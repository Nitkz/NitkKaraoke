// DJ Soundboard SFX Engine (Web Audio API) for NitkKaraoke
// Exposes window.nitkSfx with procedural Web Audio synthesis + optional /sfx/manifest.json audio buffer preloading.
(function () {
    'use strict';

    const DEFAULT_CATALOG = [
        { key: 'applause', label: 'Applause', icon: '👏', attackType: 'fade', defaultVolume: 0.9, url: null },
        { key: 'airhorn', label: 'Airhorn', icon: '📯', attackType: 'fade', defaultVolume: 0.85, url: null },
        { key: 'rimshot', label: 'Rimshot', icon: '🥁', attackType: 'instant', defaultVolume: 0.95, url: null },
        { key: 'boom', label: 'Boom', icon: '💥', attackType: 'instant', defaultVolume: 0.95, url: null },
        { key: 'ding', label: 'Ding', icon: '🔔', attackType: 'instant', defaultVolume: 0.85, url: null },
        { key: 'cheer', label: 'Cheer', icon: '🎉', attackType: 'fade', defaultVolume: 0.9, url: null }
    ];

    let audioCtx = null;
    let masterGain = null;
    let compressor = null;
    let masterVolumePercent = 100; // 0..150
    let catalog = DEFAULT_CATALOG.map(item => ({ ...item }));
    const decodedBuffers = new Map();
    const activeVoices = new Set();
    let manifestLoadPromise = null;
    let gestureListenersAttached = false;
    let noiseBufferCache = null;

    function clamp(val, min, max) {
        return Math.min(max, Math.max(min, val));
    }

    function ensureAudioGraph() {
        if (!audioCtx) {
            const Ctx = window.AudioContext || window.webkitAudioContext;
            if (!Ctx) {
                return null;
            }
            audioCtx = new Ctx();

            masterGain = audioCtx.createGain();
            masterGain.gain.value = masterVolumePercent / 100;

            compressor = audioCtx.createDynamicsCompressor();
            compressor.threshold.setValueAtTime(-14, audioCtx.currentTime);
            compressor.knee.setValueAtTime(18, audioCtx.currentTime);
            compressor.ratio.setValueAtTime(8, audioCtx.currentTime);
            compressor.attack.setValueAtTime(0.003, audioCtx.currentTime);
            compressor.release.setValueAtTime(0.2, audioCtx.currentTime);

            masterGain.connect(compressor);
            compressor.connect(audioCtx.destination);
        }

        return audioCtx;
    }

    function unlockAudioContext() {
        const ctx = ensureAudioGraph();
        if (ctx && ctx.state === 'suspended') {
            ctx.resume().catch(() => {
                // Ignore if browser still requires a direct user gesture
            });
        }
    }

    function attachGestureUnlock() {
        if (gestureListenersAttached || typeof document === 'undefined') {
            return;
        }
        gestureListenersAttached = true;

        const onGesture = () => {
            unlockAudioContext();
            if (audioCtx && audioCtx.state === 'running') {
                document.removeEventListener('pointerdown', onGesture, true);
                document.removeEventListener('touchstart', onGesture, true);
                document.removeEventListener('keydown', onGesture, true);
                document.removeEventListener('click', onGesture, true);
            }
        };

        document.addEventListener('pointerdown', onGesture, { capture: true, passive: true });
        document.addEventListener('touchstart', onGesture, { capture: true, passive: true });
        document.addEventListener('keydown', onGesture, { capture: true, passive: true });
        document.addEventListener('click', onGesture, { capture: true, passive: true });
    }

    function getNoiseBuffer(ctx) {
        if (noiseBufferCache && noiseBufferCache.sampleRate === ctx.sampleRate) {
            return noiseBufferCache;
        }
        const length = ctx.sampleRate * 3;
        const buffer = ctx.createBuffer(1, length, ctx.sampleRate);
        const data = buffer.getChannelData(0);
        for (let i = 0; i < length; i++) {
            data[i] = Math.random() * 2 - 1;
        }
        noiseBufferCache = buffer;
        return buffer;
    }

    function registerVoice(stopFn, durationMs) {
        const entry = { stop: stopFn, timerId: null };
        activeVoices.add(entry);
        entry.timerId = setTimeout(() => {
            activeVoices.delete(entry);
        }, durationMs + 120);
        return entry;
    }

    async function loadManifestAndBuffers() {
        if (manifestLoadPromise) {
            return manifestLoadPromise;
        }

        manifestLoadPromise = (async () => {
            try {
                const response = await fetch('/sfx/manifest.json', { cache: 'no-cache' });
                if (!response.ok) {
                    return;
                }
                const data = await response.json();
                const items = Array.isArray(data) ? data : (Array.isArray(data?.sounds) ? data.sounds : null);
                if (!items || items.length === 0) {
                    return;
                }

                const byKey = new Map(catalog.map(c => [c.key, c]));
                for (const item of items) {
                    if (!item || !item.key) continue;
                    const key = String(item.key).trim().toLowerCase();
                    const merged = {
                        key,
                        label: item.label || byKey.get(key)?.label || key,
                        icon: item.icon || byKey.get(key)?.icon || '🔊',
                        attackType: item.attackType === 'fade' ? 'fade' : (item.attackType === 'instant' ? 'instant' : (byKey.get(key)?.attackType || 'instant')),
                        defaultVolume: typeof item.defaultVolume === 'number' ? clamp(item.defaultVolume, 0, 1.5) : (byKey.get(key)?.defaultVolume ?? 0.9),
                        url: item.url || item.audioUrl || item.src || null
                    };
                    byKey.set(key, merged);
                }
                catalog = Array.from(byKey.values());

                const ctx = ensureAudioGraph();
                if (!ctx) return;

                await Promise.all(catalog.map(async (item) => {
                    if (!item.url) return;
                    try {
                        const audioRes = await fetch(item.url);
                        if (!audioRes.ok) return;
                        const arrayBuf = await audioRes.arrayBuffer();
                        const decoded = await ctx.decodeAudioData(arrayBuf);
                        decodedBuffers.set(item.key, decoded);
                    } catch {
                        // Fallback to procedural Web Audio synthesis if file fails to load/decode
                    }
                }));
            } catch {
                // Keep default catalog and procedural synthesis
            }
        })();

        return manifestLoadPromise;
    }

    function playDecodedBuffer(ctx, buffer, gainLevel, attackType) {
        const now = ctx.currentTime;
        const source = ctx.createBufferSource();
        source.buffer = buffer;

        const voiceGain = ctx.createGain();
        if (attackType === 'fade') {
            voiceGain.gain.setValueAtTime(0.0001, now);
            voiceGain.gain.linearRampToValueAtTime(gainLevel, now + 0.14);
        } else {
            voiceGain.gain.setValueAtTime(gainLevel, now);
        }

        source.connect(voiceGain);
        voiceGain.connect(masterGain);

        let stopped = false;
        const stopFn = () => {
            if (stopped) return;
            stopped = true;
            try {
                const t = ctx.currentTime;
                voiceGain.gain.cancelScheduledValues(t);
                voiceGain.gain.setValueAtTime(voiceGain.gain.value, t);
                voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
                source.stop(t + 0.035);
            } catch {
                // Ignore if already stopped
            }
        };

        const entry = registerVoice(stopFn, buffer.duration * 1000);
        source.onended = () => {
            if (entry.timerId) clearTimeout(entry.timerId);
            activeVoices.delete(entry);
        };
        source.start(now);
    }

    function playApplause(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 2.2;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(0.0001, now);
        voiceGain.gain.linearRampToValueAtTime(gainLevel * 0.85, now + 0.22);
        voiceGain.gain.setValueAtTime(gainLevel * 0.85, now + 1.35);
        voiceGain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
        voiceGain.connect(masterGain);

        const nodes = [];
        const noiseBuf = getNoiseBuffer(ctx);

        // Layered crowd clap texture using multiple bandpass-filtered noise bursts
        const bands = [950, 1450, 2100];
        bands.forEach((freq, idx) => {
            const src = ctx.createBufferSource();
            src.buffer = noiseBuf;
            src.loop = true;

            const filter = ctx.createBiquadFilter();
            filter.type = 'bandpass';
            filter.frequency.setValueAtTime(freq, now);
            filter.Q.setValueAtTime(1.1, now);

            const lfo = ctx.createOscillator();
            const lfoGain = ctx.createGain();
            lfo.frequency.setValueAtTime(7.5 + idx * 2.3, now);
            lfoGain.gain.setValueAtTime(0.28, now);

            const bandGain = ctx.createGain();
            bandGain.gain.setValueAtTime(0.55, now);

            lfo.connect(lfoGain);
            lfoGain.connect(bandGain.gain);
            src.connect(filter);
            filter.connect(bandGain);
            bandGain.connect(voiceGain);

            src.start(now, idx * 0.37);
            lfo.start(now);
            src.stop(now + duration + 0.05);
            lfo.stop(now + duration + 0.05);
            nodes.push(src, lfo);
        });

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            nodes.forEach(n => { try { n.stop(t + 0.035); } catch { } });
        }, duration * 1000);
    }

    function playAirhorn(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 0.9;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(0.0001, now);
        // Smooth fade-in
        voiceGain.gain.linearRampToValueAtTime(gainLevel * 0.75, now + 0.06);
        voiceGain.gain.setValueAtTime(gainLevel * 0.75, now + 0.65);
        voiceGain.gain.exponentialRampToValueAtTime(0.0001, now + duration);

        const filter = ctx.createBiquadFilter();
        filter.type = 'lowpass';
        filter.frequency.setValueAtTime(2800, now);
        filter.Q.setValueAtTime(2.5, now);

        filter.connect(voiceGain);
        voiceGain.connect(masterGain);

        const freqs = [466.16, 587.33, 698.46]; // Bb4, D5, F5 brassy chord
        const oscs = [];
        freqs.forEach((f, i) => {
            const osc = ctx.createOscillator();
            osc.type = i === 0 ? 'sawtooth' : 'square';
            osc.frequency.setValueAtTime(f * 0.97, now);
            osc.frequency.exponentialRampToValueAtTime(f, now + 0.045);
            osc.detune.setValueAtTime((i - 1) * 9, now);

            const oscGain = ctx.createGain();
            oscGain.gain.setValueAtTime(0.32, now);
            osc.connect(oscGain);
            oscGain.connect(filter);
            osc.start(now);
            osc.stop(now + duration + 0.04);
            oscs.push(osc);
        });

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            oscs.forEach(o => { try { o.stop(t + 0.035); } catch { } });
        }, duration * 1000);
    }

    function playRimshot(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 0.78;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(gainLevel, now);
        voiceGain.connect(masterGain);

        const nodes = [];
        const noiseBuf = getNoiseBuffer(ctx);

        // Two punchy drum hits ("ba-dum")
        [0.0, 0.14].forEach((offset, idx) => {
            const t = now + offset;
            const osc = ctx.createOscillator();
            const g = ctx.createGain();
            osc.type = 'triangle';
            osc.frequency.setValueAtTime(idx === 0 ? 195 : 245, t);
            osc.frequency.exponentialRampToValueAtTime(idx === 0 ? 95 : 120, t + 0.09);

            g.gain.setValueAtTime(0.85, t);
            g.gain.exponentialRampToValueAtTime(0.0001, t + 0.11);

            osc.connect(g);
            g.connect(voiceGain);
            osc.start(t);
            osc.stop(t + 0.12);
            nodes.push(osc);

            // Snare snap
            const snap = ctx.createBufferSource();
            snap.buffer = noiseBuf;
            const bp = ctx.createBiquadFilter();
            bp.type = 'bandpass';
            bp.frequency.setValueAtTime(2400, t);
            const sg = ctx.createGain();
            sg.gain.setValueAtTime(0.45, t);
            sg.gain.exponentialRampToValueAtTime(0.0001, t + 0.06);
            snap.connect(bp);
            bp.connect(sg);
            sg.connect(voiceGain);
            snap.start(t);
            snap.stop(t + 0.07);
            nodes.push(snap);
        });

        // Bright cymbal crash ("tss")
        const cymTime = now + 0.28;
        const cym = ctx.createBufferSource();
        cym.buffer = noiseBuf;
        const hp = ctx.createBiquadFilter();
        hp.type = 'highpass';
        hp.frequency.setValueAtTime(5500, cymTime);
        const cg = ctx.createGain();
        cg.gain.setValueAtTime(0.75, cymTime);
        cg.gain.exponentialRampToValueAtTime(0.0001, now + duration);
        cym.connect(hp);
        hp.connect(cg);
        cg.connect(voiceGain);
        cym.start(cymTime);
        cym.stop(now + duration + 0.03);
        nodes.push(cym);

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            nodes.forEach(n => { try { n.stop(t + 0.035); } catch { } });
        }, duration * 1000);
    }

    function playBoom(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 0.85;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(gainLevel, now);
        voiceGain.connect(masterGain);

        // Sub-bass drop
        const sub = ctx.createOscillator();
        sub.type = 'sine';
        sub.frequency.setValueAtTime(135, now);
        sub.frequency.exponentialRampToValueAtTime(32, now + 0.45);
        const subGain = ctx.createGain();
        subGain.gain.setValueAtTime(1.0, now);
        subGain.gain.exponentialRampToValueAtTime(0.0001, now + 0.65);
        sub.connect(subGain);
        subGain.connect(voiceGain);
        sub.start(now);
        sub.stop(now + 0.7);

        // Lowpass explosion rumble
        const noise = ctx.createBufferSource();
        noise.buffer = getNoiseBuffer(ctx);
        const lp = ctx.createBiquadFilter();
        lp.type = 'lowpass';
        lp.frequency.setValueAtTime(520, now);
        lp.frequency.exponentialRampToValueAtTime(75, now + duration);
        const nGain = ctx.createGain();
        nGain.gain.setValueAtTime(0.85, now);
        nGain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
        noise.connect(lp);
        lp.connect(nGain);
        nGain.connect(voiceGain);
        noise.start(now);
        noise.stop(now + duration + 0.04);

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            try { sub.stop(t + 0.035); } catch { }
            try { noise.stop(t + 0.035); } catch { }
        }, duration * 1000);
    }

    function playDing(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 1.15;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(gainLevel, now);
        voiceGain.connect(masterGain);

        const partials = [
            { freq: 1046.5, amp: 0.65, decay: 1.1 },  // C6
            { freq: 2093.0, amp: 0.32, decay: 0.75 }, // C7
            { freq: 3135.96, amp: 0.18, decay: 0.45 } // G7
        ];

        const oscs = [];
        partials.forEach(p => {
            const osc = ctx.createOscillator();
            osc.type = 'sine';
            osc.frequency.setValueAtTime(p.freq, now);

            const g = ctx.createGain();
            g.gain.setValueAtTime(0.0001, now);
            g.gain.linearRampToValueAtTime(p.amp, now + 0.004); // Instant chime attack
            g.gain.exponentialRampToValueAtTime(0.0001, now + p.decay);

            osc.connect(g);
            g.connect(voiceGain);
            osc.start(now);
            osc.stop(now + p.decay + 0.04);
            oscs.push(osc);
        });

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            oscs.forEach(o => { try { o.stop(t + 0.035); } catch { } });
        }, duration * 1000);
    }

    function playCheer(ctx, gainLevel) {
        const now = ctx.currentTime;
        const duration = 2.0;
        const voiceGain = ctx.createGain();
        voiceGain.gain.setValueAtTime(0.0001, now);
        voiceGain.gain.linearRampToValueAtTime(gainLevel * 0.85, now + 0.18);
        voiceGain.gain.setValueAtTime(gainLevel * 0.85, now + 1.2);
        voiceGain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
        voiceGain.connect(masterGain);

        const nodes = [];
        const noiseBuf = getNoiseBuffer(ctx);

        // Crowd roar formants
        [650, 1350].forEach((freq, idx) => {
            const src = ctx.createBufferSource();
            src.buffer = noiseBuf;
            src.loop = true;

            const bp = ctx.createBiquadFilter();
            bp.type = 'bandpass';
            bp.frequency.setValueAtTime(freq, now);
            bp.frequency.linearRampToValueAtTime(freq * 1.18, now + 0.5);
            bp.Q.setValueAtTime(1.6, now);

            const g = ctx.createGain();
            g.gain.setValueAtTime(0.55, now);

            src.connect(bp);
            bp.connect(g);
            g.connect(voiceGain);
            src.start(now, idx * 0.45);
            src.stop(now + duration + 0.04);
            nodes.push(src);
        });

        // Celebratory bright major triad shimmer
        [523.25, 659.25, 783.99].forEach((freq, idx) => {
            const osc = ctx.createOscillator();
            osc.type = 'triangle';
            osc.frequency.setValueAtTime(freq, now);
            osc.detune.setValueAtTime((idx - 1) * 6, now);

            const g = ctx.createGain();
            g.gain.setValueAtTime(0.0001, now);
            g.gain.linearRampToValueAtTime(0.14, now + 0.2);
            g.gain.exponentialRampToValueAtTime(0.0001, now + 1.4);

            osc.connect(g);
            g.connect(voiceGain);
            osc.start(now);
            osc.stop(now + 1.45);
            nodes.push(osc);
        });

        registerVoice(() => {
            const t = ctx.currentTime;
            voiceGain.gain.cancelScheduledValues(t);
            voiceGain.gain.setValueAtTime(Math.max(0.0001, voiceGain.gain.value), t);
            voiceGain.gain.exponentialRampToValueAtTime(0.0001, t + 0.03);
            nodes.forEach(n => { try { n.stop(t + 0.035); } catch { } });
        }, duration * 1000);
    }

    const SYNTH_MAP = {
        applause: playApplause,
        airhorn: playAirhorn,
        rimshot: playRimshot,
        boom: playBoom,
        ding: playDing,
        cheer: playCheer
    };

    const api = {
        async init() {
            attachGestureUnlock();
            const ctx = ensureAudioGraph();
            await loadManifestAndBuffers();
            return {
                ok: !!ctx,
                state: ctx ? ctx.state : 'unavailable',
                catalogCount: catalog.length
            };
        },

        async play(sfxKey, volumeScale = 1.0) {
            if (!sfxKey) return false;
            const key = String(sfxKey).trim().toLowerCase();

            attachGestureUnlock();
            const ctx = ensureAudioGraph();
            if (!ctx) return false;

            if (ctx.state === 'suspended') {
                try {
                    await ctx.resume();
                } catch {
                    // Continue; some browsers resume synchronously on gesture
                }
            }

            if (!manifestLoadPromise) {
                loadManifestAndBuffers();
            }

            const item = catalog.find(c => c.key === key);
            const defaultVol = item ? item.defaultVolume : 0.9;
            const scale = typeof volumeScale === 'number' && !Number.isNaN(volumeScale)
                ? clamp(volumeScale, 0, 2.0)
                : 1.0;
            const gainLevel = clamp(defaultVol * scale, 0.0001, 1.8);

            const buffer = decodedBuffers.get(key);
            if (buffer) {
                playDecodedBuffer(ctx, buffer, gainLevel, item?.attackType || 'instant');
                return true;
            }

            const synth = SYNTH_MAP[key] || SYNTH_MAP.ding;
            synth(ctx, gainLevel);
            return true;
        },

        setMasterVolume(percent) {
            const clamped = clamp(Number(percent) || 0, 0, 150);
            masterVolumePercent = clamped;
            if (masterGain && audioCtx) {
                masterGain.gain.setTargetAtTime(clamped / 100, audioCtx.currentTime, 0.015);
            }
            return clamped;
        },

        stopAll() {
            const voices = Array.from(activeVoices);
            activeVoices.clear();
            voices.forEach(entry => {
                if (entry.timerId) clearTimeout(entry.timerId);
                try {
                    entry.stop();
                } catch {
                    // Ignore stop errors
                }
            });
        },

        getCatalog() {
            return catalog.map(item => ({
                key: item.key,
                label: item.label,
                icon: item.icon,
                attackType: item.attackType,
                defaultVolume: item.defaultVolume,
                hasAudioFile: decodedBuffers.has(item.key)
            }));
        }
    };

    attachGestureUnlock();
    window.nitkSfx = api;
})();
