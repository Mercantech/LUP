const instances = new WeakMap();
const controlSelector = 'a,button,input,textarea,select,summary,label,canvas,iframe,video,audio,[contenteditable]:not([contenteditable="false"]),[role="button"],[role="link"],[role="textbox"],[role="slider"],[role="combobox"],[tabindex]:not([tabindex="-1"])';
const heartSvg = `
    <svg viewBox="-20 -20 40 40" aria-hidden="true" focusable="false">
        <path class="seasonal-shape" d="M0 17C-36-5-9-26 0-10C9-26 36-5 0 17Z"/>
        <path class="seasonal-fold" d="M0 17C-36-5-9-26 0-10Z"/>
    </svg>`;
const balloonSvg = `
    <svg viewBox="0 0 40 40" aria-hidden="true" focusable="false">
        <g transform="translate(20 14) scale(.72)">
            <path class="seasonal-string" d="M0 20q6 5 0 10t0 5"/>
            <ellipse class="seasonal-shape" rx="15" ry="18"/>
            <path class="seasonal-shape" d="M0 15L-4 22H4Z"/>
            <path class="seasonal-shine" d="M-9-3Q-9-10-4-11"/>
        </g>
    </svg>`;
const palettes = {
    valentine: ['#ee7997', '#b53c6e'],
    birthday: ['#f3a83f', '#9a79d5', '#e7557b', '#3eae94']
};
const clamp = (value, min, max) => Math.max(min, Math.min(max, value));

/** A deliberately idle mount: the layout owns theme, tab, editor and modal visibility. */
export function mountSeasonalParticles(host, theme, options = {}) {
    const idle = { setEnabled() {}, dispose() {} };
    if (!host || !palettes[theme]) return idle;
    const existing = instances.get(host);
    if (existing?.theme === theme) return existing.handle;
    existing?.handle.dispose();
    const doc = host.ownerDocument || document, view = doc.defaultView || window;
    if (!view.requestAnimationFrame || !doc.createElement) return idle;
    const random = typeof options.random === 'function' ? options.random : Math.random;
    const sample = () => clamp(Number(random()) || 0, 0, .999999);
    const particles = [], bursts = [], byElement = new Map();
    const hadClass = host.classList.contains('lup-seasonal-particles');
    const oldTheme = host.getAttribute('data-seasonal-theme');
    host.classList.add('lup-seasonal-particles'); host.setAttribute('data-seasonal-theme', theme);
    let enabled = false, disposed = false, frame = 0, previous = null, lastScan = -Infinity;
    let geometryDirty = true, occlusionDirty = true;
    let textRects = [], textDirty = true, lastTextScan = -Infinity;
    let bounds = { width: 0, height: 0, top: 8, bottom: 0, count: 0 };

    function measure() {
        const width = Math.max(0, doc.documentElement.clientWidth || view.innerWidth || 0);
        const height = Math.max(0, view.innerHeight || doc.documentElement.clientHeight || 0);
        let top = 8, bottom = height - 8;
        const header = doc.querySelector('.lup-header')?.getBoundingClientRect();
        const footer = doc.querySelector('.lup .footer')?.getBoundingClientRect();
        if (header?.bottom > 0 && header.top < height) top = Math.max(top, header.bottom + 8);
        if (footer?.bottom > 0 && footer.top < height) bottom = Math.min(bottom, footer.top - 8);
        top = clamp(top, 0, height); bottom = clamp(bottom, top, height);
        bounds = { width, height, top, bottom, count: width >= 58 && bottom - top >= 64 ? width <= 620 ? 4 : 8 : 0 };
        host.style.setProperty('--seasonal-top', top + 'px');
        host.style.setProperty('--seasonal-bottom', Math.max(0, height - bottom) + 'px');
        geometryDirty = false; textDirty = true;
    }

    function seed(particle, initial = false, index = 0) {
        const { width, top, bottom, count } = bounds;
        particle.size = (theme === 'birthday' ? 34 : 30) + Math.floor(sample() * 7);
        particle.sway = Math.min(15, Math.max(0, (width - particle.size - 16) / 4));
        particle.baseX = 8 + particle.sway + sample() * Math.max(0, width - particle.size - 16 - particle.sway * 2);
        particle.phase = sample() * Math.PI * 2;
        particle.speed = (theme === 'birthday' ? -1 : 1) * (12 + sample() * 9);
        const span = Math.max(0, bottom - top - particle.size);
        particle.y = initial ? top + span * ((index + .2 + sample() * .6) / count) : theme === 'birthday' ? bottom - particle.size : top;
        particle.x = clamp(particle.baseX + Math.sin(particle.phase) * particle.sway, 8, width - particle.size - 8);
        particle.age = 0; particle.occluded = false; particle.fadeAge = initial ? 220 : 0;
        particle.blockedFor = 0; particle.nextSearchAt = 0;
        particle.element.style.setProperty('--particle-size', particle.size + 'px');
        particle.element.style.setProperty('--particle-color', palettes[theme][Math.floor(sample() * palettes[theme].length)]);
    }

    function removeParticle(particle) {
        const index = particles.indexOf(particle);
        if (index >= 0) particles.splice(index, 1);
        byElement.delete(particle.element); particle.element.remove();
    }

    function fill(initial = false) {
        while (particles.length > bounds.count) {
            // A narrower viewport should keep the currently focused item whenever possible.
            removeParticle([...particles].reverse().find(p => doc.activeElement !== p.element) || particles[particles.length - 1]);
        }
        while (particles.length < bounds.count) {
            const element = doc.createElement('button'); element.type = 'button';
            element.className = 'lup-seasonal-particle';
            element.setAttribute('aria-label', theme === 'birthday' ? 'Pop ballonen' : 'Pop hjertet');
            element.innerHTML = theme === 'birthday' ? balloonSvg : heartSvg;
            const particle = { element }; seed(particle, initial, particles.length);
            particles.push(particle); byElement.set(element, particle); host.appendChild(element);
        }
    }

    function controlsUnder(particle) {
        if (typeof doc.elementsFromPoint !== 'function') return true;
        const margin = 4, { x, y, size } = particle;
        const xs = [x - margin, x + size / 2, x + size + margin];
        const ys = [y - margin, y + size / 2, y + size + margin];
        for (const px of xs) for (const py of ys) {
            const stack = doc.elementsFromPoint(clamp(px, 0, bounds.width - 1), clamp(py, 0, bounds.height - 1));
            if (stack.some(element => element !== host && !host.contains(element) && element.closest?.(controlSelector))) return true;
        }
        return false;
    }

    function readTextLines() {
        textRects = []; textDirty = false;
        if (!doc.createTreeWalker || !doc.createRange) return;
        const content = doc.querySelector('.lup .body') || doc.body;
        if (!content) return;
        const walker = doc.createTreeWalker(content, 4), range = doc.createRange();
        let node, visited = 0;
        try {
            while ((node = walker.nextNode()) && visited++ < 1200) {
                const parent = node.parentElement;
                if (!node.nodeValue?.trim() || !parent || host.contains(parent)
                    || parent.closest('script,style,noscript,svg,[hidden],.lup-seasonal-particles')) continue;
                const style = view.getComputedStyle?.(parent);
                if (style?.visibility === 'hidden' || style?.visibility === 'collapse' || style?.opacity === '0') continue;
                range.selectNodeContents(node);
                for (const rect of range.getClientRects()) {
                    if (rect.width > 0 && rect.height > 0 && rect.right > 0 && rect.left < bounds.width
                        && rect.bottom > bounds.top && rect.top < bounds.bottom)
                        textRects.push({ left: rect.left, right: rect.right, top: rect.top, bottom: rect.bottom });
                }
            }
        } finally { range.detach?.(); }
    }
    function textUnder(particle) {
        const pad = 5, { x, y, size } = particle;
        return textRects.some(rect => x - pad < rect.right && x + size + pad > rect.left
            && y - pad < rect.bottom && y + size + pad > rect.top);
    }

    function projected(particle, elapsed) {
        return {
            x: clamp(particle.baseX + Math.sin(particle.phase + (particle.age + elapsed) / 2300) * particle.sway, 8, bounds.width - particle.size - 8),
            y: particle.y + particle.speed * elapsed / 1000,
            size: particle.size
        };
    }
    function safePath(candidate, particle) {
        for (const elapsed of [0, 450, 900]) {
            const point = projected(candidate, elapsed);
            if (point.y < bounds.top + 4 || point.y + point.size > bounds.bottom - 4 || controlsUnder(point)) return false;
            for (const other of particles) {
                if (other === particle || other.occluded || other.element.hidden && other.fadeAge >= 200) continue;
                const at = doc.activeElement === other.element ? other : projected(other, elapsed);
                const gap = 10;
                if (point.x < at.x + at.size + gap && point.x + point.size + gap > at.x
                    && point.y < at.y + at.size + gap && point.y + point.size + gap > at.y) return false;
            }
        }
        return true;
    }
    function findSafePosition(particle) {
        // Twenty-four candidates, three short path samples and a retry delay bound the work.
        const minY = bounds.top + 26, maxY = bounds.bottom - particle.size - 26;
        if (maxY < minY || typeof doc.elementsFromPoint !== 'function') return false;
        const offset = Math.floor(sample() * 4);
        for (let attempt = 0; attempt < 24; attempt++) {
            const column = (attempt + offset) % 4, row = Math.floor(attempt / 4);
            const x = 8 + (bounds.width - particle.size - 16) * column / 3;
            const y = clamp(minY + (maxY - minY) * row / 5 + (theme === 'birthday' && row === 0 ? 30 : 0) + sample() * 8, minY, maxY);
            const candidate = { ...particle, x, y, age: 0, baseX: x - Math.sin(particle.phase) * particle.sway };
            if (!safePath(candidate, particle)) continue;
            Object.assign(particle, { x, y, age: 0, baseX: candidate.baseX, occluded: false, blockedFor: 0, fadeAge: 0 });
            return true;
        }
        return false;
    }

    function paint(particle) {
        const focused = doc.activeElement === particle.element;
        const edge = Math.min(particle.y - bounds.top, bounds.bottom - particle.size - particle.y);
        const opacity = focused ? 1 : clamp(edge / 22, 0, .88) * clamp(particle.fadeAge / 200, 0, 1);
        const hidden = particle.occluded || opacity < .12;
        particle.overText = textUnder(particle);
        particle.element.hidden = hidden; particle.element.tabIndex = hidden || particle.overText ? -1 : 0;
        particle.element.style.pointerEvents = particle.overText ? 'none' : 'auto';
        particle.element.style.opacity = String(particle.overText ? Math.min(opacity, .12) : opacity);
        if (particle.overText) particle.element.setAttribute('data-seasonal-text-muted', ''); else particle.element.removeAttribute('data-seasonal-text-muted');
        const rotation = Math.sin(particle.phase + particle.age / 1700) * (theme === 'birthday' ? 6 : 12);
        particle.element.style.transform = `translate3d(${particle.x.toFixed(2)}px,${particle.y.toFixed(2)}px,0) rotate(${rotation.toFixed(2)}deg)`;
    }

    function removeBurst(burst) { const index = bursts.indexOf(burst); if (index >= 0) bursts.splice(index, 1); burst.element.remove(); }
    function burstAt(particle) {
        if (bursts.length >= 6) removeBurst(bursts[0]);
        const element = doc.createElement('span'); element.className = 'lup-seasonal-burst'; element.setAttribute('aria-hidden', 'true');
        element.style.transform = `translate3d(${particle.x + particle.size / 2}px,${particle.y + particle.size / 2}px,0)`;
        const burst = { element, age: 0, pieces: [] }, count = theme === 'birthday' ? 10 : 8;
        for (let i = 0; i < count; i++) {
            const bit = doc.createElement('span'); bit.className = 'lup-seasonal-bit';
            if (theme === 'valentine') bit.innerHTML = heartSvg;
            bit.style.setProperty('--particle-color', palettes[theme][i % palettes[theme].length]);
            const angle = Math.PI * 2 * i / count + sample() * .35;
            burst.pieces.push({ element: bit, dx: Math.cos(angle) * (28 + sample() * 32), dy: Math.sin(angle) * (25 + sample() * 28), rotation: sample() * 180 });
            element.appendChild(bit);
        }
        bursts.push(burst); host.appendChild(element); paintBurst(burst);
    }
    function paintBurst(burst) {
        const progress = clamp(burst.age / 620, 0, 1);
        for (const piece of burst.pieces) {
            piece.element.style.opacity = String(1 - progress);
            piece.element.style.transform = `translate3d(${(piece.dx * progress).toFixed(2)}px,${(piece.dy * progress - Math.sin(Math.PI * progress) * 12 + progress * progress * 18).toFixed(2)}px,0) rotate(${piece.rotation + progress * 200}deg)`;
        }
    }

    function clicked(event) {
        if (!enabled || disposed) return;
        const particle = byElement.get(event.target.closest?.('.lup-seasonal-particle'));
        if (!particle || particle.element.hidden) return;
        // A control may have moved since the last throttled scan.
        if (controlsUnder(particle)) { particle.occluded = true; paint(particle); return; }
        // Text may also have moved since its last cached Range measurement.
        readTextLines();
        if (textUnder(particle)) { paint(particle); return; }
        const keyboard = event.detail === 0 && doc.activeElement === particle.element;
        const next = keyboard ? particles.find(p => p !== particle && !p.element.hidden && !textUnder(p) && !controlsUnder(p)) : null;
        burstAt(particle);
        next?.element.focus({ preventScroll: true });
        removeParticle(particle); fill();
        if (keyboard && !next) {
            // The just-freed position is already safe, even on a page with only one opening.
            const replacement = particles[particles.length - 1];
            if (replacement) {
                for (const property of ['x', 'y', 'size', 'baseX', 'phase', 'speed', 'sway', 'age']) replacement[property] = particle[property];
                replacement.fadeAge = 220; replacement.occluded = controlsUnder(replacement);
                replacement.element.style.setProperty('--particle-size', replacement.size + 'px'); paint(replacement);
                if (!replacement.element.hidden) replacement.element.focus({ preventScroll: true });
            }
        }
        for (const item of particles) paint(item);
        ensureLoop();
    }

    function stopLoop() { if (frame) view.cancelAnimationFrame(frame); frame = 0; previous = null; }
    function ensureLoop() { if (enabled && !disposed && !frame && (geometryDirty || particles.length || bursts.length)) frame = view.requestAnimationFrame(loop); }
    function loop(time) {
        frame = 0;
        if (!enabled || disposed) return;
        if (host.isConnected === false) { setEnabled(false); return; }
        const delta = previous === null ? 0 : clamp(time - previous, 0, 80); previous = time;
        if (geometryDirty) {
            measure(); fill();
            for (const particle of particles) {
                particle.baseX = clamp(particle.baseX, 8 + particle.sway, Math.max(8 + particle.sway, bounds.width - particle.size - 8 - particle.sway));
                particle.x = clamp(particle.x, 8, bounds.width - particle.size - 8);
                particle.y = clamp(particle.y, bounds.top, bounds.bottom - particle.size);
            }
        }
        if (textDirty || time - lastTextScan >= 640) { readTextLines(); lastTextScan = time; }
        const scan = time - lastScan >= 160;
        for (const particle of particles) {
            particle.fadeAge += delta;
            if (doc.activeElement !== particle.element) {
                particle.age += delta; particle.y += particle.speed * delta / 1000;
                if (particle.y < bounds.top || particle.y > bounds.bottom - particle.size) { seed(particle); findSafePosition(particle); }
                particle.x = clamp(particle.baseX + Math.sin(particle.phase + particle.age / 2300) * particle.sway, 8, bounds.width - particle.size - 8);
            }
            if (scan) particle.occluded = controlsUnder(particle);
            else if (occlusionDirty) particle.occluded = true;
            particle.blockedFor = particle.occluded ? particle.blockedFor + delta : 0;
            if (scan && particle.occluded && particle.blockedFor >= 800 && time >= particle.nextSearchAt && doc.activeElement !== particle.element) {
                findSafePosition(particle); particle.nextSearchAt = time + 2500; particle.blockedFor = 0;
            }
            paint(particle);
        }
        if (scan) { lastScan = time; occlusionDirty = false; }
        for (const burst of [...bursts]) { burst.age += delta; if (burst.age >= 620) removeBurst(burst); else paintBurst(burst); }
        ensureLoop();
    }

    function changed() {
        if (!enabled || disposed) return;
        geometryDirty = true; occlusionDirty = true;
        textDirty = true;
        for (const particle of particles) { particle.occluded = true; paint(particle); }
        ensureLoop();
    }
    function setEnabled(value) {
        if (disposed || enabled === !!value) return;
        enabled = !!value;
        if (!enabled) {
            stopLoop();
            for (const particle of [...particles]) removeParticle(particle);
            for (const burst of [...bursts]) removeBurst(burst);
            textRects = []; textDirty = true;
            return;
        }
        measure(); fill(true); lastScan = -Infinity; occlusionDirty = false;
        readTextLines(); lastTextScan = -Infinity;
        for (const particle of particles) { particle.occluded = controlsUnder(particle); paint(particle); }
        for (const particle of particles) if (particle.occluded) { findSafePosition(particle); paint(particle); }
        ensureLoop();
    }
    host.addEventListener('click', clicked);
    view.addEventListener('resize', changed, { passive: true });
    view.addEventListener('scroll', changed, { passive: true, capture: true });
    const textContent = doc.querySelector('.lup .body') || doc.body;
    const textObserver = view.MutationObserver && textContent ? new view.MutationObserver(records => {
        if (records.some(record => !host.contains(record.target))) textDirty = true;
    }) : null;
    textObserver?.observe(textContent, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style', 'hidden'] });
    const handle = {
        setEnabled,
        dispose() {
            if (disposed) return;
            setEnabled(false); disposed = true;
            host.removeEventListener('click', clicked);
            view.removeEventListener('resize', changed);
            view.removeEventListener('scroll', changed, true);
            textObserver?.disconnect();
            if (!hadClass) host.classList.remove('lup-seasonal-particles');
            if (oldTheme === null) host.removeAttribute('data-seasonal-theme'); else host.setAttribute('data-seasonal-theme', oldTheme);
            host.style.removeProperty('--seasonal-top'); host.style.removeProperty('--seasonal-bottom');
            instances.delete(host);
        }
    };
    instances.set(host, { theme, handle });
    return handle;
}
