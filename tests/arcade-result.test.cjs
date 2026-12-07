const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-result.js'), 'utf8');
const moduleUrl = 'data:text/javascript;base64,' + Buffer.from(source).toString('base64');
const settle = () => new Promise(resolve => setImmediate(resolve));

class Element extends EventTarget {
    hidden = false;
    disabled = false;
    textContent = '';
    value = '';
    dataset = {};
    attributes = {};
    isConnected = true;
    focus() { this.focused = true; }
    scrollIntoView() { this.scrolled = true; }
    setAttribute(name, value) { this.attributes[name] = value; }
    removeAttribute(name) { delete this.attributes[name]; }
}

async function scene(t, { authenticated = true, preview = false, bridge = null, onRetry = () => {}, onRestart = () => {} } = {}) {
    const originalDocument = Object.getOwnPropertyDescriptor(globalThis, 'document');
    const originalCustom = Object.getOwnPropertyDescriptor(globalThis, 'CustomEvent');
    globalThis.document = { hidden: false };
    globalThis.CustomEvent = class extends Event {
        constructor(type, options = {}) { super(type, options); this.detail = options.detail; }
    };
    const section = new Element();
    const panel = new Element();
    const nodes = new Map();
    const node = name => {
        if (!nodes.has(name)) nodes.set(name, new Element());
        return nodes.get(name);
    };
    panel.hidden = true;
    panel.dataset = { resultAuthenticated: String(authenticated), resultPreview: String(preview) };
    panel.querySelector = selector => node(selector.slice('[data-result-'.length, -1));
    section.querySelector = () => panel;
    section.closest = () => ({ open: true });
    const cues = [];
    section.addEventListener('arcade:cue', event => cues.push(event.detail.kind));
    const { mountArcadeResult } = await import(moduleUrl);
    const handle = mountArcadeResult(section, { game: 'stack', bridge, onRetry, onRestart });
    t.after(() => {
        handle.dispose();
        if (originalDocument) Object.defineProperty(globalThis, 'document', originalDocument); else delete globalThis.document;
        if (originalCustom) Object.defineProperty(globalThis, 'CustomEvent', originalCustom); else delete globalThis.CustomEvent;
    });
    return { handle, panel, section, node, cues };
}

test('a verified result shows the personal rank beyond top ten and announces a record only once', async t => {
    const app = await scene(t);
    app.handle.show({ score: 4120, durationMs: 125690, level: 4, localBest: true });
    assert.equal(app.panel.hidden, false);
    assert.equal(app.section.attributes['data-game-complete'], 'true');
    assert.equal(app.node('score').textContent, '4120');
    assert.equal(app.node('time').textContent, '2:05,6');
    assert.equal(app.node('level').textContent, '4');
    app.handle.saving();
    assert.match(app.node('message').textContent, /Gemmer/);
    const feedback = { saved: true, score: 4120, durationMs: 125690, level: 4, rank: 14, newBest: true };
    app.handle.complete(feedback);
    assert.equal(app.node('rank').textContent, '#14');
    assert.equal(app.node('title').textContent, 'Ny rekord!');
    assert.equal(app.node('retry').hidden, true);
    app.handle.hide();
    app.handle.show({ score: 4120, durationMs: 125690, level: 4, localBest: true });
    assert.equal(app.node('rank').textContent, '#14');
    assert.equal(app.cues.filter(kind => kind === 'record').length, 1);
});

test('local guest and pupil-preview rounds never offer an impossible retry or publish anything', async t => {
    let calls = 0;
    const app = await scene(t, { authenticated: false, bridge: { invokeMethodAsync() { calls++; } } });
    app.handle.show({ score: 40, durationMs: 1000, level: 1 });
    app.handle.complete({ saved: false, localOnly: true });
    assert.equal(app.node('login').hidden, false);
    assert.equal(app.node('retry').hidden, true);
    assert.equal(app.node('profile-form').hidden, true);
    assert.match(app.node('message').textContent, /kommende runder/);
    app.node('profile-name').value = 'Elev';
    app.node('profile-form').dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    assert.equal(calls, 0);
    app.panel.dataset.resultPreview = 'true';
    app.handle.complete({ saved: false, localOnly: true });
    assert.equal(app.node('login').hidden, true);
    assert.match(app.node('message').textContent, /elevvisningen/);
});

test('a rejected or missing save is not presented as success and retry is a deliberate action', async t => {
    let retries = 0;
    const app = await scene(t, { onRetry() { retries++; } });
    app.handle.show({ score: 90, durationMs: 1900, level: 1 });
    app.handle.complete(null);
    assert.equal(app.node('retry').hidden, false);
    assert.equal(app.node('rank').textContent, '—');
    assert.equal(retries, 0);
    app.node('retry').dispatchEvent(new Event('click'));
    assert.equal(retries, 1);
    app.handle.saving();
    assert.equal(app.node('retry').hidden, true);
    app.handle.complete({ saved: false, score: 0, durationMs: 0, level: 0, message: 'Forbindelsen blev afbrudt.' });
    assert.equal(app.node('score').textContent, '90');
    assert.equal(app.node('time').textContent, '0:01,9');
    assert.match(app.node('message').textContent, /afbrudt/);
});

test('only a verified successful response can replace the displayed score and duration', async t => {
    const app = await scene(t);
    app.handle.show({ score: 200, durationMs: 2000, level: 2 });
    app.handle.complete({ saved: false, score: 0, durationMs: 0, level: 0, needsProfileName: true });
    assert.equal(app.node('score').textContent, '200');
    app.handle.complete({ saved: true, score: 210, durationMs: 2100, level: 3, rank: 6 });
    assert.equal(app.node('score').textContent, '210');
    assert.equal(app.node('time').textContent, '0:02,1');
    assert.equal(app.node('level').textContent, '3');
});

test('reopening a missing-name result focuses the profile input instead of the surrounding panel', async t => {
    const app = await scene(t);
    const summary = { score: 100, durationMs: 1000, level: 1 };
    app.handle.show(summary);
    app.handle.complete({ saved: false, needsProfileName: true });
    app.handle.hide();
    app.panel.focused = false;
    app.node('profile-name').focused = false;
    app.handle.show(summary);
    assert.equal(app.node('profile-name').focused, true);
    assert.equal(app.panel.focused, false);
});

test('a valid inline profile name retries the same finished round after the profile request succeeds', async t => {
    const calls = [];
    let retries = 0;
    const app = await scene(t, {
        bridge: { async invokeMethodAsync(...args) { calls.push(args); return { saved: true }; } },
        async onRetry() { retries++; app.handle.complete({ saved: true, rank: 2, newBest: false }); }
    });
    app.handle.show({ score: 150, durationMs: 2000, level: 1 });
    app.handle.complete({ saved: false, needsProfileName: true });
    assert.equal(app.node('profile-form').hidden, false);
    assert.equal(app.node('retry').hidden, true);
    app.node('profile-name').value = '  Vera  ';
    app.node('profile-form').dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    assert.deepEqual(calls, [['SaveArcadeProfileName', 'stack', 'Vera']]);
    assert.equal(retries, 1);
    assert.equal(app.node('profile-form').hidden, true);
    assert.equal(app.node('profile-submit').disabled, false);
    assert.equal(app.node('rank').textContent, '#2');
});

test('profile validation failure preserves the result and permits correcting the name', async t => {
    let retries = 0;
    const app = await scene(t, {
        bridge: { async invokeMethodAsync() { return { saved: false, message: 'Brug et profilnavn uden mailadresse.' }; } },
        onRetry() { retries++; }
    });
    app.handle.show({ score: 320, durationMs: 5000, level: 2 });
    app.handle.complete({ saved: false, needsProfileName: true });
    app.node('profile-name').value = 'mail@example.dk';
    app.node('profile-form').dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    assert.equal(retries, 0);
    assert.equal(app.node('profile-form').hidden, false);
    assert.equal(app.node('score').textContent, '320');
    assert.match(app.node('profile-status').textContent, /mailadresse/);
    assert.equal(app.node('profile-submit').disabled, false);
});

test('reset and disposal invalidate late profile responses and remove old account feedback', async t => {
    let resolveProfile;
    let retries = 0;
    const app = await scene(t, {
        bridge: { invokeMethodAsync() { return new Promise(resolve => { resolveProfile = resolve; }); } },
        onRetry() { retries++; }
    });
    app.handle.show({ score: 90, durationMs: 2000, level: 1 });
    app.handle.complete({ saved: false, needsProfileName: true });
    app.node('profile-name').value = 'Vera';
    app.node('profile-form').dispatchEvent(new Event('submit', { cancelable: true }));
    assert.equal(app.node('profile-submit').disabled, true);
    app.handle.reset();
    resolveProfile({ saved: true });
    await settle();
    assert.equal(retries, 0);
    assert.equal(app.node('profile-name').value, '');
    assert.equal(app.panel.hidden, true);
    app.handle.show({ score: 10, durationMs: 1000, level: 1 });
    app.handle.complete({ saved: false, localOnly: true });
    assert.equal(app.node('rank').textContent, '—');
    app.handle.dispose();
    app.node('again').dispatchEvent(new Event('click'));
    assert.equal(app.panel.hidden, true);
});

test('highscore navigation emits the selected game and replay delegates only while visible', async t => {
    let replays = 0;
    const app = await scene(t, { onRestart() { replays++; } });
    const visits = [];
    app.section.addEventListener('arcade:highscores', event => visits.push(event.detail.game));
    app.handle.show({ score: 50, durationMs: 4000, level: 1 });
    app.node('highscores').dispatchEvent(new Event('click'));
    assert.deepEqual(visits, ['stack']);
    app.handle.hide();
    app.node('again').dispatchEvent(new Event('click'));
    assert.equal(replays, 0);
    app.handle.show({ score: 50, durationMs: 4000, level: 1 });
    app.node('again').dispatchEvent(new Event('click'));
    assert.equal(replays, 1);
    assert.equal(app.panel.hidden, true);
});
