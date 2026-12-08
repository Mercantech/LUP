// This visitor is a decoration. It never creates eggs, points or collection events.
import { SEASONAL_HARE_ARTWORK } from './seasonal-hare-art.js?v=hare-roaming-20261208';

const CONTROLS = 'a,button,summary,input,textarea,select,form,canvas,video,[role="button"],[role="textbox"],[contenteditable="true"],[data-easter-egg]';
const TEXT_BLOCKS = 'p,h1,h2,h3,h4,h5,h6,li,dt,dd,pre,blockquote,table,label,figcaption';
const TOUR = [1, 2, 0, 3];
const MAX_BLOCKS = 1200, MAX_SPOTS = 180;
const clamp = (value, min, max) => Math.max(min, Math.min(max, value));

/** One travelling decoration. Page text is crossed softly, never used as a wall. */
export function mountSeasonalHare(host, options = {}) {
    const environment = options.environment || globalThis;
    const doc = host.ownerDocument || environment.document;
    const win = doc.defaultView || environment.window || environment;
    const requestFrame = win.requestAnimationFrame?.bind(win), cancelFrame = win.cancelAnimationFrame?.bind(win);
    const setTimer = win.setTimeout?.bind(win), clearTimer = win.clearTimeout?.bind(win);
    const button = doc.createElement('button');
    button.type = 'button';
    button.className = 'seasonal-hare';
    button.setAttribute('aria-label', 'Få påskeharen til at hoppe');
    button.innerHTML = SEASONAL_HARE_ARTWORK;
    button.hidden = true;
    const oldPointerEvents = host.style.pointerEvents;
    host.style.pointerEvents = 'none';
    let enabled = false, disposed = false, position = null, geometry = null, blocks = [];
    let animation = null, frame = 0, layoutFrame = 0, idleTimer = 0, tourStep = 0, firstHop = true, facing = 1;
    const listeners = [];
    const on = (target, name, fn, config) => {
        target?.addEventListener(name, fn, config);
        listeners.push(() => target?.removeEventListener(name, fn, config));
    };

    function measure() {
        const view = win.visualViewport;
        const width = view?.width || win.innerWidth || doc.documentElement.clientWidth;
        const height = view?.height || win.innerHeight || doc.documentElement.clientHeight;
        const left = view?.offsetLeft || 0, top = view?.offsetTop || 0;
        const small = width <= 620, size = small ? 60 : 80, tall = small ? 66 : 88, padding = small ? 10 : 14;
        const clearance = Math.max(0, parseFloat(win.getComputedStyle?.(doc.documentElement)
            .getPropertyValue('--lup-footer-clearance')) || 0);
        const header = doc.querySelector?.('.lup-header')?.getBoundingClientRect?.();
        const visualTop = Math.max(top + padding, header?.bottom ? header.bottom + 10 : top + 76);
        const minimumY = visualTop + (small ? 20 : 30);
        const bounds = { width: size, height: tall, visualTop, minimumX: left + padding, maximumX: left + width - size - padding,
            minimumY, bottom: top + height - clearance - tall - padding, small };
        bounds.valid = bounds.maximumX >= bounds.minimumX && bounds.bottom >= bounds.minimumY;
        bounds.spanX = Math.max(1, bounds.maximumX - bounds.minimumX);
        bounds.spanY = Math.max(1, bounds.bottom - bounds.minimumY);
        bounds.diagonal = Math.hypot(bounds.spanX, bounds.spanY);
        return bounds;
    }

    function obstacles() {
        const visible = element => {
            if (!element || element.hidden || host.contains(element) || element.closest?.('[hidden]')) return false;
            if (element.checkVisibility && !element.checkVisibility({ checkVisibilityCSS: true })) return false;
            const closed = element.closest?.('details:not([open])');
            return !closed || !!closed.querySelector('summary')?.contains(element);
        };
        const result = [];
        const add = (rect, kind) => {
            if (result.length >= MAX_BLOCKS || !rect || rect.width <= 0 || rect.height <= 0) return;
            result.push({ left: rect.left ?? rect.x, right: rect.right ?? rect.x + rect.width,
                top: rect.top ?? rect.y, bottom: rect.bottom ?? rect.y + rect.height, kind });
        };
        for (const element of doc.querySelectorAll(CONTROLS)) if (visible(element)) add(element.getBoundingClientRect(), 'control');
        if (doc.body && doc.createTreeWalker && doc.createRange) {
            const walker = doc.createTreeWalker(doc.body, 4), range = doc.createRange();
            let text, visited = 0;
            while (result.length < MAX_BLOCKS && visited++ < 1600 && (text = walker.nextNode())) {
                const parent = text.parentElement;
                if (!text.textContent.trim() || !visible(parent)
                    || parent.closest('script,style,noscript,template,svg,' + CONTROLS)) continue;
                range.selectNodeContents(text);
                for (const rect of range.getClientRects()) add(rect, 'text');
            }
        } else for (const element of doc.querySelectorAll(TEXT_BLOCKS))
            if (visible(element)) add(element.getBoundingClientRect(), 'text');
        return result;
    }

    function bounded(point) {
        return { x: clamp(point.x, geometry.minimumX, geometry.maximumX),
            y: clamp(point.y, geometry.minimumY, geometry.bottom) };
    }
    function overlap(point, lift = 0) {
        const rect = { left: point.x, right: point.x + geometry.width,
            top: point.y - lift, bottom: point.y - lift + geometry.height };
        let text = 0, control = 0;
        for (const block of blocks) {
            const width = Math.min(rect.right + 4, block.right) - Math.max(rect.left - 4, block.left);
            const height = Math.min(rect.bottom + 4, block.bottom) - Math.max(rect.top - 4, block.top);
            if (width > 0 && height > 0) {
                if (block.kind === 'control') control += width * height;
                else text += width * height;
            }
        }
        const area = geometry.width * geometry.height;
        return { kind: control ? 'control' : text ? 'text' : 'none', cost: (control * 5 + text) / area };
    }
    function quadrant(point) {
        return (point.x + geometry.width / 2 >= (geometry.minimumX + geometry.maximumX + geometry.width) / 2 ? 1 : 0)
            + (point.y + geometry.height / 2 >= (geometry.minimumY + geometry.bottom + geometry.height) / 2 ? 2 : 0);
    }
    function landingSpots() {
        const result = [], seen = new Set();
        const add = point => {
            if (result.length >= MAX_SPOTS) return;
            const next = bounded(point), key = Math.round(next.x) + ':' + Math.round(next.y);
            if (!seen.has(key)) { seen.add(key); result.push(next); }
        };
        for (const y of [0, .24, .5, .76, 1]) for (const x of [0, .24, .5, .76, 1])
            add({ x: geometry.minimumX + geometry.spanX * x, y: geometry.minimumY + geometry.spanY * y });
        // Real text gaps supplement the viewport grid, without constraining travel to an edge.
        for (const block of blocks.slice(0, 80)) {
            add({ x: block.left - geometry.width - 8, y: block.top });
            add({ x: block.right + 8, y: block.top });
            add({ x: block.left, y: block.top - geometry.height - 8 });
            add({ x: block.left, y: block.bottom + 8 });
        }
        return result;
    }
    function initialPosition() {
        const home = { x: geometry.minimumX + geometry.spanX * .16, y: geometry.minimumY + geometry.spanY * .78 };
        return landingSpots().sort((a, b) => overlap(a).cost * 2000 + Math.hypot(a.x - home.x, a.y - home.y)
            - overlap(b).cost * 2000 - Math.hypot(b.x - home.x, b.y - home.y))[0];
    }
    function chooseRoam() {
        const desired = TOUR[tourStep++ % TOUR.length];
        const anchor = { x: desired % 2 ? geometry.maximumX : geometry.minimumX,
            y: desired >= 2 ? geometry.bottom : geometry.minimumY };
        const choices = landingSpots().filter(point => quadrant(point) === desired);
        choices.sort((a, b) => {
            const score = point => overlap(point).cost * 180 + Math.hypot(point.x - anchor.x, point.y - anchor.y) * 1.4
                - Math.hypot(point.x - position.x, point.y - position.y) * .35;
            return score(a) - score(b);
        });
        return choices[0] || position;
    }
    function escapeFrom(pointer) {
        const center = { x: position.x + geometry.width / 2, y: position.y + geometry.height / 2 };
        const away = { x: center.x - pointer.x, y: center.y - pointer.y };
        const distance = Math.hypot(away.x, away.y);
        const candidates = landingSpots().filter(point => {
            const dx = point.x - position.x, dy = point.y - position.y;
            return Math.hypot(dx, dy) >= Math.min(150, geometry.diagonal * .28)
                && dx * away.x + dy * away.y >= -.01
                && Math.hypot(point.x + geometry.width / 2 - pointer.x, point.y + geometry.height / 2 - pointer.y) > distance + 20;
        });
        candidates.sort((a, b) => {
            const score = point => Math.hypot(point.x + geometry.width / 2 - pointer.x, point.y + geometry.height / 2 - pointer.y)
                + Math.hypot(point.x - position.x, point.y - position.y) * .35 - overlap(point).cost * 100;
            return score(b) - score(a);
        });
        return candidates[0];
    }

    function paint(progress = 0) {
        if (!position || !geometry) return;
        const travelling = !!animation?.travelling;
        const lift = animation ? Math.min(4 * progress * (1 - progress) * animation.lift,
            Math.max(0, position.y - geometry.visualTop)) : 0;
        const cover = overlap(position, lift), focused = doc.activeElement === button;
        button.style.transform = 'translate3d(' + position.x + 'px,' + position.y + 'px,0)';
        button.style.setProperty('--hare-lift', -lift + 'px');
        button.style.setProperty('--hare-facing', String(facing));
        button.style.setProperty('--hare-shadow-scale', String(1 - Math.sin(Math.PI * progress) * .4));
        button.style.setProperty('--hare-progress', String(progress));
        button.style.setProperty('--hare-airborne', String(animation ? Math.sin(Math.PI * progress) : 0));
        const compress = animation ? Math.max(0, 1 - Math.min(progress, 1 - progress) / .16) : 0;
        button.style.setProperty('--hare-squash-x', String(1 + compress * .06 + Math.sin(Math.PI * progress) * .03));
        button.style.setProperty('--hare-squash-y', String(1 - compress * .06 + Math.sin(Math.PI * progress) * .02));
        button.style.setProperty('--hare-tilt', (animation ? (progress - .5) * 12 : 0) + 'deg');
        button.style.setProperty('--hare-leg-angle', (animation ? Math.sin(Math.PI * progress) * 18 : 0) + 'deg');
        button.style.opacity = cover.kind === 'control' ? '.4' : cover.kind === 'text' ? '.5' : '1';
        // Flying or text-covered illustrations must never steal a click intended for page content.
        button.style.pointerEvents = travelling || cover.kind !== 'none' ? 'none' : 'auto';
        button.tabIndex = focused || !animation && cover.kind === 'none' ? 0 : -1;
        button.setAttribute('aria-hidden', !focused && button.tabIndex === -1 ? 'true' : 'false');
        button.setAttribute('data-hare-state', animation ? travelling ? 'travelling' : 'hopping' : 'resting');
        button.setAttribute('data-hare-muted', cover.kind);
    }
    function stopIdle() { if (idleTimer) clearTimer?.(idleTimer); idleTimer = 0; }
    function stopHop() {
        if (frame) cancelFrame?.(frame);
        frame = 0; animation = null; paint();
    }
    function scheduleIdle() {
        if (!setTimer || idleTimer || animation || !enabled || disposed || doc.hidden || doc.activeElement === button) return;
        idleTimer = setTimer(() => {
            idleTimer = 0;
            if (!enabled || disposed || doc.hidden || doc.activeElement === button) return;
            updateLayout();
            if (position) hop(chooseRoam());
            scheduleIdle();
        }, firstHop ? 550 : 850 + tourStep % 3 * 150);
    }
    function updateLayout() {
        layoutFrame = 0;
        if (!enabled || disposed || doc.hidden) return;
        geometry = measure();
        button.style.width = geometry.width + 'px'; button.style.height = geometry.height + 'px';
        if (!geometry.valid) { stopIdle(); stopHop(); button.hidden = true; position = null; return; }
        blocks = obstacles();
        position = position ? bounded(position) : initialPosition();
        if (animation) { animation.from = bounded(animation.from); animation.to = bounded(animation.to); }
        button.hidden = false;
        paint(animation?.progress || 0);
        scheduleIdle();
    }
    function scheduleLayout() {
        if (!enabled || disposed || layoutFrame) return;
        if (requestFrame) layoutFrame = requestFrame(updateLayout); else updateLayout();
    }
    function hop(destination) {
        if (!enabled || disposed || !position || animation || doc.hidden) return;
        stopIdle();
        const target = bounded(destination), dx = target.x - position.x, distance = Math.hypot(dx, target.y - position.y);
        if (Math.abs(dx) > 1) facing = dx < 0 ? -1 : 1;
        firstHop = false;
        if (!requestFrame) { position = target; paint(); scheduleIdle(); return; }
        animation = { from: { ...position }, to: target, travelling: distance > 1, started: null, progress: 0,
            duration: distance > 1 ? clamp(600 + distance * .5, 650, 1150) : 460,
            lift: distance > 1 ? clamp(distance * .12, geometry.small ? 30 : 42, geometry.small ? 60 : 90) : geometry.small ? 20 : 30 };
        paint();
        const animate = time => {
            frame = 0;
            if (!enabled || disposed || !animation || doc.hidden) return;
            animation.started ??= time;
            const progress = clamp((time - animation.started) / animation.duration, 0, 1);
            animation.progress = progress;
            position = { x: animation.from.x + (animation.to.x - animation.from.x) * progress,
                y: animation.from.y + (animation.to.y - animation.from.y) * progress };
            paint(progress);
            if (progress < 1) frame = requestFrame(animate);
            else { animation = null; paint(); scheduleIdle(); }
        };
        frame = requestFrame(animate);
    }
    function flee(event) {
        if (!enabled || !position || animation || doc.hidden || doc.activeElement === button
            || event.pointerType === 'touch' || event.isPrimary === false) return;
        const pointer = { x: event.clientX, y: event.clientY };
        if (!Number.isFinite(pointer.x) || !Number.isFinite(pointer.y)) return;
        if (Math.hypot(pointer.x - position.x - geometry.width / 2, pointer.y - position.y - geometry.height / 2)
            > (geometry.small ? 115 : 165)) return;
        updateLayout();
        const destination = position && escapeFrom(pointer);
        if (destination) hop(destination);
    }
    function activate(event) {
        if (!enabled || !position || animation) return;
        updateLayout();
        if (!position) return;
        hop(position);
        // Pointer activation is a friendly bounce, not a permanent keyboard pause.
        if (event.detail > 0 || event.pointerType === 'touch') button.blur?.();
    }

    on(doc, 'pointermove', flee, { passive: true });
    on(button, 'click', activate);
    on(button, 'focus', () => { stopIdle(); stopHop(); });
    on(button, 'blur', scheduleIdle);
    on(win, 'resize', scheduleLayout, { passive: true });
    on(win, 'scroll', scheduleLayout, { passive: true, capture: true });
    on(win.visualViewport, 'resize', scheduleLayout, { passive: true });
    on(win.visualViewport, 'scroll', scheduleLayout, { passive: true });
    on(doc, 'visibilitychange', () => {
        if (doc.hidden) { stopIdle(); stopHop(); } else scheduleLayout();
    });
    const Observer = win.MutationObserver || environment.MutationObserver;
    const observer = Observer ? new Observer(records => {
        if (records.some(record => !host.contains(record.target))) scheduleLayout();
    }) : null;

    function setEnabled(value) {
        if (disposed || enabled === !!value) return;
        enabled = !!value;
        if (enabled) {
            host.appendChild(button); updateLayout();
            observer?.observe(doc.documentElement, { attributes: true, attributeFilter: ['style'] });
            if (doc.body) observer?.observe(doc.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden', 'open'] });
        } else {
            observer?.disconnect(); stopIdle(); stopHop();
            if (layoutFrame) cancelFrame?.(layoutFrame);
            layoutFrame = 0; button.remove(); button.hidden = true;
            position = null; geometry = null; blocks = []; firstHop = true; tourStep = 0;
        }
    }
    return {
        setEnabled,
        dispose() {
            if (disposed) return;
            setEnabled(false); disposed = true; observer?.disconnect();
            listeners.splice(0).forEach(remove => remove());
            host.style.pointerEvents = oldPointerEvents;
        }
    };
}
