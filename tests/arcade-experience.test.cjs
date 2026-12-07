const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-experience.js'), 'utf8');
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');
const settle = () => new Promise(resolve => setImmediate(resolve));

class Element extends EventTarget {
    constructor() { super(); this.attributes = {}; this.textContent = ''; this.isConnected = true; this.hidden = false; }
    setAttribute(name, value) { this.attributes[name] = value; }
}

async function scene(t, { blockedStorage = false, audioSupported = true, suspended = false, remembered = 'on' } = {}) {
    const root = new Element();
    const button = new Element();
    const dialog = new Element();
    dialog.open = true;
    const view = new Element();
    const transitions = [];
    view.animate = (frames, options) => {
        let finish;
        const animation = { frames, options, cancelled: false,
            finished: new Promise(resolve => { finish = resolve; }),
            cancel() { this.cancelled = true; finish(); }, finish() { finish(); }
        };
        transitions.push(animation);
        return animation;
    };
    root.querySelector = selector => selector === '[data-arcade-sound]' ? button : selector === '[data-arcade-dialog]' ? dialog : null;
    root.contains = element => element === view || element === button || element === dialog;
    const document = new EventTarget();
    document.documentElement = { dataset: { theme: 'arcade' } };
    document.hidden = false;
    const window = new EventTarget();
    const motion = new EventTarget();
    motion.matches = false;
    window.matchMedia = () => motion;
    const contexts = [];
    const observers = [];
    const writes = [];
    const notes = [];
    const gains = [];
    class AudioContext {
        constructor() { this.state = suspended ? 'suspended' : 'running'; this.currentTime = 0; this.destination = {}; contexts.push(this); }
        resume() { this.resumeCalled = true; return new Promise(resolve => { this.releaseResume = () => { if (this.state !== 'closed') this.state = 'running'; resolve(); }; }); }
        close() { this.state = 'closed'; this.closed = true; return Promise.resolve(); }
        createOscillator() {
            const note = { frequency: { setValueAtTime(value, at) { note.frequencyValue = value; note.at = at; } },
                connect() { this.connected = true; }, disconnect() { this.connected = false; },
                start(at) { this.started = at; }, stop(at) { if (at === undefined) this.stoppedNow = true; else this.stoppedAt = at; },
                finish() { this.onended?.(); }
            };
            notes.push(note); return note;
        }
        createGain() {
            const gain = { gain: { setValueAtTime() {}, linearRampToValueAtTime() {} },
                connect() { this.connected = true; }, disconnect() { this.connected = false; }
            };
            gains.push(gain); return gain;
        }
    }
    if (audioSupported) window.AudioContext = AudioContext;
    class Observer {
        constructor(callback) { this.callback = callback; observers.push(this); }
        observe() {}
        disconnect() { this.disconnected = true; }
    }
    const globals = { window, document, MutationObserver: Observer, localStorage: {
        getItem() { if (blockedStorage) throw new Error('Storage disabled'); return remembered; },
        setItem(key, value) { if (blockedStorage) throw new Error('Storage disabled'); writes.push({ key, value }); }
    } };
    const originals = new Map(Object.keys(globals).map(key => [key, Object.getOwnPropertyDescriptor(globalThis, key)]));
    for (const [key, value] of Object.entries(globals)) Object.defineProperty(globalThis, key, { configurable: true, writable: true, value });
    const { mountArcadeExperience } = await import(moduleUrl);
    const handle = mountArcadeExperience(root);
    t.after(() => {
        handle.dispose();
        for (const [key, descriptor] of originals) {
            if (descriptor) Object.defineProperty(globalThis, key, descriptor); else delete globalThis[key];
        }
    });
    return { root, button, dialog, view, document, window, motion, contexts, observers, writes, notes, gains, transitions, handle, mountArcadeExperience,
        toggle: () => button.dispatchEvent(new Event('click')) };
}

test('a fresh visit is muted and stored preferences or play calls cannot create or resume audio', async t => {
    const app = await scene(t, { remembered: 'on' });
    assert.equal(app.button.attributes['aria-pressed'], 'false');
    assert.equal(app.button.textContent, 'Lyd: fra');
    for (const kind of ['menu', 'start', 'point', 'record', 'end']) app.handle.play(kind);
    assert.equal(app.contexts.length, 0);
    assert.equal(app.notes.length, 0);
    assert.equal(app.writes.length, 0);
});

test('only the sound button arms audio and muting stops every voice and closes the context', async t => {
    const app = await scene(t);
    app.toggle();
    assert.equal(app.contexts.length, 1);
    assert.equal(app.button.attributes['aria-pressed'], 'true');
    assert.equal(app.button.textContent, 'Lyd: til');
    assert.ok(app.notes.some(note => note.connected));
    assert.deepEqual(app.writes, [{ key: 'lup-arcade-sound-v1', value: 'on' }]);
    app.contexts[0].currentTime = 1;
    app.handle.play('record');
    assert.equal(app.notes.filter(note => note.connected).length, 4);
    app.toggle();
    assert.equal(app.button.attributes['aria-pressed'], 'false');
    assert.ok(app.contexts[0].closed);
    assert.ok(app.notes.every(note => !note.connected));
    assert.ok(app.gains.every(gain => !gain.connected));
    app.handle.play('start');
    assert.equal(app.contexts.length, 1);
    assert.equal(app.writes.at(-1).value, 'off');
});

test('resume that resolves after muting or disposal cannot start a stale cue', async t => {
    const app = await scene(t, { suspended: true });
    app.toggle();
    assert.ok(app.contexts[0].resumeCalled);
    assert.equal(app.notes.length, 0);
    app.toggle();
    app.contexts[0].releaseResume();
    await settle();
    assert.equal(app.notes.length, 0);
    assert.ok(app.contexts[0].closed);
    app.toggle();
    app.handle.dispose();
    app.contexts[1].releaseResume();
    await settle();
    assert.equal(app.notes.length, 0);
    assert.ok(app.contexts[1].closed);
});

test('bursts of score effects stay rate-limited with at most four connected voices', async t => {
    const app = await scene(t);
    app.toggle();
    app.contexts[0].currentTime = 1;
    for (let i = 0; i < 200; i++) app.handle.play('point');
    assert.equal(app.notes.length, 2, 'one toggle cue and one scoring cue');
    app.handle.play('record');
    assert.equal(app.notes.filter(note => note.connected).length, 4);
    for (const note of app.notes) note.finish();
    assert.ok(app.notes.every(note => !note.connected));
});

test('hidden dialogs, background tabs, detached roots and unsupported browsers remain silent', async t => {
    const app = await scene(t);
    app.toggle();
    const initial = app.notes.length;
    app.contexts[0].currentTime = 1;
    app.dialog.open = false; app.handle.play('start');
    app.dialog.open = true; app.document.hidden = true; app.handle.play('record');
    app.document.dispatchEvent(new Event('visibilitychange'));
    assert.ok(app.notes.every(note => !note.connected));
    app.document.hidden = false; app.root.isConnected = false; app.handle.play('end');
    assert.equal(app.notes.length, initial);
    app.root.isConnected = true; app.dialog.dispatchEvent(new Event('close'));
    assert.ok(app.notes.every(note => !note.connected));
});

test('blocked storage and missing Web Audio do not break controls', async t => {
    const app = await scene(t, { blockedStorage: true, audioSupported: false });
    assert.doesNotThrow(app.toggle);
    assert.equal(app.button.attributes['aria-pressed'], 'false');
    assert.doesNotThrow(() => app.handle.play('point'));
    assert.equal(app.contexts.length, 0);
});

test('sound still works when storage writes are blocked', async t => {
    const app = await scene(t, { blockedStorage: true });
    app.toggle();
    assert.equal(app.button.attributes['aria-pressed'], 'true');
    assert.equal(app.contexts.length, 1);
    app.toggle();
    assert.equal(app.button.attributes['aria-pressed'], 'false');
});

test('leaving the theme stops audio and animations and requires a fresh explicit opt-in', async t => {
    const app = await scene(t);
    app.toggle(); app.handle.transition(app.view);
    assert.equal(app.transitions.length, 1);
    app.document.documentElement.dataset.theme = 'christmas'; app.observers[0].callback();
    assert.ok(app.contexts[0].closed);
    assert.ok(app.transitions[0].cancelled);
    assert.equal(app.button.attributes['aria-pressed'], 'false');
    app.document.documentElement.dataset.theme = 'arcade';
    app.handle.play('menu');
    assert.equal(app.contexts.length, 1);
    app.toggle();
    assert.equal(app.contexts.length, 2);
});

test('transitions are short, scoped, cancelled on replacement and omitted for reduced motion', async t => {
    const app = await scene(t);
    app.handle.transition(new Element());
    assert.equal(app.transitions.length, 0);
    app.handle.transition(app.view);
    assert.equal(app.transitions[0].options.duration, 120);
    assert.equal(app.transitions[0].options.easing, 'steps(3, end)');
    app.handle.transition(app.view);
    assert.ok(app.transitions[0].cancelled);
    app.motion.matches = true; app.motion.dispatchEvent(new Event('change'));
    assert.ok(app.transitions[1].cancelled);
    app.handle.transition(app.view);
    assert.equal(app.transitions.length, 2);
    app.motion.matches = false; app.view.hidden = true; app.handle.transition(app.view);
    assert.equal(app.transitions.length, 2);
});

test('one mounted instance owns the button and disposal is complete and idempotent', async t => {
    const app = await scene(t);
    assert.equal(app.mountArcadeExperience(app.root), app.handle);
    app.toggle(); app.handle.transition(app.view); app.handle.dispose(); app.handle.dispose();
    assert.ok(app.contexts[0].closed);
    assert.ok(app.transitions[0].cancelled);
    assert.ok(app.observers[0].disconnected);
    app.toggle(); app.handle.play('start'); app.handle.transition(app.view);
    assert.equal(app.contexts.length, 1);
    assert.equal(app.transitions.length, 1);
});
