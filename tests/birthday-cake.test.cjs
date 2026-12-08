const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { setMaxListeners } = require('node:events');
const engine = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/birthday-cake-engine.js'), 'utf8');
const engineUrl = 'data:text/javascript;base64,' + Buffer.from(engine).toString('base64');
const resultSource = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-result.js'), 'utf8');
const resultUrl = 'data:text/javascript;base64,' + Buffer.from(resultSource).toString('base64');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/birthday-cake.js'), 'utf8')
    .replace("'./birthday-cake-engine.js?v=cake-highscore-20261208'", JSON.stringify(engineUrl))
    .replace("'./arcade-result.js?v=cake-highscore-20261208'", JSON.stringify(resultUrl));
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');
const NativeAbortController = globalThis.AbortController;
class Element extends EventTarget {
    constructor(name) { super(); this.attributes = new Map(); this.dataset = {}; this.name = name; this.hidden = false; this.disabled = false; this.textContent = ''; this.isConnected = true; this.style = {}; }
    setAttribute(name, value) { this.attributes.set(name, value); }
    removeAttribute(name) { this.attributes.delete(name); }
    getAttribute(name) { return this.attributes.get(name) ?? null; }
    focus() { this.focused = true; if (globalThis.document) globalThis.document.activeElement = this; }
    closest(selector) { if (selector === 'dialog') return this.name === 'dialog' ? this : null; return selector === 'button' && !['board', 'dialog'].includes(this.name) ? this : null; }
    getBoundingClientRect() { return { width: 300, height: 480 }; }
}
const settle = () => new Promise(resolve => setImmediate(resolve));
async function scene(t, { storageBlocked = false, noCanvas = false, fullscreen = 'unsupported', asynchronousClose = false, bridge = null, withResult = false } = {}) {
    const root = new Element('root'), nodes = new Map(), resultNodes = new Map();
    const resultPanel = withResult ? new Element('result-panel') : null;
    if (resultPanel) { resultPanel.hidden = true; resultPanel.dataset = { resultAuthenticated: 'true', resultPreview: 'false' };
        resultPanel.querySelector = selector => { const name = selector.slice('[data-result-'.length, -1); if (!resultNodes.has(name)) resultNodes.set(name, new Element('result-' + name)); return resultNodes.get(name); }; }
    const resultNode = name => resultPanel?.querySelector('[data-result-' + name + ']');
    root.querySelector = selector => { if (selector === '[data-arcade-result]') return resultPanel; const name = selector.slice('[data-cake-'.length, -1); if (!nodes.has(name)) nodes.set(name, new Element(name)); return nodes.get(name); };
    const node = name => root.querySelector('[data-cake-' + name + ']');
    const topLayer = [];
    const promote = element => { const at = topLayer.indexOf(element); if (at >= 0) topLayer.splice(at, 1); topLayer.push(element); };
    const remove = element => { const at = topLayer.indexOf(element); if (at >= 0) topLayer.splice(at, 1); };
    const dialog = node('dialog'); dialog.open = false; dialog.querySelector = root.querySelector;
    dialog.contains = element => [...nodes.values()].includes(element);
    dialog.showModal = () => { dialog.open = true; promote(dialog); node('close').focus(); };
    dialog.close = () => { dialog.open = false; remove(dialog); if (asynchronousClose) queueMicrotask(() => dialog.dispatchEvent(new Event('close'))); else dialog.dispatchEvent(new Event('close')); };
    const context = new Proxy({}, { get: (target, key) => key in target ? target[key] : () => {} });
    node('board').getContext = () => noCanvas ? null : context;
    const document = new EventTarget(); document.hidden = false; document.documentElement = { dataset: { theme: 'birthday' } };
    document.fullscreenElement = null; document.querySelector = () => root;
    let fullscreenRequests = 0, fullscreenExits = 0, resolveFullscreen;
    document.exitFullscreen = async () => { fullscreenExits++; document.fullscreenElement = null; document.dispatchEvent(new Event('fullscreenchange')); };
    if (fullscreen !== 'unsupported') root.requestFullscreen = () => {
        fullscreenRequests++;
        if (fullscreen === 'reject') return Promise.reject(new Error('Unavailable'));
        if (fullscreen === 'pending') return new Promise(resolve => { resolveFullscreen = () => { document.fullscreenElement = root; promote(root); document.dispatchEvent(new Event('fullscreenchange')); resolve(); }; });
        document.fullscreenElement = root; document.dispatchEvent(new Event('fullscreenchange')); return Promise.resolve();
    };
    const window = new EventTarget(); window.devicePixelRatio = 1;
    let nextFrame = 0; const frames = new Map(), observers = [], stored = new Map();
    class Observer { constructor(callback) { this.callback = callback; observers.push(this); } observe() {} disconnect() { this.disconnected = true; } }
    class QuietAbortController extends NativeAbortController { constructor() { super(); setMaxListeners(0, this.signal); } }
    const globals = { document, window, DotNet: { createJSObjectReference() { throw Error('Blazor already wraps IJSObjectReference return values'); } },
        AbortController: QuietAbortController, MutationObserver: Observer, ResizeObserver: Observer,
        requestAnimationFrame: callback => { frames.set(++nextFrame, callback); return nextFrame; }, cancelAnimationFrame: id => frames.delete(id),
        localStorage: { getItem(key) { if (storageBlocked) throw Error('Blocked'); return stored.get(key) ?? null; }, setItem(key, value) { if (storageBlocked) throw Error('Blocked'); stored.set(key, value); } } };
    const originals = new Map(Object.keys(globals).map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
    for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
    const { mount } = await import(moduleUrl); const handle = mount(root, bridge);
    t.after(() => { handle.dispose(); for (const [key, original] of originals) { if (original) Object.defineProperty(globalThis, key, original); else delete globalThis[key]; } });
    const click = name => { const element = node(name); if (!element.disabled) element.dispatchEvent(new Event('click')); };
    const key = (key, target = node('board'), options = {}) => { const event = new Event('keydown', { cancelable: true }); Object.defineProperties(event, { key: { value: key }, code: { value: key === ' ' ? 'Space' : key }, target: { value: target }, repeat: { value: false }, ...Object.fromEntries(Object.entries(options).map(([name,value]) => [name,{value}])) }); dialog.dispatchEvent(event); return event; };
    const frame = time => { const entry = frames.entries().next().value; if (!entry) return; frames.delete(entry[0]); entry[1](time); };
    return { root, nodes, node, resultNode, resultPanel, dialog, document, window, handle, click, key, frame, frames, observers, stored, topLayer,
        fullscreenRequests: () => fullscreenRequests, fullscreenExits: () => fullscreenExits, resolveFullscreen: () => resolveFullscreen?.() };
}

test('mount returns a plain callable controller without manual DotNet wrapping', async t => {
    const app = await scene(t); assert.equal(typeof app.handle.open, 'function'); assert.equal(typeof app.handle.dispose, 'function');
    app.handle.open(); assert.equal(app.dialog.open, true); app.handle.dispose(); assert.equal(app.dialog.open, false);
});

test('the launcher opens a modal white-game surface but motion waits for Start', async t => {
    const app = await scene(t); assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0);
    app.click('open'); assert.equal(app.dialog.open, true); assert.equal(app.frames.size, 0); assert.equal(app.node('overlay').hidden, false);
    app.click('start'); assert.equal(app.frames.size, 1); assert.equal(app.node('overlay').hidden, true); assert.equal(app.node('drop').disabled, false);
    app.click('start'); assert.equal(app.frames.size, 1, 'never starts a second loop');
});
test('drop, miss, local record and replay work without a server or timer', async t => {
    const app = await scene(t); app.click('open'); app.click('start'); app.click('drop');
    assert.equal(app.node('layers').textContent, '1'); assert.equal(app.node('score').textContent, '10'); assert.equal(app.node('best').textContent, '10');
    app.click('drop'); assert.equal(app.node('overlay').hidden, false); assert.match(app.node('title').textContent, /ved siden/); assert.equal(app.node('drop').disabled, true);
    for (let time = 0; time <= 1400; time += 100) app.frame(time);
    assert.equal(app.frames.size, 0, 'miss animation stops after its bounded tail');
    assert.ok(app.stored.size > 0);
    app.click('start'); assert.equal(app.node('layers').textContent, '0'); assert.equal(app.node('score').textContent, '0'); assert.equal(app.node('best').textContent, '10'); assert.equal(app.frames.size, 1);
});
test('pause, blur and hidden tabs stop animation and require a deliberate resume', async t => {
    const app = await scene(t); app.click('open'); app.click('start'); app.frame(0); app.frame(100);
    app.click('pause'); assert.equal(app.frames.size, 0); assert.match(app.node('title').textContent, /pause/); assert.equal(app.node('drop').disabled, true);
    app.click('pause'); assert.equal(app.frames.size, 1);
    app.window.dispatchEvent(new Event('blur')); assert.equal(app.frames.size, 0);
    app.click('start'); assert.equal(app.frames.size, 1);
    app.document.hidden = true; app.document.dispatchEvent(new Event('visibilitychange')); assert.equal(app.frames.size, 0);
    app.document.hidden = false; app.document.dispatchEvent(new Event('visibilitychange')); assert.equal(app.frames.size, 0);
});
test('space drops one layer, P pauses, and button key events keep native activation', async t => {
    const app = await scene(t); app.click('open'); app.click('start');
    assert.equal(app.key(' ', app.node('drop')).defaultPrevented, false); assert.equal(app.node('layers').textContent, '0');
    assert.equal(app.key(' ').defaultPrevented, true); assert.equal(app.node('layers').textContent, '1');
    app.key('p'); assert.equal(app.frames.size, 0); app.key('p'); assert.equal(app.frames.size, 1);
    app.key('Escape'); assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0);
});
test('closing and changing the theme stop every loop and preserve a paused round', async t => {
    const app = await scene(t); app.click('open'); app.click('start'); app.click('drop'); app.click('close');
    assert.equal(app.frames.size, 0); app.click('open'); assert.match(app.node('title').textContent, /pause/); assert.equal(app.frames.size, 0);
    app.click('start'); app.document.documentElement.dataset.theme = 'dark'; app.observers[1].callback();
    assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0); app.click('open'); assert.equal(app.dialog.open, false);
});
test('unsupported fullscreen, blocked storage and canvas failure degrade gracefully', async t => {
    const app = await scene(t, { storageBlocked: true, noCanvas: true }); app.click('open'); app.click('start');
    assert.equal(app.dialog.open, true); assert.equal(app.node('start').disabled, true); assert.equal(app.frames.size, 0); assert.match(app.node('message').textContent, /browser/);
});
test('a rejected fullscreen request leaves the viewport modal playable', async t => {
    const app = await scene(t, { fullscreen: 'reject' }); app.click('open'); await settle(); app.click('start');
    assert.equal(app.fullscreenRequests(), 1); assert.equal(app.dialog.open, true); assert.equal(app.frames.size, 1);
});
test('owned fullscreen exits on Close while an existing other fullscreen is preserved', async t => {
    const app = await scene(t, { fullscreen: 'allow' }); app.click('open'); await settle();
    assert.equal(app.document.fullscreenElement, app.root); app.click('close'); await settle(); assert.equal(app.fullscreenExits(), 1);
    app.document.fullscreenElement = new Element('other'); app.click('open'); await settle(); app.click('close');
    assert.equal(app.fullscreenRequests(), 1); assert.equal(app.fullscreenExits(), 1);
});
test('a fullscreen request resolving after Close exits again and never revives the game', async t => {
    const app = await scene(t, { fullscreen: 'pending' }); app.click('open'); app.click('close'); app.resolveFullscreen(); await settle();
    assert.equal(app.fullscreenExits(), 1); assert.equal(app.document.fullscreenElement, null); assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0);
});
test('exiting owned fullscreen closes the game and disposal aborts all callbacks', async t => {
    const app = await scene(t, { fullscreen: 'allow' }); app.click('open'); await settle(); app.click('start');
    app.document.fullscreenElement = null; app.document.dispatchEvent(new Event('fullscreenchange'));
    assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0);
    app.handle.dispose(); app.click('open'); app.window.dispatchEvent(new Event('resize')); assert.equal(app.dialog.open, false);
    assert.ok(app.observers.every(observer => observer.disconnected));
});

test('blocked local storage still permits scoring and pointer input ignores secondary touches', async t => {
    const app = await scene(t, { storageBlocked: true }); app.click('open'); app.click('start');
    const secondary = new Event('pointerdown', { cancelable: true }); Object.defineProperties(secondary, { isPrimary: { value: false }, button: { value: 0 } });
    app.node('board').dispatchEvent(secondary); assert.equal(app.node('layers').textContent, '0');
    const primary = new Event('pointerdown', { cancelable: true }); Object.defineProperties(primary, { isPrimary: { value: true }, button: { value: 0 } });
    app.node('board').dispatchEvent(primary); assert.equal(app.node('layers').textContent, '1'); assert.equal(app.node('best').textContent, '10');
    assert.equal(primary.defaultPrevented, true);
});

test('fullscreen re-promotes the visible dialog above its wrapper without pausing or losing canvas focus', async t => {
    const app = await scene(t, { fullscreen: 'pending', asynchronousClose: true });
    app.click('open'); app.click('start'); app.frame(0); app.frame(100);
    assert.equal(app.document.activeElement, app.node('board'));
    app.resolveFullscreen(); await settle();
    assert.equal(app.document.fullscreenElement, app.root);
    assert.equal(app.topLayer.at(-1), app.dialog, 'game dialog must be painted above the fullscreen wrapper');
    assert.equal(app.dialog.open, true); assert.equal(app.node('overlay').hidden, true);
    assert.equal(app.frames.size, 1, 'internal dialog re-show must not pause the game');
    assert.equal(app.document.activeElement, app.node('board'), 'restore the input target after native modal focus changes');
    assert.equal(app.fullscreenExits(), 0, 'queued internal close must not exit fullscreen');
    app.click('close'); await settle(); assert.equal(app.fullscreenExits(), 1); assert.equal(app.frames.size, 0);
});

const rankedCake = { id: 'cake-run-1', seed: 42, rulesVersion: 'birthday-cake-1' };
const savedCake = { saved: true, score: 10, durationMs: 0, level: 1, rank: 3, message: 'Din kage er gemt på highscore.' };
test('a completed ranked cake saves automatically once using drops rather than a claimed score', async t => {
    const calls = [];
    const bridge = { async invokeMethodAsync(method, ...args) { calls.push({ method, args }); return method === 'BeginArcadeRun' ? rankedCake : method === 'SaveArcadeRun' ? savedCake : true; } };
    const app = await scene(t, { bridge, withResult: true });
    app.click('open'); app.click('start'); assert.equal(app.node('start').disabled, true); await settle();
    app.click('drop'); app.click('drop'); await settle();
    const saves = calls.filter(call => call.method === 'SaveArcadeRun');
    assert.equal(saves.length, 1);
    assert.deepEqual(saves[0].args, ['cake', rankedCake.id, { rulesVersion: 'birthday-cake-1', steps: 0, inputs: [{ step: 0, action: 'drop' }, { step: 0, action: 'drop' }] }]);
    assert.equal(app.resultPanel.hidden, false); assert.equal(app.resultNode('rank').textContent, '#3');
    assert.equal(app.resultNode('message').textContent, savedCake.message);
    app.click('drop'); app.click('open'); await settle(); assert.equal(calls.filter(call => call.method === 'SaveArcadeRun').length, 1);
});
test('active replay time uses 20ms ticks and excludes pauses and closed windows', async t => {
    let replay;
    const bridge = { async invokeMethodAsync(method, ...args) { if (method === 'BeginArcadeRun') return rankedCake; if (method === 'SaveArcadeRun') { replay = args[2]; return savedCake; } return true; } };
    const app = await scene(t, { bridge }); app.click('open'); app.click('start'); await settle();
    app.frame(0); app.frame(100); app.click('drop'); app.click('pause');
    assert.equal(app.frames.size, 0); app.frame(100000); app.click('start');
    app.frame(100000); app.frame(100100); app.click('drop'); await settle();
    assert.equal(replay.steps, 10); assert.deepEqual(replay.inputs.map(input => input.step), [5, 10]);
});
test('a failed autosave keeps the same run retryable and prevents concurrent retry writes', async t => {
    let saves = 0, resolveSave; const payloads = [];
    const bridge = { async invokeMethodAsync(method, ...args) {
        if (method === 'BeginArcadeRun') return rankedCake;
        if (method !== 'SaveArcadeRun') return true;
        saves++; payloads.push(args);
        if (saves === 1) return { saved: false, message: 'Prøv igen.' };
        return new Promise(resolve => { resolveSave = resolve; });
    } };
    const app = await scene(t, { bridge, withResult: true }); app.click('open'); app.click('start'); await settle();
    app.click('drop'); app.click('drop'); await settle(); assert.equal(app.resultNode('retry').hidden, false);
    app.resultNode('retry').dispatchEvent(new Event('click')); app.resultNode('retry').dispatchEvent(new Event('click')); await settle();
    assert.equal(saves, 2); resolveSave(savedCake); await settle();
    assert.deepEqual(payloads[0], payloads[1]); assert.equal(app.resultNode('retry').hidden, true);
});
test('closing or switching account during a pending start cannot revive or publish that round', async t => {
    let resolveBegin; const calls = [];
    const bridge = { invokeMethodAsync(method) { calls.push(method); return method === 'BeginArcadeRun' ? new Promise(resolve => { resolveBegin = resolve; }) : Promise.resolve(true); } };
    const app = await scene(t, { bridge }); app.click('open'); app.click('start'); app.click('close'); resolveBegin(rankedCake); await settle();
    assert.equal(app.dialog.open, false); assert.equal(app.frames.size, 0); assert.equal(app.node('drop').disabled, true);
    app.click('open'); app.click('start'); app.handle.accountChanged(); resolveBegin(rankedCake); await settle();
    assert.equal(app.frames.size, 0); assert.equal(calls.includes('SaveArcadeRun'), false);
});
test('a guest result stays local and highscore navigation pauses and returns to the cake', async t => {
    const calls = [];
    const bridge = { async invokeMethodAsync(method) { calls.push(method); return null; } };
    const app = await scene(t, { bridge, withResult: true }); app.resultPanel.dataset.resultAuthenticated = 'false';
    app.click('open'); app.click('start'); await settle(); app.click('drop'); app.click('drop'); await settle();
    assert.equal(calls.includes('SaveArcadeRun'), false); assert.equal(app.resultNode('login').hidden, false);
    assert.match(app.resultNode('message').textContent, /Log ind/);
    app.resultNode('highscores').dispatchEvent(new Event('click')); assert.equal(app.node('highscores').hidden, false);
    app.click('highscores-close'); assert.equal(app.node('highscores').hidden, true); assert.equal(app.resultPanel.hidden, false);
});
test('browser physics reproduce every shared server cake replay exactly', async () => {
    const api = await import(engineUrl);
    const fixtures = JSON.parse(fs.readFileSync(path.join(__dirname, 'Mercantec.Tech.Api.Tests/Fixtures/arcade-cake-replays.json'), 'utf8'));
    assert.equal(api.CAKE_RULES_VERSION, fixtures.rulesVersion);
    for (const fixture of fixtures.cases) {
        const game = api.createCakeGame({ seed: fixture.seed }); api.startCakeGame(game); let input = 0;
        for (let step = 0; step <= fixture.replay.steps; step++) {
            while (fixture.replay.inputs[input]?.step === step) { api.dropCakeLayer(game); input++; }
            if (step < fixture.replay.steps) api.stepCakeGame(game, api.CAKE_STEP_MS);
        }
        assert.equal(game.status, 'gameover', fixture.name);
        assert.deepEqual({ score: game.score, durationMs: game.elapsedMs, level: game.stacked }, fixture.expected, fixture.name);
    }
});
