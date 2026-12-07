const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { setMaxListeners } = require('node:events');
const NativeAbortController = global.AbortController;
const engineSource = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/pixel-breaker-engine.js'), 'utf8');
const engineURL = 'data:text/javascript;base64,' + Buffer.from(engineSource).toString('base64');
const resultURL = 'data:text/javascript;base64,' + Buffer.from("export function mountArcadeResult(section, options) {\n    const result = { options, visible: false, shows: [], states: [], disposed: false,\n        show(value) { this.visible = true; this.shows.push({ ...value }); },\n        saving() { this.states.push('saving'); this.state = 'saving'; },\n        complete(value) { this.feedback = value; this.state = value.saved ? 'saved' : value.localOnly ? 'local' : value.needsProfileName ? 'profile' : 'error'; this.states.push(this.state); },\n        failed(message) { this.failure = message; this.state = 'error'; this.states.push('error'); },\n        hide() { this.visible = false; }, reset() { this.visible = false; this.feedback = null; this.failure = null; this.state = null; }, dispose() { this.disposed = true; this.visible = false; }\n    };\n    section.arcadeResult = result; return result;\n}").toString('base64');
const controllerSource = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/lup-pixel-breaker.js'), 'utf8')
    .replace("'./pixel-breaker-engine.js?v=arcade-duo-20261204'", JSON.stringify(engineURL))
    .replace("'./arcade-result.js?v=arcade-finish-20261207'", JSON.stringify(resultURL));
let sceneSequence = 0;

class Element extends EventTarget {
    constructor(tag = 'div', attributes = {}, parent = null) {
        super(); this.tagName = tag; this.attributes = attributes; this.parent = parent;
        this.hidden = false; this.disabled = false; this.isConnected = true; this.textContent = ''; this.style = {};
        this.children = []; this.queries = new Map(); if (parent) parent.children.push(this);
    }
    getAttribute(name) { return this.attributes[name] ?? null; }
    hasAttribute(name) { return Object.hasOwn(this.attributes, name); }
    matches(selector) {
        return selector.split(',').some(part => {
            part = part.trim();
            if (part === this.tagName) return true;
            const match = /^\[([^=\]]+)(?:=["']?([^"'\]]+)["']?)?\]$/.exec(part);
            return match && this.hasAttribute(match[1]) && (match[2] === undefined || this.getAttribute(match[1]) === match[2]);
        });
    }
    closest(selector) { for (let node = this; node; node = node.parent) if (node.matches(selector)) return node; return null; }
    contains(node) { for (; node; node = node.parent) if (node === this) return true; return false; }
    querySelector(selector) { return this.queries.get(selector) || null; }
    querySelectorAll(selector) { return this.children.filter(child => child.matches(selector)); }
    focus() { global.document.activeElement = this; }
    setPointerCapture() {}
}
function dispatch(container, type, target, properties = {}) {
    const event = new Event(type, { cancelable: true });
    Object.defineProperty(event, 'target', { value: target });
    for (const [name, value] of Object.entries(properties)) Object.defineProperty(event, name, { value });
    container.dispatchEvent(event); return event;
}

async function scene(t, { blockedStorage = false, missingContext = false, reducedMotion = false, savedRecord = '0', bridge = null } = {}) {
    const old = new Map();
    const install = (name, value) => { old.set(name, { own: Object.hasOwn(global, name), value: global[name] }); global[name] = value; };
    const root = new Element('div', { 'data-arcade-root': '' });
    const dialog = new Element('dialog', { 'data-arcade-dialog': '' }, root); dialog.open = true;
    const section = new Element('section', { 'data-arcade-play': 'breaker' }, dialog);
    const canvas = new Element('canvas', { 'data-breaker-board': '', tabindex: '0' }, section);
    canvas.bounds = { left: 0, top: 0, width: 600, height: 600 };
    canvas.getBoundingClientRect = () => canvas.bounds;
    const calls = [];
    const context = {};
    for (const method of ['setTransform', 'fillRect', 'strokeRect', 'beginPath', 'arc', 'fill', 'fillText']) context[method] = (...args) => calls.push({ method, args, fillStyle: context.fillStyle });
    canvas.getContext = () => missingContext ? null : context;
    root.queries.set('[data-arcade-play="breaker"]', section); root.queries.set('[data-arcade-dialog]', dialog);
    section.queries.set('[data-breaker-board]', canvas);
    const hooks = {};
    for (const name of ['score', 'record', 'lives', 'level', 'status', 'boost', 'start', 'pause', 'restart', 'save', 'save-status']) {
        hooks[name] = new Element(['start', 'pause', 'restart', 'save'].includes(name) ? 'button' : 'span', { ['data-breaker-' + name]: '' }, section);
        section.queries.set('[data-breaker-' + name + ']', hooks[name]);
    }
    const actions = {};
    for (const name of ['left', 'right', 'launch']) actions[name] = new Element('button', { 'data-breaker-action': name }, section);
    const document = new EventTarget(); document.hidden = false; document.documentElement = { dataset: { theme: 'arcade' } }; document.activeElement = null;
    const window = new EventTarget(); window.devicePixelRatio = 1;
    const motion = new EventTarget(); motion.matches = reducedMotion; window.matchMedia = () => motion;
    const frames = new Map(); let nextFrame = 0;
    const mutations = [], resizers = [];
    class Mutation { constructor(callback) { this.callback = callback; this.disconnected = false; mutations.push(this); } observe() {} disconnect() { this.disconnected = true; } }
    class Resizer { constructor(callback) { this.callback = callback; this.disconnected = false; resizers.push(this); } observe() {} disconnect() { this.disconnected = true; } }
    const storage = new Map([['lup-arcade-pixel-breaker-best-v1', savedRecord], ['lup-arcade-snake-best-v1', '888']]);
    class BrowserAbortController extends NativeAbortController { constructor() { super(); setMaxListeners(32, this.signal); } }
    install('AbortController', BrowserAbortController);
    install('document', document); install('window', window);
    install('MutationObserver', Mutation); install('ResizeObserver', Resizer);
    install('localStorage', { getItem(key) { if (blockedStorage) throw new Error('blocked'); return storage.get(key) ?? null; }, setItem(key, value) { if (blockedStorage) throw new Error('blocked'); storage.set(key, value); } });
    install('requestAnimationFrame', callback => { frames.set(++nextFrame, callback); return nextFrame; });
    install('cancelAnimationFrame', id => frames.delete(id));
    const module = await import('data:text/javascript;base64,' + Buffer.from(controllerSource + '\n// scene ' + ++sceneSequence).toString('base64'));
    const handle = module.mountPixelBreaker(root, bridge);
    t.after(() => {
        handle.dispose();
        for (const [name, entry] of old) { if (entry.own) global[name] = entry.value; else delete global[name]; }
    });
    const click = node => { if (!node.disabled && !node.hidden) dispatch(section, 'click', node); };
    return { root, dialog, section, canvas, hooks, actions, context, calls, document, window, motion, frames, mutations, resizers, storage, handle, module, result: section.arcadeResult,
        click: name => click(hooks[name] || actions[name]),
        key(key, repeat = false) { return dispatch(section, 'keydown', canvas, { key, code: key === ' ' ? 'Space' : key, repeat }); },
        keyup(key) { return dispatch(window, 'keyup', canvas, { key }); },
        pointer(x) { return dispatch(canvas, 'pointermove', canvas, { clientX: x, button: 0, pointerId: 1 }); },
        hold(action, id) { return dispatch(section, 'pointerdown', actions[action], { button: 0, pointerId: id }); },
        release(id) { return dispatch(section, 'pointerup', section, { pointerId: id }); },
        frame(time) { const callbacks = [...frames.values()]; frames.clear(); callbacks.forEach(callback => callback(time)); },
        paddle() { return calls.filter(call => call.method === 'fillRect' && call.fillStyle === '#63e3db' && call.args[1] === 548 && call.args[3] === 14).at(-1)?.args; },
        ball() { return calls.filter(call => call.method === 'arc' && call.args[2] === 7).at(-1)?.args; }
    };
}

test('show renders all 72 colored pixels and a paddle without moving or scheduling animation', async t => {
    const app = await scene(t);
    app.handle.show();
    assert.equal(app.frames.size, 0);
    assert.equal(app.hooks.lives.textContent, '3'); assert.equal(app.hooks.level.textContent, '1');
    assert.equal(app.hooks.score.textContent, '0'); assert.equal(app.hooks.start.hidden, false);
    assert.equal(app.document.activeElement, app.hooks.start);
    const bricks = app.calls.filter(call => call.method === 'fillRect' && ['#c39bff', '#63e3db', '#ffce75'].includes(call.fillStyle) && call.args[2] === 32 && call.args[3] === 32);
    assert.equal(bricks.length, 72);
    assert.equal(app.module.mountPixelBreaker(app.root), app.handle, 'mounting twice reuses one controller');
    app.click('start'); assert.equal(app.frames.size, 1);
    app.key(' '); assert.equal(app.frames.size, 1);
});

test('pause preserves visibility and Resume works, while hide cancels animation and show never auto-resumes', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.frame(0); app.frame(16);
    app.handle.pause(); assert.equal(app.frames.size, 0); assert.match(app.hooks.status.textContent, /Pause/);
    app.click('pause'); assert.equal(app.frames.size, 1);
    app.handle.hide(); assert.equal(app.frames.size, 0);
    app.handle.show(); assert.equal(app.frames.size, 0); assert.match(app.hooks.status.textContent, /Pause/);
    assert.equal(app.document.activeElement, app.hooks.pause);
    app.click('pause'); assert.equal(app.frames.size, 1);
});

test('hidden tabs, blur, theme changes and hidden sections stop the loop without automatic resumption', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.document.hidden = true; app.document.dispatchEvent(new Event('visibilitychange'));
    assert.equal(app.frames.size, 0);
    app.document.hidden = false; app.document.dispatchEvent(new Event('visibilitychange')); assert.equal(app.frames.size, 0);
    app.click('pause'); assert.equal(app.frames.size, 1);
    app.window.dispatchEvent(new Event('blur')); assert.equal(app.frames.size, 0);
    app.click('pause'); app.section.hidden = true; app.mutations.forEach(observer => observer.callback());
    assert.equal(app.frames.size, 0);
    app.section.hidden = false; app.handle.show(); app.click('pause');
    app.document.documentElement.dataset.theme = 'light'; app.mutations.forEach(observer => observer.callback());
    assert.equal(app.frames.size, 0);
    assert.equal(app.key(' ').defaultPrevented, false);
});

test('closed dialogs and disconnected roots cannot keep running or react to keyboard input', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.dialog.open = false; app.frame(16);
    assert.equal(app.frames.size, 0); assert.equal(app.key(' ').defaultPrevented, false);
    app.dialog.open = true; app.handle.show(); app.click('pause');
    app.root.isConnected = false; app.frame(32); assert.equal(app.frames.size, 0);
    const outside = dispatch(app.window, 'keydown', app.window, { key: ' ', code: 'Space', repeat: false });
    assert.equal(outside.defaultPrevented, false);
});

test('pointer controls scale to the canvas, clamp to edges and reserve touch movement for the board', async t => {
    const app = await scene(t); app.handle.show();
    app.canvas.bounds = { left: 20, top: 0, width: 400, height: 400 }; app.window.devicePixelRatio = 2;
    app.resizers[0].callback();
    assert.equal(app.canvas.width, 800); assert.equal(app.canvas.height, 800);
    assert.equal(app.canvas.style.touchAction, 'none');
    assert.equal(app.pointer(20).defaultPrevented, true); assert.equal(app.paddle()[0], 0); assert.equal(app.ball()[0], 54);
    app.pointer(420); assert.equal(app.paddle()[0], 492); assert.equal(app.ball()[0], 546);
    app.pointer(220); assert.equal(app.paddle()[0], 246); assert.equal(app.ball()[0], 300);
    assert.equal(app.frames.size, 0);
});

test('keyboard and independent touch pointers move the paddle without stale held keys after pause', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.frame(0); app.key('ArrowLeft'); app.frame(100);
    assert.ok(app.paddle()[0] < 246);
    app.handle.pause(); const pausedX = app.paddle()[0]; app.click('pause'); app.frame(200); app.frame(300);
    assert.equal(app.paddle()[0], pausedX);
    app.hold('left', 2); app.hold('right', 3); app.frame(350);
    assert.equal(app.paddle()[0], pausedX);
    app.release(3); app.release(99); app.frame(400);
    assert.ok(app.paddle()[0] < pausedX, 'releasing another finger leaves the left finger active');
    app.release(2); const releasedX = app.paddle()[0]; app.frame(450);
    assert.equal(app.paddle()[0], releasedX);
});

test('a delayed animation frame advances only 250ms and does not fast-forward through lives', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.frame(0); app.frame(100000);
    assert.equal(app.hooks.lives.textContent, '3'); assert.equal(app.hooks.score.textContent, '0');
    assert.ok(app.ball()[1] > 460);
    assert.equal(app.frames.size, 1);
});

test('real brick points update only the unique local record and restart returns to a frozen fresh board', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    for (let time = 0; time <= 1100; time += 16) app.frame(time);
    assert.ok(Number(app.hooks.score.textContent) >= 10);
    assert.equal(app.hooks.record.textContent, app.hooks.score.textContent);
    assert.equal(app.storage.get('lup-arcade-pixel-breaker-best-v1'), app.hooks.score.textContent);
    assert.equal(app.storage.get('lup-arcade-snake-best-v1'), '888');
    const record = app.hooks.record.textContent;
    app.click('restart'); assert.equal(app.frames.size, 0);
    assert.equal(app.hooks.score.textContent, '0'); assert.equal(app.hooks.lives.textContent, '3'); assert.equal(app.hooks.level.textContent, '1');
    assert.equal(app.hooks.record.textContent, record); assert.equal(app.document.activeElement, app.hooks.start);
});

test('blocked storage, missing canvas support and invalid saved records fail gracefully', async t => {
    const app = await scene(t, { blockedStorage: true }); app.handle.show(); app.click('start');
    for (let time = 0; time <= 700; time += 16) app.frame(time);
    assert.ok(Number(app.hooks.score.textContent) >= 10); app.handle.pause(); assert.equal(app.frames.size, 0);
});

test('a missing canvas context keeps Start disabled and never schedules a loop', async t => {
    const app = await scene(t, { missingContext: true, savedRecord: 'NaN' }); app.handle.show();
    assert.equal(app.hooks.start.disabled, true); assert.match(app.hooks.status.textContent, /kunne ikke/);
    app.key(' '); assert.equal(app.frames.size, 0); assert.equal(app.hooks.record.textContent, '0');
});

test('disposing aborts listeners, observers and animation and restores the canvas touch setting', async t => {
    const app = await scene(t); app.handle.show(); app.click('start'); assert.equal(app.frames.size, 1);
    app.handle.dispose(); app.handle.dispose();
    assert.equal(app.frames.size, 0); assert.equal(app.canvas.style.touchAction, '');
    assert.ok(app.mutations.every(observer => observer.disconnected)); assert.ok(app.resizers.every(observer => observer.disconnected));
    app.handle.show(); app.key(' '); app.click('pause'); app.click('start'); app.pointer(0);
    assert.equal(app.frames.size, 0);
});


test('reduced motion keeps the game playable while omitting decorative trails and particles', async t => {
    const app = await scene(t, { reducedMotion: true }); app.handle.show(); app.click('start');
    for (let time = 0; time <= 700; time += 16) app.frame(time);
    assert.ok(Number(app.hooks.score.textContent) >= 10);
    assert.equal(app.calls.filter(call => call.method === 'arc' && call.args[2] < 7).length, 0);
    assert.equal(app.calls.filter(call => call.method === 'fillRect' && call.args[2] === 3 && call.args[3] === 3).length, 0);
    app.handle.pause(); assert.equal(app.frames.size, 0);
});


test('releasing a steering key after focus leaves the game cannot leave the paddle stuck moving', async t => {
    const app = await scene(t); app.handle.show(); app.click('start');
    app.frame(0); app.key('a'); app.frame(100);
    const movedX = app.paddle()[0]; assert.ok(movedX < 246);
    const close = new Element('button', { 'data-arcade-close': '' }, app.dialog); close.focus();
    const released = dispatch(app.window, 'keyup', close, { key: 'a' });
    assert.equal(released.defaultPrevented, false);
    app.frame(200); assert.equal(app.paddle()[0], movedX);
    const shortcut = dispatch(app.section, 'keydown', app.canvas, { key: 'a', code: 'KeyA', ctrlKey: true });
    assert.equal(shortcut.defaultPrevented, false);
    app.frame(250); assert.equal(app.paddle()[0], movedX);
});


const settleRanked = () => new Promise(resolve => setImmediate(resolve));
const rankedEngine = import(engineURL);
const challenge = (seed = 0, id = 'breaker-run') => ({ id, seed, rulesVersion: 'pixel-breaker-1' });

async function replayPayload(seed, replay) {
    const engine = await rankedEngine;
    const game = engine.createPixelBreaker({ seed }); let axis = 0, cursor = 0;
    for (let step = 0; step <= replay.steps; step++) {
        while (cursor < replay.inputs.length && replay.inputs[cursor].step === step) {
            const input = replay.inputs[cursor++];
            if (input.action === 'launch') engine.launchPixelBreaker(game);
            else if (input.action === 'paddle') engine.moveBreakerPaddle(game, input.value / 10);
            else if (input.action === 'axis') axis = input.value;
        }
        if (step < replay.steps) {
            assert.equal(game.status, 'running', 'replay cannot consume ticks while serving or after game over');
            engine.stepPixelBreaker(game, 20, axis);
        }
    }
    assert.equal(game.status, 'gameover');
    return { score: game.score, durationMs: replay.steps * 20, level: game.level };
}
function finishByMissing(app, startTime = 0) {
    for (let tick = 0; tick < 6000 && !/Spillet er slut/.test(app.hooks.status.textContent); tick++) {
        app.click('launch');
        const ball = app.ball(); if (ball) app.pointer(ball[0] < 300 ? 600 : 0);
        app.frame(startTime + tick * 20); app.frame(startTime + (tick + 1) * 20);
        if (app.calls.length > 5000) app.calls.splice(0, app.calls.length - 1000);
    }
    assert.match(app.hooks.status.textContent, /Spillet er slut/);
}

test('ranked Start waits for the server seed and automatically saves its exact replay once at game over', async t => {
    const calls = []; let releaseStart;
    const bridge = { async invokeMethodAsync(method, ...args) {
        calls.push({ method, args });
        if (method === 'BeginArcadeRun') return await new Promise(resolve => { releaseStart = resolve; });
        if (method === 'SaveArcadeRun') return { saved: true, ...(await replayPayload(42, args[2])), rank: 2, newBest: true };
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start');
    assert.equal(app.frames.size, 0); assert.equal(app.hooks.start.disabled, true);
    releaseStart(challenge(42)); await settleRanked(); assert.equal(app.frames.size, 1);
    assert.deepEqual(calls[0], { method: 'BeginArcadeRun', args: ['breaker'] }); finishByMissing(app);
    assert.equal(app.hooks.save.hidden, true); assert.equal(app.result.visible, true);
    assert.equal(calls.filter(call => call.method === 'SaveArcadeRun').length, 1);
    const score = Number(app.hooks.score.textContent); await settleRanked();
    const save = calls.find(call => call.method === 'SaveArcadeRun');
    assert.equal(save.args[0], 'breaker'); assert.equal(save.args[1], 'breaker-run');
    assert.deepEqual(Object.keys(save.args[2]).sort(), ['inputs', 'rulesVersion', 'steps']);
    assert.equal(save.args[2].rulesVersion, 'pixel-breaker-1');
    assert.ok(save.args[2].inputs.every(input => input.step >= 0 && input.step <= save.args[2].steps));
    assert.equal((await replayPayload(42, save.args[2])).score, score);
    assert.equal(app.result.state, 'saved'); assert.equal(app.result.feedback.rank, 2);
    assert.equal(app.result.shows[0].durationMs, save.args[2].steps * 20);
    app.handle.pause(); app.handle.hide(); app.handle.show(); app.frame(99999);
    assert.equal(app.result.visible, true); assert.equal(app.result.state, 'saved');
    assert.equal(calls.filter(call => call.method === 'SaveArcadeRun').length, 1);
});

test('reusing a pointer target after axis movement logs the second absolute position so server replay stays exact', async t => {
    let sent;
    const bridge = { async invokeMethodAsync(method, ...args) {
        if (method === 'BeginArcadeRun') return challenge();
        if (method === 'SaveArcadeRun') { sent = args[2]; return { saved: true, ...(await replayPayload(0, sent)) }; }
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked();
    app.pointer(500); app.key('ArrowLeft'); app.frame(0); app.frame(20); app.keyup('ArrowLeft'); app.pointer(500);
    assert.equal(app.paddle()[0] + app.paddle()[2] / 2, 500);
    finishByMissing(app, 20);
    const score = Number(app.hooks.score.textContent); await settleRanked();
    assert.equal(sent.inputs.filter(input => input.action === 'paddle' && input.value === 5000).length, 2);
    assert.equal((await replayPayload(0, sent)).score, score);
});

test('pointer centers are quantized before movement and the replay preserves the same tenths of a pixel', async t => {
    let sent;
    const bridge = { async invokeMethodAsync(method, ...args) {
        if (method === 'BeginArcadeRun') return challenge();
        if (method === 'SaveArcadeRun') { sent = args[2]; return await replayPayload(0, sent); }
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked();
    app.pointer(333.3333); assert.ok(Math.abs(app.paddle()[0] + app.paddle()[2] / 2 - 333.3) < 0.000001);
    finishByMissing(app); await settleRanked();
    assert.ok(sent.inputs.some(input => input.action === 'paddle' && input.value === 3333));
    assert.ok(sent.inputs.filter(input => input.action === 'paddle').every(input => Number.isInteger(input.value) && input.value >= 0 && input.value <= 6000));
});

test('a requested Save can finish while hidden and reopens as Gemt instead of an unusable second Save', async t => {
    let releaseSave;
    const bridge = { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return challenge();
        if (method === 'SaveArcadeRun') return await new Promise(resolve => { releaseSave = resolve; });
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app);
    assert.equal(app.result.state, 'saving');
    app.handle.hide(); releaseSave({ saved: true, score: Number(app.hooks.score.textContent), durationMs: 10000, level: 1 }); await settleRanked();
    app.handle.show(); assert.equal(app.result.state, 'saved'); assert.equal(app.hooks.save.hidden, true);
});

test('account changes and hide invalidate pending Start without automatically starting another account run', async t => {
    let releaseStart;
    const bridge = { async invokeMethodAsync() { return await new Promise(resolve => { releaseStart = resolve; }); } };
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start');
    app.handle.accountChanged(); releaseStart(challenge()); await settleRanked();
    assert.equal(app.frames.size, 0); assert.equal(app.hooks.save.hidden, true);
    assert.match(app.hooks['save-status'].textContent, /Kontoen er skiftet/);
    app.click('start'); app.handle.hide(); releaseStart(challenge(1)); await settleRanked(); app.handle.show();
    assert.equal(app.frames.size, 0); assert.equal(app.hooks.start.disabled, false);
});

test('an account change during Save prevents stale completion feedback from crossing to the new account', async t => {
    let releaseSave;
    const bridge = { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return challenge();
        if (method === 'SaveArcadeRun') return await new Promise(resolve => { releaseSave = resolve; });
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app);
    const completedDuration = app.result.shows.at(-1).durationMs;
    app.handle.accountChanged(); releaseSave({ saved: true, score: 100, durationMs: 10000, level: 1 }); await settleRanked();
    assert.equal(app.result.shows.at(-1).durationMs, completedDuration);
    assert.equal(app.hooks.save.hidden, true); assert.match(app.hooks['save-status'].textContent, /Kontoen er skiftet/);
});

test('failed or guest challenge creation falls back to local play without exposing a Save action', async t => {
    const bridge = { async invokeMethodAsync() { throw new Error('offline'); } };
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked();
    assert.equal(app.frames.size, 1); assert.equal(app.hooks.save.hidden, true);
    finishByMissing(app); assert.equal(app.hooks.save.hidden, true); assert.ok(Number(app.hooks.record.textContent) >= 0);
    assert.equal(app.result.visible, true); assert.equal(app.result.feedback.localOnly, true);
});


test('profile-name feedback permits a deliberate retry with the exact same captured replay', async t => {
    let saves = 0; const payloads = [];
    const bridge = { async invokeMethodAsync(method, ...args) {
        if (method === 'BeginArcadeRun') return challenge();
        payloads.push(args); return ++saves === 1
            ? { saved: false, needsProfileName: true, message: 'Vælg et profilnavn.' }
            : { saved: true, ...(await replayPayload(0, args[2])), rank: 7 };
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app); await settleRanked();
    assert.equal(app.result.state, 'profile'); assert.equal(saves, 1);
    app.handle.show(); app.handle.pause(); assert.equal(saves, 1);
    app.result.options.onRetry(); await settleRanked();
    assert.equal(saves, 2); assert.deepEqual(payloads[0], payloads[1]);
    assert.equal(app.result.state, 'saved'); assert.equal(app.result.feedback.rank, 7);
});

test('null or unrecognized save feedback never claims success and re-opening does not create a retry loop', async t => {
    let saves = 0;
    const bridge = { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return challenge();
        return ++saves === 1 ? null : saves === 2 ? { score: 100 } : { saved: true, score: 100, rank: 10 };
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app); await settleRanked();
    assert.equal(app.result.state, 'error'); assert.equal(saves, 1);
    app.handle.hide(); app.handle.show(); app.handle.pause(); assert.equal(saves, 1);
    app.result.options.onRetry(); await settleRanked(); assert.equal(saves, 2); assert.equal(app.result.state, 'error');
    app.result.options.onRetry(); await settleRanked(); assert.equal(saves, 3); assert.equal(app.result.state, 'saved');
});

test('the result Replay action clears feedback and starts a fresh server challenge', async t => {
    let starts = 0; let saves = 0;
    const bridge = { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return challenge(0, 'run-' + ++starts);
        saves++; return { saved: true, score: 100 };
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app); await settleRanked();
    assert.equal(app.result.visible, true); assert.equal(saves, 1);
    app.result.options.onRestart(); await settleRanked();
    assert.equal(starts, 2); assert.equal(app.result.visible, false); assert.equal(app.hooks.lives.textContent, '3'); assert.equal(app.frames.size, 1);
    app.handle.dispose(); assert.equal(app.result.disposed, true);
});


test('disposing during automatic Save discards the eventual success without touching the old result screen', async t => {
    let releaseSave;
    const bridge = { async invokeMethodAsync(method) {
        if (method === 'BeginArcadeRun') return challenge();
        return await new Promise(resolve => { releaseSave = resolve; });
    }};
    const app = await scene(t, { bridge }); app.handle.show(); app.click('start'); await settleRanked(); finishByMissing(app);
    const states = app.result.states.length; app.handle.dispose();
    releaseSave({ saved: true, score: 100, rank: 1 }); await settleRanked();
    assert.equal(app.result.disposed, true); assert.equal(app.result.visible, false); assert.equal(app.result.states.length, states);
});
