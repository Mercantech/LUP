const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const engine = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-snake-engine.js'), 'utf8');
const engineUrl = 'data:text/javascript;base64,' + Buffer.from(engine).toString('base64');
const controller = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/lup-arcade.js'), 'utf8')
    .replace("'./arcade-snake-engine.js?v=highscore-colors-20261204'", JSON.stringify(engineUrl));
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
    const directionButtons = ['up', 'down', 'left', 'right'].map(direction => button(`data-snake-direction="${direction}"`, { snakeDirection: direction }));
    root.querySelectorAll = () => directionButtons;
    const dialog = node('[data-arcade-dialog]');
    dialog.open = false;
    dialog.showModal = () => { dialog.open = true; };
    dialog.close = () => { dialog.open = false; dialog.dispatchEvent(new Event('close')); };
    const play = node('[data-arcade-play]');
    play.hidden = true;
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
    const globals = {
        window, document,
        requestAnimationFrame: callback => { frames.set(++frameId, callback); return frameId; },
        cancelAnimationFrame: id => frames.delete(id),
        MutationObserver: Observer, ResizeObserver: Observer,
        DotNet: { createJSObjectReference: value => value },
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
        handle, dialog, play, frames, observers, document, window,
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

test('a ranked result is submitted only on Save with replay inputs instead of client points or time', async t => {
    const calls = [];
    const bridge = {
        async invokeMethodAsync(method, ...args) {
            calls.push({ method, args });
            if (method === 'BeginRankedRun') return { id: 'ranked-run', seed: 42, rulesVersion: 'logo-colors-1' };
            if (method === 'SaveRankedRun') return { score: 0, durationMs: 2160, won: false };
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
    assert.equal(app.button('data-snake-save').hidden, false);
    assert.equal(calls.filter(call => call.method === 'SaveRankedRun').length, 0);
    app.click('data-snake-save');
    await settle();
    const submissions = calls.filter(call => call.method === 'SaveRankedRun');
    assert.deepEqual(submissions[0].args, ['ranked-run', { rulesVersion: 'logo-colors-1', steps: 12,
        turns: [{ step: 0, direction: 'up' }, { step: 1, direction: 'left' }] }]);
    assert.equal(app.button('data-snake-save').disabled, true);
    assert.match(app.node('[data-snake-save-status]').textContent, /er gemt/);
    app.click('data-snake-save');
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
