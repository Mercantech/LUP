// Only mounted on the selected, authenticated OLC display. A browser-wide
// lock keeps a duplicate tab or a staged release from doubling the audio.
export function mount(button, source, initialVolume) {
    const lifetime = new AbortController();
    const { signal } = lifetime;
    const player = new Audio();
    player.loop = true;
    player.preload = 'none';
    const label = button.querySelector('span');
    const volume = percent => { player.volume = Math.min(1, Math.max(0, percent / 100)); };
    volume(initialVolume);

    function show(state, text, hint) {
        if (signal.aborted) return;
        button.dataset.state = state;
        button.disabled = state === 'waiting';
        label.textContent = text;
        button.title = hint;
        button.setAttribute('aria-label', hint);
    }
    const blocked = () => show('blocked', 'Aktivér lyd', 'Aktivér lyd på denne skærm');
    const failed = () => show('error', 'Prøv lyd igen', 'Lyden kunne ikke afspilles. Tjek lydkilden, og prøv igen');
    const playing = () => show('playing', 'Musik · Pause', 'Sæt musikken på pause på denne skærm');
    const paused = () => show('paused', 'Fortsæt musik', 'Fortsæt musikken på denne skærm');
    async function play() {
        try {
            if (player.error) player.load();
            show('loading', 'Henter lyd…', 'Stop indlæsning af musik');
            await player.play();
        } catch (error) {
            if (error.name === 'NotAllowedError') blocked();
            else if (error.name !== 'AbortError') failed();
        }
    }

    function dispose() {
        if (signal.aborted) return;
        lifetime.abort();
        player.pause();
        player.removeAttribute('src');
        player.load();
    }

    async function ownSpeaker() {
        if (signal.aborted) return;
        const stopped = new Promise(resolve => signal.addEventListener('abort', resolve, { once: true }));
        player.addEventListener('playing', playing, { signal });
        player.addEventListener('error', failed, { signal });
        player.addEventListener('pause', () => { if (!player.error) paused(); }, { signal });
        button.addEventListener('click', () => {
            if (player.paused || player.error) void play();
            else player.pause();
        }, { signal });
        player.src = source;
        void play();
        await stopped;
    }

    show('waiting', 'Lyd i anden fane', 'En anden fane bruger højttaleren');
    window.addEventListener('pagehide', dispose, { signal });
    function start() {
        if (navigator.locks) {
            navigator.locks.request('lup-olc-speaker', { signal }, ownSpeaker)
                .catch(() => { if (!signal.aborted) void ownSpeaker(); });
        } else void ownSpeaker();
    }
    const frame = window.frameElement;
    if (frame?.hasAttribute('data-olc-view') && frame.inert) {
        const observer = new MutationObserver(() => {
            if (frame.inert) return;
            observer.disconnect();
            if (!signal.aborted) start();
        });
        observer.observe(frame, { attributes: true, attributeFilter: ['inert'] });
        signal.addEventListener('abort', () => observer.disconnect(), { once: true });
    } else start();
    return { volume, dispose };
}
