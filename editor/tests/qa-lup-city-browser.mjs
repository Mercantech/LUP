// Run against a fresh tests/Notebook.BrowserQa instance. Only synthetic loopback identities are used.
import assert from 'node:assert/strict';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || 9098);
const health = await fetch('http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || 8088) + '/_qa/health');
assert.equal((await health.json()).fixture, 'fictional-notebook-browser-qa');
const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const errors = [];
const client = async (account, width) => {
  const page = await browser.newPage({ viewport: { width, height: 940 }, serviceWorkers: 'block' });
  page.on('pageerror', error => errors.push(error.message));
  page.on('response', r => {
    const path = new URL(r.url()).pathname;
    if (path.startsWith('/api/city/') && !r.ok()) errors.push(path + ' ' + r.status());
  });
  page.setDefaultTimeout(16000);
  await page.route('**/*', route => {
    const url = new URL(route.request().url());
    // The notebook harness has no Lectio collector for the student dashboard.
    if (url.pathname === '/api/lectio/me') return route.fulfill({ json: { lectio: null } });
    return ['blob:', 'data:'].includes(url.protocol) || ['localhost', '127.0.0.1'].includes(url.hostname)
      ? route.continue() : route.abort('blockedbyclient');
  });
  await page.goto(base + '/_qa/login?user=' + account);
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await page.goto(base + '/games/city');
  await page.locator('.city-app .terrain').waitFor();
  return page;
};
const app = page => page.locator('.city-app');
const click = (p, name) => app(p).getByRole('button', { name, exact: typeof name === 'string' }).first().click();
const assertFits = async page => {
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  assert.ok(await app(page).evaluate(node => node.scrollWidth <= node.clientWidth + 1));
  assert.ok(await page.evaluate(() => {
    const board = document.querySelector('.city-app .viewport').getBoundingClientRect();
    const dock = document.querySelector('.city-app .chain').getBoundingClientRect();
    return board.width === innerWidth && board.height >= innerHeight * .74 &&
      dock.top > board.top && dock.bottom <= innerHeight && document.documentElement.scrollHeight <= innerHeight;
  }), 'the map and all production actions fit the window');
};
async function submit(p, endpoint, trigger) {
  const wait = p.waitForResponse(r => r.url().endsWith('/api/city/' + endpoint) && r.request().method() === 'POST');
  if (typeof trigger === 'function') await trigger(); else await click(p, trigger);
  const response = await wait;
  assert.equal(response.status(), 200, endpoint + ' ' + response.status());
  return response.json();
}
try {
  const [a, b] = await Promise.all([client('pupil', 1366), client('peer', 375)]);
  await assertFits(a);
  await assertFits(b);
  assert.equal(await app(a).locator('.site').count(), 3);
  assert.equal(await app(a).locator('.field').count(), 0);
  await click(a, 'Fuldskærm');
  await a.waitForFunction(() => document.fullscreenElement === document.querySelector('.city-app'));
  await click(a, 'Afslut fuldskærm');
  await a.waitForFunction(() => !document.fullscreenElement);
  for (const p of [a, b]) {
    const delivery = app(p).locator('.courier[data-id="0"]');
    assert.equal(await delivery.getAttribute('data-road'), '2,4 3,4 4,4 5,4 6,4');
    const harvest = await submit(p, 'action', 'Høst bær');
    assert.equal(harvest.state.inventory[0], 3, 'use a fresh fixture');
    await delivery.locator('.driver').waitFor();
    assert.equal(await delivery.locator('.goods').getAttribute('src'), '/images/city/items/0.svg');
    assert.ok(await delivery.locator('.driver').evaluate(node => node.getAnimations().some(animation =>
      animation.effect.getKeyframes().some(frame => frame.transform?.includes('translate')))));
    assert.equal((await submit(p, 'action', 'Kog syltetøj')).state.inventory[1], 1);
    await app(p).locator('.courier[data-id="1"] .wagon').waitFor();
    assert.equal((await submit(p, 'action', 'Sælg syltetøj')).state.coins, 12);
  }
  await submit(a, 'action', 'Høst bær');
  await submit(a, 'action', 'Kog syltetøj');
  await submit(a, 'action', 'Sælg syltetøj');
  await click(a, /^Vælg Syltetøjskøkken/);
  assert.ok((await app(a).locator('.inspector .preview img').getAttribute('src')).endsWith('/1.svg#lv5'));
  const hired = await submit(a, 'action', /^Hyr Bilbo Backend/);
  assert.equal(hired.state.buildings[1].hired, true);
  assert.equal(hired.state.coins, 0);
  await click(a, 'Luk bygning');
  await click(a, 'Zoom ind');
  await app(a).getByText('125%').waitFor();
  await a.waitForFunction(() => document.querySelector('.city-app .viewport').scrollLeft > 10);
  const kitchen = await app(a).locator('.site.picked').boundingBox();
  const before = await app(a).locator('.viewport').evaluate(node => node.scrollLeft);
  await a.mouse.move(kitchen.x + kitchen.width / 2, kitchen.y + kitchen.height / 2);
  await a.mouse.down();
  await a.mouse.move(kitchen.x + kitchen.width / 2 - 60, kitchen.y + kitchen.height / 2, { steps: 5 });
  await a.mouse.up();
  const after = await app(a).locator('.viewport').evaluate(node => node.scrollLeft);
  assert.ok(after > before + 50, 'dragging a building pans the map');
  assert.equal(await app(a).getByRole('dialog').count(), 0);
  await click(a, 'Kvarterer');
  assert.equal(await app(a).locator('.stage .traffic').count(), 0, 'pause deliveries behind panels');
  await click(a, 'Tilbage til byen');
  await app(a).locator('.stage .traffic').waitFor({ state: 'attached' });
  assert.equal(await app(a).locator('.viewport').evaluate(node => node.scrollLeft), after);
  await a.reload();
  await app(a).getByText('125%').waitFor();
  await a.waitForFunction(x => Math.abs(document.querySelector('.city-app .viewport').scrollLeft - x) <= 1, after);
  await click(a, 'Nulstil zoom');
  await app(a).locator('.link.current .link-name').click();
  await app(a).getByText('Bilbo Backend er ansat').waitFor();
  await click(a, 'Flyt');
  await click(a, 'Felt 2, 3');
  assert.equal(await app(a).getByRole('button', { name: 'Bekræft' }).isDisabled(), true);
  await click(a, 'Felt 7, 6');
  const moved = await submit(a, 'action', 'Bekræft');
  assert.deepEqual([moved.state.buildings[1].x, moved.state.buildings[1].y], [6, 5]);
  await app(a).locator('.courier[data-id="0"][data-road$="7,4"]').waitFor({ state: 'attached' });
  await click(b, 'Zoom ind');
  await app(b).getByText('125%').waitFor();
  await click(b, 'Nulstil zoom');
  await click(b, 'Indret byen');
  assert.equal(await app(b).locator('.traffic').count(), 0);
  await click(b, 'Felt 4, 6');
  assert.ok((await submit(b, 'action', 'Bekræft')).state.tiles.some(t => t.x === 3 && t.y === 5 && t.kind === 'road'));
  await click(b, 'Færdig');
  console.log('Work, hire, reload, move, overlap, zoom and road OK');

  await submit(a, 'action', 'Høst bær');
  await click(a, 'Marked');
  const listed = await submit(a, 'market', 'Sæt til salg');
  assert.equal(listed.state.reserved[0], 1);
  await click(b, 'Marked');
  await assertFits(b);
  await click(b, 'Køb');
  const bought = await submit(b, 'market', 'Betal 5 bymønter');
  assert.equal(bought.state.coins, 7);
  assert.equal(bought.state.inventory[0], 2);
  await b.reload();
  await submit(b, 'action', 'Høst bær');
  await click(b, 'Spillere');
  await click(b, /^Besøg /);
  await submit(b, 'social', 'Send venneanmodning');
  await a.reload();
  await click(a, 'Spillere');
  await submit(a, 'social', 'Acceptér');
  await b.reload();
  await click(b, 'Spillere');
  await click(b, /^Besøg /);
  await assertFits(b);
  await submit(b, 'social', 'Giv 20 % ekstra i én time');
  await app(b).getByText(/har allerede en bonus/).waitFor();
  await submit(b, 'social', 'Send 3 brombær');
  await app(b).getByText(/Du har sendt en gave/).waitFor();
  console.log('Cross-account market, friendship, boost and gift OK');

  await click(b, 'Ranglister');
  await submit(b, 'settings', () => app(b).getByRole('checkbox').check());
  await app(b).locator('.scoreboard li').first().waitFor();
  for (const category of ['weekly', 'milestones', 'production', 'size']) {
    await app(b).locator('.filters select').first().selectOption(category);
    await app(b).locator('.scoreboard li').first().waitFor();
  }
  for (const scope of ['friends', 'hold', 'all']) {
    const board = b.waitForResponse(r => r.url().includes('/api/city/ranking?') && r.url().includes('scope=' + scope));
    await app(b).locator('.filters select').nth(1).selectOption(scope);
    assert.equal((await board).status(), 200);
    await app(b).locator('.scoreboard li').first().waitFor();
  }
  await click(b, 'Kvarterer');
  assert.equal(await app(b).locator('.district').count(), 4);
  assert.equal(await app(b).locator('.goal').count(), 7);
  await app(b).getByText(/af 28 milepæle/).waitFor();
  await assertFits(b);
  const sheet = app(b).locator('.city-panel .sheet-body');
  await sheet.evaluate(node => node.scrollTop = node.scrollHeight);
  assert.ok(await sheet.locator('.district').last().evaluate(node => node.getBoundingClientRect().bottom <= innerHeight));
  await sheet.evaluate(node => node.scrollTop = 0);
  const portrait = b.getByRole('dialog');
  await click(b, 'Se BIP-01');
  const residents = [
    ['bip01', 'Gå'], ['bilbo', 'Gå'], ['raymond', 'Gå'],
    ['beaver', 'Gå'], ['knud', 'Gå'], ['lupp', 'Gå'], ['bat', 'Flyv'], ['karla', 'Gå'],
    ['uptimedaddy', 'Gå'], ['gitmejsen', 'Hop'], ['bee', 'Flyv'], ['whale', 'Svøm']
  ];
  for (const [avatar, travel] of residents) {
    await portrait.locator('[data-resident="' + avatar + '"]').waitFor();
    for (const [label, mode] of [['Hvile', 'idle'], [travel, 'walk'], ['Arbejde', 'work']]) {
      await portrait.getByRole('button', { name: label, exact: true }).click();
      await b.waitForFunction(path => {
        const image = document.querySelector('dialog.portrait .figure');
        // Chromium reports the cached resource's first fragment in currentSrc.
        // The selected pose lives on the image's own URL.
        return image?.complete && image.naturalWidth && image.src.endsWith(path)
          && image.currentSrc.split('#')[0] === image.src.split('#')[0];
      }, '/actors/' + avatar + '.svg#' + mode);
    }
    assert.ok(await portrait.evaluate(el => el.scrollWidth <= el.clientWidth + 1));
    if (avatar !== 'whale') await click(b, 'Næste figur');
  }
  await b.emulateMedia({ reducedMotion: 'reduce' });
  await b.waitForFunction(() => document.querySelector('dialog.portrait .figure')?.currentSrc.endsWith('whale.svg?v=static#still'));
  await b.keyboard.press('Escape');
  await portrait.waitFor({ state: 'hidden' });
  assert.equal(await b.evaluate(() => document.activeElement.innerText), 'BIP-01');
  await b.emulateMedia({ reducedMotion: 'no-preference' });
  console.log('All 12 residents, walking, working, resting, reduced motion and keyboard focus OK');
  await click(b, 'Indstillinger');
  const preferences = await submit(b, 'settings', () => app(b).getByRole('checkbox').first().check());
  await b.goto(base + '/student');
  await b.locator('.city-shortcut').waitFor();
  await b.getByRole('button', { name: 'Spring over', exact: true }).click();
  await b.locator('.city-shortcut').click();
  await app(b).locator('.terrain').first().waitFor();
  assert.ok(preferences.showCard);
  await b.setViewportSize({width:320,height:780});
  await assertFits(b);
  await b.setViewportSize({width:780,height:375});
  await assertFits(b);
  await app(b).locator('.link.current .link-name').click();
  await click(b, 'Flyt');
  await click(b, 'Felt 7, 6');
  await click(b, 'Annuller');
  await click(b, 'Færdig');
  assert.equal(await app(b).locator('.field').count(), 0);
  await b.setViewportSize({width:375,height:800});
  for (let i = 0; i < 5; i++) {
    await submit(b, 'action', 'Høst bær');
    await submit(b, 'action', 'Kog syltetøj');
    await submit(b, 'action', 'Sælg syltetøj');
  }
  const kitchenCard = app(b).locator('.link').nth(1);
  await click(b, '×5');
  assert.ok(await kitchenCard.locator('.upgrade').isDisabled());
  await kitchenCard.locator('.link-name').click();
  await app(b).locator('.inspector .preview').getByText('Med udbygning på niveau 5').waitFor();
  await click(b, 'Luk bygning');
  await click(b, 'Maks');
  const upgraded = await submit(b, 'action', () => kitchenCard.locator('.upgrade').click());
  assert.equal(upgraded.state.buildings[1].level, 2);
  assert.equal(upgraded.state.coins, 10);
  await kitchenCard.getByText('Nv. 2', { exact: true }).waitFor();
  await kitchenCard.locator('.link-name').click();
  await app(b).locator('.inspector .dialog-wallet').filter({ hasText: /^\s*10\s*$/ }).waitFor();
  await click(b, 'Luk bygning');
  console.log('Mobile upgrade quantities, server price, level and balance OK');
  assert.deepEqual(errors, []);
  console.log('Rankings, four districts, opt-in and dashboard shortcut OK');
} catch (error) {
  for (const c of browser.contexts()) for (const p of c.pages()) {
    console.error((await app(p).innerText({timeout:1500}).catch(()=>'No city')).slice(0,480));
  }
  throw error;
} finally { await browser.close(); }
