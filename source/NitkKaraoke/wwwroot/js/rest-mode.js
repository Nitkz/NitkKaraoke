// Screen Wake Lock and Idle/Rest Mode manager for NitkKaraoke
(function () {
    const REST_IDLE_MS = 3 * 60 * 1000;       // 3 minutes
    const DEEP_REST_IDLE_MS = 30 * 60 * 1000; // 30 minutes
    const ACTIVITY_THROTTLE_MS = 1000;

    let wakeLockSentinel = null;
    let isPlaying = false;
    let restTimerId = null;
    let deepRestTimerId = null;
    let currentState = 'active'; // 'active' | 'rest' | 'deep'
    let dotNetRef = null;
    let jsCallback = null;
    let initialized = false;
    let lastActivityAt = 0;

    let restIdleMs = REST_IDLE_MS;
    let deepRestIdleMs = DEEP_REST_IDLE_MS;

    function notifyStateChange(nextState) {
        if (currentState === nextState) {
            return;
        }
        currentState = nextState;

        if (typeof jsCallback === 'function') {
            try {
                jsCallback(nextState);
            } catch {
                // Ignore callback errors
            }
        }

        if (dotNetRef && typeof dotNetRef.invokeMethodAsync === 'function') {
            dotNetRef.invokeMethodAsync('OnRestStateChanged', nextState).catch(() => {
                // Ignore if Blazor circuit/component is disposed
            });
        }
    }

    function clearTimers() {
        if (restTimerId !== null) {
            clearTimeout(restTimerId);
            restTimerId = null;
        }
        if (deepRestTimerId !== null) {
            clearTimeout(deepRestTimerId);
            deepRestTimerId = null;
        }
    }

    function enterRest() {
        if (!document.body) return;
        document.body.classList.add('rest');
        if (currentState !== 'deep') {
            notifyStateChange('rest');
        }
    }

    async function enterDeepRest() {
        if (!document.body) return;
        document.body.classList.add('rest', 'rest-deep');
        await releaseWakeLock();
        notifyStateChange('deep');
    }

    function scheduleTimers() {
        clearTimers();
        restTimerId = setTimeout(enterRest, restIdleMs);
        deepRestTimerId = setTimeout(enterDeepRest, deepRestIdleMs);
    }

    async function acquireWakeLock() {
        if (!('wakeLock' in navigator)) {
            return false;
        }
        if (wakeLockSentinel && !wakeLockSentinel.released) {
            return true;
        }
        try {
            wakeLockSentinel = await navigator.wakeLock.request('screen');
            wakeLockSentinel.addEventListener('release', () => {
                wakeLockSentinel = null;
            });
            return true;
        } catch {
            wakeLockSentinel = null;
            return false;
        }
    }

    async function releaseWakeLock() {
        if (!wakeLockSentinel) {
            return;
        }
        try {
            await wakeLockSentinel.release();
        } catch {
            // Ignore release errors
        } finally {
            wakeLockSentinel = null;
        }
    }

    function wake() {
        if (document.body) {
            document.body.classList.remove('rest', 'rest-deep');
        }
        lastActivityAt = Date.now();
        scheduleTimers();

        if (currentState !== 'active') {
            notifyStateChange('active');
        }
        if (isPlaying && document.visibilityState === 'visible') {
            acquireWakeLock();
        }
    }

    async function setPlaying(playing) {
        isPlaying = Boolean(playing);
        if (isPlaying) {
            wake();
            await acquireWakeLock();
        } else {
            await releaseWakeLock();
        }
    }

    function handleActivity(event) {
        if (currentState === 'active') {
            const now = Date.now();
            if (event && event.type === 'mousemove' && now - lastActivityAt < ACTIVITY_THROTTLE_MS) {
                return;
            }
            lastActivityAt = now;
            scheduleTimers();
            return;
        }
        wake();
    }

    function handleVisibilityChange() {
        if (document.visibilityState === 'hidden') {
            enterRest();
        } else if (document.visibilityState === 'visible') {
            wake();
            if (isPlaying) {
                acquireWakeLock();
            }
        }
    }

    function attachListeners() {
        if (initialized) return;
        initialized = true;

        const activityEvents = ['pointerdown', 'keydown', 'touchstart', 'mousemove', 'wheel'];
        for (const evt of activityEvents) {
            window.addEventListener(evt, handleActivity, { passive: true });
        }
        document.addEventListener('visibilitychange', handleVisibilityChange);
        scheduleTimers();
    }

    function detachListeners() {
        if (!initialized) return;
        initialized = false;

        const activityEvents = ['pointerdown', 'keydown', 'touchstart', 'mousemove', 'wheel'];
        for (const evt of activityEvents) {
            window.removeEventListener(evt, handleActivity);
        }
        document.removeEventListener('visibilitychange', handleVisibilityChange);
        clearTimers();
    }

    function init(blazorRef, options) {
        dotNetRef = blazorRef || null;
        if (options && typeof options === 'object') {
            if (typeof options.restMs === 'number' && options.restMs > 0) {
                restIdleMs = options.restMs;
            }
            if (typeof options.deepRestMs === 'number' && options.deepRestMs > 0) {
                deepRestIdleMs = options.deepRestMs;
            }
            if (typeof options.onRestStateChanged === 'function') {
                jsCallback = options.onRestStateChanged;
            }
        }
        attachListeners();
        wake();
    }

    function dispose() {
        detachListeners();
        dotNetRef = null;
        jsCallback = null;
        releaseWakeLock();
    }

    // Auto-start idle tracking as soon as the script loads
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', attachListeners, { once: true });
    } else {
        attachListeners();
    }

    window.nitkRestMode = {
        init,
        dispose,
        acquireWakeLock,
        releaseWakeLock,
        setPlaying,
        wake,
        getState: () => currentState
    };
})();
