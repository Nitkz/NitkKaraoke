// Lightweight festive fireworks canvas for NitkKaraoke ("Midnight Neon Stage")
// Automatically pauses when body.rest, body.rest-deep, prefers-reduced-motion, or hidden tab is active.
(function () {
    const COLORS = [
        '#FF3B6B', // Stage Rose-Magenta
        '#22D3EE', // Electric Cyan
        '#FBBF24', // Stage Amber
        '#34D399', // Emerald
        '#F8FAFC', // Crisp White
        '#A855F7'  // Neon Violet
    ];

    const MAX_PARTICLES = 180;
    const LAUNCH_INTERVAL_MS = 950;

    let canvas = null;
    let ctx = null;
    let rafId = null;
    let running = false;
    let particles = [];
    let lastFrameTime = 0;
    let lastLaunchTime = 0;
    let dpr = 1;
    let width = 0;
    let height = 0;

    let bodyObserver = null;
    let motionQuery = null;
    let motionListener = null;
    let resizeListener = null;
    let visibilityListener = null;

    function isPaused() {
        if (document.hidden) {
            return true;
        }
        if (document.body && (document.body.classList.contains('rest') || document.body.classList.contains('rest-deep'))) {
            return true;
        }
        if (motionQuery && motionQuery.matches) {
            return true;
        }
        return false;
    }

    function resizeCanvas() {
        if (!canvas) return;
        dpr = Math.min(window.devicePixelRatio || 1, 2);
        width = window.innerWidth || document.documentElement.clientWidth || 1280;
        height = window.innerHeight || document.documentElement.clientHeight || 720;
        canvas.width = Math.floor(width * dpr);
        canvas.height = Math.floor(height * dpr);
        if (ctx) {
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        }
    }

    function clearCanvas() {
        if (!ctx || !canvas) return;
        ctx.save();
        ctx.setTransform(1, 0, 0, 1, 0, 0);
        ctx.clearRect(0, 0, canvas.width, canvas.height);
        ctx.restore();
    }

    function spawnBurst(x, y, count) {
        if (particles.length >= MAX_PARTICLES) return;
        const primaryColor = COLORS[Math.floor(Math.random() * COLORS.length)];
        const secondaryColor = COLORS[Math.floor(Math.random() * COLORS.length)];
        const available = Math.min(count, MAX_PARTICLES - particles.length);

        for (let i = 0; i < available; i++) {
            const angle = (Math.PI * 2 * i) / available + (Math.random() - 0.5) * 0.25;
            const speed = 1.6 + Math.random() * 3.8;
            particles.push({
                x: x,
                y: y,
                vx: Math.cos(angle) * speed,
                vy: Math.sin(angle) * speed - 0.6,
                alpha: 1,
                decay: 0.012 + Math.random() * 0.014,
                size: 1.8 + Math.random() * 2.2,
                color: i % 3 === 0 ? secondaryColor : primaryColor
            });
        }
    }

    function launchRandomBurst() {
        const x = width * (0.15 + Math.random() * 0.7);
        const y = height * (0.14 + Math.random() * 0.36);
        spawnBurst(x, y, 24 + Math.floor(Math.random() * 14));
    }

    function frame(now) {
        rafId = null;
        if (!running || !ctx) return;

        if (isPaused()) {
            particles = [];
            clearCanvas();
            return;
        }

        const dt = lastFrameTime ? Math.min((now - lastFrameTime) / 16.667, 2.5) : 1;
        lastFrameTime = now;

        if (now - lastLaunchTime >= LAUNCH_INTERVAL_MS) {
            launchRandomBurst();
            lastLaunchTime = now;
        }

        // Fade previous frame gently without painting an opaque background
        ctx.globalCompositeOperation = 'destination-out';
        ctx.fillStyle = 'rgba(0, 0, 0, 0.22)';
        ctx.fillRect(0, 0, width, height);
        ctx.globalCompositeOperation = 'lighter';

        for (let i = particles.length - 1; i >= 0; i--) {
            const p = particles[i];
            p.x += p.vx * dt;
            p.y += p.vy * dt;
            p.vy += 0.045 * dt; // subtle gravity
            p.vx *= 0.985;
            p.alpha -= p.decay * dt;

            if (p.alpha <= 0.02) {
                particles.splice(i, 1);
                continue;
            }

            ctx.globalAlpha = p.alpha;
            ctx.fillStyle = p.color;
            ctx.beginPath();
            ctx.arc(p.x, p.y, p.size, 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.globalAlpha = 1;
        ctx.globalCompositeOperation = 'source-over';

        rafId = requestAnimationFrame(frame);
    }

    function ensureLoop() {
        if (!running) return;
        if (isPaused()) {
            if (rafId !== null) {
                cancelAnimationFrame(rafId);
                rafId = null;
            }
            particles = [];
            clearCanvas();
            return;
        }
        if (rafId === null) {
            lastFrameTime = 0;
            lastLaunchTime = performance.now() - LAUNCH_INTERVAL_MS + 150;
            rafId = requestAnimationFrame(frame);
        }
    }

    function detachListeners() {
        if (bodyObserver) {
            bodyObserver.disconnect();
            bodyObserver = null;
        }
        if (motionQuery && motionListener) {
            if (typeof motionQuery.removeEventListener === 'function') {
                motionQuery.removeEventListener('change', motionListener);
            } else if (typeof motionQuery.removeListener === 'function') {
                motionQuery.removeListener(motionListener);
            }
        }
        motionQuery = null;
        motionListener = null;

        if (resizeListener) {
            window.removeEventListener('resize', resizeListener);
            resizeListener = null;
        }
        if (visibilityListener) {
            document.removeEventListener('visibilitychange', visibilityListener);
            visibilityListener = null;
        }
    }

    function startFireworks(canvasId) {
        stopFireworks();

        const el = document.getElementById(canvasId);
        if (!el || !(el instanceof HTMLCanvasElement)) {
            return false;
        }

        canvas = el;
        ctx = canvas.getContext('2d');
        if (!ctx) {
            return false;
        }

        running = true;
        particles = [];
        resizeCanvas();

        if (window.matchMedia) {
            motionQuery = window.matchMedia('(prefers-reduced-motion: reduce)');
            motionListener = () => ensureLoop();
            if (typeof motionQuery.addEventListener === 'function') {
                motionQuery.addEventListener('change', motionListener);
            } else if (typeof motionQuery.addListener === 'function') {
                motionQuery.addListener(motionListener);
            }
        }

        if (document.body && typeof MutationObserver === 'function') {
            bodyObserver = new MutationObserver(() => ensureLoop());
            bodyObserver.observe(document.body, {
                attributes: true,
                attributeFilter: ['class']
            });
        }

        resizeListener = () => resizeCanvas();
        window.addEventListener('resize', resizeListener, { passive: true });

        visibilityListener = () => ensureLoop();
        document.addEventListener('visibilitychange', visibilityListener);

        ensureLoop();
        return true;
    }

    function stopFireworks() {
        running = false;
        if (rafId !== null) {
            cancelAnimationFrame(rafId);
            rafId = null;
        }
        detachListeners();
        particles = [];
        clearCanvas();
        canvas = null;
        ctx = null;
    }

    function triggerSound(soundKey) {
        if (!soundKey) return;
        try {
            if (window.nitkSfx && typeof window.nitkSfx.play === 'function') {
                window.nitkSfx.play(soundKey);
            }
        } catch {
            // Ignore if SFX engine is not loaded
        }
    }

    window.nitkFestive = {
        startFireworks,
        stopFireworks,
        triggerSound
    };
})();
