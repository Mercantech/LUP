const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { setMaxListeners } = require('node:events');

const engine = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-snake-engine.js'), 'utf8');
const engineUrl = 'data:text/javascript;base64,' + Buffer.from(engine).toString('base64');
const gameMocksUrl = 'data:text/javascript;base64,' + Buffer.from(`
    export function mountLogoStack(root, bridge) { return globalThis.arcadeGameMocks.mount('stack', root, bridge); }
    export function mountPixelBreaker(root, bridge) { return globalThis.arcadeGameMocks.mount('breaker', root, bridge); }
    export function mountArcadeResult(section, options) { return globalThis.arcadeGameMocks.result(section, options); }
    export function mountArcadeExperience(root) { return globalThis.arcadeGameMocks.experience(root); }
`).toString('base64');
const controller = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/lup-arcade.js'), 'utf8')
    .replace("'./arcade-snake-engine.js?v=highscore-colors-20261204'", JSON.stringify(engineUrl))
    .replace("'./lup-logo-stack.js?v=arcade-finish-20261207'", JSON.stringify(gameMocksUrl))
    .replace("'./lup-pixel-breaker.js?v=arcade-finish-20261207'", JSON.stringify(gameMocksUrl))
    .replace("'./arcade-result.js?v=arcade-finish-20261207'", JSON.stringify(gameMocksUrl))
    .replace("'./arcade-experience.js?v=arcade-finish-20261207'", JSON.stringify(gameMocksUrl));
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(controller).toString('base64');

class Element extends EventTarget {
    constructor(attributes = {}) {
        super();
        this.attributes = attributes;
        this.dataset = {};
        this.hidden = false;
        this.disabled = false;
        this.textContent = '';
        this.isConnected = true;
    }
    hasAttribute(name) { return name in this.attributes; }
    setAttribute(name, value) { this.attributes[name] = value; }
    closest(selector) { return (selector === 'button' && this.button) || (selector === 'a[href]' && this.link) ? this : null; }
    focus() { this.focused = true; }
    scrollIntoView(options) { this.scrollOptions = options; }
}

async function scene(t, blockedStorage = false, bridge = null) {
    const root = new Element();
    const nodes = new Map();
    const node = selector => {
        if (!nodes.has(selector)) nodes.set(selector, new Element());
        return nodes.get(selector);
    };
    root.querySelector = node;
    root.contains = element => [...nodes.values()].includes(element);
    const buttons = new Map();
    function button(hook, dataset = {}) {
        const element = node(`[${hook}]`);
        element.button = true;
        element.attributes[hook] = '';
        element.dataset = dataset;
        buttons.set(hook, element);
        return element;
    }
    for (const hook of ['data-arcade-open', 'data-arcade-close', 'data-arcade-back', 'data-snake-start', 'data-snake-pause', 'data-snake-restart', 'data-snake-save']) button(hook);
    const snake = button('data-arcade-game="snake"', { arcadeGame: 'snake' });
    button('data-arcade-game="stack"', { arcadeGame: 'stack' });
    button('data-arcade-game="breaker"', { arcadeGame: 'breaker' });
    const directionButtons = ['up', 'down', 'left', 'right'].map(direction => button(`data-snake-direction="${direction}"`, { snakeDirection: direction }));
    root.querySelectorAll = () => directionButtons;
    const dialog = node('[data-arcade-dialog]');
    dialog.open = false;
    dialog.showModal = () => { dialog.open = true; };
    dialog.close = () => { dialog.open = false; dialog.dispatchEvent(new Event('close')); };
    const plays = Object.fromEntries(['snake', 'stack', 'breaker'].map(id => {
        const view = node(`[data-arcade-play="${id}"]`);
        view.hidden = true;
        return [id, view];
    }));
    const play = plays.snake;
    for (const id of ['snake', 'stack', 'breaker']) {
        node('[data-' + id + '-highscores]').querySelector = selector => node('[data-' + id + '-highscores] ' + selector);
    }
    const canvas = node('[data-snake-board]');
    canvas.getBoundingClientRect = () => ({ width: 400, height: 400 });
    canvas.setPointerCapture = () => {};
    canvas.getContext = () => Object.fromEntries(['setTransform', 'fillRect', 'beginPath', 'moveTo', 'lineTo', 'stroke', 'strokeRect', 'save', 'translate', 'scale', 'fill', 'restore'].map(name => [name, () => {}]));
    const document = new EventTarget();
    document.documentElement = { dataset: { theme: 'arcade' } };
    document.hidden = false;
    const window = new EventTarget();
    window.devicePixelRatio = 1;
    const frames = new Map();
    const observers = [];
    let frameId = 0;
    class Observer {
        constructor(callback) { this.callback = callback; observers.push(this); }
        observe() {}
        disconnect() { this.disconnected = true; }
    }
    const gameControllers = {};
    let resultOptions;
    const resultView = {
        summary: null, feedback: null, visible: false, savingCount: 0,
        show(summary) { this.summary = summary; this.visible = true; },
        saving() { this.savingCount++; },
        complete(feedback) { this.feedback = feedback; },
        hide() { this.visible = false; },
        reset() { this.visible = false; this.feedback = null; this.summary = null; },
        dispose() { this.disposed = true; }
    };
    const experience = { cues: [], transitions: [],
        play(kind) { this.cues.push(kind); }, transition(view) { this.transitions.push(view); },
        dispose() { this.disposed = true; } };
    const globals = {
        window, document,
        // The hub owns a fixed set of more than ten DOM listeners on one lifetime signal.
        AbortController: class extends AbortController {
            constructor() { super(); setMaxListeners(30, this.signal); }
        },
        arcadeGameMocks: {
            result(section, options) {
                assert.equal(section, play);
                resultOptions = options;
                return resultView;
            },
            experience(mountedRoot) { assert.equal(mountedRoot, root); return experience; },
            mount(id, mountedRoot, mountedBridge) {
                assert.equal(mountedRoot, root);
                assert.equal(mountedBridge, bridge);
                return gameControllers[id] = {
                    shows: 0, hides: 0, pauses: 0, accountChanges: 0, disposed: false,
                    show() { this.shows++; },
                    hide() { this.hides++; },
                    pause() { this.pauses++; },
                    accountChanged() { this.accountChanges++; },
                    dispose() { this.disposed = true; }
                };
            }
        },
        requestAnimationFrame: callback => { frames.set(++frameId, callback); return frameId; },
        cancelAnimationFrame: id => frames.delete(id),
        MutationObserver: Observer, ResizeObserver: Observer,
        DotNet: { createJSObjectReference() { throw new Error('Blazor already wraps the returned controller reference.'); } },
        fetch: () => new Promise(() => {}),
        localStorage: {
            getItem() { if (blockedStorage) throw new Error('Blocked'); return null; },
            setItem() { if (blockedStorage) throw new Error('Blocked'); }
        }
    };
    const originals = new Map(Object.keys(globals).map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
    for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
    const { mount } = await import(moduleUrl);
    const handle = mount(root, bridge);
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
        root.dispatchEvent(event);
    }
    return {
        root, handle, dialog, play, plays, gameControllers, resultView, experience, frames, observers, document, window,
        resultOptions: () => resultOptions,
        status: () => node('[data-snake-status]').textContent,
        node,
        button: hook => buttons.get(hook),
        click: hook => click(buttons.get(hook)),
        followLink(href) {
            const link = node(`a[href="${href}"]`);
            link.link = true;
            click(link);
        },
        key(key) {
            const event = new Event('keydown', { cancelable: true });
            Object.defineProperties(event, { key: { value: key }, code: { value: key }, target: { value: canvas } });
            dialog.dispatchEvent(event);
            return event;
        },
        openSnake() { click(buttons.get('data-arcade-open')); click(snake); },
        frame(time) {
            const callbacks = [...frames.values()];
            frames.clear();
            callbacks.forEach(callback => callback(time));
        }
    };
}

test('Snake only runs after Start and closing, hiding or changing theme pauses and cleans up', async t => {
    const app = await scene(t);
    app.openSnake();
    assert.equal(app.dialog.open, true);
    assert.equal(app.frames.size, 0);
    app.click('data-snake-start');
    assert.equal(app.frames.size, 1);
    app.frame(16);
    app.frame(166);
    app.click('data-arcade-close');
    assert.equal(app.dialog.open, false);
    assert.equal(app.frames.size, 0);
    app.openSnake();
    assert.match(app.status(), /Pause/);
    app.click('data-snake-pause');
    assert.equal(app.frames.size, 1);
    app.document.hidden = true;
    app.document.dispatchEvent(new Event('visibilitychange'));
    assert.equal(app.frames.size, 0);
    app.document.hidden = false;
    app.click('data-snake-pause');
    app.document.documentElement.dataset.theme = 'light';
    app.observers[0].callback();
    assert.equal(app.dialog.open, false);
    assert.equal(app.frames.size, 0);
    app.handle.dispose();
    assert.ok(app.observers.every(observer => observer.disconnected));
});

test('the logo challenge explains a small start and shows the required growth before play', async t => {
    const app = await scene(t);
    app.openSnake();
    assert.equal(app.node('[data-snake-length]').textContent, '3');
    assert.equal(app.node('[data-snake-goal]').textContent, '72');
    assert.equal(app.node('[data-snake-phase]').textContent, '1 · Voks');
    assert.equal(app.node('[data-snake-progress]').value, 3);
    assert.equal(app.node('[data-snake-progress]').max, 72);
    assert.match(app.status(), /Start med 3 felter/);
    assert.match(app.status(), /72 felter/);
    assert.equal(app.frames.size, 0);
    app.click('data-snake-start');
    assert.match(app.status(), /69 felter til den rigtige længde/);
});

test('Hitting the wall exposes a working restart and returning to the chooser stops play', async t => {
    const app = await scene(t);
    app.openSnake();
    app.click('data-snake-start');
    for (let time = 16; time < 4000; time += 150) app.frame(time);
    assert.match(app.status(), /Spillet er slut/);
    assert.equal(app.frames.size, 0);
    assert.equal(app.button('data-snake-restart').hidden, false);
    app.click('data-snake-restart');
    assert.match(app.status(), /Spillet kører/);
    assert.equal(app.frames.size, 1);
    app.click('data-arcade-back');
    assert.equal(app.play.hidden, true);
    assert.equal(app.frames.size, 0);
});

test('Blocked local storage does not prevent playing or pausing', async t => {
    const app = await scene(t, true);
    app.openSnake();
    app.click('data-snake-start');
    assert.match(app.status(), /Spillet kører/);
    app.window.dispatchEvent(new Event('blur'));
    assert.match(app.status(), /Pause/);
    assert.equal(app.frames.size, 0);
});

const settle = () => new Promise(resolve => setImmediate(resolve));

test('a ranked result is saved automatically once with replay inputs instead of client points or time', async t => {
    const calls = [];
    const bridge = {
        async invokeMethodAsync(method, ...args) {
            calls.push({ method, args });
            if (method === 'BeginRankedRun') return { id: 'ranked-run', seed: 42, rulesVersion: 'logo-colors-1' };
            if (method === 'SaveRankedRun') return { saved: true, score: 0, durationMs: 2160, rank: 12, newBest: true };
        }
    };
    const app = await scene(t, false, bridge);
    app.openSnake();
    app.click('data-snake-start');
    assert.equal(app.frames.size, 0, 'wait for the server seed before moving');
    await settle();
    assert.equal(app.frames.size, 1);
    app.key('ArrowUp');
    app.frame(16);
    app.frame(196);
    app.key('ArrowLeft');
    for (let time = 376; time < 4000; time += 180) app.frame(time);
    assert.match(app.status(), /Spillet er slut/);
    assert.equal(app.node('[data-snake-time]').textContent, '0:02');
    assert.equal(app.button('data-snake-save').hidden, true);
    assert.equal(calls.filter(call => call.method === 'SaveRankedRun').length, 1);
    await settle();
    const submissions = calls.filter(call => call.method === 'SaveRankedRun');
    assert.deepEqual(submissions[0].args, ['ranked-run', { rulesVersion: 'logo-colors-1', steps: 12,
        turns: [{ step: 0, direction: 'up' }, { step: 1, direction: 'left' }] }]);
    assert.equal(app.button('data-snake-save').disabled, true);
    assert.match(app.node('[data-snake-save-status]').textContent, /er gemt/);
    assert.equal(app.resultView.feedback.saved, true);
    assert.equal(app.resultView.feedback.rank, 12);
    assert.equal(app.resultView.summary.durationMs, 2160);
    assert.equal(app.key('ArrowDown').defaultPrevented, false, 'terminal views keep ordinary keyboard scrolling');
    app.click('data-arcade-back');
    app.click('data-arcade-game="snake"');
    await settle();
    assert.equal(calls.filter(call => call.method === 'SaveRankedRun').length, 1);
    app.handle.accountChanged();
    assert.equal(app.button('data-snake-save').hidden, true);
});

test('closing or switching account while a ranked start is pending cannot start a stale game', async t => {
    const pending = [];
    const app = await scene(t, false, {
        invokeMethodAsync(method) {
            if (method === 'BeginRankedRun') return new Promise(resolve => pending.push(resolve));
            return Promise.resolve();
        }
    });
    app.openSnake();
    app.click('data-snake-start');
    app.click('data-arcade-close');
    pending.shift()({ id: 'closed', seed: 42, rulesVersion: 'logo-colors-1' });
    await settle();
    assert.equal(app.frames.size, 0);
    app.openSnake();
    app.click('data-snake-start');
    app.handle.accountChanged();
    pending.shift()({ id: 'old-account', seed: 42, rulesVersion: 'logo-colors-1' });
    await settle();
    assert.equal(app.frames.size, 0);
    assert.equal(app.button('data-snake-save').hidden, true);
    assert.equal(app.button('data-snake-start').disabled, false);
});

test('a failed highscore connection still permits local play without publishing controls', async t => {
    const app = await scene(t, false, {
        invokeMethodAsync(method) {
            return method === 'BeginRankedRun' ? Promise.reject(new Error('Offline')) : Promise.resolve();
        }
    });
    app.openSnake();
    app.click('data-snake-start');
    await settle();
    assert.equal(app.frames.size, 1);
    for (let time = 16; time < 4000; time += 180) app.frame(time);
    assert.match(app.status(), /Spillet er slut/);
    assert.equal(app.button('data-snake-save').hidden, true);
});

test('following a profile or login link closes the modal so the destination remains usable', async t => {
    const app = await scene(t);
    app.openSnake();
    app.click('data-snake-start');
    app.followLink('/profile');
    assert.equal(app.dialog.open, false);
    assert.equal(app.frames.size, 0);
    app.openSnake();
    app.followLink('/login');
    assert.equal(app.dialog.open, false);
});

test('the game chooser opens one view at a time and preserves a paused Snake when switching games', async t => {
    const app = await scene(t);
    app.openSnake();
    app.click('data-snake-start');
    assert.equal(app.frames.size, 1);
    app.click('data-arcade-back');
    assert.equal(app.frames.size, 0);
    app.dialog.scrollTop = 900;
    app.click('data-arcade-game="stack"');
    assert.equal(app.dialog.scrollTop, 0);
    assert.equal(app.plays.stack.hidden, false);
    assert.equal(app.plays.snake.hidden, true);
    assert.equal(app.plays.breaker.hidden, true);
    assert.equal(app.gameControllers.stack.shows, 1);
    assert.equal(app.node('[data-snake-highscores]').hidden, true);
    assert.equal(app.node('[data-stack-highscores]').hidden, false);
    assert.equal(app.node('[data-breaker-highscores]').hidden, true);
    const priorStackHides = app.gameControllers.stack.hides;
    app.click('data-arcade-back');
    assert.ok(app.gameControllers.stack.hides > priorStackHides);
    assert.equal(app.node('[data-arcade-game="stack"]').focused, true);
    assert.deepEqual(app.node('[data-arcade-game="stack"]').scrollOptions, { block: 'nearest' });
    assert.ok(Object.values(app.plays).every(view => view.hidden));
    app.click('data-arcade-game="breaker"');
    assert.equal(app.plays.breaker.hidden, false);
    assert.equal(app.gameControllers.breaker.shows, 1);
    assert.equal(app.plays.stack.hidden, true);
    app.click('data-arcade-back');
    app.click('data-arcade-game="snake"');
    assert.match(app.status(), /Pause/);
    assert.equal(app.node('[data-snake-highscores]').hidden, false);
    assert.equal(app.frames.size, 0, 'returning to Snake does not start it automatically');
});

test('closing, leaving the theme and disposal stop all game controllers', async t => {
    const app = await scene(t);
    app.click('data-arcade-open');
    app.click('data-arcade-game="breaker"');
    const priorHides = app.gameControllers.breaker.hides;
    app.click('data-arcade-close');
    assert.equal(app.dialog.open, false);
    assert.ok(app.gameControllers.breaker.hides > priorHides);
    app.click('data-arcade-open');
    app.click('data-arcade-game="stack"');
    app.document.documentElement.dataset.theme = 'dark';
    app.observers[0].callback();
    assert.equal(app.dialog.open, false);
    app.handle.dispose();
    assert.ok(Object.values(app.gameControllers).every(controller => controller.disposed));
});

test('a window blur pauses a selected game without hiding it or disabling its resume flow', async t => {
    const app = await scene(t);
    app.click('data-arcade-open');
    app.click('data-arcade-game="stack"');
    const controller = app.gameControllers.stack;
    const priorHides = controller.hides;
    const priorPauses = controller.pauses;
    app.window.dispatchEvent(new Event('blur'));
    assert.ok(controller.pauses > priorPauses);
    assert.equal(controller.hides, priorHides);
    assert.equal(app.plays.stack.hidden, false);
});

test('account changes invalidate both game sessions and the chooser exposes all three rankings', async t => {
    const app = await scene(t, false, { invokeMethodAsync() { return Promise.resolve(null); } });
    app.click('data-arcade-open');
    for (const id of ['snake', 'stack', 'breaker']) assert.equal(app.node(`[data-${id}-highscores]`).hidden, false);
    app.handle.accountChanged();
    assert.ok(Object.values(app.gameControllers).every(controller => controller.accountChanges === 1));
});

async function finishStraightRun(app) {
    app.openSnake();
    app.click('data-snake-start');
    await settle();
    for (let time = 16; time < 4000; time += 180) app.frame(time);
    await settle();
}

for (const malformed of [null, {}]) {
    test('an unconfirmed autosave offers retry without resubmitting on return: ' + JSON.stringify(malformed), async t => {
        let saves = 0;
        const app = await scene(t, false, {
            async invokeMethodAsync(method) {
                if (method === 'BeginRankedRun') return { id: 'ranked', seed: 42, rulesVersion: 'logo-colors-1' };
                if (method === 'SaveRankedRun') { saves++; return malformed; }
            }
        });
        await finishStraightRun(app);
        assert.equal(saves, 1);
        assert.equal(app.resultView.feedback.saved, false);
        assert.match(app.resultView.feedback.message, /kunne ikke gemmes/);
        app.click('data-arcade-back');
        app.click('data-arcade-game="snake"');
        await settle();
        assert.equal(saves, 1);
        assert.equal(app.resultView.visible, true);
    });
}

test('a missing-profile autosave can retry the identical finished replay after choosing a name', async t => {
    const submissions = [];
    const app = await scene(t, false, {
        async invokeMethodAsync(method, ...args) {
            if (method === 'BeginRankedRun') return { id: 'ranked', seed: 42, rulesVersion: 'logo-colors-1' };
            if (method === 'SaveRankedRun') {
                submissions.push(args);
                return submissions.length === 1
                    ? { saved: false, needsProfileName: true, message: 'Vælg et profilnavn.' }
                    : { saved: true, score: 0, durationMs: 1800, rank: 14, newBest: true };
            }
        }
    });
    await finishStraightRun(app);
    assert.equal(app.resultView.feedback.needsProfileName, true);
    await app.resultOptions().onRetry();
    assert.equal(submissions.length, 2);
    assert.deepEqual(submissions[0], submissions[1]);
    assert.equal(app.resultView.feedback.saved, true);
    assert.equal(app.resultView.feedback.rank, 14);
});

test('closing the hub during autosave preserves completion and reopening does not save again', async t => {
    let finish;
    let saves = 0;
    const app = await scene(t, false, {
        invokeMethodAsync(method) {
            if (method === 'BeginRankedRun') return Promise.resolve({ id: 'ranked', seed: 42, rulesVersion: 'logo-colors-1' });
            if (method === 'SaveRankedRun') { saves++; return new Promise(resolve => { finish = resolve; }); }
            return Promise.resolve();
        }
    });
    await finishStraightRun(app);
    assert.equal(saves, 1);
    app.click('data-arcade-close');
    finish({ saved: true, score: 0, durationMs: 1800, rank: 5, newBest: false });
    await settle();
    assert.equal(app.resultView.visible, false);
    assert.equal(app.resultView.feedback.saved, true);
    app.openSnake();
    await settle();
    assert.equal(app.resultView.visible, true);
    assert.equal(app.resultView.feedback.rank, 5);
    assert.equal(saves, 1);
});

test('an old autosave response cannot follow the player into another account or a restarted run', async t => {
    let finish;
    const app = await scene(t, false, {
        invokeMethodAsync(method) {
            if (method === 'BeginRankedRun') return Promise.resolve({ id: 'ranked', seed: 42, rulesVersion: 'logo-colors-1' });
            if (method === 'SaveRankedRun') return new Promise(resolve => { finish = resolve; });
            return Promise.resolve();
        }
    });
    await finishStraightRun(app);
    app.handle.accountChanged();
    finish({ saved: true, score: 0, durationMs: 1800, rank: 1, newBest: true });
    await settle();
    assert.equal(app.resultView.feedback, null);
    assert.equal(app.resultView.visible, false);
    await app.resultOptions().onRetry();
    assert.equal(app.resultView.feedback, null);
});

test('a highscore action opens the selected board and a deep link opens the chooser once', async t => {
    const calls = [];
    const app = await scene(t, false, { async invokeMethodAsync(...args) { calls.push(args); } });
    app.handle.openFromLink();
    assert.equal(app.dialog.open, true);
    app.click('data-arcade-game="stack"');
    const event = new Event('arcade:highscores');
    Object.defineProperty(event, 'detail', { value: { game: 'stack' } });
    app.root.dispatchEvent(event);
    assert.equal(app.node('[data-stack-highscores]').open, true);
    assert.deepEqual(app.node('[data-stack-highscores]').scrollOptions, { block: 'start' });
    assert.ok(calls.some(args => args[0] === 'RefreshArcadeLeaderboard' && args[1] === 'stack'));
    app.click('data-arcade-close');
    assert.equal(app.dialog.open, false);
    app.document.documentElement.dataset.theme = 'christmas';
    app.handle.openFromLink();
    assert.equal(app.dialog.open, false);
});
