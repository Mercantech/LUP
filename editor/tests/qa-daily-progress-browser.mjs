// Start a fresh loopback notebook fixture before running this script.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'http://localhost:9098';
const fixture = 'http://127.0.0.1:8088';
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const accounts = Object.fromEntries((await (await fetch(fixture + '/_qa/identities')).json()).map(row => [row.key, row]));
const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const errors = [];
const screenshotFolder = process.env.DAILY_BADGE_QA_SCREENSHOTS;
if (screenshotFolder) await mkdir(screenshotFolder, { recursive: true });

function request(account, path, method = 'GET', body) {
  return fetch(fixture + '/api/' + path, {
    method,
    headers: {
      Authorization: 'Bearer ' + account.token,
      'X-LUP-Profile-Subject': account.sub,
      'X-LUP-Daily-Subject': account.sub,
      'Content-Type': 'application/json'
    },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
}

async function json(account, path, method, body) {
  const response = await request(account, path, method, body);
  assert.ok(response.ok, path + ': ' + response.status);
  return response.json();
}

async function client(options = {}) {
  const context = await browser.newContext({ serviceWorkers: 'block', ...options });
  await context.route('**/*', route => {
    const url = new URL(route.request().url());
    return ['localhost', '127.0.0.1'].includes(url.hostname) || ['blob:', 'data:'].includes(url.protocol)
      ? route.continue() : route.abort('blockedbyclient');
  });
  const page = await context.newPage();
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(20000);
  return page;
}

async function completeNumbers(account, tokens) {
  const round = await json(account, 'games/daily/taljagt/round');
  assert.equal(round.status, 0);
  return json(account, 'games/daily/taljagt/submit', 'POST', {
    date: round.day.date, version: round.version, requestId: randomUUID(), tokens
  });
}

const milestones = [100, 250, 365, 500, 1000];
const badgeGames = [
  { id: 'wordle', title: 'Dagens Wordle', width: 1440 },
  { id: 'dagens-ord', title: 'Dagens ord', width: 390 },
  { id: 'taljagt', title: 'Taljagt', width: 320 }
];
const badgePath = (game, days) => '/badges/' + game + '-' + days + '-dage';

async function verifyGameEmblems(desktop) {
  await desktop.setViewportSize({ width: 1440, height: 960 });
  await desktop.goto(base + '/badges');
  const catalog = desktop.getByRole('region', { name: 'Emblemer for daglige spil' });
  await catalog.waitFor();
  assert.equal(await catalog.getByRole('article').count(), 3);
  for (const { id, title } of badgeGames) {
    const family = catalog.locator('article#spil-' + id);
    await family.getByRole('heading', { level: 3, name: title, exact: true }).waitFor();
    const links = family.locator('a[href$="-dage"]');
    assert.deepEqual(await links.evaluateAll(items => items.map(link => link.getAttribute('href'))),
      milestones.map(days => badgePath(id, days)));
    const artwork = family.locator('img[src="/images/badges/daily/' + id + '.webp"]');
    await artwork.scrollIntoViewIfNeeded();
    assert.equal(await artwork.evaluate(async img => {
      await img.decode();
      return img.naturalWidth > 0 && img.naturalHeight > 0;
    }), true, title + ' artwork');
  }
  if (screenshotFolder) await catalog.screenshot({ path: resolve(screenshotFolder, 'familier-desktop.png') });

  for (const { id, title, width } of badgeGames) {
    const touch = width !== 1440;
    const page = touch ? await client({ viewport: { width, height: 844 }, isMobile: true, hasTouch: true }) : desktop;
    if (touch) {
      await page.goto(base + '/badges');
      const entry = page.locator('article#spil-' + id + ' a[href="' + badgePath(id, 365) + '"]');
      await entry.waitFor();
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true, width + 'px katalog');
      await entry.tap();
      await page.waitForURL(url => url.pathname === badgePath(id, 365));
      await page.reload();
    } else await page.goto(base + badgePath(id, 365));
    for (const days of [365, 500, 1000, 100, 250]) {
      const path = badgePath(id, days);
      const link = page.locator('a[href="' + path + '"]');
      if (days !== 365) {
        if (touch) await link.tap();
        else {
          if (days === 500) {
            await page.locator('article#spil-' + id + ' a[aria-current="page"]').focus();
            await page.keyboard.press('Tab');
            assert.equal(await page.evaluate(() => document.activeElement.getAttribute('href')), path);
          } else await link.focus();
          await page.keyboard.press('Enter');
        }
      }
      await page.waitForURL(url => url.pathname === path);
      await page.getByRole('heading', { level: 1, name: title + ' – ' + days.toLocaleString('da-DK') + ' dage i træk' }).waitFor();
      assert.equal(await link.getAttribute('aria-current'), 'page');
      assert.equal(await page.locator('a[href$="-dage"][aria-current="page"]').count(), 1);
      assert.equal(await page.getByRole('link', { name: 'Spil ' + title }).getAttribute('href'), '/games/' + id);
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true, width + 'px ' + path);
      if (days === 1000 && screenshotFolder)
        await page.screenshot({ path: resolve(screenshotFolder, id + '-' + width + '.png'), fullPage: true });
    }
    await page.goBack();
    await page.locator('a[href="' + badgePath(id, 100) + '"][aria-current="page"]').waitFor();
    if (touch) await page.context().close();
  }

  await desktop.goto(base + '/library?category=badges');
  await desktop.locator('article#spil-wordle').waitFor();
  for (const { id } of badgeGames)
    assert.equal(await desktop.locator('article#spil-' + id + ' a[href$="-dage"]').count(), milestones.length);
  const search = desktop.getByRole('searchbox', { name: 'Søg i oversigten' });
  await search.fill('Wordle');
  const results = desktop.locator('#library-content .library-search-results a[href*="/badges"]');
  await results.first().waitFor();
  assert.equal(await results.count(), 1);
  assert.equal(await results.first().getAttribute('href'), '/badges#spil-wordle');
  await search.fill('Wordle 1.000');
  await desktop.locator('#library-content a[href="' + badgePath('wordle', 1000) + '"]').waitFor();
  assert.equal(await results.count(), 1);
  await search.fill('Taljagt');
  await desktop.locator('#library-content a[href="/badges#spil-taljagt"]').click();
  await desktop.waitForURL(url => url.pathname === '/badges' && url.hash === '#spil-taljagt');
  await desktop.waitForFunction(() => {
    const box = document.getElementById('spil-taljagt')?.getBoundingClientRect();
    return box && box.top < innerHeight && box.bottom > 0;
  });
}

try {
  const guest = await client();
  await guest.goto(base + '/games');
  await guest.getByRole('link', { name: 'Historik og ranglister' }).click();
  await guest.getByRole('heading', { name: 'Dine daglige spil' }).waitFor();
  const login = guest.getByRole('link', { name: /Log ind/ }).last();
  assert.equal(new URL(await login.getAttribute('href'), base).searchParams.get('returnUrl'), '/games/fremskridt');
  await verifyGameEmblems(guest);

  const [pupil, peer, outsider] = [accounts.pupil, accounts.peer, accounts.outsider];
  const settingsPath = 'games/progress/settings';
  const boardPath = 'games/progress/taljagt/leaderboard';
  const settings = await json(pupil, settingsPath);
  assert.equal(settings.visible, false);
  assert.ok(settings.holds.length);
  const holdId = settings.holds[0].id;
  const otherBoard = await request(outsider, boardPath + '?holdId=' + holdId);
  assert.ok([403, 404].includes(otherBoard.status));

  const draftPage = await client();
  await draftPage.goto(base + '/_qa/login?user=outsider');
  await draftPage.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await draftPage.goto(base + '/games');
  const numbersCard = draftPage.locator('.daily-game-numbers');
  await numbersCard.getByText('Klar til spil').waitFor();
  await numbersCard.getByRole('link', { name: 'Spil Taljagt' }).click();
  await draftPage.getByRole('button', { name: /brik 1/ }).click();
  await draftPage.getByRole('link', { name: /Alle spil/ }).click();
  await numbersCard.getByText('I gang', { exact: true }).waitFor();
  await numbersCard.getByRole('link', { name: 'Fortsæt runden i Taljagt' }).click();
  assert.notEqual(await draftPage.getByLabel('Dit regnestykke').inputValue(), '');

  for (const [account, name] of [[pupil, 'QA Taljæger'], [peer, 'QA Regnemester']])
    await json(account, 'me/profile', 'PUT', { displayName: name });
  const play = await completeNumbers(pupil, ['0', '+', '1']);
  await completeNumbers(peer, ['0', '+', '1']);
  await json(peer, settingsPath, 'PUT', { visible: true });
  const before = await json(pupil, boardPath + '?period=day');
  assert.deepEqual(before.entries.map(entry => entry.name), ['QA Regnemester']);
  assert.equal(before.own, null);

  const phone = await client({ viewport: { width: 340, height: 844 }, isMobile: true, hasTouch: true });
  await phone.goto(base + '/_qa/login?user=pupil');
  await phone.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await phone.goto(base + '/games');
  const card = phone.locator('.daily-game-numbers');
  await card.getByText('Gennemført i dag').waitFor();
  await card.getByRole('link', { name: 'Se dit resultat i Taljagt' }).waitFor();
  await card.getByRole('link', { name: '1 dag i træk' }).tap();
  await phone.getByRole('heading', { name: 'Din historik' }).waitFor();
  await phone.getByRole('heading', { name: 'Rangliste', exact: true }).waitFor();
  assert.equal(await phone.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
  const history = await json(pupil, 'games/progress/taljagt/history');
  assert.equal(history.entries.length, 1);
  assert.equal(history.entries[0].score, play.score);
  assert.equal(history.entries[0].distance, play.distance);
  assert.equal(history.streak, 1);
  await phone.getByText('99 dage igen').waitFor();
  assert.equal(await phone.locator('.game-progress-week li').count(), 7);
  assert.equal(await phone.locator('.game-progress-week .is-done[aria-current="date"]').count(), 1);
  await phone.getByText('Emblemer for Taljagt', { exact: true }).tap();
  assert.equal(await phone.locator('.daily-streak details a').count(), 5);
  await phone.locator('.daily-streak details').getByRole('link', { name: '100 dage', exact: true }).tap();
  await phone.getByRole('heading', { name: 'Taljagt – 100 dage i træk' }).waitFor();
  await phone.goBack();
  await phone.getByRole('button', { name: 'Vis mig på ranglister' }).tap();
  await phone.getByRole('button', { name: 'Skjul mig på ranglister' }).waitFor();
  await phone.getByLabel('Periode').selectOption('week');
  await phone.getByLabel('Vis rangliste for').selectOption(holdId);
  const ranking = phone.getByRole('table', { name: /Placeringer/ });
  await ranking.getByText('QA Regnemester', { exact: false }).waitFor();
  await ranking.getByText('QA Taljæger', { exact: false }).waitFor();

  for (const period of ['day', 'week', 'month']) {
    const board = await json(pupil, boardPath + '?period=' + period + '&holdId=' + holdId);
    assert.deepEqual(board.entries.map(entry => entry.rank), [1, 1]);
    assert.equal(board.own.name, 'QA Taljæger');
    assert.equal(board.own.score, play.score);
    assert.ok(board.entries.every(entry => !('userSub' in entry) && !('email' in entry)));
  }

  await phone.getByRole('button', { name: 'Skjul mig på ranglister' }).tap();
  await phone.getByRole('button', { name: 'Vis mig på ranglister' }).waitFor();
  const after = await json(peer, boardPath + '?period=day');
  assert.deepEqual(after.entries.map(entry => entry.name), ['QA Regnemester']);
  assert.equal((await json(pupil, 'games/progress/taljagt/history')).entries.length, 1);
  assert.deepEqual(errors, []);
  console.log('Tre spilfamilier og 15 emblemniveauer bestod på desktop og mobil. Historik, privat adgang og ranglister bestod.');
} finally {
  await browser.close();
}
