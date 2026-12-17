const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/theme-atmosphere.js'), 'utf8')
    .replace(/import \{ mountSeasonalParticles \} from '[^']+';/, 'const mountSeasonalParticles = () => { throw Error("Factory should be injected"); };')
    .replace(/import \{ mountSeasonalHare \} from '[^']+';/, 'const mountSeasonalHare = () => { throw Error("Factory should be injected"); };');
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

async function scene(theme = 'valentine', { withViewportArt = false } = {}) {
    const { mount } = await modulePromise;
    const doc = new EventTarget(), win = new EventTarget();
    doc.documentElement = { dataset: { theme } }; doc.hidden = false; doc.fullscreenElement = null;
    doc.defaultView = win; win.location = { pathname: '/library' };
    let blocked = false, callback, disconnected = false;
    const viewportArt = withViewportArt ? { hidden: true } : null;
    doc.querySelector = selector => selector === '.lup > .app > .lup-viewport-art' ? viewportArt : blocked ? {} : null;
    const nodes = new Map(['particles', 'hare', 'garlands'].map(name => [name, { dataset: {}, hidden: true }]));
    const root = { ownerDocument: doc, hidden: true, contains: target => target?.inside === true,
        querySelector: selector => nodes.get(selector.match(/seasonal-([^\]]+)/)[1]) };
    const pending = [], controllers = [];
    const factory = kind => (host, theme) => {
        const controller = { kind, host, theme, enabled: false, disposed: false, calls: [],
            setEnabled(value) { assert.equal(this.disposed, false); this.enabled = value; this.calls.push(value); },
            dispose() { this.enabled = false; this.disposed = true; } };
        controllers.push(controller); return controller;
    };
    class Observer { constructor(fn) { callback = fn; } observe() {} disconnect() { disconnected = true; } }
    const handle = mount(root, { particles: factory('particles'), hare: factory('hare'),
        MutationObserver: Observer, queueMicrotask: fn => pending.push(fn) });
    const flush = () => { while (pending.length) pending.shift()(); };
    const mutate = inside => { callback([{ target: { inside } }]); flush(); };
    flush();
    return { doc, win, root, nodes, controllers, handle, pending, flush, mutate, viewportArt,
        setBlocked(value) { blocked = value; mutate(false); }, disconnected: () => disconnected };
}

test('only the selected theme owns one controller and theme changes release the previous one', async () => {
    const app = await scene('light');
    assert.equal(app.root.hidden, true); assert.equal(app.controllers.length, 0);
    app.doc.documentElement.dataset.theme = 'valentine'; app.mutate(false);
    const hearts = app.controllers[0]; assert.equal(hearts.theme, 'valentine'); assert.equal(hearts.enabled, true);
    assert.equal(app.nodes.get('garlands').dataset.activeTheme, 'valentine');
    for (let i = 0; i < 10; i++) app.mutate(false);
    assert.equal(app.controllers.length, 1); assert.deepEqual(hearts.calls, [true]);
    app.doc.documentElement.dataset.theme = 'easter'; app.mutate(false);
    assert.equal(hearts.disposed, true); assert.equal(app.controllers[1].kind, 'hare');
    app.doc.documentElement.dataset.theme = 'birthday'; app.mutate(false);
    assert.equal(app.controllers[1].disposed, true); assert.equal(app.controllers[2].theme, 'birthday');
    app.doc.documentElement.dataset.theme = 'christmas'; app.mutate(false);
    assert.equal(app.controllers[2].disposed, true); assert.equal(app.root.hidden, true);
});

test('the site backdrop follows theme and dialog state without enabling other decorations', async () => {
    const app = await scene('christmas', { withViewportArt: true });
    assert.equal(app.viewportArt.hidden, false);
    assert.equal(app.nodes.get('garlands').hidden, true);
    assert.equal(app.controllers.length, 0);
    app.setBlocked(true);
    assert.equal(app.viewportArt.hidden, true);
    app.setBlocked(false);
    assert.equal(app.viewportArt.hidden, false);
    app.doc.documentElement.dataset.theme = 'valentine'; app.mutate(false);
    assert.equal(app.viewportArt.hidden, true);
    assert.equal(app.controllers[0].enabled, true);
    app.doc.documentElement.dataset.theme = 'easter'; app.mutate(false);
    assert.equal(app.viewportArt.hidden, false);
    assert.equal(app.controllers[1].kind, 'hare');
    assert.equal(app.controllers[1].enabled, true);
    app.handle.dispose();
    assert.equal(app.viewportArt.hidden, true);
});

test('dialogs, menus and editor surfaces pause all effects and resume without a duplicate controller', async () => {
    const app = await scene(); const hearts = app.controllers[0];
    app.setBlocked(true); assert.equal(app.root.hidden, true); assert.equal(hearts.enabled, false);
    app.setBlocked(false); assert.equal(hearts.enabled, true); assert.equal(app.controllers.length, 1);
    app.doc.fullscreenElement = {}; app.doc.dispatchEvent(new Event('fullscreenchange')); app.flush();
    assert.equal(hearts.enabled, false);
    app.doc.fullscreenElement = null; app.doc.dispatchEvent(new Event('fullscreenchange')); app.flush();
    assert.equal(hearts.enabled, true);
    app.doc.hidden = true; app.doc.dispatchEvent(new Event('visibilitychange')); app.flush();
    assert.equal(hearts.enabled, false);
    app.doc.hidden = false; app.doc.dispatchEvent(new Event('visibilitychange')); app.flush();
    assert.equal(hearts.enabled, true);
});

test('navigation and printing preserve page work, and disposal prevents queued restarts', async () => {
    const app = await scene('easter'); const hare = app.controllers[0];
    app.win.location.pathname = '/auth/callback'; app.win.dispatchEvent(new Event('popstate')); app.flush();
    assert.equal(hare.enabled, false);
    app.win.location.pathname = '/library'; app.handle.refresh(); app.flush(); assert.equal(hare.enabled, true);
    app.win.dispatchEvent(new Event('beforeprint')); app.flush(); assert.equal(hare.enabled, false);
    app.win.dispatchEvent(new Event('afterprint')); app.flush(); assert.equal(hare.enabled, true);
    app.handle.refresh(); app.handle.dispose(); app.handle.dispose(); app.flush();
    assert.equal(hare.disposed, true); assert.equal(app.root.hidden, true); assert.equal(app.disconnected(), true);
    app.win.dispatchEvent(new Event('pageshow')); assert.equal(app.pending.length, 0);
});

test('particle and hare DOM updates do not schedule their own lifecycle loop', async () => {
    const app = await scene();
    app.mutate(true); assert.equal(app.pending.length, 0); assert.equal(app.controllers.length, 1);
});

test('document and game routes are suppressed while ordinary content routes remain available', async () => {
    const { isAtmospherePath } = await modulePromise;
    for (const route of ['/auth', '/login', '/notion/123/edit', '/arena', '/games/arena', '/games/avatar-demo', '/spil/hjem', '/presentation/1'])
        assert.equal(isAtmospherePath(route), false, route);
    for (const route of ['/', '/library', '/characters', '/courses/template/editor-pattern', '/games'])
        assert.equal(isAtmospherePath(route), true, route);
});
