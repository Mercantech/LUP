const centers = new WeakMap();
const cameras = new WeakMap();

// Only keep the owner's framing for this tab. The game state lives on the server.
export function attach(viewport, city) {
    const key = 'lup.city.view.' + city;
    let saved;
    try { saved = JSON.parse(sessionStorage.getItem(key)); } catch {}
    const valid = Array.isArray(saved?.view) && saved.view.length === 3 &&
        saved.view.every(Number.isSafeInteger) && Number.isFinite(saved.x) && Number.isFinite(saved.y);
    const camera = { key, saved: valid ? saved : null };
    cameras.set(viewport, camera);
    viewport.addEventListener('scroll', () => save(viewport, camera), { passive: true });
    return camera.saved?.view ?? [];
}

function save(viewport, camera) {
    if (!camera.view || !viewport.clientWidth || !viewport.clientHeight) return;
    const data = { view: camera.view, x: viewport.scrollLeft / viewport.clientWidth,
        y: viewport.scrollTop / viewport.clientHeight };
    try { sessionStorage.setItem(camera.key, JSON.stringify(data)); } catch {}
}

export function remember(viewport, zoom, site, district) {
    const camera = cameras.get(viewport);
    if (!camera) return;
    if (camera.saved) {
        viewport.scrollLeft = camera.saved.x * viewport.clientWidth;
        viewport.scrollTop = camera.saved.y * viewport.clientHeight;
        camera.saved = null;
    }
    camera.view = [zoom, site, district];
    save(viewport, camera);
}

export function rememberCenter(viewport) {
    centers.set(viewport, [
        (viewport.scrollLeft + viewport.clientWidth / 2) / viewport.scrollWidth,
        (viewport.scrollTop + viewport.clientHeight / 2) / viewport.scrollHeight
    ]);
}

export function center(viewport, fraction) {
    if (!viewport) return;
    const [x, y] = fraction < 0 ? centers.get(viewport) ?? [.5, .5] : [fraction, .5];
    viewport.scrollLeft = viewport.scrollWidth * x - viewport.clientWidth / 2;
    viewport.scrollTop = viewport.scrollHeight * y - viewport.clientHeight / 2;
}
