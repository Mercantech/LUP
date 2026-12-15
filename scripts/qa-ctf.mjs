// Browser checks with fictional data, sharing the capture identity used by Nyt i LUP.
// Start the local Blazor app first. Run with node scripts/qa-ctf.mjs http://127.0.0.1:5187 <output>.
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import { browserSeed, createCaptureFixtures, fixtureId } from '../release-news/fixtures.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const origin = new URL(process.argv[2] || 'http://127.0.0.1:5187').origin;
assert(['localhost', '127.0.0.1'].includes(new URL(origin).hostname));
const output = process.argv[3] || '.tools/ctf-browser';
await mkdir(output, { recursive: true });
const browser = await chromium.launch({ channel: process.env.CTF_QA_BROWSER || 'chrome', headless: true });
const page = await browser.newPage({ viewport: { width: 1360, height: 900 }, locale: 'da-DK', serviceWorkers: 'block' });
const failures = [], queries = [];
page.on('pageerror', e => failures.push(e.message));
page.on('console', m => { if (/Unhandled exception rendering component|crit: Microsoft/.test(m.text())) failures.push(m.text()); });
page.setDefaultTimeout(25000);
const fixture = createCaptureFixtures();
const reply = (route, data) => route.fulfill({ json: data });
const task = { id: fixtureId(550), title: 'Find mønstret', category: 'Logik', points: 200, total: 1, found: 0,
    awards: 3, hasLab: false, complete: false, earned: 0, declining: false };
let saved = { alias: null, hidden: false }, correct = false;
await page.route('**/*', async route => {
    const req = route.request(), url = new URL(req.url()), p = url.pathname;
    if (url.origin !== origin) return route.abort();
    if (p.startsWith('/appsettings')) return reply(route, { ApiBaseUrl: origin + '/api/',
        Auth: { ClientId: 'capture-fixture-only', Authority: 'https://invalid.example', RedirectPath: '/auth/callback' } });
    if (!p.startsWith('/api/')) return route.continue();
    if (p === '/api/ctf/me') {
        if (req.method() === 'PUT') saved = req.postDataJSON();
        const original = JSON.parse((await fixture(url.href, 'GET')).body);
        return reply(route, { ...original, ...saved, points: correct ? 1025 : 825 });
    }
    if (p === '/api/ctf/activities') return reply(route, { title: 'Træningsbank', tasks: [task] });
    if (p.endsWith('/flags')) {
        correct = req.postDataJSON().flag === 'LUP{42}';
        if (correct) Object.assign(task, { complete: true, found: 1, earned: 200 });
        return reply(route, { correct, message: correct ? 'Du fik 200 point.' : 'Flaget passer ikke. Prøv igen.', task });
    }
    if (p.startsWith('/api/ctf/activities/')) return reply(route,
        { task, description: 'Find det næste tal i rækken 36, 38, 40.', hint: 'Forskellen er to.', materials: [] });
    if (p.endsWith('/standings')) {
        queries.push(url.search);
        return reply(route, { title: 'Samlet rangliste', teams: false, rows: [
            { name: 'Nordlys', points: 1025, solved: 6, place: 1, mine: true, members: [] }] });
    }
    if (p === '/api/ctf/events/catalog') return reply(route, []);
    if (p === '/api/ctf/workshop') return reply(route, { mine: [], queue: [] });
    if (p === '/api/ctf/labs') return reply(route, { configured: false, versions: [], workspaces: [], uploads: false, failures: 0, active: 0, waiting: 0 });
    const data = await fixture(req.url(), req.method(), req.postData());
    return data && !data.staticPath ? route.fulfill(data) : route.fulfill({ status: 404, body: '{}' });
});
await page.addInitScript(seed => {
    localStorage.setItem('lup-theme', 'light');
    sessionStorage.setItem('mt_access_token', seed.token);
    sessionStorage.setItem('mt_expires_at', seed.expiresAt);
}, browserSeed());

const shell = page.locator('.ctf-shell');
const nav = label => shell.locator('nav.ctf-tabs').getByText(label, { exact: true }).click();
async function capture(name) {
    await page.evaluate(() => document.fonts.ready);
    await shell.screenshot({ path: path.join(output, name + '.png') });
    const overflow = await shell.evaluate(el => [...el.querySelectorAll('input,button,select,a,textarea,table,section')]
        .filter(n => n.getBoundingClientRect().right > document.documentElement.clientWidth + 2)
        .map(n => n.tagName + '.' + n.className));
    assert.deepEqual(overflow, [], name);
}
try {
    await page.goto(origin + '/ctf');
    await shell.getByRole('link', { name: 'Vælg alias', exact: true }).click();
    await shell.locator('input[name=ctfAlias]').fill('Nordlys');
    await shell.getByText('Gem profil').click();
    await shell.getByText('Profilen er gemt.').waitFor();
    assert.deepEqual(saved, { alias: 'Nordlys', hidden: false });
    await nav('Overblik');
    await shell.getByRole('link', { name: 'Fortsæt konkurrencen' }).waitFor();
    await shell.getByText('Kodejagten').first().waitFor();
    await capture('oversigt');
    await page.setViewportSize({ width: 390, height: 844 });
    await capture('mobil');
    await nav('Træning');
    await shell.getByText(task.title).click();
    await shell.getByText('Vis et hint').click();
    const flag = shell.locator('input[name=flag]');
    await flag.fill('LUP{41}');
    await flag.press('Enter');
    await shell.getByText(/Flaget passer ikke/).waitFor();
    assert.equal(await flag.inputValue(), 'LUP{41}');
    await capture('opgave');
    await flag.fill('LUP{42}');
    await flag.press('Enter');
    await shell.getByText('Du fik 200 point.').waitFor();
    await shell.locator('.ctf-profile-link').filter({ hasText: /1.?025/ }).waitFor();
    await nav('Rangliste');
    await shell.locator('tbody').waitFor();
    await shell.locator('select').last().selectOption('week');
    await page.waitForURL(/periode=week/);
    const filtered = page.waitForRequest(req => req.url().includes('/standings?') && req.url().includes('holdId='));
    await shell.locator('select').first().selectOption(fixtureId(22));
    await filtered;
    await page.waitForURL(/hold=/);
    await capture('rangliste');
    assert(queries.some(q => q.includes('period=week') && q.includes('holdId=')));
    await shell.locator('.ctf-profile-link').click();
    await shell.locator('input[name=ctfAlias]').fill('Sydlys');
    await shell.getByRole('checkbox').check();
    await shell.getByText('Gem profil').click();
    await shell.getByText('Profilen er gemt.').waitFor();
    assert.deepEqual(saved, { alias: 'Sydlys', hidden: true });
    await nav('Mine opgaver');
    await shell.getByText('Ny opgave', { exact: true }).click();
    await shell.getByText('Opgavetekst', { exact: true }).first().waitFor();
    await capture('vaerksted');
    await nav('Konkurrencer');
    await shell.getByText('Ny konkurrence').click();
    await shell.locator('input').first().waitFor();
    await capture('konkurrence');
    assert.deepEqual(failures, []);
    console.log('CTF: desktop, mobile, hints, retry, scoring, filters, profile, workshop and competition passed.');
} catch (e) {
    console.error(failures, await page.locator('body').innerText().then(s => s.slice(-600)));
    throw e;
} finally { await browser.close(); }
