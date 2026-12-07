const instances = new WeakMap();
const preferenceKey = 'lup-arcade-sound-v1';
const maximumVoices = 4;
const emptyHandle = () => ({ play() {}, transition() {}, dispose() {} });
const tunes = Object.freeze({
    menu: [[440, 0.035]],
    start: [[330, 0.05], [660, 0.075]],
    point: [[988, 0.035]],
    record: [[523.25, 0.065], [659.25, 0.065], [783.99, 0.065], [1046.5, 0.12]],
    end: [[392, 0.07], [293.66, 0.07], [196, 0.12]]
});

/** Local, opt-in sound and short user-triggered transitions; no network or game state. */
export function mountArcadeExperience(root) {
    if (!root) return emptyHandle();
    if (instances.has(root)) return instances.get(root);
    const soundButton = root.querySelector('[data-arcade-sound]');
    const dialog = root.querySelector('[data-arcade-dialog]');
    const events = new AbortController();
    const motion = window.matchMedia?.('(prefers-reduced-motion: reduce)');
    const voices = new Set();
    const animations = new Set();
    let enabled = false;
    let disposed = false;
    let context = null;
    let audioAttempt = 0;
    let lastEffectAt = -Infinity;
    let observer;

    const inArcade = () => document.documentElement.dataset.theme === 'arcade';
    const visible = () => !disposed && root.isConnected !== false && inArcade()
        && !document.hidden && (!dialog || dialog.open);
    const listen = (target, name, handler) => target?.addEventListener?.(name, handler, { signal: events.signal });

    function paintSoundButton() {
        if (!soundButton) return;
        soundButton.setAttribute('aria-pressed', String(enabled));
        soundButton.textContent = enabled ? 'Lyd: til' : 'Lyd: fra';
        soundButton.setAttribute('aria-label', enabled ? 'Slå arcade-lyd fra' : 'Slå arcade-lyd til');
    }

    function releaseVoice(voice) {
        voices.delete(voice);
        try { voice.oscillator.disconnect(); } catch { /* An already closed context needs no cleanup. */ }
        try { voice.gain.disconnect(); } catch { /* An already closed context needs no cleanup. */ }
    }

    function stopSounds() {
        for (const voice of [...voices]) {
            try { voice.oscillator.stop(); } catch { /* It may already have reached its scheduled end. */ }
            releaseVoice(voice);
        }
    }

    function stopAnimations() {
        for (const animation of animations) {
            try { animation.cancel(); } catch { /* A disconnected view may already have removed it. */ }
        }
        animations.clear();
    }

    function closeAudio() {
        const oldContext = context;
        context = null;
        if (oldContext && oldContext.state !== 'closed') {
            try { Promise.resolve(oldContext.close()).catch(() => {}); } catch { /* Audio is optional. */ }
        }
    }

    function mute() {
        audioAttempt++;
        enabled = false;
        lastEffectAt = -Infinity;
        stopSounds();
        closeAudio();
        paintSoundButton();
    }

    function note(frequency, at, duration) {
        if (!context || voices.size >= maximumVoices) return;
        let oscillator, gain, voice;
        try {
            oscillator = context.createOscillator();
            gain = context.createGain();
            oscillator.type = 'square';
            oscillator.frequency.setValueAtTime(frequency, at);
            gain.gain.setValueAtTime(0, at);
            gain.gain.linearRampToValueAtTime(0.022, at + 0.004);
            gain.gain.setValueAtTime(0.022, at + Math.max(0.005, duration - 0.012));
            gain.gain.linearRampToValueAtTime(0, at + duration);
            oscillator.connect(gain);
            gain.connect(context.destination);
            voice = { oscillator, gain };
            voices.add(voice);
            oscillator.onended = () => releaseVoice(voice);
            oscillator.start(at);
            oscillator.stop(at + duration + 0.005);
        } catch {
            if (voice) voices.delete(voice);
            try { oscillator?.stop(); } catch { /* It may not have started. */ }
            try { oscillator?.disconnect(); } catch { /* Audio is optional. */ }
            try { gain?.disconnect(); } catch { /* Audio is optional. */ }
        }
    }

    function play(kind) {
        if (!enabled || !visible() || !context || context.state !== 'running' || !Object.hasOwn(tunes, kind)) return;
        const now = context.currentTime;
        if (['menu', 'point'].includes(kind) && now - lastEffectAt < (kind === 'point' ? 0.09 : 0.035)) return;
        lastEffectAt = now;
        // A new cue replaces the previous cue; rapid scoring never stacks unbounded oscillators.
        stopSounds();
        let at = now;
        for (const [frequency, duration] of tunes[kind]) {
            note(frequency, at, duration);
            at += duration + 0.012;
        }
    }

    async function toggleSound() {
        if (!visible()) return;
        if (enabled) {
            mute();
            try { localStorage.setItem(preferenceKey, 'off'); } catch { /* Storage is optional. */ }
            return;
        }
        const AudioContext = window.AudioContext || window.webkitAudioContext;
        if (!AudioContext) return;
        const attempt = ++audioAttempt;
        try {
            // Only this explicit button gesture creates or resumes an AudioContext. A saved
            // preference never arms sound on a fresh page or after leaving the arcade theme.
            context = new AudioContext();
            enabled = true;
            paintSoundButton();
            try { localStorage.setItem(preferenceKey, 'on'); } catch { /* Storage is optional. */ }
            if (context.state !== 'running') await context.resume();
            if (disposed || attempt !== audioAttempt || !enabled) return;
            if (!visible()) { mute(); return; }
            play('menu');
        } catch {
            if (attempt === audioAttempt) mute();
        }
    }

    function transition(view) {
        if (!visible() || motion?.matches || !view || view.hidden || !root.contains(view) || typeof view.animate !== 'function') return;
        stopAnimations();
        const animation = view.animate([
            { opacity: 0.72, filter: 'brightness(0.84)', clipPath: 'inset(0 0 3% 0)' },
            { opacity: 1, filter: 'brightness(1)', clipPath: 'inset(0)' }
        ], { duration: 120, easing: 'steps(3, end)' });
        animations.add(animation);
        Promise.resolve(animation.finished).then(() => animations.delete(animation), () => animations.delete(animation));
    }

    listen(soundButton, 'click', () => { void toggleSound(); });
    listen(dialog, 'close', () => { stopSounds(); stopAnimations(); });
    listen(dialog, 'cancel', () => { stopSounds(); stopAnimations(); });
    listen(window, 'blur', stopSounds);
    listen(document, 'visibilitychange', () => { if (document.hidden) { stopSounds(); stopAnimations(); } });
    listen(motion, 'change', () => { if (motion.matches) stopAnimations(); });
    if (typeof MutationObserver !== 'undefined') {
        observer = new MutationObserver(() => {
            if (!inArcade()) { mute(); stopAnimations(); }
        });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    }
    paintSoundButton();
    const handle = {
        play,
        transition,
        dispose() {
            if (disposed) return;
            disposed = true;
            mute();
            stopAnimations();
            events.abort();
            observer?.disconnect();
            instances.delete(root);
        }
    };
    instances.set(root, handle);
    return handle;
}
