import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createContext, runInContext } from 'node:vm';

const source = await readFile(new URL('../../web/wwwroot/js/olc-release.js', import.meta.url), 'utf8');
const original = 'a'.repeat(64), next = 'b'.repeat(64);

async function fixture({ registration, storage = new Map(), web = original } = {}) {
    let tick;
    const app = {
        web, api: web, requests: [], reloads: 0, storage,
        async poll() { await tick?.(); },
    };
    const context = createContext({
        AbortController, AbortSignal,
        setInterval(fn, ms) { assert.equal(ms, 30_000); tick = fn; return 1; },
        clearInterval() { tick = null; },
        navigator: { serviceWorker: registration && { getRegistration: async () => registration } },
        sessionStorage: { getItem: key => storage.get(key), setItem: (key, value) => storage.set(key, value) },
        location: { reload() { app.reloads++; } },
        async fetch(url, { cache, signal }) {
            const path = new URL(url, 'https://lup.example').pathname;
            app.requests.push({ path, cache, signal });
            const revision = path === '/release.json' ? app.web : app.api;
            if (revision instanceof Error) throw revision;
            return { ok: revision !== null, json: async () => ({ revision }) };
        },
    });
    app.watcher = runInContext(source.replace('export function watchRelease', 'function watchRelease') +
        '\nwatchRelease()', context, { filename: 'olc-release.js' });
    await new Promise(resolve => setImmediate(resolve));
    return app;
}

test('only a new matching web and API release triggers a single reload', async () => {
    const app = await fixture();
    await app.poll();
    app.web = next;
    await app.poll();
    assert.equal(app.reloads, 0);
    app.api = next;
    await app.poll();
    await app.poll();
    assert.equal(app.reloads, 1);
    assert.ok(app.requests.every(r => r.cache === 'no-store'));
    assert.equal(app.requests.at(-1).path, '/api/platform-updates/deployment');
});

test('temporary errors, incomplete metadata and a pending worker do not replace the live page', async () => {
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
    assert.equal(app.reloads, 0);
    registration.installing = null;
    registration.update = async () => {};
    await app.poll();
    assert.equal(app.reloads, 1);
});

test('disposing while waiting for the worker cancels reload and polling', async () => {
    let release;
    const registration = { active: { state: 'activated' }, update: () => new Promise(resolve => { release = resolve; }) };
    const app = await fixture({ registration });
    app.web = app.api = next;
    const pending = app.poll();
    await new Promise(resolve => setImmediate(resolve));
    app.watcher.dispose();
    release();
    await pending;
    const count = app.requests.length;
    await app.poll();
    assert.equal(app.requests.length, count);
    assert.equal(app.reloads, 0);
});

test('alternating revisions after reload do not cause a loop or erase the existing session', async () => {
    const storage = new Map([['mt_auth_revision', 'unchanged']]);
    const app = await fixture({ storage });
    app.web = app.api = next;
    await app.poll();
    assert.equal(app.reloads, 1);
    const reloaded = await fixture({ web: next, storage });
    reloaded.web = reloaded.api = original;
    await reloaded.poll();
    assert.equal(reloaded.reloads, 0);
    assert.equal(storage.get('mt_auth_revision'), 'unchanged');
});
