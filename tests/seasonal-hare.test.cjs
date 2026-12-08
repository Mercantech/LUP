const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/seasonal-hare.js'), 'utf8');
const artwork = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/seasonal-hare-art.js'), 'utf8');
const inline = source.replace("import { SEASONAL_HARE_ARTWORK } from './seasonal-hare-art.js?v=hare-roaming-20261208';",
    artwork.replace('export const SEASONAL_HARE_ARTWORK', 'const SEASONAL_HARE_ARTWORK'));
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(inline).toString('base64'));

class Target {
    constructor() { this.listeners = new Map(); }
    addEventListener(name, callback) { if (!this.listeners.has(name)) this.listeners.set(name, new Set()); this.listeners.get(name).add(callback); }
    removeEventListener(name, callback) { this.listeners.get(name)?.delete(callback); }
    emit(name, event = {}) { for (const callback of this.listeners.get(name) || []) callback(event); }
    get listenerCount() { return [...this.listeners.values()].reduce((count, items) => count + items.size, 0); }
}
class Element extends Target {
    constructor(doc) { super(); this.ownerDocument = doc; this.children = []; this.attributes = {}; this.style = { setProperty(name, value) { this[name] = value; } }; }
    setAttribute(name, value) { this.attributes[name] = value; }
    appendChild(child) { if (child.parentNode) child.remove(); this.children.push(child); child.parentNode = this; }
    contains(child) { return child === this || this.children.some(node => node.contains(child)); }
    remove() { if (this.parentNode) this.parentNode.children = this.parentNode.children.filter(child => child !== this); this.parentNode = null; }
    closest() { return null; }
    focus() { this.ownerDocument.activeElement = this; this.emit('focus'); }
    blur() { if (this.ownerDocument.activeElement === this) this.ownerDocument.activeElement = null; this.emit('blur'); }
}
async function scene(t, { width = 1000, height = 800, footer = 0, header = 66, reducedMotion = false, obstacles = [], textRects = [] } = {}) {
    const doc = new Target(), win = new Target(), frames = new Map(), timers = new Map(), observers = [], created = [];
    const motion = Object.assign(new Target(), { matches: reducedMotion });
    let nextFrame = 0, nextTimer = 0, time = 0, measureReads = 0;
    Object.assign(win, { innerWidth: width, innerHeight: height,
        getComputedStyle() { return { getPropertyValue() { return footer + 'px'; } }; },
        requestAnimationFrame(callback) { frames.set(++nextFrame, callback); return nextFrame; },
        cancelAnimationFrame(id) { frames.delete(id); }, matchMedia() { return motion; },
        setTimeout(callback, delay) { timers.set(++nextTimer, { callback, due: time + delay }); return nextTimer; },
        clearTimeout(id) { timers.delete(id); } });
    doc.defaultView = win; doc.activeElement = null; doc.hidden = false;
    doc.documentElement = new Element(doc); doc.body = new Element(doc);
    doc.createElement = () => { const element = new Element(doc); created.push(element); return element; };
    doc.querySelector = selector => selector === '.lup-header' && header ? { getBoundingClientRect() { return { bottom: header }; } } : null;
    doc.querySelectorAll = selector => {
        measureReads++;
        return (selector.startsWith('a,button') ? obstacles : []).map(rect => ({ hidden: false, closest() { return null; },
            checkVisibility() { return rect.visible !== false; }, getBoundingClientRect() { return rect; } }));
    };
    doc.createTreeWalker = () => {
        measureReads++;
        const nodes = textRects.map(rect => ({ textContent: 'En rigtig tekstlinje', parentElement: new Element(doc), rect }));
        let index = 0; return { nextNode() { return nodes[index++] || null; } };
    };
    doc.createRange = () => { let node; return { selectNodeContents(value) { node = value; }, getClientRects() { return [node.rect]; } }; };
    const host = new Element(doc);
    const environment = { MutationObserver: class {
        constructor(callback) { this.callback = callback; this.connected = false; observers.push(this); }
        observe() { this.connected = true; }
        disconnect() { this.connected = false; }
    } };
    const { mountSeasonalHare } = await modulePromise;
    const handle = mountSeasonalHare(host, { environment }), button = created[0];
    const point = () => {
        const [x, y] = button.style.transform.match(/translate3d\(([-.\d]+)px,([-.\d]+)px,0\)/).slice(1).map(Number);
        return { x, y };
    };
    const frame = () => {
        const pending = [...frames.entries()]; frames.clear(); time += 35;
        for (const [, callback] of pending) callback(time);
    };
    const land = () => {
        for (let count = 0; frames.size && count < 80; count++) frame();
        assert.equal(frames.size, 0, 'a completed hop does not leave a background animation loop');
    };
    const advance = milliseconds => {
        const target = time + milliseconds; let next;
        while ((next = [...timers.entries()].sort((a, b) => a[1].due - b[1].due)[0]) && next[1].due <= target) {
            timers.delete(next[0]); time = next[1].due; next[1].callback();
        }
        time = target;
    };
    const pointer = (x, y, extra = {}) => doc.emit('pointermove', { clientX: x, clientY: y, isPrimary: true, pointerType: 'mouse', ...extra });
    t.after(() => handle.dispose());
    return { doc, win, host, button, handle, frames, timers, observers, motion, obstacles, textRects, point, frame, land, advance, pointer,
        get measureReads() { return measureReads; },
        setFooter(value) { footer = value; }, setSize(w, h) { win.innerWidth = w; win.innerHeight = h; win.emit('resize'); land(); } };
}
const rect = (left, top, width, height) => ({ left, top, right: left + width, bottom: top + height, width, height });
const tour = s => {
    const points = [s.point()];
    for (let hop = 0; hop < 4; hop++) { s.advance(1300); assert.equal(s.frames.size, 1); s.land(); points.push(s.point()); }
    return points;
};

test('mount is disabled; enabling creates one labelled, independently illustrated native button', async t => {
    const s = await scene(t);
    assert.deepEqual(Object.keys(s.handle).sort(), ['dispose', 'setEnabled']);
    assert.equal(s.host.children.length, 0); assert.equal(s.frames.size, 0);
    s.handle.setEnabled(true); s.handle.setEnabled(true);
    assert.equal(s.host.children.length, 1); assert.equal(s.button.type, 'button');
    assert.equal(s.button.attributes['aria-label'], 'Få påskeharen til at hoppe');
    assert.equal(s.button.hidden, false); assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 1);
    assert.match(s.button.innerHTML, /seasonal-hare-figure/);
    assert.match(s.button.innerHTML, /hare-back-leg/);
});

for (const viewport of [{ width: 1000, height: 800, footer: 50 }, { width: 320, height: 700, footer: 100 }]) {
    test('autonomous tour visits all four screen quadrants on ' + viewport.width + 'px without an edge enclosure', async t => {
        const s = await scene(t, viewport); s.handle.setEnabled(true);
        s.advance(549); assert.equal(s.frames.size, 0); s.advance(1); assert.equal(s.frames.size, 1); s.land();
        const points = [s.point()];
        for (let count = 0; count < 3; count++) { s.advance(1300); s.land(); points.push(s.point()); }
        const xs = points.map(p => p.x), ys = points.map(p => p.y);
        assert.ok(Math.max(...xs) - Math.min(...xs) > viewport.width * .65);
        assert.ok(Math.max(...ys) - Math.min(...ys) > (viewport.height - viewport.footer - 66) * .65);
        assert.equal(new Set(points.map(p => (p.x > viewport.width / 2 ? 1 : 0) + (p.y > (viewport.height - viewport.footer) / 2 ? 2 : 0))).size, 4);
        assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 1);
    });
}

test('the first crossing is a long visible arc and cannot intercept clicks on a control barrier', async t => {
    const s = await scene(t, { obstacles: [rect(450, 66, 100, 734)] });
    s.handle.setEnabled(true); const before = s.point(); s.advance(550);
    const measurements = s.measureReads; let crossed = false, lifted = false;
    while (s.frames.size) {
        s.frame(); const point = s.point(), lift = -parseFloat(s.button.style['--hare-lift']);
        if (s.button.attributes['data-hare-state'] === 'travelling') {
            assert.equal(s.button.style.pointerEvents, 'none', 'every moving hit target is click-through');
            assert.equal(s.button.tabIndex, -1);
        }
        lifted ||= lift > 30;
        if (point.x + 80 > 450 && point.x < 550) {
            crossed = true; assert.equal(s.button.attributes['data-hare-muted'], 'control');
            assert.equal(s.button.style.opacity, '.4', 'the illustration remains visible instead of disappearing');
        }
    }
    assert.equal(crossed, true); assert.equal(lifted, true);
    assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) > 500);
    assert.equal(s.measureReads, measurements, 'animation reuses its measured obstacles rather than rescanning the page per frame');
    assert.equal(s.button.attributes['data-hare-state'], 'resting');
    assert.equal(s.button.style.pointerEvents, 'auto', 'a clear landing is interactive again');
});

test('a dense text page still permits a full tour with softly visible click-through crossings', async t => {
    const s = await scene(t, { textRects: [rect(0, 0, 1000, 800)] }); s.handle.setEnabled(true);
    assert.equal(s.button.hidden, false); assert.equal(s.button.style.opacity, '.5');
    assert.equal(s.button.style.pointerEvents, 'none'); assert.equal(s.button.tabIndex, -1);
    const points = tour(s), xs = points.map(p => p.x), ys = points.map(p => p.y);
    assert.ok(Math.max(...xs) - Math.min(...xs) > 700);
    assert.ok(Math.max(...ys) - Math.min(...ys) > 500);
});

test('a small crowded egg corner does not become a permanent enclosure', async t => {
    const s = await scene(t, { width: 320, height: 700, footer: 100,
        obstacles: [rect(263, 450, 42, 65), rect(160, 560, 144, 48)] });
    s.handle.setEnabled(true); const points = tour(s);
    assert.ok(Math.min(...points.map(p => p.y)) < 150);
    assert.ok(Math.max(...points.map(p => p.x)) - Math.min(...points.map(p => p.x)) > 200);
});

test('landings choose free space in their target quadrant when a quiet adjacent gap exists', async t => {
    const s = await scene(t, { obstacles: [rect(850, 76, 136, 155)] });
    s.handle.setEnabled(true); s.advance(550); s.land();
    assert.ok(s.point().x > 500 && s.point().y < 400);
    assert.equal(s.button.attributes['data-hare-muted'], 'none');
    assert.equal(s.button.style.pointerEvents, 'auto');
});

for (const reducedMotion of [false, true]) test('system preference ' + (reducedMotion ? 'reduce' : 'no-preference') + ' never disables touring or keyboard hops', async t => {
    const s = await scene(t, { reducedMotion }); s.handle.setEnabled(true); const before = s.point();
    s.advance(550); s.land();
    assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) > 400);
    s.button.focus(); const focused = s.point(); s.button.emit('click', { detail: 0 }); s.frame(); s.frame();
    assert.ok(parseFloat(s.button.style['--hare-lift']) < 0);
    s.land(); assert.deepEqual(s.point(), focused); assert.equal(s.doc.activeElement, s.button);
    assert.equal(s.timers.size, 0);
});

test('a near pointer causes a large escape away from it rather than another tiny same-edge hop', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const start = s.point();
    const pointer = { x: start.x + 110, y: start.y + 44 };
    s.pointer(pointer.x, pointer.y); assert.equal(s.frames.size, 1); s.land(); const end = s.point();
    assert.ok(Math.hypot(end.x - start.x, end.y - start.y) >= 300);
    assert.ok((end.x - start.x) * (start.x + 40 - pointer.x) + (end.y - start.y) * (start.y + 44 - pointer.y) >= 0);
    assert.ok(Math.hypot(end.x + 40 - pointer.x, end.y + 44 - pointer.y) > Math.hypot(start.x + 40 - pointer.x, start.y + 44 - pointer.y));
});

test('secondary pointers and touch hover do not start a chase', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x, before.y, { pointerType: 'touch' });
    s.pointer(before.x, before.y, { isPrimary: false });
    assert.equal(s.frames.size, 0); assert.deepEqual(s.point(), before);
});

test('keyboard focus freezes a moving target and Enter hops without losing focus or moving its hit area', async t => {
    const s = await scene(t); s.handle.setEnabled(true); s.advance(550); s.frame(); s.frame();
    s.button.focus(); const focused = s.point(); assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0);
    s.pointer(focused.x - 20, focused.y + 30); s.advance(5000);
    assert.equal(s.frames.size, 0); assert.deepEqual(s.point(), focused);
    s.button.emit('click', { detail: 0 }); s.frame(); s.frame();
    assert.ok(parseFloat(s.button.style['--hare-lift']) < 0);
    assert.deepEqual(s.point(), focused); s.land(); assert.deepEqual(s.point(), focused);
    assert.equal(s.doc.activeElement, s.button); assert.equal(s.timers.size, 0);
    s.button.blur(); assert.equal(s.timers.size, 1);
});

test('a native mouse or touch activation resumes the tour after its friendly in-place bounce', async t => {
    for (const pointerType of ['mouse', 'touch']) {
        const s = await scene(t); s.handle.setEnabled(true); s.button.focus(); const before = s.point();
        s.button.emit('click', { detail: 1, pointerType });
        assert.notEqual(s.doc.activeElement, s.button);
        s.land(); assert.deepEqual(s.point(), before); assert.equal(s.timers.size, 1);
        s.advance(1300); s.land(); assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) > 300);
    }
});

test('hare, ears and hit target stay inside the visual viewport above the footer through every arc', async t => {
    const s = await scene(t, { width: 320, height: 700, footer: 100, header: 58 }); s.handle.setEnabled(true);
    assert.equal(s.button.style.width, '60px'); assert.equal(s.button.style.height, '66px');
    for (let count = 0; count < 4; count++) {
        s.advance(1300);
        while (s.frames.size) {
            s.frame(); const point = s.point(), lift = -parseFloat(s.button.style['--hare-lift']);
            assert.ok(point.x >= 10 && point.x + 60 <= 310);
            assert.ok(point.y + 66 <= 590);
            assert.ok(point.y - lift >= 68);
        }
    }
    s.setFooter(160); s.observers[0].callback([{ target: s.doc.documentElement }]); s.land();
    assert.ok(s.point().y + 66 <= 530);
    s.setSize(300, 240); assert.equal(s.button.hidden, true); assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0);
});

test('new page content updates muting without teleporting the hare to a different edge', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.obstacles.push(rect(0, 0, 1000, 800)); s.win.emit('resize'); s.land();
    assert.deepEqual(s.point(), before); assert.equal(s.button.hidden, false);
    assert.equal(s.button.style.pointerEvents, 'none');
    s.advance(1300); s.land(); assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) > 400);
});

test('closed and non-rendered menus do not mute a free landing', async t => {
    const blocker = { ...rect(0, 0, 1000, 800), visible: false };
    const s = await scene(t, { obstacles: [blocker] }); s.handle.setEnabled(true);
    assert.equal(s.button.style.opacity, '1'); assert.equal(s.button.style.pointerEvents, 'auto');
});

test('hidden pages stop all motion and wake up with one bounded timer', async t => {
    const s = await scene(t); s.handle.setEnabled(true); s.advance(550); s.frame();
    s.doc.hidden = true; s.doc.emit('visibilitychange');
    assert.equal(s.timers.size, 0); assert.equal(s.frames.size, 0);
    s.advance(10000); assert.equal(s.frames.size, 0);
    s.doc.hidden = false; s.doc.emit('visibilitychange'); s.land();
    assert.equal(s.timers.size, 1);
});

test('obstacle measurement is bounded on unusually large documents', async t => {
    const s = await scene(t, { obstacles: Array.from({ length: 3000 }, () => rect(300, 300, 1, 1)) });
    s.handle.setEnabled(true); s.advance(550); const reads = s.measureReads;
    s.land(); assert.equal(s.measureReads, reads);
    assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 1);
});

test('disable and dispose cancel every callback, observer and event without reviving the hare', async t => {
    const s = await scene(t); s.handle.setEnabled(true); s.advance(550); s.win.emit('resize');
    assert.ok(s.frames.size > 0);
    s.handle.setEnabled(false);
    assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0); assert.equal(s.host.children.length, 0);
    assert.equal(s.observers[0].connected, false);
    s.handle.setEnabled(true); assert.equal(s.host.children.length, 1);
    s.handle.dispose(); s.handle.dispose();
    assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0); assert.equal(s.host.children.length, 0);
    assert.equal(s.host.style.pointerEvents, undefined);
    assert.equal(s.doc.listenerCount + s.win.listenerCount + s.motion.listenerCount + s.button.listenerCount, 0);
    s.handle.setEnabled(true); s.win.emit('resize'); s.observers[0].callback([{ target: s.doc.body }]);
    assert.equal(s.host.children.length, 0); assert.equal(s.frames.size, 0);
});
