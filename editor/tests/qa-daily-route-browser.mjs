// Run against a fresh local notebook fixture. Both players complete the actual daily round.
import assert from 'node:assert/strict';
import { mkdir, readFile } from 'node:fs/promises';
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
const unfilteredRequests = [];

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
  page.on('request', request => {
    const url = new URL(request.url());
    if (url.pathname.includes(roundPath + '/') && url.searchParams.get('mode') !== 'guess')
      unfilteredRequests.push(url.pathname);
  });
  return page;
}

async function signIn(page, who) {
  await page.goto(base + '/_qa/login?user=' + who);
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
}

function shortestPath(day, countries) {
  const neighbors = new Map(countries.map(country => [country.code, country.borders]));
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
  assert.fail('Ingen rute gennem dagens region');
}

function isTravel(request) {
  return request.method() === 'POST' && new URL(request.url()).pathname.endsWith(roundPath + '/travel');
}

const picker = page => page.getByRole('combobox', { name: 'Søg efter et land' });
const nameOf = (day, code) => day.catalog.find(country => country.code === code).name;
const visibleLabels = page => page.locator('.route-map .map-labels text:visible');

async function checkMap(page, expected, day) {
  const map = page.locator('.route-map');
  const codes = [...new Set(expected)].sort();
  await map.locator('.land[data-country="' + codes[0] + '"]').first().waitFor();
  const revealed = await map.locator('.land[data-country]').evaluateAll(lands => lands.map(land => land.dataset.country));
  assert.deepEqual([...new Set(revealed)].sort(), codes);
  for (const code of codes)
    assert.equal(await map.locator('.land[data-country="' + code + '"] title').textContent(), nameOf(day, code));
  const hidden = map.locator('.land.unknown');
  assert.ok(await hidden.count() > 0);
  assert.deepEqual(await hidden.evaluateAll(lands => [...new Set(lands.flatMap(land => {
    const style = getComputedStyle(land);
    const identifying = ['title', 'aria-label', 'data-country', 'data-map-choice', 'tabindex'].filter(attr => land.hasAttribute(attr));
    if (land.querySelector('title, text') || land.textContent.trim()) identifying.push('navn');
    if (style.cursor === 'pointer') identifying.push('klikbar');
    return identifying;
  }))]), []);
  const hiddenFills = await hidden.evaluateAll(lands => [...new Set(lands.map(land => getComputedStyle(land).fill))]);
  assert.equal(hiddenFills.length, 1, 'Alle uopdagede lande har samme farve');
  assert.equal(await map.locator('[data-map-choice], .neighbour, .selected, .can-choose').count(), 0);
  const markedCountries = await map.locator('.map-markers [data-guess]').evaluateAll(pins => pins.map(pin => pin.dataset.guess));
  assert.ok(markedCountries.every(code => codes.includes(code)));
  if (codes.length === 2) assert.equal(await map.locator('.map-markers > g').count(), 2);
  const labels = (await visibleLabels(page).allTextContents()).map(text => text.trim());
  const names = codes.map(code => nameOf(day, code));
  assert.ok(labels.every(label => names.includes(label)), 'Kortet afslører et ugættet navn: ' + labels);
  if (codes.length === 2) assert.deepEqual(labels.sort(), names.sort());
}

async function checkLog(page, codes) {
  const details = page.locator('details.route-guesses');
  if (await details.getAttribute('open') === null) await details.locator('summary').click();
  const guesses = details.locator('ol.route-guess-log li');
  await guesses.last().waitFor();
  assert.deepEqual(await guesses.evaluateAll(rows => rows.map(row => row.dataset.guess)), [...codes].reverse());
}

async function choose(page, country, day, mobile = false) {
  const input = picker(page);
  if (mobile) await input.tap();
  else await input.click();
  await input.fill(nameOf(day, country));
  const option = page.getByRole('option').and(page.locator('[data-country-option="' + country + '"]'));
  await option.waitFor();
  if (mobile) await option.tap();
  else {
    // The country's name can also match longer names. Choose the exact option with the keyboard.
    const options = page.getByRole('option');
    for (let step = 0; await input.getAttribute('aria-activedescendant') !== await option.getAttribute('id'); step++) {
      assert.ok(step <= await options.count(), 'Tastaturet kunne ikke vælge ' + country);
      await input.press('ArrowDown');
    }
    await input.press('Enter');
  }
  const confirmation = page.getByRole('button', { name: 'Gæt på ' + nameOf(day, country) });
  await confirmation.waitFor();
  if (!mobile) assert.equal(await confirmation.evaluate(button => button === document.activeElement), true);
}

async function confirmGuess(page, country, { mobile, practice, correct = true } = {}) {
  const confirm = page.locator('button.route-confirm');
  const reply = practice ? null : page.waitForResponse(response => isTravel(response.request()));
  if (mobile) await confirm.tap();
  else await confirm.press('Enter');
  if (reply) {
    const response = await reply;
    assert.equal(response.status(), 200);
    const round = await response.json();
    assert.equal(round.routeGuesses.at(-1).countryCode, country);
    assert.equal(round.routeGuesses.at(-1).isNeighbor, correct);
    if (correct) assert.equal(round.routePath.at(-1), country);
    return round;
  }
}

async function guess(page, country, day, options = {}) {
  await choose(page, country, day, options.mobile);
  return confirmGuess(page, country, options);
}

async function itinerary(page, codes, day) {
  const names = codes.map(code => nameOf(day, code));
  const entries = page.locator('.route-itinerary li');
  await page.locator('.route-itinerary li:last-child:nth-child(' + names.length + ')').waitFor();
  const visible = await entries.allTextContents();
  assert.equal(visible.length, names.length);
  names.forEach((name, index) => assert.ok(visible[index].includes(name), 'Rejseplanen mangler ' + name));
}

async function checkLayout(page, name, fullPage = true) {
  const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  assert.ok(scrollWidth <= page.viewportSize().width, name + ' er ' + scrollWidth + ' px bred');
  if (screenshots) await page.screenshot({ path: resolve(screenshots, name + '.png'), fullPage });
}

async function enableRanking(account, fallbackName) {
  const previous = await api(account, settingsPath);
  if (!previous.displayName) await api(account, '/me/profile', 'PUT', { displayName: fallbackName });
  if (!previous.visible) await api(account, settingsPath, 'PUT', { visible: true });
  return previous.visible;
}

async function checkCatalog(page, day) {
  const input = picker(page);
  await input.click();
  const options = page.getByRole('listbox').getByRole('option');
  await options.first().waitFor();
  const rows = await options.evaluateAll(elements => elements.map(element => ({
    code: element.dataset.countryOption, name: element.textContent.trim()
  })));
  assert.ok(day.catalog.length >= 240, 'Landelisten skal også indeholde øer og territorier');
  const alphabet = new Intl.Collator('da');
  assert.deepEqual(rows, [...day.catalog].sort((a, b) => alphabet.compare(a.name, b.name)));
  for (const code of ['FJI', 'GRL', 'ISL', 'JPN', 'NZL'])
    assert.ok(rows.some(row => row.code === code), 'Mangler ' + code);
  await input.press('Escape');
  assert.equal(await page.getByRole('listbox').count(), 0);
}

async function checkMapWhileGuessing(page) {
  const map = page.locator('.route-map');
  const remainsVisible = await map.evaluate(svg => {
    const rect = svg.getBoundingClientRect();
    const top = Math.max(rect.top, window.visualViewport?.offsetTop ?? 0);
    const bottom = Math.min(rect.bottom, window.visualViewport?.height ?? window.innerHeight);
    if (bottom - top < Math.min(65, rect.height / 2)) return false;
    const mid = document.elementFromPoint(rect.x + rect.width / 2, (top + bottom) / 2);
    return svg === mid || svg.contains(mid);
  });
  assert.ok(remainsVisible, 'Kortet skal kunne ses, mens man vælger et land på telefonen');
  for (const element of [page.locator('label[for="route-country-search"]'), picker(page), page.getByRole('option').first()]) {
    const readable = await element.evaluate(control => {
      const rect = control.getBoundingClientRect();
      const visibleHeight = Math.min(innerHeight, rect.bottom) - Math.max(0, rect.top);
      if (visibleHeight < rect.height - 1) return false;
      const hit = document.elementFromPoint(rect.x + rect.width / 2, Math.min(innerHeight - 1, rect.top + rect.height / 2));
      const topHit = document.elementFromPoint(rect.x + rect.width / 2, rect.top + 1);
      return (hit === control || control.contains(hit)) && (topHit === control || control.contains(topHit));
    });
    assert.ok(readable, 'Ledetekst, søgefelt og søgeresultat skal kunne ses sammen med kortet');
  }
}

const restore = [];
try {
  const route = await api(null, roundPath + '/daily?mode=guess');
  const day = route.route;
  assert.ok(day.countries.every(country => country.borders.length === 0), 'Dagens svar skal være skjult indtil ankomst');
  const boards = JSON.parse(await readFile(new URL('../../api/DailyGames/Data/route-regions.json', import.meta.url), 'utf8'));
  const region = boards.find(board => board.id === day.regionId);
  const shortest = shortestPath(day, region.countries);
  const neighbors = region.countries.find(country => country.code === day.startCode).borders;
  const wrong = region.countries.find(country => country.code !== day.startCode && country.code !== day.goalCode
    && !neighbors.includes(country.code)).code;
  const overseas = 'NZL';
  const endpoints = [day.startCode, day.goalCode];
  assert.ok(shortest.length >= 3);
  const first = shortest[1];
  const detour = [shortest[0], first, ...shortest];

  const guest = await player();
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Spil Dagens rute' }).click();
  await checkMap(guest, endpoints, day);
  const login = guest.getByRole('link', { name: 'Log ind og spil' });
  assert.equal(new URL(await login.getAttribute('href'), base).searchParams.get('returnUrl'), playPath);
  assert.equal(await picker(guest).count(), 0);
  await checkLayout(guest, 'dagens-rute-gaest');
  assert.equal((await fetch(fixture + '/api' + roundPath + '/round?mode=guess')).status, 401);
  const pupil = accounts.pupil;
  const peer = accounts.peer;
  for (const account of [pupil, peer]) {
    const initial = await api(account, roundPath + '/round?mode=guess');
    assert.equal(initial.version, 0, 'Start en frisk lokal fixture');
    assert.equal(initial.shortestCrossings, null);
    assert.deepEqual(initial.routePath, [day.startCode]);
    assert.deepEqual(initial.routeGuesses, []);
  }
  await signIn(guest, 'pupil');
  await guest.goto(base + playPath);
  await picker(guest).waitFor();
  await checkMap(guest, endpoints, day);
  assert.equal(await guest.locator('button.route-confirm').isDisabled(), true);
  await checkLayout(guest, 'dagens-rute-desktop');

  let confirmed = 0;
  guest.on('request', request => { if (isTravel(request)) confirmed++; });
  await checkCatalog(guest, day);
  const blank = await guest.locator('.route-map').innerHTML();
  await choose(guest, overseas, day);
  assert.equal(await guest.locator('.route-map').innerHTML(), blank, 'Et ubekræftet valg må ikke optræde på kortet');
  assert.equal(confirmed, 0);
  const failedFar = await confirmGuess(guest, overseas, { correct: false });
  assert.deepEqual(failedFar.routePath, [day.startCode]);
  await guest.locator('.route-feedback[data-guess="' + overseas + '"][data-correct="false"]').waitFor();
  await guest.locator('.route-map[data-view="world"] .land.guessed[data-country="' + overseas + '"]').waitFor();
  await visibleLabels(guest).filter({ hasText: nameOf(day, overseas) }).waitFor();
  await checkMap(guest, [...endpoints, overseas], day);
  await guest.reload();
  await guest.locator('.route-map[data-view="world"] .land.guessed[data-country="' + overseas + '"]').waitFor();
  await checkLog(guest, [overseas]);
  await guest.getByRole('button', { name: 'Vis ' + day.regionName, exact: true }).click();
  await guest.locator('.route-map[data-view="region"]').waitFor();
  await checkMap(guest, endpoints, day);
  await choose(guest, wrong, day);
  await checkMap(guest, endpoints, day);
  const failedNear = await confirmGuess(guest, wrong, { correct: false });
  assert.deepEqual(failedNear.routePath, [day.startCode]);
  await guest.locator('.route-feedback[data-guess="' + wrong + '"][data-correct="false"]').waitFor();
  await guest.locator('.route-map .land.guessed[data-country="' + wrong + '"]').waitFor();
  await visibleLabels(guest).filter({ hasText: nameOf(day, wrong) }).waitFor();
  await checkMap(guest, [...endpoints, wrong], day);
  await itinerary(guest, [day.startCode], day);
  await checkLayout(guest, 'dagens-rute-forkert-gaet');
  await guest.reload();
  await guest.locator('.route-map .land.guessed[data-country="' + wrong + '"]').waitFor();
  await checkLog(guest, [overseas, wrong]);
  await choose(guest, first, day);
  await checkMap(guest, [...endpoints, wrong], day);
  await confirmGuess(guest, first);
  await guest.locator('.route-feedback[data-guess="' + first + '"][data-correct="true"]').waitFor();
  await guest.locator('.route-map .land.current[data-country="' + first + '"]').waitFor();
  await checkMap(guest, [...endpoints, wrong, first], day);
  await itinerary(guest, [day.startCode, first], day);
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByText('I gang', { exact: true }).waitFor();
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Fortsæt runden i Dagens rute' }).click();
  await itinerary(guest, [day.startCode, first], day);
  let official;
  for (const country of detour.slice(2)) official = await guess(guest, country, day);
  await guest.getByRole('heading', { name: 'Du er fremme!' }).waitFor();
  await itinerary(guest, detour, day);
  const officialGuessCount = detour.length + 1; // Two misses in addition to the crossings.
  assert.equal(confirmed, officialGuessCount);
  assert.deepEqual(official.routeGuesses.map(attempt => attempt.countryCode), [overseas, wrong, ...detour.slice(1)]);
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
  await checkMap(guest, endpoints, day);
  await guess(guest, wrong, day, { practice: true, correct: false });
  await guest.locator('.route-map .land.guessed[data-country="' + wrong + '"]').waitFor();
  await itinerary(guest, [day.startCode], day);
  await guess(guest, first, day, { practice: true });
  await guest.reload();
  await itinerary(guest, [day.startCode, first], day);
  await checkLog(guest, [wrong, first]);
  for (const country of shortest.slice(2)) await guess(guest, country, day, { practice: true });
  await guest.getByRole('button', { name: 'Start ny øverunde' }).waitFor();
  await itinerary(guest, shortest, day);
  await guest.getByRole('button', { name: 'Afslut øverunde' }).click();
  await itinerary(guest, detour, day);
  assert.equal(confirmed, officialGuessCount, 'Øverunden skal være lokal');
  assert.deepEqual(await api(pupil, progressPath + '/history'), history);
  const saved = await api(pupil, roundPath + '/round?mode=guess');
  assert.deepEqual(saved.routePath, detour);
  assert.deepEqual(saved.routeGuesses, official.routeGuesses);
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Se dit resultat i Dagens rute' }).click();
  await itinerary(guest, detour, day);

  const phone = await player(true);
  await signIn(phone, 'peer');
  await phone.goto(base + playPath);
  await picker(phone).waitFor();
  const mapLabel = phone.locator('.route-map .map-labels text:visible').first();
  await mapLabel.waitFor();
  const labelHeight = await mapLabel.evaluate(label => {
    const transform = label.getScreenCTM();
    return parseFloat(getComputedStyle(label).fontSize) * Math.hypot(transform.a, transform.b);
  });
  assert.ok(labelHeight >= 10, 'Kortets landenavne er kun ' + labelHeight.toFixed(1) + ' px på telefonen');
  await checkLayout(phone, 'dagens-rute-mobil');
  let best;
  for (const [index, country] of shortest.slice(1).entries()) {
    if (index === 0) await phone.setViewportSize({ width: 320, height: 560 });
    await picker(phone).tap();
    await picker(phone).fill(nameOf(day, country));
    await phone.getByRole('option').and(phone.locator('[data-country-option="' + country + '"]')).waitFor();
    await checkMapWhileGuessing(phone);
    if (index === 0) await checkLayout(phone, 'dagens-rute-mobil-gaet', false);
    await choose(phone, country, day, true);
    best = await confirmGuess(phone, country, { mobile: true });
    if (index === 0) await phone.setViewportSize({ width: 320, height: 800 });
  }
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
  assert.deepEqual(unfilteredRequests, []);
  console.log(day.catalog.length + ' lande og områder i vælgeren. Gæt på ' + nameOf(day, wrong) + ' og '
    + nameOf(day, overseas) + ' blev gemt uden grænsekryds. ' + day.regionName + ': '
    + shortest[0] + ' → ' + shortest.at(-1) + ', ' + (detour.length - 1)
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
