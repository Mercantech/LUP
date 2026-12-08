const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/seasonal-hare.js'), 'utf8');
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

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

async function scene(t, { width = 1000, height = 800, footer = 0, reducedMotion = false, obstacles = [], textRects = null } = {}) {
    const doc = new Target(), win = new Target(), frames = new Map(), timers = new Map(), observers = [], created = [];
    const motion = Object.assign(new Target(), { matches: reducedMotion });
    let nextFrame = 0, nextTimer = 0, time = 0;
    Object.assign(win, { innerWidth: width, innerHeight: height,
        getComputedStyle() { return { getPropertyValue() { return `${footer}px`; } }; },
        requestAnimationFrame(callback) { frames.set(++nextFrame, callback); return nextFrame; },
        cancelAnimationFrame(id) { frames.delete(id); }, matchMedia() { return motion; },
        setTimeout(callback, delay) { timers.set(++nextTimer, { callback, due: time + delay }); return nextTimer; },
        clearTimeout(id) { timers.delete(id); } });
    doc.defaultView = win; doc.activeElement = null;
    doc.documentElement = new Element(doc); doc.body = new Element(doc);
    doc.createElement = () => { const element = new Element(doc); created.push(element); return element; };
    doc.querySelectorAll = () => obstacles.map(rect => ({ hidden: false, closest() { return null; },
        checkVisibility() { return rect.visible !== false; }, getBoundingClientRect() { return rect; } }));
    if (textRects) {
        const nodes = textRects.map(rect => ({ textContent: 'Tekst i en bred blok', parentElement: new Element(doc), rect }));
        doc.createTreeWalker = () => { let index = 0; return { nextNode() { return nodes[index++] || null; } }; };
        doc.createRange = () => { let node; return { selectNodeContents(value) { node = value; }, getClientRects() { return [node.rect]; } }; };
    }
    const host = new Element(doc);
    const environment = { MutationObserver: class {
        constructor(callback) { this.callback = callback; this.connected = false; observers.push(this); }
        observe() { this.connected = true; }
        disconnect() { this.connected = false; }
    } };
    const { mountSeasonalHare } = await modulePromise;
    const handle = mountSeasonalHare(host, { environment });
    const button = created[0];
    const point = () => {
        const [x, y] = button.style.transform.match(/translate3d\(([-.\d]+)px,([-.\d]+)px,0\)/).slice(1).map(Number);
        return { x, y };
    };
    const frame = () => {
        const pending = [...frames.entries()]; frames.clear(); time += 35;
        for (const [, callback] of pending) callback(time);
    };
    const land = () => { for (let count = 0; frames.size && count < 30; count++) frame(); assert.equal(frames.size, 0, 'every hop finishes without an idle animation loop'); };
    const advance = milliseconds => {
        const target = time + milliseconds;
        let next;
        while ((next = [...timers.entries()].sort((a, b) => a[1].due - b[1].due)[0]) && next[1].due <= target) {
            timers.delete(next[0]); time = next[1].due; next[1].callback();
        }
        time = target;
    };
    const pointer = (x, y, extra = {}) => doc.emit('pointermove', { clientX: x, clientY: y, isPrimary: true, pointerType: 'mouse', ...extra });
    t.after(() => handle.dispose());
    return { doc, win, host, button, handle, frames, timers, observers, motion, obstacles, point, frame, land, advance, pointer,
        setFooter(value) { footer = value; }, setSize(w, h) { win.innerWidth = w; win.innerHeight = h; win.emit('resize'); land(); } };
}

test('mount is disabled and returns a plain handle; enabling creates one labelled native button', async t => {
    const s = await scene(t);
    assert.deepEqual(Object.keys(s.handle).sort(), ['dispose', 'setEnabled']);
    assert.equal(s.host.children.length, 0); assert.equal(s.frames.size, 0);
    assert.equal(s.host.style.pointerEvents, 'none');
    s.handle.setEnabled(true); s.handle.setEnabled(true);
    assert.equal(s.host.children.length, 1); assert.equal(s.button.type, 'button');
    assert.equal(s.button.attributes['aria-label'], 'Få påskeharen til at hoppe');
    assert.equal(s.button.hidden, false); assert.equal(s.frames.size, 0);
    assert.match(s.button.innerHTML, /viewBox="0 0 96 110"/);
});

test('a pointer on the right makes it flee left; a pointer on the left makes a real rightward escape', async t => {
    const s = await scene(t); s.handle.setEnabled(true);
    const start = s.point();
    s.pointer(start.x + 70 + 12, start.y + 40); assert.equal(s.frames.size, 1); s.land();
    const left = s.point();
    assert.ok(left.x < start.x - 30); assert.equal(s.button.style['--hare-facing'], '-1');
    s.pointer(left.x - 12, left.y + 40); s.land();
    const right = s.point();
    assert.ok(right.x > left.x + 30); assert.equal(s.button.style['--hare-facing'], '1');
    assert.ok(right.x < 200, 'the entire journey remains at the same spare edge');
});

test('escapes never head toward the pointer, and a crowded edge waits instead of crossing content', async t => {
    const s = await scene(t); s.handle.setEnabled(true);
    const start = s.point(), pointer = { x: start.x + 110, y: start.y + 40 };
    s.pointer(pointer.x, pointer.y); s.land();
    const end = s.point(), dx = end.x - start.x, dy = end.y - start.y;
    assert.ok(dx * (start.x + 35 - pointer.x) + dy * (start.y + 40 - pointer.y) >= 0);
    assert.ok(Math.hypot(end.x + 35 - pointer.x, end.y + 40 - pointer.y)
        > Math.hypot(start.x + 35 - pointer.x, start.y + 40 - pointer.y));
    // Block every other left-edge spot, without blocking the hare itself.
    s.obstacles.push({ left: 0, right: 200, top: 0, bottom: end.y - 10, width: 200, height: end.y - 10 },
        { left: 0, right: 200, top: end.y + 90, bottom: 800, width: 200, height: 800 - end.y - 90 },
        { left: 94, right: 214, top: 0, bottom: 800, width: 120, height: 800 });
    const before = s.point(); s.pointer(before.x + 35, before.y + 40);
    assert.equal(s.frames.size, 0); assert.deepEqual(s.point(), before);
});

test('the upper edge spot keeps enough headroom to hop away again', async t => {
    const s = await scene(t); s.handle.setEnabled(true);
    const before = s.point();
    s.pointer(before.x + 35, before.y + 79); s.land();
    const upper = s.point(); assert.ok(upper.y < before.y);
    s.pointer(upper.x + 35, upper.y - 20); s.land();
    assert.ok(s.point().y > upper.y, 'a landed hare is free to escape in the reverse direction');
});

test('controls, reading text and existing eggs block placement and the complete hop route', async t => {
    const s = await scene(t, { obstacles: [{ left: 94, right: 110, top: 0, bottom: 800, width: 16, height: 800 }] });
    s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x + 82, before.y + 40); s.land();
    const after = s.point();
    assert.equal(after.x, before.x, 'cannot cross the narrow control between otherwise free landing spots');
    s.obstacles.push({ left: 0, right: 1000, top: 0, bottom: 800, width: 1000, height: 800 });
    s.win.emit('resize'); s.land();
    assert.equal(s.button.hidden, true); assert.equal(s.frames.size, 0);
    assert.match(source, /\[data-easter-egg\]/); assert.match(source, /canvas/); assert.match(source, /form/);
});

test('non-rendered menu contents do not reserve the rectangles of closed details', async t => {
    const s = await scene(t, { obstacles: [{ left: 0, right: 1000, top: 0, bottom: 800, width: 1000, height: 800, visible: false }] });
    s.handle.setEnabled(true); assert.equal(s.button.hidden, false);
});

test('actual text lines in div layouts are protected while blank paragraph space remains usable', async t => {
    const s = await scene(t, { textRects: [{ left: 0, right: 220, top: 0, bottom: 800, width: 220, height: 800 }] });
    s.handle.setEnabled(true); assert.ok(s.point().x > 750, 'raw text at the left edge is a real obstacle');
    s.handle.setEnabled(false); s.handle.dispose();
    const blank = await scene(t, { textRects: [{ left: 300, right: 1000, top: 0, bottom: 800, width: 700, height: 800 }] });
    blank.handle.setEnabled(true); assert.ok(blank.point().x < 200, 'the blank left part of a wide text block is free');
});

test('a measured gap between a side egg and dock supplies an escape missing from the fixed grid', async t => {
    const s = await scene(t, { obstacles: [
        { left: 0, right: 220, top: 0, bottom: 800, width: 220, height: 800 },
        { left: 800, right: 1000, top: 736, bottom: 800, width: 200, height: 64 },
        { left: 900, right: 1000, top: 540, bottom: 623, width: 100, height: 83 },
        { left: 800, right: 1000, top: 460, bottom: 530, width: 200, height: 70 }
    ] });
    s.handle.setEnabled(true); const before = s.point();
    assert.equal(before.x, 810); assert.equal(before.y, 606);
    s.pointer(before.x + 35 - 60, before.y + 40 - 60); s.land();
    assert.ok(s.point().y > before.y + 20); assert.equal(s.point().x, before.x);
});

test('mobile and footer changes keep the hare and its hop above the visible footer', async t => {
    const s = await scene(t, { width: 320, height: 620, footer: 88 }); s.handle.setEnabled(true);
    assert.equal(s.button.style.width, '55px');
    const before = s.point(); assert.ok(before.x >= 10 && before.x + 55 <= 310); assert.ok(before.y + 64 <= 620 - 88 - 10);
    s.pointer(before.x - 10, before.y + 32);
    while (s.frames.size) { s.frame(); const point = s.point(); assert.ok(point.x >= 10 && point.x + 55 <= 310); assert.ok(point.y + 64 <= 522); }
    s.setFooter(160); s.observers[0].callback([{ target: s.doc.documentElement }]); s.land();
    assert.ok(s.point().y + 64 <= 620 - 160 - 10);
    s.setSize(300, 240); assert.equal(s.button.hidden, true);
});

test('a newly occupied side pauses the hare instead of teleporting across the reading center', async t => {
    const s = await scene(t); s.handle.setEnabled(true);
    s.obstacles.push({ left: 0, right: 220, top: 0, bottom: 800, width: 220, height: 800 });
    s.win.emit('resize'); s.land(); assert.equal(s.button.hidden, true);
    s.win.emit('resize'); s.land(); assert.equal(s.button.hidden, true, 'the free opposite edge does not become a new route');
    s.obstacles.length = 0; s.win.emit('resize'); s.land();
    assert.equal(s.button.hidden, false); assert.ok(s.point().x < 220);
});

test('focus stops an escape, pointer movement preserves the keyboard target, native Enter/click can hop in place', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x - 12, before.y + 40); s.frame(); s.frame();
    s.button.focus(); const focused = s.point(); assert.equal(s.frames.size, 0);
    s.pointer(focused.x - 10, focused.y + 40); assert.equal(s.frames.size, 0);
    // Native button activation emits click with detail=0 for Enter/Space; no custom key trap is needed.
    s.button.emit('click', { detail: 0 }); assert.equal(s.frames.size, 1);
    s.frame(); s.frame(); assert.ok(parseFloat(s.button.style['--hare-lift']) < 0);
    assert.deepEqual(s.point(), focused); s.land(); assert.deepEqual(s.point(), focused);
    s.button.emit('click', { detail: 1, pointerType: 'touch', clientX: focused.x + 20, clientY: focused.y + 30 });
    assert.equal(s.frames.size, 1); s.land(); assert.deepEqual(s.point(), focused);
});

test('touch hover and secondary pointers do not start a chase', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x, before.y, { pointerType: 'touch' });
    s.pointer(before.x, before.y, { isPrimary: false }); assert.equal(s.frames.size, 0);
    assert.deepEqual(s.point(), before);
});

for (const reducedMotion of [false, true]) test(`system motion preference (${reducedMotion ? 'reduce' : 'no-preference'}) does not disable the Easter interaction`, async t => {
    const s = await scene(t, { reducedMotion }); s.handle.setEnabled(true);
    const before = s.point();
    s.pointer(before.x + 82, before.y + 40); assert.equal(s.frames.size, 1); s.land();
    assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) >= 22);
    s.button.focus(); s.button.emit('click', { detail: 0 }); s.frame(); s.frame();
    assert.ok(parseFloat(s.button.style['--hare-lift']) < 0, 'native keyboard activation still makes a visible hop');
    s.land();
});

test('idle hops use a safe edge route, then sleep without background animation frames', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    assert.equal(s.timers.size, 1); s.advance(2500); assert.equal(s.frames.size, 0);
    s.advance(100); assert.equal(s.frames.size, 1); assert.equal(s.timers.size, 0);
    s.frame(); s.frame();
    assert.ok(parseFloat(s.button.style['--hare-lift']) < 0);
    s.land();
    assert.ok(Math.hypot(s.point().x - before.x, s.point().y - before.y) >= 22);
    assert.ok(s.point().x < 200, 'the idle route stays at its original page edge');
    assert.equal(s.timers.size, 1); assert.equal(s.frames.size, 0);
});

test('mobile idle hops respect text, controls and footer clearance for the entire arc', async t => {
    const blocker = { left: 110, right: 320, top: 0, bottom: 620, width: 210, height: 620 };
    const s = await scene(t, { width: 320, height: 620, footer: 88, obstacles: [blocker] });
    s.handle.setEnabled(true); s.advance(2600);
    assert.equal(s.frames.size, 1);
    while (s.frames.size) {
        s.frame(); const point = s.point(), lift = -parseFloat(s.button.style['--hare-lift']);
        assert.ok(point.x + 55 < blocker.left - 7);
        assert.ok(point.y + 64 <= 522);
        assert.ok(point.y - lift >= 88);
    }
    assert.equal(s.timers.size, 1);
});

test('mobile placement prefers hop headroom over a nearby resting-only gap below text', async t => {
    const text = { left: 0, right: 130, top: 520, bottom: 532, width: 130, height: 12 };
    const s = await scene(t, { width: 320, height: 700, obstacles: [text] });
    s.handle.setEnabled(true);
    assert.ok(s.point().y >= text.bottom + 12 + 7, 'the chosen resting spot also leaves room for raised ears');
    s.advance(2600); assert.equal(s.frames.size, 1, 'the first idle hop can actually start');
    while (s.frames.size) {
        s.frame(); const point = s.point(), lift = -parseFloat(s.button.style['--hare-lift']);
        assert.ok(point.y - lift > text.bottom + 7);
    }
});

test('a mobile egg blocking the outer edge leaves the measured inner gap free for idle hops', async t => {
    const egg = { left: 263, right: 305, top: 525, bottom: 590, width: 42, height: 65 };
    const s = await scene(t, { width: 320, height: 700, obstacles: [
        { left: 0, right: 160, top: 0, bottom: 700, width: 160, height: 700 },
        { left: 170, right: 320, top: 0, bottom: 499.875, width: 150, height: 499.875 },
        { left: 150, right: 290, top: 592, bottom: 636, width: 140, height: 44 },
        { left: 160, right: 304, top: 638, bottom: 686, width: 144, height: 48 }, egg
    ] });
    s.handle.setEnabled(true);
    const before = s.point();
    assert.ok(before.x > 170 && before.x < 185, 'the inner edge column fits the real blank gap beside the egg');
    assert.ok(before.y > 518 && before.y < 522);
    assert.equal(s.button.hidden, false);
    s.advance(2600); assert.equal(s.frames.size, 1, 'the hare can hop in the gap even without room to travel');
    let jumped = false;
    while (s.frames.size) {
        s.frame(); const point = s.point(), lift = -parseFloat(s.button.style['--hare-lift']);
        jumped ||= lift > 2;
        assert.ok(point.x + 55 < egg.left - 7, 'the complete raised figure stays clear of the collectible egg');
        assert.ok(point.y - lift > 499.875 + 7, 'raised ears stay clear of the preceding text');
    }
    assert.equal(jumped, true); assert.deepEqual(s.point(), before);
});

test('layout moves a resting-only mobile spot to a same-side spot with hop headroom', async t => {
    const s = await scene(t, { width: 320, height: 700 }); s.handle.setEnabled(true);
    const before = s.point();
    s.obstacles.push({ left: 0, right: 130, top: before.y - 22, bottom: before.y - 10, width: 130, height: 12 });
    s.win.emit('resize'); s.land();
    assert.ok(s.point().y > before.y + 20);
    assert.ok(s.point().x < 100, 'the hare keeps its original edge instead of crossing the page');
    s.advance(2600); assert.equal(s.frames.size, 1); s.land();
});

test('headroom preference preserves a focused mobile target until focus leaves it', async t => {
    const s = await scene(t, { width: 320, height: 700 }); s.handle.setEnabled(true); const before = s.point();
    s.button.focus();
    s.obstacles.push({ left: 0, right: 130, top: before.y - 22, bottom: before.y - 10, width: 130, height: 12 });
    s.win.emit('resize'); s.land();
    assert.deepEqual(s.point(), before, 'a harmless resting spot is not moved underneath keyboard focus');
    assert.equal(s.timers.size, 0);
    s.button.blur(); s.advance(2600);
    assert.ok(s.point().y > before.y + 20, 'the next idle layout can choose a spot with full hop headroom');
    assert.equal(s.frames.size, 1); s.land();
});

test('a resting-only gap remains visible when its edge has no safe hop alternative', async t => {
    const s = await scene(t, { width: 320, height: 700 }); s.handle.setEnabled(true); const before = s.point();
    const edge = before.x + 55 + 15;
    s.obstacles.push({ left: 0, right: edge, top: 0, bottom: before.y - 10, width: edge, height: before.y - 10 },
        { left: 0, right: edge, top: before.y + 73, bottom: 700, width: edge, height: 700 - before.y - 73 },
        { left: edge, right: 320, top: 0, bottom: 700, width: 320 - edge, height: 700 });
    s.win.emit('resize'); s.land();
    assert.equal(s.button.hidden, false); assert.deepEqual(s.point(), before);
    s.advance(2600); assert.equal(s.frames.size, 0, 'a visible fallback never hops through nearby text');
    assert.equal(s.timers.size, 1, 'only a bounded future retry remains');
});

test('focus and hidden pages stop idle timers, and blur or visibility restoration restarts them', async t => {
    const s = await scene(t); s.handle.setEnabled(true);
    s.button.focus(); assert.equal(s.timers.size, 0);
    s.advance(10000); assert.equal(s.frames.size, 0);
    s.button.blur(); assert.equal(s.timers.size, 1);
    s.doc.hidden = true; s.doc.emit('visibilitychange');
    assert.equal(s.timers.size, 0); assert.equal(s.frames.size, 0);
    s.advance(10000); assert.equal(s.frames.size, 0);
    s.doc.hidden = false; s.doc.emit('visibilitychange'); s.land();
    assert.equal(s.timers.size, 1);
});

test('disable and dispose cancel every callback, observer and event listener, without reviving the hare', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x - 10, before.y + 40); s.win.emit('resize'); assert.ok(s.frames.size > 0);
    s.handle.setEnabled(false); assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0); assert.equal(s.host.children.length, 0);
    assert.equal(s.observers[0].connected, false); s.pointer(before.x, before.y); assert.equal(s.frames.size, 0);
    s.handle.setEnabled(true); assert.equal(s.host.children.length, 1);
    const { dispose } = s.handle; dispose(); dispose();
    assert.equal(s.frames.size, 0); assert.equal(s.timers.size, 0); assert.equal(s.host.children.length, 0); assert.equal(s.host.style.pointerEvents, undefined);
    assert.equal(s.doc.listenerCount + s.win.listenerCount + s.motion.listenerCount + s.button.listenerCount, 0);
    s.handle.setEnabled(true); s.win.emit('resize'); s.observers[0].callback([{ target: s.doc.body }]);
    assert.equal(s.host.children.length, 0); assert.equal(s.frames.size, 0);
});
