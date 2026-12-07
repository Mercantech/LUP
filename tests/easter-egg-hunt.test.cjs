const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/easter-egg-hunt.js'), 'utf8');
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function surface() {
    const calls = [], events = [], timers = new Map();
    const target = () => ({ addEventListener(name, fn) { events.push([this, name, fn]); }, removeEventListener(name, fn) { const i = events.findIndex(e => e[0] === this && e[1] === name && e[2] === fn); if (i >= 0) events.splice(i, 1); } });
    const win = Object.assign(target(), { location: { pathname: '/games' }, navigator: { onLine: true }, innerWidth: 320, innerHeight: 700,
        setInterval(fn) { timers.set(1, fn); return 1; }, clearInterval(id) { timers.delete(id); } });
    const board = { open: false, showModal() { this.open = true; }, close() { this.open = false; } };
    const open = target(), close = target();
    const egg = { dataset: { encounter: 'a-test-egg' }, style: {} };
    const doc = Object.assign(target(), { defaultView: win, hidden: false, fullscreenElement: null,
        documentElement: { dataset: { theme: 'easter' } }, modals: [], editor: false,
        querySelectorAll() { return this.modals; }, querySelector() { return this.editor ? {} : null; }, elementFromPoint() { return null; } });
    const root = { ownerDocument: doc, hidden: true, contains(node) { return node === board || node === egg; },
        querySelector(selector) { return ({ '[data-easter-board]': board, '[data-easter-open]': open, '[data-easter-close]': close, '[data-easter-egg]': egg })[selector]; } };
    let observer;
    const environment = { queueMicrotask,
        MutationObserver: class { constructor(fn) { this.fn = fn; observer = this; } observe() {} disconnect() { this.disconnected = true; } } };
    const bridge = { async invokeMethodAsync(...args) { calls.push(args); } };
    return { root, doc, win, board, calls, events, timers, environment, bridge, egg, get observer() { return observer; } };
}
const tick = () => new Promise(resolve => setImmediate(resolve));

test('ordinary pages allow automatic eggs while editors, login and previews are excluded', async () => {
    const { isOrdinaryPath } = await modulePromise;
    for (const page of ['/', '/games', '/student', '/notion/abc', '/courses/a']) assert.equal(isOrdinaryPath(page), true);
    for (const page of ['/editor', '/login', '/auth/callback', '/preview/a', '/notebooks/abc/edit']) assert.equal(isOrdinaryPath(page), false);
});

test('mount activates without a start click, leaves own ranking modal active and hides for foreign modals', async () => {
    const { mount } = await modulePromise;
    const s = surface();
    const controller = mount(s.root, s.bridge, false, s.environment);
    await tick();
    assert.equal(s.root.hidden, false);
    assert.deepEqual(s.calls[0], ['SetHuntEnvironment', true]);
    assert.ok(parseInt(s.egg.style.left) >= 0 && parseInt(s.egg.style.left) + 48 <= 320);
    controller.openBoard();
    s.doc.modals = [s.board];
    s.observer.fn(); await tick();
    assert.equal(s.root.hidden, false);
    assert.equal(s.board.open, true);
    s.doc.modals.push({});
    s.observer.fn(); await tick();
    assert.equal(s.root.hidden, true);
    assert.equal(s.board.open, false);
    assert.deepEqual(s.calls.at(-1), ['SetHuntEnvironment', false]);
    controller.dispose();
});

test('theme, preview, offline and visibility guards prevent background requests; dispose removes all work', async () => {
    const { mount } = await modulePromise;
    const s = surface();
    const controller = mount(s.root, s.bridge, false, s.environment);
    await tick();
    const count = s.calls.length;
    s.win.navigator.onLine = false;
    await s.timers.get(1)();
    s.win.navigator.onLine = true; s.doc.hidden = true;
    await s.timers.get(1)();
    assert.equal(s.calls.length, count);
    s.doc.hidden = false;
    await s.timers.get(1)();
    assert.deepEqual(s.calls.at(-1), ['RefreshEncounter']);
    controller.setPreview(true); await tick();
    assert.equal(s.root.hidden, true);
    controller.setPreview(false); await tick();
    s.doc.documentElement.dataset.theme = 'christmas';
    s.observer.fn(); await tick();
    assert.equal(s.root.hidden, true);
    controller.dispose(); controller.dispose();
    assert.equal(s.timers.size, 0);
    assert.equal(s.events.length, 0);
    assert.equal(s.observer.disconnected, true);
});

test('navigation into an editor suppresses the egg before the next refresh', async () => {
    const { mount } = await modulePromise;
    const s = surface();
    const controller = mount(s.root, s.bridge, false, s.environment);
    await tick();
    s.win.location.pathname = '/editor/course';
    controller.navigationChanged(); await tick();
    assert.equal(s.root.hidden, true);
    const count = s.calls.filter(call => call[0] === 'RefreshEncounter').length;
    await s.timers.get(1)();
    assert.equal(s.calls.filter(call => call[0] === 'RefreshEncounter').length, count);
    controller.dispose();
});
