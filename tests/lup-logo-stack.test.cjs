const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const engine = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/logo-stack-engine.js'), 'utf8');
const engineUrl = 'data:text/javascript;base64,' + Buffer.from(engine).toString('base64');
const resultURL = 'data:text/javascript;base64,' + Buffer.from("export function mountArcadeResult(section, options) {\n    const result = { options, visible: false, shows: [], states: [], disposed: false,\n        show(value) { this.visible = true; this.shows.push({ ...value }); },\n        saving() { this.states.push('saving'); this.state = 'saving'; },\n        complete(value) { this.feedback = value; this.state = value.saved ? 'saved' : value.localOnly ? 'local' : value.needsProfileName ? 'profile' : 'error'; this.states.push(this.state); },\n        failed(message) { this.failure = message; this.state = 'error'; this.states.push('error'); },\n        hide() { this.visible = false; }, reset() { this.visible = false; this.feedback = null; this.failure = null; this.state = null; }, dispose() { this.disposed = true; this.visible = false; }\n    };\n    section.arcadeResult = result; return result;\n}").toString('base64');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/lup-logo-stack.js'), 'utf8')
    .replace("'./logo-stack-engine.js?v=arcade-shared-20261204'", JSON.stringify(engineUrl))
    .replace("'./arcade-result.js?v=arcade-finish-20261207'", JSON.stringify(resultURL));
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');

class Element extends EventTarget {
    constructor(attributes = {}) {
        super();
        this.attributes = attributes;
        this.dataset = {};
        this.hidden = false;
        this.disabled = false;
        this.isConnected = true;
        this.textContent = '';
        this.focusCount = 0;
    }
    hasAttribute(name) { return name in this.attributes; }
    closest(selector) {
        if (selector === 'button') return this.button ? this : null;
        if (selector === 'dialog') return this.dialog;
        if (selector === 'input,textarea,select,[contenteditable="true"]') return this.editable ? this : null;
        return null;
    }
    focus() { this.focusCount++; }
}

async function scene(t, { blockedStorage = false, missingContext = false, storedRecord = null, bridge = null } = {}) {
    const section = new Element();
    const dialog = new Element();
    dialog.open = true;
    section.dialog = dialog;
    section.matches = selector => selector === '[data-arcade-play="stack"]';
    const nodes = new Map();
    const node = selector => {
        if (!nodes.has(selector)) nodes.set(selector, new Element());
        return nodes.get(selector);
    };
    section.querySelector = node;
    section.contains = element => [...nodes.values()].includes(element);
    const buttons = new Map();
    function button(hook, dataset = {}) {
        const element = node(`[${hook}]`);
        element.button = true;
        element.attributes[hook] = '';
        element.dataset = dataset;
        buttons.set(hook, element);
        return element;
    }
    for (const hook of ['data-stack-start', 'data-stack-pause', 'data-stack-restart', 'data-stack-save']) button(hook);
    const actions = ['left', 'right', 'rotate', 'down', 'drop'].map(action =>
        button(`data-stack-action="${action}"`, { stackAction: action }));
    section.querySelectorAll = () => actions;
    function canvas(hook, width, height) {
        const element = node(`[${hook}]`);
        const drawing = {
            tiles: [],
            setTransform() {}, beginPath() {}, moveTo() {}, lineTo() {}, stroke() {}, strokeRect() {},
            fillRect(x, y, w, h) {
                if (this.fillStyle === '#080d1a') this.tiles = [];
                if (['#c39bff', '#63e3db', '#ffce75'].includes(this.fillStyle)) this.tiles.push({ x, y, w, h });
            }
        };
        element.getContext = () => missingContext ? null : drawing;
        element.getBoundingClientRect = () => ({ width, height });
        element.drawing = drawing;
        return element;
    }
    const board = canvas('data-stack-board', 200, 400);
    canvas('data-stack-next-board', 100, 100);
    const document = new EventTarget();
    document.documentElement = { dataset: { theme: 'arcade' } };
    document.hidden = false;
    const window = new EventTarget();
    window.devicePixelRatio = 1;
    let frameId = 0;
    const frames = new Map();
    const observers = [];
    const storage = new Map(storedRecord === null ? [] : [['lup-arcade-logo-stack-best-v1', storedRecord]]);
    class Observer {
        constructor(callback) { this.callback = callback; observers.push(this); }
        observe() {}
        disconnect() { this.disconnected = true; }
    }
    const globals = {
        document, window, MutationObserver: Observer, ResizeObserver: Observer,
        requestAnimationFrame: callback => { frames.set(++frameId, callback); return frameId; },
        cancelAnimationFrame: id => frames.delete(id),
        localStorage: {
            getItem(key) { if (blockedStorage) throw new Error('Blocked'); return storage.get(key) ?? null; },
            setItem(key, value) { if (blockedStorage) throw new Error('Blocked'); storage.set(key, value); }
        }
    };
    const originals = new Map(Object.keys(globals).map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
    for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
    const { mountLogoStack } = await import(moduleUrl);
    const handle = mountLogoStack(section, bridge);
    t.after(() => {
        handle.dispose();
        for (const [key, descriptor] of originals) {
            if (descriptor) Object.defineProperty(globalThis, key, descriptor);
            else delete globalThis[key];
        }
    });
    function click(element) {
        const event = new Event('click');
        Object.defineProperty(event, 'target', { value: element });
        section.dispatchEvent(event);
    }
    return {
        section, dialog, document, window, frames, observers, storage, handle, node, board, result: section.arcadeResult,
        status: () => node('[data-stack-status]').textContent,
        score: () => Number(node('[data-stack-score]').textContent),
        button: hook => buttons.get(hook),
        click: hook => click(buttons.get(hook)),
        clickElement: click,
        key(key, { target = board, code = key, repeat = false, ctrlKey = false } = {}) {
            const event = new Event('keydown', { cancelable: true });
            Object.defineProperties(event, {
                key: { value: key }, code: { value: code }, target: { value: target },
                repeat: { value: repeat }, ctrlKey: { value: ctrlKey }
            });
            section.dispatchEvent(event);
            return event;
        },
        frame(time) {
            const callbacks = [...frames.values()];
            frames.clear();
            callbacks.forEach(callback => callback(time));
        }
    };
}

test('show leaves the board ready and Start runs exactly one animation loop', async t => {
    const app = await scene(t);
    app.handle.show();
    assert.match(app.status(), /Byg med L, U og P/);
    assert.equal(app.frames.size, 0);
    assert.equal(app.board.drawing.tiles.length >= 2, true);
    assert.equal(app.button('data-stack-start').focusCount, 1);
    assert.equal(app.button('data-stack-action="left"').disabled, true);
    app.click('data-stack-start');
    assert.equal(app.frames.size, 1);
    assert.equal(app.button('data-stack-action="left"').disabled, false);
    app.click('data-stack-start');
    assert.equal(app.frames.size, 1);
    app.frame(16);
    assert.equal(app.frames.size, 1);
    app.handle.show();
    assert.equal(app.frames.size, 1);
});

test('a late frame is clamped so background time cannot instantly fill the board', async t => {
    const app = await scene(t);
    app.handle.show();
    app.click('data-stack-start');
    const initialBottom = Math.max(...app.board.drawing.tiles.map(cell => cell.y));
    app.frame(16);
    app.frame(10016);
    assert.equal(Math.max(...app.board.drawing.tiles.map(cell => cell.y)), initialBottom);
    app.frame(10266);
    app.frame(10516);
    app.frame(10766);
    assert.equal(Math.max(...app.board.drawing.tiles.map(cell => cell.y)), initialBottom + 20);
    assert.equal(app.frames.size, 1);
});

test('hide pauses and returning focuses Resume without automatically resuming', async t => {
    const app = await scene(t);
    app.handle.show();
    app.click('data-stack-start');
    app.key('ArrowDown');
    assert.equal(app.score(), 1);
    app.handle.hide();
    assert.equal(app.frames.size, 0);
    assert.match(app.status(), /Pause/);
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 0);
    app.handle.show();
    assert.equal(app.button('data-stack-pause').focusCount, 1);
    assert.equal(app.frames.size, 0);
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 1);
    assert.equal(app.score(), 1);
    app.click('data-stack-restart');
    assert.equal(app.frames.size, 0);
    assert.equal(app.score(), 0);
    assert.equal(app.button('data-stack-start').hidden, false);
});

test('blur and tab visibility pause while keeping Resume available in the active view', async t => {
    const app = await scene(t);
    app.handle.show();
    app.click('data-stack-start');
    app.window.dispatchEvent(new Event('blur'));
    assert.equal(app.frames.size, 0);
    assert.match(app.status(), /Pause/);
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 1);
    app.document.hidden = true;
    app.document.dispatchEvent(new Event('visibilitychange'));
    assert.equal(app.frames.size, 0);
    app.document.hidden = false;
    app.key('p');
    assert.equal(app.frames.size, 1);
    app.key('p');
    assert.equal(app.frames.size, 0);
});

test('closing the dialog, hiding the view and changing the theme prevent play', async t => {
    const app = await scene(t);
    app.handle.show();
    app.click('data-stack-start');
    app.dialog.open = false;
    app.dialog.dispatchEvent(new Event('close'));
    assert.equal(app.frames.size, 0);
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 0);
    app.dialog.open = true;
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 1);
    app.section.hidden = true;
    app.frame(16);
    assert.equal(app.frames.size, 0);
    app.section.hidden = false;
    app.click('data-stack-pause');
    assert.equal(app.frames.size, 1);
    app.document.documentElement.dataset.theme = 'light';
    app.observers[0].callback();
    assert.equal(app.frames.size, 0);
    const ignored = app.key('ArrowDown');
    assert.equal(ignored.defaultPrevented, false);
});

test('movement is scoped to the game and hard drop updates the local record', async t => {
    const app = await scene(t);
    app.handle.show();
    assert.equal(app.key('ArrowDown').defaultPrevented, false);
    app.click('data-stack-start');
    assert.equal(app.key('ArrowDown', { ctrlKey: true }).defaultPrevented, false);
    const editable = new Element();
    editable.editable = true;
    assert.equal(app.key('ArrowDown', { target: editable }).defaultPrevented, false);
    assert.equal(app.key(' ', { code: 'Space', target: app.button('data-stack-pause') }).defaultPrevented, false);
    assert.equal(app.key(' ', { code: 'Space', repeat: true }).defaultPrevented, false);
    assert.equal(app.score(), 0);
    const outsider = new Element({ 'data-stack-start': '' });
    outsider.button = true;
    app.clickElement(outsider);
    assert.equal(app.frames.size, 1);
    assert.equal(app.key(' ', { code: 'Space' }).defaultPrevented, true);
    assert.ok(app.score() > 0);
    assert.equal(app.storage.get('lup-arcade-logo-stack-best-v1'), String(app.score()));
    assert.equal(app.node('[data-stack-record]').textContent, String(app.score()));
    assert.equal(app.frames.size, 1);
});

test('a blocked or invalid local record does not prevent playing', async t => {
    const app = await scene(t, { blockedStorage: true });
    app.handle.show();
    app.click('data-stack-start');
    app.click('data-stack-action="drop"');
    assert.ok(app.score() > 0);
    assert.equal(app.node('[data-stack-record]').textContent, String(app.score()));
    app.handle.pause();
    assert.equal(app.frames.size, 0);
});

test('an unusable canvas leaves Start disabled with an explanation', async t => {
    const app = await scene(t, { missingContext: true });
    app.handle.show();
    assert.equal(app.button('data-stack-start').disabled, true);
    assert.match(app.status(), /kunne ikke åbne spilbanen/);
    app.click('data-stack-start');
    assert.equal(app.frames.size, 0);
});

test('dispose stops the loop, removes listeners and disconnects observers', async t => {
    const app = await scene(t);
    app.handle.show();
    app.click('data-stack-start');
    app.handle.dispose();
    app.handle.dispose();
    assert.equal(app.frames.size, 0);
    assert.ok(app.observers.every(observer => observer.disconnected));
    app.handle.show();
    app.click('data-stack-pause');
    app.window.dispatchEvent(new Event('blur'));
    assert.equal(app.frames.size, 0);
    assert.equal(app.key('ArrowDown').defaultPrevented, false);
});

const rankedStart = { id: 'ranked-stack-run', seed: 42, rulesVersion: 'logo-stack-1' };
const settled = () => new Promise(resolve => setImmediate(resolve));
function finishWithDrops(app) {
    for (let i = 0; i < 30 && !app.button('data-stack-action="drop"').disabled; i++) app.click('data-stack-action="drop"');
    assert.match(app.status(), /Brikkerne nåede toppen/);
}

test('ranked play records resolved actions on fixed steps and automatically publishes exactly once at game over', async t => {
    const calls = [];
    const app = await scene(t, { bridge: { async invokeMethodAsync(...args) { calls.push(args); return args[0] === 'BeginArcadeRun' ? rankedStart : { saved: true, score: 160, rank: 4, newBest: true, message: 'Gemt' }; } } });
    app.handle.show(); app.click('data-stack-start');
    assert.equal(app.frames.size, 0); assert.equal(app.button('data-stack-start').disabled, true);
    await settled(); assert.equal(app.frames.size, 1);
    app.frame(16); app.frame(56); app.key('ArrowLeft'); app.key('ArrowDown'); finishWithDrops(app);
    assert.equal(calls.length, 2, 'the terminal transition starts the automatic save');
    assert.equal(app.button('data-stack-save').hidden, true);
    assert.equal(app.result.visible, true); assert.equal(app.result.state, 'saving');
    await settled();
    const [method, kind, id, replay] = calls[1];
    assert.deepEqual([method, kind, id], ['SaveArcadeRun', 'stack', rankedStart.id]);
    assert.equal(replay.rulesVersion, 'logo-stack-1'); assert.equal(replay.steps, 2);
    assert.deepEqual(replay.inputs.slice(0, 2), [{ step: 2, action: 'left' }, { step: 2, action: 'down' }]);
    assert.ok(replay.inputs.every(input => input.step === 2)); assert.equal('score' in replay, false);
    assert.equal(app.result.state, 'saved'); assert.equal(app.result.feedback.rank, 4); assert.equal(app.result.feedback.newBest, true);
    assert.equal(app.result.shows[0].durationMs, 40); assert.equal(app.result.shows[0].score, app.score());
    app.window.dispatchEvent(new Event('blur')); app.handle.hide(); app.handle.show(); app.frame(100);
    assert.equal(calls.length, 2, 'render, pause and re-opening never submit again');
    assert.equal(app.result.visible, true); assert.equal(app.result.state, 'saved');
});

test('leaving or changing accounts cancels a late Start without restarting play', async t => {
    let resolve;
    const app = await scene(t, { bridge: { invokeMethodAsync() { return new Promise(done => { resolve = done; }); } } });
    app.handle.show();
    app.click('data-stack-start');
    app.handle.hide();
    resolve(rankedStart);
    await settled();
    assert.equal(app.frames.size, 0);
    app.handle.show();
    app.click('data-stack-start');
    app.handle.accountChanged();
    resolve(rankedStart);
    await settled();
    assert.equal(app.frames.size, 0);
    assert.equal(app.button('data-stack-start').disabled, false);
    assert.equal(app.button('data-stack-save').hidden, true);
});

test('a late Save cannot mark a restarted or newly signed-in round as saved', async t => {
    let resolveSave;
    const app = await scene(t, { bridge: { invokeMethodAsync(method) {
        return method === 'BeginArcadeRun' ? Promise.resolve(rankedStart) : new Promise(resolve => { resolveSave = resolve; });
    } } });
    app.handle.show();
    app.click('data-stack-start');
    await settled();
    finishWithDrops(app);
    app.click('data-stack-restart');
    resolveSave({ saved: true, score: 160, rank: 1 });
    await settled();
    assert.equal(app.button('data-stack-save').hidden, true);
    assert.equal(app.node('[data-stack-save-status]').textContent, '');
    app.click('data-stack-start');
    await settled();
    finishWithDrops(app);
    app.handle.accountChanged();
    resolveSave(true);
    await settled();
    assert.equal(app.button('data-stack-save').hidden, true);
    assert.match(app.node('[data-stack-save-status]').textContent, /Kontoen er skiftet/);
    assert.equal(app.result.feedback?.saved, false);
});

test('an offline Start still runs locally and exposes no shared Save action', async t => {
    const app = await scene(t, { bridge: { async invokeMethodAsync() { throw new Error('Offline'); } } });
    app.handle.show();
    app.click('data-stack-start');
    await settled();
    assert.equal(app.frames.size, 1);
    finishWithDrops(app);
    assert.equal(app.button('data-stack-save').hidden, true);
    assert.equal(app.result.visible, true); assert.equal(app.result.feedback.localOnly, true);
});


test('profile feedback stays on the result screen and an explicit retry resends the same run', async t => {
    const savedReplays = []; let saves = 0;
    const app = await scene(t, { bridge: { async invokeMethodAsync(method, ...args) {
        if (method === 'BeginArcadeRun') return rankedStart;
        savedReplays.push(args); return ++saves === 1
            ? { saved: false, needsProfileName: true, message: 'Vælg et profilnavn.' }
            : { saved: true, score: 160, rank: 2, newBest: true, message: 'Gemt' };
    } } });
    app.handle.show(); app.click('data-stack-start'); await settled(); finishWithDrops(app); await settled();
    assert.equal(saves, 1); assert.equal(app.result.state, 'profile');
    app.handle.hide(); app.handle.show(); assert.equal(saves, 1);
    app.result.options.onRetry(); await settled();
    assert.equal(saves, 2); assert.deepEqual(savedReplays[0], savedReplays[1]);
    assert.equal(app.result.state, 'saved'); assert.equal(app.result.feedback.rank, 2);
});

test('unknown or failed save feedback never claims success and only retry submits again', async t => {
    let saves = 0;
    const app = await scene(t, { bridge: { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return rankedStart;
        return ++saves === 1 ? null : saves === 2 ? { score: 160 } : { saved: true, score: 160, rank: 3 };
    } } });
    app.handle.show(); app.click('data-stack-start'); await settled(); finishWithDrops(app); await settled();
    assert.equal(app.result.state, 'error'); assert.equal(saves, 1);
    app.handle.show(); app.window.dispatchEvent(new Event('blur')); assert.equal(saves, 1);
    app.result.options.onRetry(); await settled(); assert.equal(saves, 2); assert.equal(app.result.state, 'error');
    app.result.options.onRetry(); await settled(); assert.equal(saves, 3); assert.equal(app.result.state, 'saved');
});

test('an automatic save may complete while hidden and replay starts a fresh owned round', async t => {
    let resolveSave; let starts = 0; let saves = 0;
    const app = await scene(t, { bridge: { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') { starts++; return rankedStart; }
        saves++; return await new Promise(resolve => { resolveSave = resolve; });
    } } });
    app.handle.show(); app.click('data-stack-start'); await settled(); finishWithDrops(app);
    assert.equal(app.result.state, 'saving'); app.handle.hide();
    resolveSave({ saved: true, score: 160, rank: 1 }); await settled();
    assert.equal(app.result.visible, false); app.handle.show(); assert.equal(app.result.state, 'saved'); assert.equal(saves, 1);
    app.result.options.onRestart(); await settled();
    assert.equal(starts, 2); assert.equal(app.result.visible, false); assert.equal(app.frames.size, 1);
});


test('disposing during an automatic save prevents the late response from updating the result panel', async t => {
    let releaseSave;
    const app = await scene(t, { bridge: { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return rankedStart;
        return await new Promise(resolve => { releaseSave = resolve; });
    } } });
    app.handle.show(); app.click('data-stack-start'); await settled(); finishWithDrops(app);
    const states = app.result.states.length; app.handle.dispose();
    releaseSave({ saved: true, rank: 1 }); await settled();
    assert.equal(app.result.disposed, true); assert.equal(app.result.visible, false); assert.equal(app.result.states.length, states);
});
