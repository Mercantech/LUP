const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/seasonal-particles.js'), 'utf8');
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');

class Element extends EventTarget {
    constructor(tag = 'div', ownerDocument = null) {
        super(); this.tagName = tag.toUpperCase(); this.ownerDocument = ownerDocument; this.children = [];
        this.parentElement = null; this.attributes = new Map(); this.className = ''; this.isConnected = true;
        this.hidden = false; this.focuses = 0; this.handlers = new Map();
        const values = new Map(); this.style = { setProperty: (key, value) => values.set(key, value), getPropertyValue: key => values.get(key) || '', removeProperty: key => values.delete(key) };
        this.classList = { contains: name => this.className.split(' ').includes(name), add: name => { if (!this.classList.contains(name)) this.className += ' ' + name; }, remove: name => { this.className = this.className.split(' ').filter(part => part !== name).join(' '); } };
    }
    addEventListener(type, fn, options) { super.addEventListener(type, fn, options); if (!this.handlers.has(type)) this.handlers.set(type, new Set()); this.handlers.get(type).add(fn); }
    removeEventListener(type, fn, options) { super.removeEventListener(type, fn, options); this.handlers.get(type)?.delete(fn); }
    get listenerCount() { return [...this.handlers.values()].reduce((sum, list) => sum + list.size, 0); }
    appendChild(child) { this.children.push(child); child.parentElement = this; child.isConnected = this.isConnected; return child; }
    remove() { if (this.parentElement) this.parentElement.children = this.parentElement.children.filter(child => child !== this); this.parentElement = null; this.isConnected = false; if (this.ownerDocument?.activeElement === this) this.ownerDocument.activeElement = this.ownerDocument.body; }
    setAttribute(name, value) { this.attributes.set(name, String(value)); }
    getAttribute(name) { return this.attributes.get(name) ?? null; }
    removeAttribute(name) { this.attributes.delete(name); }
    contains(other) { return this === other || this.children.some(child => child.contains(other)); }
    closest(selector) {
        if (selector === '.lup-seasonal-particle') return this.classList.contains('lup-seasonal-particle') ? this : this.parentElement?.closest(selector) || null;
        const control = /^(A|BUTTON|INPUT|TEXTAREA|SELECT|SUMMARY|LABEL|CANVAS|IFRAME|VIDEO|AUDIO)$/.test(this.tagName)
            || this.attributes.has('contenteditable') && this.getAttribute('contenteditable') !== 'false'
            || ['button', 'link', 'textbox', 'slider', 'combobox'].includes(this.getAttribute('role'))
            || this.attributes.has('tabindex') && this.getAttribute('tabindex') !== '-1';
        return control ? this : this.parentElement?.closest(selector) || null;
    }
    focus(options) { this.focuses++; this.focusOptions = options; this.ownerDocument.activeElement = this; }
}

async function scene(t, theme = 'valentine', options = {}) {
    const pending = new Map(); let nextFrame = 0, hits = 0;
    const view = new Element(); view.innerWidth = options.width ?? 1280; view.innerHeight = options.height ?? 800;
    if (options.MutationObserver) view.MutationObserver = options.MutationObserver;
    view.requestAnimationFrame = fn => { pending.set(++nextFrame, fn); return nextFrame; };
    view.cancelAnimationFrame = id => pending.delete(id);
    const doc = { defaultView: view, documentElement: { clientWidth: view.innerWidth }, createElement: tag => new Element(tag, doc), activeElement: null };
    doc.body = new Element('body', doc); doc.activeElement = doc.body;
    const header = new Element('header', doc), footer = new Element('footer', doc);
    header.getBoundingClientRect = () => ({ top: 0, bottom: options.headerBottom ?? 72 });
    footer.getBoundingClientRect = () => ({ top: options.footerTop ?? view.innerHeight - 48, bottom: view.innerHeight });
    doc.querySelector = selector => selector === '.lup-header' ? header : selector === '.lup .footer' ? footer : null;
    const host = new Element('div', doc); doc.body.appendChild(host);
    let stack = () => [host, doc.body];
    doc.elementsFromPoint = (x, y) => { hits++; return stack(x, y); };
    const { mountSeasonalParticles } = await import(moduleUrl);
    const handle = mountSeasonalParticles(host, theme, { random: options.random || (() => .5) });
    t.after(() => handle.dispose());
    return { doc, view, header, footer, host, handle, pending, mountSeasonalParticles,
        particles: () => host.children.filter(child => child.classList.contains('lup-seasonal-particle')),
        bursts: () => host.children.filter(child => child.classList.contains('lup-seasonal-burst')),
        get hits() { return hits; }, setStack(fn) { stack = fn; },
        frame(time) { const callbacks = [...pending.values()]; pending.clear(); callbacks.forEach(fn => fn(time)); },
        resize(width, height) { view.innerWidth = width; view.innerHeight = height; doc.documentElement.clientWidth = width; view.dispatchEvent(new Event('resize')); },
        click(button, detail = 1, target = button) { const event = new Event('click', { cancelable: true }); Object.defineProperties(event, { target: { value: target }, detail: { value: detail } }); host.dispatchEvent(event); return event; }
    };
}
function position(button) { const values = /translate3d\(([\d.-]+)px,([\d.-]+)px,0\)/.exec(button.style.transform); return { x: Number(values[1]), y: Number(values[2]), size: Number.parseFloat(button.style.getPropertyValue('--particle-size')) }; }
function assertBounds(app) {
    const top = Number.parseFloat(app.host.style.getPropertyValue('--seasonal-top'));
    const bottom = app.view.innerHeight - Number.parseFloat(app.host.style.getPropertyValue('--seasonal-bottom'));
    for (const button of app.particles()) {
        const { x, y, size } = position(button);
        assert.ok(x >= 8 && x + size <= app.view.innerWidth - 8 + .01, 'particle stays inside horizontal viewport');
        assert.ok(y >= top - .01 && y + size <= bottom + .01, 'particle stays clear of header and footer');
    }
}

test('mount returns a plain idle handle, reuses a mount and starts exactly eight native buttons only when enabled', async t => {
    const app = await scene(t);
    assert.deepEqual(Object.keys(app.handle).sort(), ['dispose', 'setEnabled']);
    assert.equal(app.mountSeasonalParticles(app.host, 'valentine'), app.handle);
    assert.equal(app.pending.size, 0); assert.equal(app.host.children.length, 0);
    app.handle.setEnabled(true); app.handle.setEnabled(true);
    assert.equal(app.particles().length, 8); assert.equal(app.pending.size, 1);
    for (const button of app.particles()) { assert.equal(button.tagName, 'BUTTON'); assert.equal(button.type, 'button'); assert.equal(button.getAttribute('aria-label'), 'Pop hjertet'); }
    assertBounds(app);
});

test('hearts fall, balloons rise and repeated wrapping keeps both populations and viewport bounds stable', async t => {
    for (const theme of ['birthday', 'valentine']) {
        const app = await scene(t, theme); app.handle.setEnabled(true); app.frame(0);
        const button = app.particles()[2], first = position(button).y;
        app.frame(80); const second = position(button).y;
        assert.ok(theme === 'birthday' ? second < first : second > first);
        for (let time = 160; time < 80000; time += 80) app.frame(time);
        assert.equal(app.particles().length, 8); assert.equal(app.pending.size, 1); assertBounds(app);
        app.handle.dispose();
    }
});

test('resizing reduces to four mobile buttons, preserves focus and handles a viewport with no safe room', async t => {
    const app = await scene(t, 'birthday'); app.handle.setEnabled(true); app.frame(0);
    const focused = app.particles()[7]; focused.focus();
    app.resize(360, 640); app.frame(160);
    assert.equal(app.particles().length, 4); assert.ok(app.particles().includes(focused)); assertBounds(app);
    app.resize(40, 100); app.frame(320);
    assert.equal(app.particles().length, 0); assert.equal(app.pending.size, 0);
    app.resize(1280, 800); assert.equal(app.pending.size, 1); app.frame(480);
    assert.equal(app.particles().length, 8); assertBounds(app);
});

test('pointer and native keyboard clicks pop into bounded local bursts, then the shared RAF removes every burst', async t => {
    for (const theme of ['birthday', 'valentine']) {
        const app = await scene(t, theme); app.handle.setEnabled(true); app.frame(0);
        const first = app.particles()[2]; const svg = new Element('svg', app.doc); first.appendChild(svg);
        app.click(first, 1, svg);
        assert.equal(first.isConnected, false); assert.equal(app.particles().length, 8); assert.equal(app.bursts().length, 1);
        assert.equal(app.bursts()[0].children.length, theme === 'birthday' ? 10 : 8);
        for (let i = 0; i < 30; i++) { const button = app.particles().find(item => !item.hidden); if (button) app.click(button); }
        assert.ok(app.bursts().length <= 6); assert.equal(app.particles().length, 8);
        for (let time = 80; time <= 800; time += 80) app.frame(time);
        assert.equal(app.bursts().length, 0); app.handle.dispose();
    }
});

test('keyboard focus freezes motion and popping moves focus to an existing visible button without handling Tab', async t => {
    const app = await scene(t); app.handle.setEnabled(true); app.frame(0);
    const focused = app.particles()[3], before = focused.style.transform; focused.focus();
    for (let time = 80; time < 800; time += 80) app.frame(time);
    assert.equal(focused.style.transform, before);
    const existing = app.particles().filter(button => button !== focused && !button.hidden);
    const tab = new Event('keydown', { cancelable: true }); Object.defineProperty(tab, 'key', { value: 'Tab' }); focused.dispatchEvent(tab);
    assert.equal(tab.defaultPrevented, false);
    app.click(focused, 0);
    assert.equal(focused.isConnected, false); assert.ok(existing.includes(app.doc.activeElement));
    assert.deepEqual(app.doc.activeElement.focusOptions, { preventScroll: true });
});

test('all underlying native controls and editable areas hide particles, while own SVGs do not occlude them', async t => {
    const app = await scene(t); app.handle.setEnabled(true); app.frame(0);
    const own = app.particles()[2], svg = new Element('svg', app.doc); own.appendChild(svg);
    app.setStack(() => [svg, own, app.host, app.doc.body]); app.frame(160);
    assert.ok(app.particles().some(button => !button.hidden));
    let time = 320;
    for (const tag of ['a', 'button', 'input', 'textarea', 'select', 'summary', 'canvas', 'iframe', 'div']) {
        const control = new Element(tag, app.doc); if (tag === 'div') control.setAttribute('contenteditable', 'true');
        const child = new Element('span', app.doc); control.appendChild(child);
        app.setStack(() => [child, control, app.doc.body]); app.frame(time); time += 160;
        assert.ok(app.particles().every(button => button.hidden && button.tabIndex === -1), tag + ' must remain unobstructed');
    }
    app.setStack(() => [app.doc.body]); app.frame(time);
    assert.ok(app.particles().some(button => !button.hidden && button.tabIndex === 0));
});

test('occlusion scans are throttled, scroll hides immediately and a fresh click rechecks underlying controls', async t => {
    const app = await scene(t); app.handle.setEnabled(true); app.frame(0);
    const hits = app.hits;
    for (let time = 16; time < 160; time += 16) app.frame(time);
    assert.equal(app.hits, hits, 'normal frames do not repeat hit testing');
    app.view.dispatchEvent(new Event('scroll')); assert.ok(app.particles().every(button => button.hidden));
    app.frame(160); assert.ok(app.hits > hits); assert.ok(app.particles().some(button => !button.hidden));
    const button = app.particles().find(item => !item.hidden), control = new Element('button', app.doc);
    app.setStack(() => [control, app.doc.body]); app.click(button);
    assert.equal(button.isConnected, true); assert.equal(button.hidden, true); assert.equal(app.bursts().length, 0);
});

test('pause clears particles and bursts with no pending work; resume is bounded and disposal removes every listener', async t => {
    const app = await scene(t); const original = new Element('span', app.doc); app.host.appendChild(original);
    app.handle.setEnabled(true); app.frame(0); app.click(app.particles()[2]);
    const queued = [...app.pending.values()]; app.handle.setEnabled(false);
    assert.deepEqual(app.host.children, [original]); assert.equal(app.pending.size, 0);
    queued.forEach(callback => callback(80)); assert.equal(app.pending.size, 0);
    app.resize(360, 640); assert.equal(app.pending.size, 0);
    app.handle.setEnabled(true); assert.equal(app.particles().length, 4); assert.equal(app.pending.size, 1);
    app.handle.dispose(); app.handle.dispose();
    assert.equal(app.host.listenerCount, 0); assert.equal(app.view.listenerCount, 0); assert.equal(app.pending.size, 0);
    assert.deepEqual(app.host.children, [original]); assert.equal(app.host.getAttribute('data-seasonal-theme'), null);
    app.handle.setEnabled(true); app.view.dispatchEvent(new Event('resize')); assert.equal(app.pending.size, 0);
    assert.doesNotMatch(source, /setTimeout|setInterval|DotNet|fetch\(|localStorage|sessionStorage/);
});

test('a removed host stops its loop and unsupported themes return harmless plain handles', async t => {
    const app = await scene(t); app.handle.setEnabled(true); app.host.isConnected = false; app.frame(0);
    assert.equal(app.pending.size, 0); assert.equal(app.particles().length, 0);
    const fallback = app.mountSeasonalParticles(null, 'birthday'); assert.doesNotThrow(() => { fallback.setEnabled(true); fallback.dispose(); });
    const unsupported = app.mountSeasonalParticles(app.host, 'easter'); unsupported.setEnabled(true); assert.equal(app.pending.size, 0);
});

test('changing theme on the same host disposes the former handle and leaves the new controller idle', async t => {
    const app = await scene(t); app.handle.setEnabled(true); app.frame(0);
    const next = app.mountSeasonalParticles(app.host, 'birthday', { random: () => .5 }); t.after(() => next.dispose());
    assert.notEqual(next, app.handle); assert.equal(app.pending.size, 0); assert.equal(app.particles().length, 0);
    assert.equal(app.host.listenerCount, 1); assert.equal(app.view.listenerCount, 2);
    app.handle.setEnabled(true); assert.equal(app.pending.size, 0);
    next.setEnabled(true); assert.equal(app.particles().length, 8); assert.equal(app.pending.size, 1);
    assert.ok(app.particles().every(button => button.getAttribute('aria-label') === 'Pop ballonen'));
});

test('missing hit testing keeps the decorative buttons out of the way', async t => {
    const app = await scene(t); delete app.doc.elementsFromPoint; app.handle.setEnabled(true); app.frame(0);
    assert.ok(app.particles().every(button => button.hidden && button.tabIndex === -1));
    app.handle.setEnabled(false); assert.equal(app.pending.size, 0);
});

test('mobile particles find nonoverlapping free space on a page of large controls and leave room for their upcoming path', async t => {
    for (const theme of ['birthday', 'valentine']) {
        const app = await scene(t, theme, { width: 320, height: 700 });
        const control = new Element('a', app.doc);
        app.setStack((x, y) => y >= 80 && y <= 210 ? [app.doc.body] : [control, app.doc.body]);
        app.handle.setEnabled(true); app.frame(0); app.frame(80); app.frame(160); app.frame(240);
        const visible = app.particles().filter(button => !button.hidden);
        assert.ok(visible.length >= 2, theme + ' needs at least two particles in the real free space');
        for (const button of visible) {
            const point = position(button), ahead = point.y + (theme === 'birthday' ? -1 : 1) * 16.5 * .9;
            assert.ok(ahead >= 80 && ahead + point.size <= 210, 'the next 900ms stay clear of controls');
            for (const other of visible) {
                if (other === button) continue;
                const at = position(other);
                assert.ok(point.x + point.size + 5 <= at.x || at.x + at.size + 5 <= point.x
                    || point.y + point.size + 5 <= at.y || at.y + at.size + 5 <= point.y, 'particles must not share a free-space slot');
            }
        }
        assertBounds(app); app.handle.dispose();
    }
});

test('long occlusion retries a bounded free-space search while a fully covered page stays hidden', async t => {
    const app = await scene(t, 'valentine', { width: 320, height: 700 }); app.handle.setEnabled(true); app.frame(0);
    const control = new Element('button', app.doc);
    app.setStack((x, y) => y >= 80 && y <= 210 ? [app.doc.body] : [control, app.doc.body]);
    for (let time = 80; time <= 1600; time += 80) app.frame(time);
    assert.ok(app.particles().filter(button => !button.hidden).length >= 2);
    app.setStack(() => [control, app.doc.body]); const before = app.hits;
    for (let time = 1680; time <= 6000; time += 80) app.frame(time);
    assert.ok(app.particles().every(button => button.hidden));
    assert.ok(app.hits - before < 1000, 'a page with no openings must not run an unbounded search');
    app.handle.setEnabled(false); assert.equal(app.pending.size, 0);
});

test('popping the only visible particle with the keyboard focuses a safe replacement at its former position', async t => {
    const app = await scene(t, 'birthday', { width: 320, height: 700 }); app.handle.setEnabled(true); app.frame(0);
    const focused = app.particles()[1]; focused.focus(); const spot = position(focused), control = new Element('button', app.doc);
    app.setStack((x, y) => x >= spot.x - 4.1 && x <= spot.x + spot.size + 4.1 && y >= spot.y - 4.1 && y <= spot.y + spot.size + 4.1 ? [app.doc.body] : [control, app.doc.body]);
    app.frame(160); assert.equal(app.particles().filter(button => !button.hidden).length, 1);
    app.click(focused, 0);
    const replacement = app.doc.activeElement;
    assert.notEqual(replacement, focused); assert.ok(app.particles().includes(replacement)); assert.equal(replacement.hidden, false);
    assert.deepEqual(position(replacement), spot); assert.equal(app.particles().length, 4);
    app.frame(320); assert.deepEqual(position(replacement), spot); assert.equal(replacement.hidden, false);
});

test('actual text Range lines mute particles without covering empty paragraph space, and clicks recheck moved text', async t => {
    const observers = [];
    class Observer { constructor(callback) { this.callback = callback; this.disconnected = false; observers.push(this); } observe() {} disconnect() { this.disconnected = true; } }
    const app = await scene(t, 'birthday', { width: 320, height: 700, MutationObserver: Observer }); app.handle.setEnabled(true); app.frame(0);
    const button = app.particles()[1]; button.focus(); const spot = position(button);
    const paragraph = new Element('p', app.doc); app.doc.body.appendChild(paragraph);
    paragraph.getBoundingClientRect = () => ({ left: 0, right: 320, top: spot.y, bottom: spot.y + 100 });
    let line = { left: spot.x - 3, right: spot.x + spot.size + 3, top: spot.y - 3, bottom: spot.y + spot.size + 3 };
    const text = { nodeValue: 'En kort tekstlinje', parentElement: paragraph }; let measurements = 0;
    app.doc.createTreeWalker = (root, kind) => { assert.equal(kind, 4); let read = false; return { nextNode() { if (read) return null; read = true; return text; } }; };
    app.doc.createRange = () => ({ selectNodeContents(node) { assert.equal(node, text); }, getClientRects() { measurements++; return [{ ...line, width: line.right - line.left, height: line.bottom - line.top }]; }, detach() {} });
    // The text appeared after the last frame. A stale hit must not pop through it.
    app.click(button, 0);
    assert.equal(button.isConnected, true); assert.equal(app.bursts().length, 0);
    assert.equal(button.hidden, false); assert.ok(Number(button.style.opacity) <= .14);
    assert.equal(button.style.pointerEvents, 'none'); assert.equal(button.tabIndex, -1);
    assert.equal(button.getAttribute('data-seasonal-text-muted'), '');
    app.frame(640); const scanned = measurements; app.frame(800); assert.equal(measurements, scanned, 'text geometry is cached between scans');
    // Its paragraph still spans the viewport, while the painted line now leaves the particle clear.
    line = { left: 0, right: 25, top: spot.y, bottom: spot.y + 20 }; app.doc.activeElement = app.doc.body;
    observers[0].callback([{ target: paragraph }]); app.frame(880);
    assert.equal(button.hidden, false); assert.ok(Number(button.style.opacity) > .14);
    assert.equal(button.style.pointerEvents, 'auto'); assert.equal(button.tabIndex, 0);
    assert.equal(button.getAttribute('data-seasonal-text-muted'), null);
    app.click(button); assert.equal(button.isConnected, false); assert.equal(app.bursts().length, 1);
    app.handle.dispose(); assert.ok(observers.every(observer => observer.disconnected));
});
