import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const source = await readFile(new URL('../../web/wwwroot/js/olc-release.js', import.meta.url), 'utf8');
const original = 'a'.repeat(64), next = 'b'.repeat(64);
const flush = () => new Promise(resolve => setImmediate(resolve));

function display() {
    return {
        screen: true, busy: false, fonts: { status: 'loaded' },
        defaultView: { getComputedStyle: () => ({ display: 'grid' }) },
        querySelector(selector) {
            if (selector.startsWith('dialog')) return this.busy;
            if (selector.startsWith('#blazor')) return null;
            if (selector.startsWith('.olc-screen') || selector === '.olc-panels') return this.screen ? this : null;
            throw new Error('Unexpected selector');
        },
        querySelectorAll: () => []
    };
}

async function fixture({ registration, child = false } = {}) {
    const timers = new Map(), frames = new Set(), deadlines = new Map();
    const document = Object.assign(display(), {
        createElement(tag) {
            assert.equal(tag, 'iframe');
            const view = display();
            view.screen = false;
            const frame = {
                contentDocument: view, dataset: {}, style: {},
                remove() { frames.delete(frame); }
            };
            return frame;
        },
        body: { append(frame) { frames.add(frame); } }
    });
    let time = 0;
    const app = {
        web: original, api: original, requests: [], retired: 0, frames, document, deadlines,
        async poll() { await timers.get(30000)?.(); },
        advance() { time += 125000; },
        async start() {
            const finished = this.poll();
            await flush();
            return { frame: [...frames].find(f => f.inert), finished };
        },
        paint() { timers.get(200)?.(); timers.get(200)?.(); }
    };
    const context = {
        window: { frameElement: child ? { hasAttribute: () => true } : null },
        callbacks: { invokeMethodAsync(name) { assert.equal(name, 'DisplayReplaced'); app.retired++; } },
        document, Date: { now: () => time }, AbortController,
        AbortSignal: { any: list => AbortSignal.any(list), timeout(ms) {
            const controller = new AbortController();
            deadlines.set(ms, controller);
            return controller.signal;
        } },
        setInterval(fn, ms) { timers.set(ms, fn); return ms; },
        clearInterval(ms) { timers.delete(ms); },
        navigator: { serviceWorker: registration && { getRegistration: async () => registration } },
        async fetch(url, { cache, signal }) {
            const path = new URL(url, 'https://lup.example').pathname;
            app.requests.push({ path, cache, signal });
            const revision = path === '/release.json' ? app.web : app.api;
            if (revision instanceof Error) throw revision;
            return { ok: revision !== null, json: async () => ({ revision }) };
        }
    };
    app.watcher = runInNewContext(source.replace('export function watchRelease', 'function watchRelease') +
        '\nwatchRelease(callbacks)', context, { filename: 'olc-release.js' });
    await flush();
    return app;
}

test('a slow replacement stays inert through startup, data and font loading', async () => {
    const app = await fixture();
    app.web = next;
    await app.poll();
    assert.equal(app.frames.size, 0);
    app.api = next;
    const { frame, finished } = await app.start();
    assert.equal(frame.src, '/OLC/Dashboard/view?release=' + next);
    app.paint();
    frame.contentDocument.screen = true;
    frame.contentDocument.fonts.status = 'loading';
    app.paint();
    await app.poll();
    assert.equal(app.frames.size, 1);
    assert.ok(frame.inert);
    assert.equal(app.retired, 0);
    frame.contentDocument.fonts.status = 'loaded';
    app.paint();
    await finished;
    assert.equal(frame.inert, false);
    assert.equal(app.retired, 1);
    assert.ok(app.requests.every(r => r.cache === 'no-store'));
    // One mismatch, then a matching API revision before and after staging.
    assert.equal(app.requests.filter(r => r.path.includes('deployment')).length, 3);
});

test('a failed or superseded build and an open schedule never replace the live page', async () => {
    const app = await fixture();
    app.web = app.api = next;
    const first = await app.start();
    app.deadlines.get(90000).abort();
    await first.finished;
    assert.equal(app.frames.size, 0);
    const second = await app.start();
    app.api = original;
    second.frame.contentDocument.screen = true;
    app.paint();
    await second.finished;
    assert.equal(app.frames.size, 0);
    app.api = next;
    const third = await app.start();
    app.document.busy = true;
    third.frame.contentDocument.screen = true;
    app.paint();
    await third.finished;
    await app.poll();
    assert.equal(app.frames.size, 0);
    assert.equal(app.retired, 0);
});

test('successive versions keep just one visible sibling and one parent watcher', async () => {
    const child = await fixture({ child: true });
    await child.poll();
    assert.equal(child.requests.length, 0);
    const app = await fixture();
    app.api = app.web = next;
    const first = await app.start();
    first.frame.contentDocument.screen = true;
    app.paint();
    await first.finished;
    app.api = app.web = original;
    await app.poll();
    assert.equal(app.frames.size, 1);
    app.advance();
    const second = await app.start();
    assert.equal(app.frames.size, 2);
    assert.equal(first.frame.inert, false);
    second.frame.contentDocument.screen = true;
    app.paint();
    await second.finished;
    assert.deepEqual([...app.frames], [second.frame]);
    assert.equal(app.retired, 1);
    app.watcher.dispose();
    assert.equal(app.frames.size, 0);
});

test('network failures, partial metadata and installing workers leave the current display alone', async () => {
    const registration = { active: { state: 'activated' }, async update() { this.installing = {}; } };
    const app = await fixture({ registration });
    for (const bad of [null, new TypeError('offline'), 'invalid']) {
        app.web = bad;
        await app.poll();
        app.web = next;
        app.api = bad;
        await app.poll();
    }
    app.api = next;
    await app.poll();
    assert.ok(registration.installing);
    assert.equal(app.frames.size, 0);
    registration.installing = null;
    registration.update = async () => {};
    const { frame, finished } = await app.start();
    assert.ok(frame.inert);
    app.watcher.dispose();
    await finished;
    assert.equal(app.frames.size, 0);
    assert.equal(app.retired, 0);
});

test('disposing while waiting for the worker cancels staging and polling', async () => {
    let release;
    const registration = { active: { state: 'activated' }, update: () => new Promise(resolve => { release = resolve; }) };
    const app = await fixture({ registration });
    app.web = app.api = next;
    const pending = app.poll();
    await flush();
    app.watcher.dispose();
    release();
    await pending;
    const count = app.requests.length;
    await app.poll();
    assert.equal(app.requests.length, count);
    assert.equal(app.frames.size, 0);
});
