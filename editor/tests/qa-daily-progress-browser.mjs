// Start a fresh loopback notebook fixture before running this script.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || 9098);
const fixture = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || 8088);
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const accounts = Object.fromEntries((await (await fetch(fixture + '/_qa/identities')).json()).map(row => [row.key, row]));
const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const errors = [];
const screenshotFolder = process.env.DAILY_BADGE_QA_SCREENSHOTS;
if (screenshotFolder) await mkdir(screenshotFolder, { recursive: true });
const progressScreens = process.env.DAILY_PROGRESS_QA_SCREENSHOTS;
if (progressScreens) await mkdir(progressScreens, { recursive: true });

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

async function signIn(page, identity) {
  await page.goto(base + '/_qa/login?user=' + identity);
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
}

function exampleTokens(round) {
  const remainingTiles = [...round.day.tiles];
  return round.example.split(' ').map(token => {
    if (!/^\d+$/.test(token)) return token;
    const index = remainingTiles.indexOf(Number(token));
    assert.notEqual(index, -1);
    remainingTiles[index] = null;
    return String(index);
  });
}

async function changePeriod(page, name, value) {
  const button = page.getByRole('group', { name: 'Periode' }).getByRole('button', { name, exact: true });
  const response = page.waitForResponse(result => {
    const url = new URL(result.url());
    return url.pathname.endsWith('/taljagt/leaderboard') && url.searchParams.get('period') === value && result.ok();
  });
  await button.focus();
  await page.keyboard.press('Enter');
  await response;
  assert.equal(await button.getAttribute('aria-pressed'), 'true');
  assert.equal(await button.evaluate(element => element === document.activeElement), true);
}

async function checkToday(page, game, title, status, action) {
  const picker = page.getByRole('navigation', { name: 'Vælg spil' });
  await picker.locator('a[aria-current="page"][href="/games/fremskridt?game=' + game + '"]').waitFor();
  assert.equal(await picker.locator('a[aria-current="page"]').count(), 1);
  const today = page.locator('.progress-today');
  await today.getByRole('heading', { name: title, exact: true }).waitFor();
  await today.locator('.today-state').filter({ hasText: status }).waitFor();
  assert.equal(await today.getByRole('link', { name: action, exact: true }).getAttribute('href'), '/games/' + game);
}

async function captureProgress(page, width, view) {
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true, width + 'px ' + view);
  if (progressScreens) {
    await page.evaluate(() => window.scrollTo({ top: 0, behavior: 'instant' }));
    await page.screenshot({ path: resolve(progressScreens, 'fremskridt-' + width + '-' + view + '.png'), fullPage: true });
  }
}

async function checkProgressLayout(page, width) {
  const ranking = page.getByRole('table', { name: /Placeringer i Taljagt/ });
  const own = ranking.locator('tr.is-me');
  await own.getByText('QA Taljæger', { exact: true }).waitFor();
  await own.getByText('Dig', { exact: true }).waitFor();
  assert.equal(await own.count(), 1);
  assert.equal(await ranking.locator('tbody tr').count(), 2);
  const switcher = page.getByRole('navigation', { name: 'Vælg visning' });
  if (width <= 390) {
    await captureProgress(page, width, 'rangliste');
    await switcher.getByRole('button', { name: 'Historik' }).tap();
    await page.getByRole('heading', { name: 'Din historik' }).waitFor();
    assert.equal(await ranking.isVisible(), false);
    await captureProgress(page, width, 'historik');
    await switcher.getByRole('button', { name: 'Rangliste' }).tap();
    await own.waitFor();
  } else {
    assert.equal(await switcher.isVisible(), false);
    await page.getByRole('heading', { name: 'Din historik' }).waitFor();
    await captureProgress(page, width, 'oversigt');
  }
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
  await guest.getByRole('navigation', { name: 'Vælg spil' }).getByRole('link', { name: 'Dagens ord' }).click();
  await guest.waitForURL(url => url.searchParams.get('game') === 'dagens-ord');
  assert.equal(new URL(await login.getAttribute('href'), base).searchParams.get('returnUrl'), '/games/fremskridt?game=dagens-ord');
  assert.equal(await guest.getByRole('heading', { name: 'Din historik' }).count(), 0);
  if (process.env.DAILY_PROGRESS_QA_ONLY !== '1') await verifyGameEmblems(guest);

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
  await signIn(draftPage, 'outsider');
  await draftPage.goto(base + '/games');
  const numbersCard = draftPage.locator('.daily-game-numbers');
  await numbersCard.getByText('Klar til spil').waitFor();
  await numbersCard.getByRole('link', { name: 'Spil Taljagt' }).click();
  await draftPage.getByRole('button', { name: /brik 1/ }).click();
  await draftPage.getByRole('link', { name: /Alle spil/ }).click();
  await numbersCard.getByText('I gang', { exact: true }).waitFor();
  await numbersCard.getByRole('link', { name: 'Fortsæt runden i Taljagt' }).click();
  assert.notEqual(await draftPage.getByLabel('Dit regnestykke').inputValue(), '');
  await draftPage.getByRole('link', { name: 'Historik og ranglister' }).click();
  await checkToday(draftPage, 'taljagt', 'Taljagt', 'Runden er i gang', 'Fortsæt runden');
  await draftPage.context().close();

  for (const [account, name] of [[pupil, 'QA Taljæger'], [peer, 'QA Regnemester']])
    await json(account, 'me/profile', 'PUT', { displayName: name });
  const example = await completeNumbers(accounts.teacher, ['0', '+', '1']);
  const winningTokens = exampleTokens(example);
  const play = await completeNumbers(pupil, winningTokens);
  assert.equal(play.score, 100);
  await completeNumbers(peer, winningTokens);
  await json(peer, settingsPath, 'PUT', { visible: true });
  const before = await json(pupil, boardPath + '?period=day');
  assert.deepEqual(before.entries.map(entry => entry.name), ['QA Regnemester']);
  assert.equal(before.own, null);

  const phone = await client({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  await signIn(phone, 'pupil');
  await phone.goto(base + '/games');
  const card = phone.locator('.daily-game-numbers');
  await card.getByText('Gennemført i dag').waitFor();
  await card.getByRole('link', { name: 'Se dit resultat i Taljagt' }).waitFor();
  await card.getByRole('link', { name: '1 dag i træk' }).tap();
  await checkToday(phone, 'taljagt', 'Taljagt', 'Dagens runde er gennemført', 'Se dit resultat');
  await phone.getByRole('heading', { name: 'Din historik' }).waitFor();
  assert.equal(await phone.getByRole('heading', { name: 'Rangliste', exact: true }).isVisible(), false);
  assert.equal(await phone.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
  const history = await json(pupil, 'games/progress/taljagt/history');
  assert.equal(history.entries.length, 1);
  assert.equal(history.entries[0].score, play.score);
  assert.equal(history.entries[0].distance, play.distance);
  assert.equal(history.streak, 1);
  const historyTable = phone.getByRole('table', { name: 'Dine runder i Taljagt' });
  await historyTable.getByRole('cell', { name: String(play.score), exact: true }).waitFor();
  await historyTable.getByText('Løst', { exact: true }).waitFor();
  await phone.getByText('99 dage igen').waitFor();
  assert.equal(await phone.locator('.game-progress-week li').count(), 7);
  assert.equal(await phone.locator('.game-progress-week .is-done[aria-current="date"]').count(), 1);
  const levels = phone.locator('details').filter({ has: phone.getByText('Se alle fem niveauer', { exact: true }) });
  await levels.locator('summary').tap();
  assert.equal(await levels.locator('a[href$="-dage"]').count(), 5);
  await levels.locator('a[href="/badges/taljagt-100-dage"]').tap();
  await phone.getByRole('heading', { name: 'Taljagt – 100 dage i træk' }).waitFor();
  await phone.goBack();
  await phone.getByRole('navigation', { name: 'Vælg visning' }).getByRole('button', { name: 'Rangliste' }).tap();
  await phone.getByRole('button', { name: 'Vis mig på ranglister' }).tap();
  await phone.getByRole('button', { name: 'Skjul mig på ranglister' }).waitFor();
  await changePeriod(phone, 'Måned', 'month');
  await changePeriod(phone, 'Uge', 'week');
  await phone.getByLabel('Vis rangliste for').selectOption(holdId);
  const ranking = phone.getByRole('table', { name: /Placeringer/ });
  await ranking.getByText('QA Regnemester', { exact: false }).waitFor();
  await ranking.getByText('QA Taljæger', { exact: false }).waitFor();
  await checkProgressLayout(phone, 390);
  await phone.setViewportSize({ width: 320, height: 844 });
  await checkProgressLayout(phone, 320);

  const desktop = await client({ viewport: { width: 1440, height: 960 } });
  await signIn(desktop, 'pupil');
  await desktop.goto(base + '/games/fremskridt?game=wordle');
  await checkToday(desktop, 'wordle', 'Dagens Wordle', 'Klar til at spille', 'Spil dagens runde');
  const picker = desktop.getByRole('navigation', { name: 'Vælg spil' });
  await picker.locator('a[aria-current="page"]').focus();
  await desktop.keyboard.press('Tab');
  assert.equal(await desktop.evaluate(() => document.activeElement.getAttribute('href')), '/games/fremskridt?game=dagens-ord');
  await desktop.keyboard.press('Enter');
  await desktop.waitForURL(url => url.searchParams.get('game') === 'dagens-ord');
  await checkToday(desktop, 'dagens-ord', 'Dagens ord', 'Klar til at spille', 'Spil dagens runde');
  await picker.getByRole('link', { name: 'Taljagt', exact: true }).click();
  await checkToday(desktop, 'taljagt', 'Taljagt', 'Dagens runde er gennemført', 'Se dit resultat');
  await checkProgressLayout(desktop, 1440);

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
  await signIn(desktop, 'outsider');
  await desktop.goto(base + '/games/fremskridt?game=taljagt');
  await checkToday(desktop, 'taljagt', 'Taljagt', 'Klar til at spille', 'Spil dagens runde');
  await desktop.getByText('Din første gennemførte runde vises her.').waitFor();
  assert.equal(await desktop.locator('.ranking-table tr.is-me').count(), 0);
  assert.equal(await desktop.getByText('QA Taljæger', { exact: true }).count(), 0);
  assert.equal(await desktop.locator('.game-progress-week .is-done').count(), 0);
  assert.deepEqual(errors, []);
  console.log('Fremskridt med fiktive resultater, privat historik, periodevalg, til- og fravalg og egen ranglisterække bestod på desktop og mobil.');
} finally {
  await browser.close();
}
