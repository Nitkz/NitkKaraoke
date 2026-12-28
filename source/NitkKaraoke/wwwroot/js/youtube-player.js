window.nitkKaraokePlayer = (function () {
    let player = null;
    let dotNetRef = null;
    let pendingVideoId = null;
    let apiLoaded = false;
    let keyHandler = null;

    let lastKnownVolume = 100;
    let pendingRestoreVolume = null;
    let fadeTimer = null;
    let autoplayCheckTimer = null;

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

    function clearFade() {
        if (fadeTimer) {
            clearInterval(fadeTimer);
            fadeTimer = null;
        }
    }

    function restoreVolumeIfNeeded() {
        if (pendingRestoreVolume !== null && player && typeof player.setVolume === 'function') {
            player.setVolume(pendingRestoreVolume);
            if (pendingRestoreVolume > 0 && player.isMuted && player.isMuted()) {
                player.unMute();
            }
            pendingRestoreVolume = null;
        }
    }

    function clearAutoplayCheck() {
        if (autoplayCheckTimer) {
            clearTimeout(autoplayCheckTimer);
            autoplayCheckTimer = null;
        }
    }

    function scheduleAutoplayCheck() {
        clearAutoplayCheck();
        autoplayCheckTimer = setTimeout(function () {
            if (!player || typeof player.getPlayerState !== 'function') return;
            const state = player.getPlayerState();
            // -1: unstarted, 5: cued, 2: paused (when autoplay was expected)
            if (state === -1 || state === 5 || state === 2) {
                if (dotNetRef) {
                    dotNetRef.invokeMethodAsync('OnAutoplayBlocked', true);
                }
            }
        }, 1500);
    }

    function createOrLoad(videoId) {
        if (!window.YT || !window.YT.Player) {
            pendingVideoId = videoId;
            ensureApiLoaded();
            return;
        }

        clearFade();
        restoreVolumeIfNeeded();

        if (player) {
            player.loadVideoById(videoId);
            scheduleAutoplayCheck();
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
                onReady: function () {
                    if (player && typeof player.getVolume === 'function') {
                        const vol = player.getVolume();
                        if (vol > 0) lastKnownVolume = vol;
                    }
                    scheduleAutoplayCheck();
                },
                onStateChange: function (event) {
                    if (event.data === window.YT.PlayerState.PLAYING) {
                        clearAutoplayCheck();
                        restoreVolumeIfNeeded();
                        if (dotNetRef) {
                            dotNetRef.invokeMethodAsync('OnAutoplayBlocked', false);
                        }
                    }
                    if (event.data === window.YT.PlayerState.ENDED && dotNetRef) {
                        dotNetRef.invokeMethodAsync('OnVideoEnded');
                    }
                    if (dotNetRef) {
                        dotNetRef.invokeMethodAsync('OnPlayerStateChanged', event.data);
                    }
                },
                onError: function (event) {
                    clearAutoplayCheck();
                    clearFade();
                    if (dotNetRef) {
                        dotNetRef.invokeMethodAsync('OnVideoError', event.data);
                    }
                }
            }
        });
    }

    function attachShortcuts() {
        if (keyHandler) return;
        keyHandler = function (e) {
            const target = e.target;
            const tag = (target && target.tagName) ? target.tagName.toLowerCase() : '';
            const inputType = (target && target.type) ? target.type.toLowerCase() : '';
            if ((tag === 'input' && inputType !== 'range') || tag === 'textarea' || tag === 'select' || e.isComposing) {
                return;
            }

            if (e.code === 'Space') {
                e.preventDefault();
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutTogglePlay');
            } else if (e.key === 'n' || e.key === 'N') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutNext');
            } else if (e.key === 'r' || e.key === 'R') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutRestart');
            } else if (e.key === 's' || e.key === 'S') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutFadeStop');
            } else if (e.key === '[') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutTempoDelta', -1);
            } else if (e.key === ']') {
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnShortcutTempoDelta', 1);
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
            clearFade();
            restoreVolumeIfNeeded();
            if (player && typeof player.playVideo === 'function') player.playVideo();
        },
        pause: function () {
            clearFade();
            if (player && typeof player.pauseVideo === 'function') player.pauseVideo();
        },
        resumeFromAutoplayGate: function () {
            clearAutoplayCheck();
            restoreVolumeIfNeeded();
            if (player && typeof player.playVideo === 'function') {
                player.playVideo();
            }
        },
        seekTo: function (seconds) {
            if (!player || typeof player.seekTo !== 'function') return;
            const target = Math.max(0, Number(seconds) || 0);
            player.seekTo(target, true);
        },
        seekRelative: function (deltaSeconds) {
            if (!player || typeof player.getCurrentTime !== 'function' || typeof player.seekTo !== 'function') return;
            const cur = player.getCurrentTime() || 0;
            const dur = (typeof player.getDuration === 'function' ? player.getDuration() : 0) || 0;
            let next = Math.max(0, cur + (Number(deltaSeconds) || 0));
            if (dur > 0) {
                next = Math.min(dur, next);
            }
            player.seekTo(next, true);
        },
        restart: function () {
            clearFade();
            restoreVolumeIfNeeded();
            if (!player) return;
            if (typeof player.seekTo === 'function') {
                player.seekTo(0, true);
            }
            if (typeof player.playVideo === 'function') {
                player.playVideo();
            }
        },
        setPlaybackRate: function (rate) {
            if (!player || typeof player.setPlaybackRate !== 'function') return 1;
            const nextRate = Number(rate) || 1;
            player.setPlaybackRate(nextRate);
            return typeof player.getPlaybackRate === 'function' ? player.getPlaybackRate() : nextRate;
        },
        fadeOutStop: function (durationMs) {
            if (!player || typeof player.getVolume !== 'function' || typeof player.setVolume !== 'function') return;
            clearFade();

            const totalMs = Math.max(200, Number(durationMs) || 1500);
            const startVol = player.getVolume();
            if (startVol > 0) {
                lastKnownVolume = startVol;
            }
            pendingRestoreVolume = lastKnownVolume > 0 ? lastKnownVolume : 100;

            if (startVol <= 0) {
                if (typeof player.pauseVideo === 'function') player.pauseVideo();
                if (dotNetRef) dotNetRef.invokeMethodAsync('OnFadeOutCompleted');
                return;
            }

            const stepMs = 50;
            const steps = Math.max(1, Math.round(totalMs / stepMs));
            let currentStep = 0;

            fadeTimer = setInterval(function () {
                currentStep++;
                const progress = Math.min(1, currentStep / steps);
                const nextVol = Math.round(startVol * (1 - progress));
                if (player && typeof player.setVolume === 'function') {
                    player.setVolume(Math.max(0, nextVol));
                }

                if (progress >= 1) {
                    clearFade();
                    if (player && typeof player.pauseVideo === 'function') {
                        player.pauseVideo();
                    }
                    if (dotNetRef) {
                        dotNetRef.invokeMethodAsync('OnFadeOutCompleted');
                    }
                }
            }, stepMs);
        },
        setVolume: function (volume) {
            if (!player || typeof player.setVolume !== 'function') return;
            clearFade();
            pendingRestoreVolume = null;
            const next = Math.max(0, Math.min(100, Math.round(Number(volume) || 0)));
            player.setVolume(next);
            if (next > 0) {
                lastKnownVolume = next;
                if (player.isMuted && player.isMuted()) {
                    player.unMute();
                }
            }
        },
        adjustVolume: function (delta) {
            if (!player || typeof player.getVolume !== 'function') return;
            clearFade();
            pendingRestoreVolume = null;
            const next = Math.max(0, Math.min(100, player.getVolume() + delta));
            player.setVolume(next);
            if (next > 0) {
                lastKnownVolume = next;
                if (player.isMuted && player.isMuted()) {
                    player.unMute();
                }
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
        getPlaybackInfo: function () {
            if (!player || typeof player.getDuration !== 'function' || typeof player.getCurrentTime !== 'function') {
                return {
                    currentTime: 0,
                    duration: 0,
                    playbackRate: 1,
                    volume: lastKnownVolume,
                    isMuted: false,
                    playerState: -1
                };
            }
            const dur = player.getDuration() || 0;
            const cur = player.getCurrentTime() || 0;
            const rate = typeof player.getPlaybackRate === 'function' ? (player.getPlaybackRate() || 1) : 1;
            const vol = typeof player.getVolume === 'function' ? player.getVolume() : lastKnownVolume;
            const muted = typeof player.isMuted === 'function' ? player.isMuted() : false;
            const state = typeof player.getPlayerState === 'function' ? player.getPlayerState() : -1;
            return {
                currentTime: Math.max(0, cur),
                duration: Math.max(0, dur),
                playbackRate: rate,
                volume: vol,
                isMuted: muted,
                playerState: state
            };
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
            clearFade();
            clearAutoplayCheck();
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
