window.nitkKaraokePlayer = (function () {
    let player = null;
    let dotNetRef = null;
    let pendingVideoId = null;
    let apiLoaded = false;
    let keyHandler = null;

    function ensureApiLoaded() {
        if (apiLoaded || document.getElementById('yt-iframe-api')) return;
        apiLoaded = true;
        const tag = document.createElement('script');
        tag.id = 'yt-iframe-api';
        tag.src = 'https://www.youtube.com/iframe_api';
        document.head.appendChild(tag);
    }

    window.onYouTubeIframeAPIReady = function () {
        if (pendingVideoId) {
            createOrLoad(pendingVideoId);
        }
    };

    function createOrLoad(videoId) {
        if (!window.YT || !window.YT.Player) {
            pendingVideoId = videoId;
            ensureApiLoaded();
            return;
        }

        if (player) {
            player.loadVideoById(videoId);
            return;
        }

        player = new window.YT.Player('yt-player-host', {
            width: '100%',
            height: '100%',
            videoId: videoId,
            playerVars: {
                autoplay: 1,
                rel: 0,
                modestbranding: 1,
                playsinline: 1
            },
            events: {
                onStateChange: function (event) {
                    if (event.data === window.YT.PlayerState.ENDED && dotNetRef) {
                        dotNetRef.invokeMethodAsync('OnVideoEnded');
                    }
                }
            }
        });
    }

    function attachShortcuts() {
        if (keyHandler) return;
        keyHandler = function (e) {
            const tag = (e.target && e.target.tagName) ? e.target.tagName.toLowerCase() : '';
            if (tag === 'input' || tag === 'textarea' || e.isComposing) return;

            if (e.code === 'Space') {
                e.preventDefault();
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutTogglePlay');
            } else if (e.key === 'n' || e.key === 'N') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutNext');
            } else if (e.key === 'f' || e.key === 'F') {
                toggleFullscreen('screen-player-container');
            }
        };
        window.addEventListener('keydown', keyHandler);
    }

    function toggleFullscreen(elementId) {
        const el = document.getElementById(elementId) || document.documentElement;
        if (!document.fullscreenElement) {
            if (el.requestFullscreen) el.requestFullscreen().catch(() => {});
        } else if (document.exitFullscreen) {
            document.exitFullscreen().catch(() => {});
        }
    }

    return {
        init: function (ref) {
            dotNetRef = ref;
            ensureApiLoaded();
            attachShortcuts();
        },
        loadVideo: function (videoId) {
            if (!videoId) return;
            createOrLoad(videoId);
        },
        play: function () {
            if (player && typeof player.playVideo === 'function') player.playVideo();
        },
        pause: function () {
            if (player && typeof player.pauseVideo === 'function') player.pauseVideo();
        },
        adjustVolume: function (delta) {
            if (!player || typeof player.getVolume !== 'function') return;
            const next = Math.max(0, Math.min(100, player.getVolume() + delta));
            player.setVolume(next);
            if (next > 0 && player.isMuted && player.isMuted()) {
                player.unMute();
            }
        },
        toggleMute: function () {
            if (!player || typeof player.isMuted !== 'function') return;
            if (player.isMuted()) player.unMute();
            else player.mute();
        },
        toggleFullscreen: function (elementId) {
            toggleFullscreen(elementId);
        },
        getRemainingSeconds: function () {
            if (!player || typeof player.getDuration !== 'function' || typeof player.getCurrentTime !== 'function') {
                return -1;
            }
            const dur = player.getDuration();
            const cur = player.getCurrentTime();
            if (!dur || dur <= 0) return -1;
            return Math.max(0, dur - cur);
        },
        savePref: function (key, value) {
            try { localStorage.setItem(key, value ?? ''); } catch {}
        },
        loadPref: function (key) {
            try { return localStorage.getItem(key) || ''; } catch { return ''; }
        },
        destroy: function () {
            if (keyHandler) {
                window.removeEventListener('keydown', keyHandler);
                keyHandler = null;
            }
            if (player && typeof player.destroy === 'function') {
                player.destroy();
                player = null;
            }
            dotNetRef = null;
        }
    };
})();
