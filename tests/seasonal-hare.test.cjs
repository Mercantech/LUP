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
}

async function scene(t, { width = 1000, height = 800, footer = 0, reducedMotion = false, obstacles = [], textRects = null } = {}) {
    const doc = new Target(), win = new Target(), frames = new Map(), observers = [], created = [];
    const motion = Object.assign(new Target(), { matches: reducedMotion });
    let nextFrame = 0, time = 0;
    Object.assign(win, { innerWidth: width, innerHeight: height,
        getComputedStyle() { return { getPropertyValue() { return `${footer}px`; } }; },
        requestAnimationFrame(callback) { frames.set(++nextFrame, callback); return nextFrame; },
        cancelAnimationFrame(id) { frames.delete(id); }, matchMedia() { return motion; } });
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
    const pointer = (x, y, extra = {}) => doc.emit('pointermove', { clientX: x, clientY: y, isPrimary: true, pointerType: 'mouse', ...extra });
    t.after(() => handle.dispose());
    return { doc, win, host, button, handle, frames, observers, motion, obstacles, point, frame, land, pointer,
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

test('touch hover, secondary pointers and reduced motion do not start a chase', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x, before.y, { pointerType: 'touch' });
    s.pointer(before.x, before.y, { isPrimary: false }); assert.equal(s.frames.size, 0);
    s.motion.matches = true; s.motion.emit('change'); s.land();
    s.pointer(before.x, before.y); s.button.emit('click', { detail: 0 });
    assert.equal(s.frames.size, 0); assert.deepEqual(s.point(), before);
});

test('disable and dispose cancel every callback, observer and event listener, without reviving the hare', async t => {
    const s = await scene(t); s.handle.setEnabled(true); const before = s.point();
    s.pointer(before.x - 10, before.y + 40); s.win.emit('resize'); assert.ok(s.frames.size > 0);
    s.handle.setEnabled(false); assert.equal(s.frames.size, 0); assert.equal(s.host.children.length, 0);
    assert.equal(s.observers[0].connected, false); s.pointer(before.x, before.y); assert.equal(s.frames.size, 0);
    s.handle.setEnabled(true); assert.equal(s.host.children.length, 1);
    const { dispose } = s.handle; dispose(); dispose();
    assert.equal(s.frames.size, 0); assert.equal(s.host.children.length, 0); assert.equal(s.host.style.pointerEvents, undefined);
    assert.equal(s.doc.listenerCount + s.win.listenerCount + s.motion.listenerCount + s.button.listenerCount, 0);
    s.handle.setEnabled(true); s.win.emit('resize'); s.observers[0].callback([{ target: s.doc.body }]);
    assert.equal(s.host.children.length, 0); assert.equal(s.frames.size, 0);
});
