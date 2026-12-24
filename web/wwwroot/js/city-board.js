const cameras = new WeakMap();

// Store x in district units, so unlocking another district doesn't move the camera.
export function attach(viewport, city, districts, listener) {
    const key = city ? 'lup.city.view.' + city : null;
    let saved;
    try { if (key) saved = JSON.parse(sessionStorage.getItem(key)); } catch {}
    const view = saved?.view;
    const valid = Array.isArray(view) && view.length === 3 && view.every(Number.isSafeInteger) &&
        view[0] >= 100 && view[0] <= 200 && view[0] % 25 === 0 &&
        view[1] >= 0 && view[1] < districts * 3 && view[2] >= 0 && view[2] < districts;
    const camera = { key, districts, x: .5, y: 3 / 8 };
    if (valid && Number.isFinite(saved.x) && Number.isFinite(saved.y)) {
        // Older tabs saved offsets in viewport widths and heights.
        camera.x = saved.center ? saved.x : (saved.x + .5) * 100 / view[0];
        camera.y = saved.center ? saved.y : (saved.y + .5) * 100 / view[0];
    }
    cameras.set(viewport, camera);
    enablePan(viewport);
    const upgrades = new MutationObserver(changes => {
        if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
        for (const {target, oldValue} of changes) {
            if (oldValue === null || Number(target.dataset.stage) <= Number(oldValue)) continue;
            target.querySelector('.facade')?.animate([
                {transform:'scale(.94)'}, {transform:'scale(1.035)', offset:.55}, {transform:'scale(1)'}
            ], {duration:420, easing:'ease-out'});
        }
    });
    upgrades.observe(viewport, {subtree:true, attributeFilter:['data-stage'], attributeOldValue:true});
    viewport.addEventListener('scrollend', () => {
        if (!viewport.isConnected || camera.districts < 2) return;
        const district = Math.floor(camera.x);
        if (district !== camera.view?.[2]) listener.invokeMethodAsync('PannedTo', district);
    });
    viewport.addEventListener('scroll', () => {
        // A resize can clamp the scroll position before ResizeObserver runs.
        if (viewport.clientWidth !== camera.width || viewport.clientHeight !== camera.height ||
            viewport.scrollWidth !== camera.mapWidth || viewport.scrollHeight !== camera.mapHeight) return;
        if (viewport.scrollLeft === camera.left && viewport.scrollTop === camera.top) return;
        rememberCenter(viewport);
        save(camera);
    }, { passive: true });

    const observer = new ResizeObserver(() => {
        if (!viewport.isConnected) {
            observer.disconnect();
            upgrades.disconnect();
        } else frame(viewport, camera);
    });
    observer.observe(viewport);
    observer.observe(viewport.firstElementChild);
    frame(viewport, camera);
    return valid ? view : [];
}

function frame(viewport, camera) {
    if (!viewport.clientWidth || !viewport.clientHeight) return;
    camera.width = viewport.clientWidth;
    camera.height = viewport.clientHeight;
    camera.mapWidth = viewport.scrollWidth;
    camera.mapHeight = viewport.scrollHeight;
    // At overview scale a whole district fits. On phones follow the chosen building.
    const districtWidth = camera.mapWidth / camera.districts;
    const x = districtWidth <= camera.width + 1 ? Math.floor(camera.x) + .5 : camera.x;
    viewport.scrollLeft = districtWidth * x - camera.width / 2;
    viewport.scrollTop = camera.mapHeight * camera.y - camera.height / 2;
    camera.left = viewport.scrollLeft;
    camera.top = viewport.scrollTop;
}

function save({ key, view, x, y }) {
    if (!key || !view) return;
    try { sessionStorage.setItem(key, JSON.stringify({ view, x, y, center: true })); } catch {}
}

export function remember(viewport, zoom, site, district, districts = 1) {
    const camera = cameras.get(viewport);
    if (!camera) return;
    if (camera.districts !== districts || camera.view?.[0] !== zoom) {
        camera.districts = districts;
        frame(viewport, camera);
    }
    camera.view = [zoom, site, district];
    save(camera);
}

export function rememberCenter(viewport) {
    const camera = cameras.get(viewport);
    if (!camera || !viewport.clientWidth || !viewport.clientHeight) return;
    camera.left = viewport.scrollLeft;
    camera.top = viewport.scrollTop;
    camera.x = (camera.left + viewport.clientWidth / 2) * camera.districts / viewport.scrollWidth;
    camera.y = (camera.top + viewport.clientHeight / 2) / viewport.scrollHeight;
}

export function center(viewport, fraction, y) {
    const camera = cameras.get(viewport);
    if (!camera) return;
    camera.x = fraction * camera.districts;
    camera.y = y;
    frame(viewport, camera);
    save(camera);
}

function enablePan(viewport) {
    let drag;
    let moved = false;
    viewport.addEventListener('pointerdown', event => {
        if (!event.isPrimary) return;
        moved = false;
        if (event.pointerType !== 'mouse' || event.button !== 0 || event.target === viewport) return;
        drag = { id: event.pointerId, x: event.clientX, y: event.clientY,
            left: viewport.scrollLeft, top: viewport.scrollTop };
    });
    viewport.addEventListener('dragstart', event => event.preventDefault());
    viewport.addEventListener('pointermove', event => {
        if (event.pointerId !== drag?.id) return;
        if (!(event.buttons & 1)) return finish(event);
        const dx = event.clientX - drag.x, dy = event.clientY - drag.y;
        if (!moved) {
            if (Math.hypot(dx, dy) < 5) return;
            moved = true;
            viewport.setPointerCapture(event.pointerId);
            viewport.classList.add('dragging');
        }
        viewport.scrollLeft = drag.left - dx;
        viewport.scrollTop = drag.top - dy;
    });
    function finish(event) {
        if (event.pointerId !== drag?.id) return;
        drag = null;
        viewport.classList.remove('dragging');
    }
    for (const type of ['pointerup', 'pointercancel', 'lostpointercapture'])
        viewport.addEventListener(type, finish);
    viewport.addEventListener('click', event => {
        if (!moved || event.detail === 0) return;
        event.preventDefault();
        event.stopImmediatePropagation();
    }, true);
}
