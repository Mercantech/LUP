// The web container and API publish the same fingerprint once a LUP rollout is complete.
// Dokploy status alone could refer to another project, a failed build or a partial rollout.
const reloadKey = 'lup.olc.lastReleaseReload';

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
    // LUP's worker calls skipWaiting() and clients.claim(). Check again on the next
    // poll if it's still installing the new asset cache.
    return !registration.installing && !registration.waiting && registration.active?.state === 'activated';
}

export function watchRelease() {
    const lifetime = new AbortController();
    let initial, checking = false;
    const timer = setInterval(check, 30_000);
    void check();

    function dispose() {
        clearInterval(timer);
        lifetime.abort();
    }

    async function check() {
        if (checking || lifetime.signal.aborted) return;
        checking = true;
        try {
            const signal = AbortSignal.any([lifetime.signal, AbortSignal.timeout(12_000)]);
            // A distinct URL also bypasses the previous worker's cache-first lookup.
            const web = await readRevision('/release.json?olc=' + Date.now(), signal);
            if (!web) return;
            initial ??= web;
            if (web === initial) return;
            if (await readRevision('/api/platform-updates/deployment', signal) !== web) return;
            if (!await workerReady() || signal.aborted) return;

            // Guard against alternating revisions behind a rolling load balancer.
            // This marker is tab-local and leaves the access cookie and login untouched.
            try {
                const lastReload = Number(sessionStorage.getItem(reloadKey));
                if (lastReload && Date.now() - lastReload < 120_000) return;
                sessionStorage.setItem(reloadKey, String(Date.now()));
            } catch { /* The in-memory baseline still prevents repeated reloads on a stable build. */ }
            dispose();
            location.reload();
        } catch {
            // During an update either source may temporarily be unavailable. Keep the screen running.
        } finally {
            checking = false;
        }
    }
    return { dispose };
}
