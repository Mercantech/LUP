// Run against a fresh local notebook fixture. Both players complete the actual daily round.
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || 9098);
const fixture = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || 8088);
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const accounts = Object.fromEntries((await (await fetch(fixture + '/_qa/identities')).json()).map(row => [row.key, row]));
const playPath = '/games/dagens-rute';
const roundPath = '/games/daily/dagens-rute';
const progressPath = '/games/progress/dagens-rute';
const settingsPath = '/games/progress/settings';
const screenshots = process.env.DAILY_ROUTE_QA_SCREENSHOTS;
if (screenshots) await mkdir(screenshots, { recursive: true });
const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const errors = [];

async function api(account, path, method = 'GET', body) {
  const response = await fetch(fixture + '/api' + path, {
    method,
    headers: account ? {
      Authorization: 'Bearer ' + account.token, 'X-LUP-Profile-Subject': account.sub,
      'X-LUP-Daily-Subject': account.sub, 'Content-Type': 'application/json'
    } : {},
    body: body && JSON.stringify(body)
  });
  assert.ok(response.ok, path + ' returned ' + response.status);
  return response.json();
}

async function player(mobile = false) {
  const context = await browser.newContext({
    viewport: mobile ? { width: 320, height: 800 } : { width: 1440, height: 960 },
    isMobile: mobile, hasTouch: mobile, serviceWorkers: 'block'
  });
  await context.route('**/*', route => {
    const url = new URL(route.request().url());
    return ['localhost', '127.0.0.1'].includes(url.hostname) || ['blob:', 'data:'].includes(url.protocol)
      ? route.continue() : route.abort('blockedbyclient');
  });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  page.on('pageerror', error => errors.push(error.message));
  return page;
}

async function signIn(page, who) {
  await page.goto(base + '/_qa/login?user=' + who);
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
}

function shortestPath(day) {
  const neighbors = new Map(day.countries.map(country => [country.code, country.borders]));
  const paths = [[day.startCode]];
  const visited = new Set(paths[0]);
  for (const path of paths) {
    if (path.at(-1) === day.goalCode) return path;
    for (const next of neighbors.get(path.at(-1))) {
      if (visited.has(next)) continue;
      visited.add(next);
      paths.push([...path, next]);
    }
  }
  assert.fail('Ingen rute gennem det offentliggjorte kort');
}

function isTravel(request) {
  return request.method() === 'POST' && new URL(request.url()).pathname.endsWith(roundPath + '/travel');
}

// SVG path bounding boxes can include sea, another country, or an empty gap between islands.
async function clickCountry(page, code) {
  const country = page.locator('.route-map path[data-country="' + code + '"]');
  await country.scrollIntoViewIfNeeded();
  const point = await country.evaluate(path => {
    const bb = path.getBBox();
    const ctm = path.getScreenCTM();
    const slices = Array.from({ length: 31 }, (_, index) => index + 1)
      .sort((left, right) => Math.abs(left - 16) - Math.abs(right - 16));
    for (const y of slices)
      for (const x of slices) {
        const local = new DOMPoint(bb.x + bb.width * x / 32, bb.y + bb.height * y / 32);
        const pt = local.matrixTransform(ctm);
        if (path.isPointInFill(local) && document.elementFromPoint(pt.x, pt.y) === path)
          return { x: pt.x, y: pt.y };
      }
    return null;
  });
  if (point) await page.mouse.click(point.x, point.y);
  else await page.locator('.route-map [data-map-choice="' + code + '"]').click();
}

const choices = page => page.getByRole('group', { name: 'Vælg naboland' });
async function travel(page, country, { mobile = false, practice = false } = {}) {
  const choice = choices(page).locator('[data-choice="' + country + '"]');
  if (mobile) await choice.tap();
  else await choice.press('Enter');
  await choices(page).locator('[data-choice="' + country + '"][aria-pressed="true"]').waitFor();
  const confirm = page.locator('button.route-confirm');
  const reply = practice ? null : page.waitForResponse(response => isTravel(response.request()));
  if (mobile) await confirm.tap();
  else await confirm.press('Enter');
  if (reply) {
    const response = await reply;
    assert.equal(response.status(), 200);
    const round = await response.json();
    assert.equal(round.routePath.at(-1), country);
    return round;
  }
}

async function itinerary(page, codes, day) {
  const names = codes.map(code => day.countries.find(country => country.code === code).name);
  const entries = page.locator('.route-itinerary li');
  await page.locator('.route-itinerary li:last-child:nth-child(' + names.length + ')').waitFor();
  const visible = await entries.allTextContents();
  assert.equal(visible.length, names.length);
  names.forEach((name, index) => assert.ok(visible[index].includes(name), 'Rejseplanen mangler ' + name));
}

async function checkLayout(page, name) {
  const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  assert.ok(scrollWidth <= page.viewportSize().width, name + ' er ' + scrollWidth + ' px bred');
  if (screenshots) await page.screenshot({ path: resolve(screenshots, name + '.png'), fullPage: true });
}

async function enableRanking(account, fallbackName) {
  const previous = await api(account, settingsPath);
  if (!previous.displayName) await api(account, '/me/profile', 'PUT', { displayName: fallbackName });
  if (!previous.visible) await api(account, settingsPath, 'PUT', { visible: true });
  return previous.visible;
}

const restore = [];
try {
  const guest = await player();
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Spil Dagens rute' }).click();
  await guest.locator('.route-map [data-country]').first().waitFor();
  const login = guest.getByRole('link', { name: 'Log ind og spil' });
  assert.equal(new URL(await login.getAttribute('href'), base).searchParams.get('returnUrl'), playPath);
  assert.equal(await choices(guest).count(), 0);
  await checkLayout(guest, 'dagens-rute-gaest');
  const day = (await api(null, roundPath + '/daily')).route;
  assert.equal((await fetch(fixture + '/api' + roundPath + '/round')).status, 401);
  const shortest = shortestPath(day);
  assert.ok(shortest.length >= 3);
  const first = shortest[1];
  const detour = [shortest[0], first, ...shortest];
  const pupil = accounts.pupil;
  const peer = accounts.peer;
  for (const account of [pupil, peer]) {
    const initial = await api(account, roundPath + '/round');
    assert.equal(initial.version, 0, 'Start en frisk lokal fixture');
    assert.equal(initial.shortestCrossings, null);
    assert.deepEqual(initial.routePath, [day.startCode]);
  }
  await signIn(guest, 'pupil');
  await guest.goto(base + playPath);
  await choices(guest).waitFor();
  assert.equal(await guest.locator('button.route-confirm').isDisabled(), true);
  await checkLayout(guest, 'dagens-rute-desktop');

  let confirmed = 0;
  guest.on('request', request => { if (isTravel(request)) confirmed++; });
  await clickCountry(guest, first);
  await choices(guest).locator('[data-choice="' + first + '"][aria-pressed="true"]').waitFor();
  assert.equal(confirmed, 0);
  assert.deepEqual((await api(pupil, roundPath + '/round')).routePath, [day.startCode]);
  const response = guest.waitForResponse(res => isTravel(res.request()));
  await guest.locator('button.route-confirm').press('Enter');
  assert.equal((await response).status(), 200);
  await itinerary(guest, [day.startCode, first], day);
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByText('I gang', { exact: true }).waitFor();
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Fortsæt runden i Dagens rute' }).click();
  await itinerary(guest, [day.startCode, first], day);
  let official;
  for (const country of detour.slice(2)) official = await travel(guest, country);
  await guest.getByRole('heading', { name: 'Du er fremme!' }).waitFor();
  await itinerary(guest, detour, day);
  assert.equal(confirmed, detour.length - 1);
  assert.deepEqual(official.routePath, detour);
  assert.equal(official.shortestCrossings, shortest.length - 1);
  assert.equal(official.score, 98);
  const history = await api(pupil, progressPath + '/history');
  assert.equal(history.completed, 1);
  assert.equal(history.streak, 1);
  assert.equal(history.entries[0].score, 98);
  assert.equal(history.entries[0].crossings, detour.length - 1);

  await guest.getByRole('button', { name: 'Start øverunde' }).click();
  await itinerary(guest, [day.startCode], day);
  await travel(guest, first, { practice: true });
  await guest.reload();
  await itinerary(guest, [day.startCode, first], day);
  for (const country of shortest.slice(2)) await travel(guest, country, { practice: true });
  await guest.getByRole('button', { name: 'Start ny øverunde' }).waitFor();
  await itinerary(guest, shortest, day);
  await guest.getByRole('button', { name: 'Afslut øverunde' }).click();
  await itinerary(guest, detour, day);
  assert.equal(confirmed, detour.length - 1, 'Øverunden skal være lokal');
  assert.deepEqual(await api(pupil, progressPath + '/history'), history);
  assert.deepEqual((await api(pupil, roundPath + '/round')).routePath, detour);
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Se dit resultat i Dagens rute' }).click();
  await itinerary(guest, detour, day);

  const phone = await player(true);
  await signIn(phone, 'peer');
  await phone.goto(base + playPath);
  await choices(phone).waitFor();
  const mapLabel = phone.locator('.route-map .map-labels text:visible').first();
  await mapLabel.waitFor();
  const labelHeight = await mapLabel.evaluate(label => {
    const transform = label.getScreenCTM();
    return parseFloat(getComputedStyle(label).fontSize) * Math.hypot(transform.a, transform.b);
  });
  assert.ok(labelHeight >= 10, 'Kortets landenavne er kun ' + labelHeight.toFixed(1) + ' px på telefonen');
  await checkLayout(phone, 'dagens-rute-mobil');
  let best;
  for (const country of shortest.slice(1)) best = await travel(phone, country, { mobile: true });
  await phone.getByRole('heading', { name: 'Du er fremme!' }).waitFor();
  assert.equal(best.score, 100);
  assert.deepEqual(best.routePath, shortest);
  await checkLayout(phone, 'dagens-rute-resultat-mobil');

  for (const [account, name] of [[pupil, 'QA Rutegænger'], [peer, 'QA Stifinder']])
    restore.push([account, await enableRanking(account, name)]);
  const board = await api(pupil, progressPath + '/leaderboard?period=day');
  assert.deepEqual(board.entries.map(entry => [entry.rank, entry.crossings, entry.isMe]),
    [[1, shortest.length - 1, false], [2, detour.length - 1, true]]);
  const weekly = await api(pupil, progressPath + '/leaderboard?period=week');
  assert.deepEqual(weekly.entries.map(entry => entry.score), [100, 98]);
  await guest.goto(base + '/games/fremskridt?game=dagens-rute');
  const log = guest.getByRole('table', { name: 'Dine runder i Dagens rute' });
  await log.getByText((detour.length - 1) + ' grænsekryds', { exact: true }).waitFor();
  const ranking = guest.getByRole('table', { name: 'Placeringer i Dagens rute' });
  await ranking.getByRole('columnheader', { name: 'Grænsekryds' }).waitFor();
  await ranking.locator('tr.is-me').getByRole('cell', { name: String(detour.length - 1), exact: true }).waitFor();
  for (const [name, period] of [['Uge', 'week'], ['Måned', 'month']]) {
    const loaded = guest.waitForResponse(response => {
      const url = new URL(response.url());
      return url.pathname.endsWith(progressPath + '/leaderboard') && url.searchParams.get('period') === period;
    });
    await guest.getByRole('group', { name: 'Periode' }).getByRole('button', { name, exact: true }).click();
    assert.equal((await loaded).status(), 200);
    await ranking.getByRole('columnheader', { name: 'Point' }).waitFor();
    await ranking.locator('tr.is-me').getByRole('cell', { name: '98', exact: true }).waitFor();
  }
  assert.deepEqual(errors, []);
  console.log(day.regionName + ': ' + shortest[0] + ' → ' + shortest.at(-1) + ', ' + (detour.length - 1)
    + ' officielle kryds med returrejse, ' + (shortest.length - 1) + ' i øverunden og på mobil.'
    + ' Mobilkortets landenavne er ' + labelHeight.toFixed(1) + ' px. Historik og ranglister godkendt.');
} finally {
  try {
    for (const [account, visible] of restore)
      if (!visible) await api(account, settingsPath, 'PUT', { visible: false });
  } finally {
    await browser.close();
  }
}
