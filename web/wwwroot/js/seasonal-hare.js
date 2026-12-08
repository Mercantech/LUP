// This visitor is a decoration. It never creates eggs, points or collection events.
const CONTROLS = 'a,button,summary,input,textarea,select,form,canvas,video,[role="button"],[role="textbox"],[contenteditable="true"],[data-easter-egg]';
const TEXT_BLOCKS = 'p,h1,h2,h3,h4,h5,h6,li,dt,dd,pre,blockquote,table,label,figcaption';
const ARTWORK = `<span class="seasonal-hare-shadow" aria-hidden="true"></span><span class="seasonal-hare-figure" aria-hidden="true"><svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 96 110" focusable="false">
  <g stroke="#825c3f" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
    <path fill="#d4b68b" d="M49 57C30 47 21 65 23 85c1 10 8 15 23 15h19c5 0 7-5 2-7l-9-3c11-10 9-24-9-33Z"/>
    <circle cx="20" cy="84" r="9" fill="#fff4d8"/>
    <path fill="#fff4d8" d="M50 54C36 44 31 16 39 9c9-7 16 18 18 36C56 24 61 2 69 5c9 4 2 28-4 43 15 0 24 9 23 20-1 11-11 17-26 15-15-2-23-14-12-29Z"/>
    <path fill="#d7a29a" stroke="none" d="M43 17c-3 6 1 22 7 28-1-12-3-24-7-28Zm23-4c-4 6-7 20-7 31 5-10 9-24 7-31Z"/>
    <path fill="#fff4d8" d="M46 81c-11 0-17 13-9 18h16c5 0 7-4 3-6l-7-2"/>
    <path fill="#84b94c" d="m47 70-6 7c7 7 19 9 28 5l-1-9c-9 4-15 2-21-3Z"/>
    <path fill="#84b94c" d="m49 78-8 16 9 1 8-14"/>
    <path fill="none" stroke="#527c35" stroke-width="1.7" d="m45 89 6 2m4-16-2 7"/>
    <ellipse cx="74" cy="59" rx="2.2" ry="3.1" fill="#47342a" stroke="none"/>
    <path fill="#a96e68" stroke="none" d="m85 65 6 2-5 4-3-3Z"/>
    <path fill="none" stroke-width="1.6" d="M83 73q-4 4-7 0"/>
    <path fill="none" stroke="#b08a65" stroke-width="1.3" d="m73 68-7-1m7 4-7 2"/>
  </g>
</svg></span>`;

/** Mount once; the owner decides when the Easter theme and page allow decoration. */
export function mountSeasonalHare(host, options = {}) {
    const environment = options.environment || globalThis;
    const doc = host.ownerDocument || environment.document;
    const win = doc.defaultView || environment.window || environment;
    const requestFrame = win.requestAnimationFrame?.bind(win);
    const cancelFrame = win.cancelAnimationFrame?.bind(win);
    const setTimer = win.setTimeout?.bind(win);
    const clearTimer = win.clearTimeout?.bind(win);
    const button = doc.createElement('button');
    button.type = 'button';
    button.className = 'seasonal-hare';
    button.setAttribute('aria-label', 'Få påskeharen til at hoppe');
    button.innerHTML = ARTWORK;
    button.hidden = true;
    const oldPointerEvents = host.style.pointerEvents;
    host.style.pointerEvents = 'none';
    let enabled = false, disposed = false, position = null, geometry = null, homeSide = null;
    let animation = null, frame = 0, layoutFrame = 0, idleTimer = 0, idleStep = 0, facing = 1;
    const listeners = [];
    const on = (target, name, fn, config) => {
        target?.addEventListener(name, fn, config);
        listeners.push(() => target?.removeEventListener(name, fn, config));
    };
    const intersects = (a, b, margin = 7) => a.x < b.right + margin && a.x + a.width > b.left - margin
        && a.y < b.bottom + margin && a.y + a.height > b.top - margin;

    function measure() {
        const view = win.visualViewport;
        const width = view?.width || win.innerWidth || doc.documentElement.clientWidth;
        const height = view?.height || win.innerHeight || doc.documentElement.clientHeight;
        const left = view?.offsetLeft || 0, top = view?.offsetTop || 0;
        const small = width <= 620, size = small ? 55 : 70, tall = small ? 64 : 80;
        const padding = small ? 10 : 14;
        const clearance = Math.max(0, parseFloat(win.getComputedStyle?.(doc.documentElement)
            .getPropertyValue('--lup-footer-clearance')) || 0);
        const bottom = top + height - clearance - tall - padding;
        const minimumY = Math.max(top + 88, Math.min(top + height * .58, bottom));
        const minimumX = left + padding, maximumX = left + width - size - padding;
        // On narrow pages a collectible egg can occupy both outer columns. Keep
        // an inner edge column available beside it, still outside the center lane.
        const lane = Math.min(small ? 78 : 106, width * (small ? .24 : .12));
        // Leave headroom for the arc even at the uppermost landing spot.
        const lift = small ? 12 : 20;
        const spotTop = Math.min(bottom, minimumY + lift + 2);
        const ys = [...new Set([bottom, Math.max(spotTop, bottom - tall - 20), spotTop])];
        const spots = ['left', 'right'].flatMap(side => [0, lane].flatMap(inset => ys.map(y => ({
            x: side === 'left' ? minimumX + inset : maximumX - inset, y, side
        }))));
        return { width: size, height: tall, lift, minimumX, maximumX, minimumY, bottom, spots,
            home: { x: minimumX + lane, y: ys[1] },
            valid: maximumX >= minimumX && bottom >= minimumY && width >= size + padding * 2 };
    }

    function obstacles() {
        const visible = element => {
            if (!element || element.hidden || host.contains(element) || element.closest?.('[hidden]')) return false;
            // Descendants of closed details can still have layout rectangles in Chromium.
            if (element.checkVisibility && !element.checkVisibility({ checkVisibilityCSS: true })) return false;
            const closed = element.closest?.('details:not([open])');
            return !closed || !!closed.querySelector('summary')?.contains(element);
        };
        const blocks = [...doc.querySelectorAll(CONTROLS)].filter(visible).map(element => element.getBoundingClientRect());
        if (doc.body && doc.createTreeWalker && doc.createRange) {
            const walker = doc.createTreeWalker(doc.body, 4), range = doc.createRange();
            let text;
            while ((text = walker.nextNode())) {
                const parent = text.parentElement;
                if (!text.textContent.trim() || !visible(parent)
                    || parent.closest(`script,style,noscript,template,svg,${CONTROLS}`)) continue;
                // Reserve the rendered text lines, including text in div/span layouts,
                // while leaving genuinely blank parts of a wide paragraph available.
                range.selectNodeContents(text);
                blocks.push(...range.getClientRects());
            }
        } else blocks.push(...[...doc.querySelectorAll(TEXT_BLOCKS)].filter(visible).map(element => element.getBoundingClientRect()));
        return blocks.filter(rect => rect.width > 0 && rect.height > 0);
    }

    function safe(point, blocks, lift = 0) {
        if (!geometry?.valid || point.x < geometry.minimumX || point.x > geometry.maximumX
            || point.y - lift < geometry.minimumY || point.y > geometry.bottom) return false;
        const rect = { x: point.x, y: point.y - lift, width: geometry.width, height: geometry.height };
        return !blocks.some(block => intersects(rect, block));
    }

    function paint(lift = 0, progress = 0) {
        if (!position) return;
        button.style.transform = `translate3d(${position.x}px,${position.y}px,0)`;
        button.style.setProperty('--hare-lift', `${-lift}px`);
        button.style.setProperty('--hare-shadow-scale', String(1 - Math.sin(Math.PI * progress) * .26));
        button.style.setProperty('--hare-facing', String(facing));
    }

    function stopHop() {
        if (frame) cancelFrame?.(frame);
        frame = 0;
        animation = null;
        paint();
    }

    function stopIdle() {
        if (idleTimer) clearTimer?.(idleTimer);
        idleTimer = 0;
    }

    function scheduleIdle() {
        if (!setTimer || idleTimer || animation || !enabled || disposed || doc.hidden || doc.activeElement === button) return;
        // A sleeping hare needs no animation frames or page scans between hops.
        idleTimer = setTimer(() => {
            idleTimer = 0;
            if (!enabled || disposed || doc.hidden || doc.activeElement === button) return;
            updateLayout();
            if (!position) { scheduleIdle(); return; }
            const blocks = obstacles();
            const candidates = geometry.spots.filter(point => {
                const distance = Math.hypot(point.x - position.x, point.y - position.y);
                return point.side === position.side && distance >= 22 && distance <= 180 && pathIsSafe(point, blocks);
            });
            // Alternate the preferred direction, but always use a complete safe edge route.
            candidates.sort((a, b) => {
                const score = point => Math.min(110, Math.hypot(point.x - position.x, point.y - position.y))
                    + ((point.y < position.y) === (idleStep % 2 === 0) ? 30 : 0);
                return score(b) - score(a);
            });
            idleStep++;
            hop(candidates[0] || position);
            scheduleIdle();
        }, 2600 + (idleStep % 3) * 400);
    }

    function updateLayout() {
        layoutFrame = 0;
        if (!enabled || disposed || doc.hidden) return;
        stopHop();
        geometry = measure();
        button.style.width = `${geometry.width}px`;
        button.style.height = `${geometry.height}px`;
        const blocks = obstacles();
        // A wide sidebar can fill one edge while a dock and an egg leave a small
        // usable gap on the other. Add only a couple of measured edge landings.
        for (const side of ['left', 'right']) {
            const columns = [...new Set(geometry.spots.filter(point => point.side === side).map(point => point.x))];
            for (const x of columns) {
                const extra = blocks.filter(block => x < block.right + 8 && x + geometry.width > block.left - 8)
                    .flatMap(block => [block.top - geometry.height - 8, block.bottom + geometry.lift + 8])
                    .map(y => ({ x, y, side })).filter(point => safe(point, blocks) && safe(point, blocks, geometry.lift));
                extra.sort((a, b) => Math.abs(a.y - geometry.home.y) - Math.abs(b.y - geometry.home.y));
                let added = 0;
                for (const point of extra) {
                    if (geometry.spots.some(spot => spot.x === x && Math.abs(spot.y - point.y) < 22)) continue;
                    geometry.spots.push(point);
                    if (++added === 2) break;
                }
            }
        }
        const restingSpots = geometry.spots.filter(point => (!homeSide || point.side === homeSide) && safe(point, blocks));
        const hoppingSpots = restingSpots.filter(point => safe(point, blocks, geometry.lift));
        const restingIsSafe = position && safe(position, blocks);
        // A resting rectangle can fit immediately below text while the raised ears
        // cannot. Prefer a spot with room for the entire hop, including after layout
        // changes, rather than repeatedly choosing a motionless gap near the dock.
        const needsHeadroom = restingIsSafe && !safe(position, blocks, geometry.lift)
            && hoppingSpots.length > 0 && doc.activeElement !== button;
        if (!restingIsSafe || needsHeadroom) {
            const origin = position;
            const available = hoppingSpots.length ? hoppingSpots : restingSpots;
            // Once it has a side, even re-layout waits there rather than crossing the reading area.
            available.sort((a, b) => origin
                ? (a.side !== origin.side) - (b.side !== origin.side)
                    || Math.hypot(a.x - origin.x, a.y - origin.y) - Math.hypot(b.x - origin.x, b.y - origin.y)
                : (a.side === 'right') - (b.side === 'right')
                    || Math.hypot(a.x - geometry.home.x, a.y - geometry.home.y)
                        - Math.hypot(b.x - geometry.home.x, b.y - geometry.home.y));
            position = available[0] || null;
            if (position) homeSide = position.side;
        }
        button.hidden = !position;
        paint();
        scheduleIdle();
    }

    function scheduleLayout() {
        if (!enabled || disposed || layoutFrame) return;
        if (requestFrame) layoutFrame = requestFrame(updateLayout);
        else updateLayout();
    }

    function pathIsSafe(destination, blocks) {
        for (let step = 0; step <= 12; step++) {
            const progress = step / 12;
            const travel = progress * progress * (3 - 2 * progress);
            const point = { x: position.x + (destination.x - position.x) * travel,
                y: position.y + (destination.y - position.y) * travel };
            // Both the resting hit target and the raised illustration must stay clear.
            if (!safe(point, blocks) || !safe(point, blocks, Math.sin(Math.PI * progress) * geometry.lift)) return false;
        }
        return true;
    }

    function escapeFrom(pointer) {
        const blocks = obstacles();
        const center = { x: position.x + geometry.width / 2, y: position.y + geometry.height / 2 };
        const away = { x: center.x - pointer.x, y: center.y - pointer.y };
        const awayLength = Math.hypot(away.x, away.y);
        const candidates = geometry.spots.filter(point => point.side === position.side).flatMap(point => {
            const dx = point.x - position.x, dy = point.y - position.y, distance = Math.hypot(dx, dy);
            const projection = dx * away.x + dy * away.y;
            if (distance < 22 || distance > 180 || projection < -.01
                || Math.hypot(center.x + dx - pointer.x, center.y + dy - pointer.y) < awayLength + 10
                || !pathIsSafe(point, blocks)) return [];
            return [{ point, score: (awayLength > .1 ? projection / (distance * awayLength) : 0) * 200 + Math.min(distance, 110) * .1 }];
        });
        candidates.sort((a, b) => b.score - a.score);
        return candidates[0]?.point;
    }

    function hop(destination) {
        if (!enabled || disposed || !position || animation || doc.hidden) return;
        if (!pathIsSafe(destination, obstacles())) return;
        stopIdle();
        const dx = destination.x - position.x;
        if (Math.abs(dx) > 1) facing = dx < 0 ? -1 : 1;
        if (!requestFrame) { position = { ...destination }; paint(); scheduleIdle(); return; }
        animation = { from: { ...position }, to: { ...destination }, started: null };
        const animate = time => {
            frame = 0;
            if (!enabled || disposed || !animation) return;
            animation.started ??= time;
            const progress = Math.min(1, Math.max(0, (time - animation.started) / 420));
            const travel = progress * progress * (3 - 2 * progress);
            position = { x: animation.from.x + (animation.to.x - animation.from.x) * travel,
                y: animation.from.y + (animation.to.y - animation.from.y) * travel, side: animation.to.side };
            paint(Math.sin(Math.PI * progress) * geometry.lift, progress);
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
        const distance = Math.hypot(pointer.x - position.x - geometry.width / 2, pointer.y - position.y - geometry.height / 2);
        if (distance > (geometry.width === 55 ? 105 : 140)) return;
        // Check the latest footer clearance before choosing the entire flight path.
        updateLayout();
        if (!position) return;
        const destination = escapeFrom(pointer);
        if (destination) hop(destination);
    }

    function activate(event) {
        if (!enabled || !position || animation) return;
        updateLayout();
        if (!position) return;
        // A native focused button keeps its hit area in place, including Enter/Space activation.
        if (doc.activeElement === button || !event.detail || event.pointerType === 'touch') hop(position);
        else {
            const pointer = { x: event.clientX, y: event.clientY };
            const destination = Number.isFinite(pointer.x) && Number.isFinite(pointer.y) ? escapeFrom(pointer) : null;
            hop(destination || position);
        }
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
        if (doc.hidden) { stopIdle(); stopHop(); }
        else scheduleLayout();
    });
    const Observer = win.MutationObserver || environment.MutationObserver;
    const observer = Observer ? new Observer(records => {
        if (records.some(record => !host.contains(record.target))) scheduleLayout();
    }) : null;

    function setEnabled(value) {
        if (disposed || enabled === !!value) return;
        enabled = !!value;
        if (enabled) {
            host.appendChild(button);
            updateLayout();
            observer?.observe(doc.documentElement, { attributes: true, attributeFilter: ['style'] });
            if (doc.body) observer?.observe(doc.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['hidden', 'open'] });
        } else {
            observer?.disconnect();
            stopIdle();
            stopHop();
            if (layoutFrame) cancelFrame?.(layoutFrame);
            layoutFrame = 0;
            button.remove();
            button.hidden = true;
            position = null;
            homeSide = null;
        }
    }
    return {
        setEnabled,
        dispose() {
            if (disposed) return;
            setEnabled(false);
            disposed = true;
            observer?.disconnect();
            listeners.splice(0).forEach(remove => remove());
            host.style.pointerEvents = oldPointerEvents;
        }
    };
}
