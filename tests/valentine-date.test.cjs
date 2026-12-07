const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/valentine-date.js'), 'utf8');
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');

class Element extends EventTarget {
    constructor(attributes = {}) { super(); this.attributes = attributes; this.isConnected = true; this.focuses = 0; this.scrolls = 0; this.queries = new Map(); }
    querySelector(selector) { return this.queries.get(selector) || null; }
    closest(selector) { return this.attributes[selector] ? this : null; }
    focus() { this.focuses++; globalThis.document.activeElement = this; }
    scrollIntoView() { this.scrolls++; }
}
function dispatch(node, type, target = node) {
    const event = new Event(type, { cancelable: true }); Object.defineProperty(event, 'target', { value: target }); node.dispatchEvent(event); return event;
}
async function scene(t) {
    const root = new Element(); const dialog = new Element(); dialog.open = false; dialog.shows = 0; dialog.closes = 0;
    dialog.showModal = () => { dialog.shows++; dialog.open = true; };
    dialog.close = () => { if (!dialog.open) return; dialog.open = false; dialog.closes++; dialog.dispatchEvent(new Event('close')); };
    dialog.escape = () => { const event = dialog.dispatchEvent(new Event('cancel', { cancelable: true })); if (event) dialog.close(); return event; };
    const launcher = new Element(); const picker = new Element(); const close = new Element({ '[data-valentine-close]': true });
    root.queries.set('[data-valentine-dialog]', dialog); root.queries.set('.valentine-launcher', launcher); root.queries.set('[data-valentine-pick]', picker);
    const document = { documentElement: { dataset: { theme: 'valentine' } }, activeElement: launcher, hidden: false };
    const window = new EventTarget(); const observers = [];
    class Observer { constructor(callback) { this.callback = callback; this.disconnected = false; observers.push(this); } observe(target, options) { this.options = options; } disconnect() { this.disconnected = true; } }
    const globals = { document, window, MutationObserver: Observer, DotNet: { createJSObjectReference() { throw new Error('mount must return a plain handle, not a prewrapped reference'); } } };
    const previous = new Map(Object.keys(globals).map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
    for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
    const { mount } = await import(moduleUrl); const handle = mount(root);
    t.after(() => { handle.dispose(); for (const [key, descriptor] of previous) { if (descriptor) Object.defineProperty(globalThis, key, descriptor); else delete globalThis[key]; } });
    return { root, dialog, launcher, picker, close, document, window, observers, handle, mount };
}

test('opening uses the native modal and focuses the current story target without duplicate mounts or modal opens', async t => {
    const app = await scene(t);
    assert.equal(app.dialog.open, false); assert.equal(app.dialog.shows, 0);
    assert.equal(app.mount(app.root), app.handle);
    assert.equal(app.handle.open(), true); assert.equal(app.dialog.open, true); assert.equal(app.dialog.shows, 1);
    assert.equal(app.document.activeElement, app.picker); assert.equal(app.picker.scrolls, 1);
    app.handle.open(); assert.equal(app.dialog.shows, 1);
});

test('native Escape remains available and closing from the button restores the opener', async t => {
    const app = await scene(t); app.handle.open();
    assert.equal(app.dialog.escape(), true, 'the controller does not cancel the native Escape behavior');
    assert.equal(app.dialog.open, false); assert.equal(app.document.activeElement, app.launcher);
    app.handle.open(); dispatch(app.root, 'click', app.close);
    assert.equal(app.dialog.open, false); assert.equal(app.dialog.closes, 2);
    assert.equal(app.document.activeElement, app.launcher);
});

test('scene changes focus only allowlisted targets inside an open visible Valentine dialog', async t => {
    const app = await scene(t); const reaction = new Element(); app.root.queries.set('[data-valentine-reaction]', reaction);
    app.handle.focus('[data-valentine-reaction]'); assert.equal(reaction.focuses, 0);
    app.handle.open(); assert.equal(app.document.activeElement, reaction);
    app.handle.focus('input[type=password]'); assert.equal(app.document.activeElement, reaction);
    app.document.hidden = true; app.handle.focus('[data-valentine-pick]'); assert.equal(app.document.activeElement, reaction);
    app.document.hidden = false; app.root.isConnected = false; app.handle.focus('[data-valentine-pick]'); assert.equal(app.document.activeElement, reaction);
});

test('theme changes close the game and prevent opening or stealing focus in another theme', async t => {
    const app = await scene(t); app.handle.open(); const focused = app.document.activeElement;
    app.document.documentElement.dataset.theme = 'easter'; app.observers[0].callback();
    assert.equal(app.dialog.open, false); assert.equal(app.document.activeElement, focused);
    assert.equal(app.handle.open(), false); assert.equal(app.dialog.shows, 1);
    assert.deepEqual(app.observers[0].options.attributeFilter, ['data-theme']);
});

test('leaving the page closes the modal and disposal removes observers and input handlers', async t => {
    const app = await scene(t); app.handle.open(); app.window.dispatchEvent(new Event('popstate'));
    assert.equal(app.dialog.open, false); app.handle.open(); app.window.dispatchEvent(new Event('pagehide'));
    assert.equal(app.dialog.open, false); app.handle.open(); app.handle.dispose(); app.handle.dispose();
    assert.equal(app.dialog.open, false); assert.ok(app.observers.every(observer => observer.disconnected));
    assert.equal(app.handle.open(), false);
    const closes = app.dialog.closes; app.dialog.open = true; dispatch(app.root, 'click', app.close); app.window.dispatchEvent(new Event('popstate'));
    assert.equal(app.dialog.closes, closes, 'disposed listeners cannot operate another modal lifecycle');
    app.dialog.open = false;
});

test('a removed opener falls back to the launcher when the dialog is closed', async t => {
    const app = await scene(t); const opener = new Element(); app.document.activeElement = opener; app.handle.open(); opener.isConnected = false;
    app.dialog.close(); assert.equal(app.document.activeElement, app.launcher);
});


test('a missing component root returns a plain harmless fallback without prewrapping it for Blazor', async t => {
    const app = await scene(t); app.document.querySelector = () => null;
    const fallback = app.mount(null);
    assert.equal(fallback.open(), false);
    assert.doesNotThrow(() => fallback.focus('[data-valentine-scene]'));
    assert.doesNotThrow(() => fallback.dispose());
});


test('a lazy import that temporarily disables the launcher cannot make BODY the return-focus target', async t => {
    const app = await scene(t); const body = new Element(); body.tagName = 'BODY';
    app.launcher.disabled = true; app.document.activeElement = body;
    assert.equal(app.handle.open(), true);
    app.launcher.disabled = false; app.dialog.escape();
    assert.equal(app.document.activeElement, app.launcher); assert.equal(body.focuses, 0);
});
