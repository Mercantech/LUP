// The outer tab keeps showing live data while the next Blazor instance starts.
// Every replacement is a sibling, including after several deployments.
const viewPath = '/OLC/Dashboard/view';

async function readRevision(path, signal) {
    const response = await fetch(path, { cache: 'no-store', signal });
    if (!response.ok) return null;
    const { revision } = await response.json();
    return typeof revision === 'string' && /^[a-f0-9]{64}$/.test(revision) ? revision : null;
}

async function workerReady() {
    const registration = await navigator.serviceWorker?.getRegistration();
    if (!registration) return true;
    if (!registration.installing && !registration.waiting) await registration.update();
    return !registration.installing && !registration.waiting && registration.active?.state === 'activated';
}

const webRevision = signal => readRevision('/release.json?olc=' + Date.now(), signal);
const apiRevision = signal => readRevision('/api/platform-updates/deployment', signal);

function ready(doc) {
    const screen = doc?.querySelector('.olc-screen[data-olc-ready="true"]');
    const panels = screen?.querySelector('.olc-panels');
    if (!panels || doc.defaultView.getComputedStyle(panels).display !== 'grid') return false;
    const error = doc.querySelector('#blazor-error-ui');
    if (error?.getClientRects().length || doc.fonts.status !== 'loaded') return false;
    return [...screen.querySelectorAll('img')].every(image => image.complete && image.naturalWidth);
}

function canSwitch(doc) {
    return doc?.querySelector('.olc-screen') && !doc.querySelector('dialog[open], .theme-picker[open]');
}

function stageDisplay(revision, signal) {
    const frame = document.createElement('iframe');
    frame.title = 'OLC-dashboard';
    frame.dataset.olcView = revision;
    frame.inert = true;
    frame.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;border:0;z-index:2147483647;opacity:0;pointer-events:none';
    frame.src = viewPath + '?release=' + revision;
    document.body.append(frame);

    // Check layout from the visible tab. Browsers can throttle animation frames
    // inside an invisible frame. A load event alone only means Blazor can start.
    const loaded = new Promise((resolve, reject) => {
        let painted = false;
        const timer = setInterval(() => {
            const complete = ready(frame.contentDocument);
            if (complete && painted) finish();
            painted = complete;
        }, 200);
        const abort = () => finish(signal.reason);
        function finish(error) {
            clearInterval(timer);
            signal.removeEventListener('abort', abort);
            if (error) reject(error);
            else resolve();
        }
        signal.addEventListener('abort', abort, { once: true });
        if (signal.aborted) abort();
    });

    return {
        loaded,
        get document() { return frame.contentDocument; },
        reveal(previous) {
            const scroll = previous.defaultView.scrollY;
            if (scroll) frame.contentWindow.scrollTo(0, scroll);
            frame.inert = false;
            frame.style.pointerEvents = 'auto';
            frame.style.opacity = '1';
        },
        remove() { frame.remove(); }
    };
}

export function watchRelease(callbacks) {
    // The staged display runs its own clock and data fetches, never another watcher.
    if (window.frameElement?.hasAttribute('data-olc-view')) return { dispose() {} };

    const lifetime = new AbortController();
    let initial, active, checking = false, switchedAt = null;
    const timer = setInterval(check, 30_000);
    void check();

    function dispose() {
        clearInterval(timer);
        lifetime.abort();
        active?.remove();
    }

    async function check() {
        if (checking || lifetime.signal.aborted || !canSwitch(active?.document ?? document)) return;
        checking = true;
        let pending;
        try {
            const probe = AbortSignal.any([lifetime.signal, AbortSignal.timeout(12_000)]);
            const web = await webRevision(probe);
            if (!web) return;
            initial ??= web;
            if (web === initial || switchedAt !== null && Date.now() - switchedAt < 120_000) return;
            if (await apiRevision(probe) !== web || !await workerReady() || probe.aborted) return;

            const load = AbortSignal.any([lifetime.signal, AbortSignal.timeout(90_000)]);
            pending = stageDisplay(web, load);
            await pending.loaded;

            // Both services must still agree. Never take over an open schedule,
            // a code prompt, or an unfinished/failed display during rollout.
            if (await webRevision(load) !== web || await apiRevision(load) !== web || load.aborted) return;
            const previous = active?.document ?? document;
            if (!canSwitch(previous) || !ready(pending.document)) return;
            const old = active;
            pending.reveal(previous);
            active = pending;
            pending = null;
            initial = web;
            switchedAt = Date.now();
            if (old) old.remove();
            else await callbacks.invokeMethodAsync('DisplayReplaced');
        } catch {
            // The working display continues polling. Retry on the next scheduled check.
        } finally {
            pending?.remove();
            checking = false;
        }
    }
    return { dispose };
}
