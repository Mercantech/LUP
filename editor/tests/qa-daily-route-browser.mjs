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
    if (url.pathname.includes(roundPath + '/') && url.searchParams.get('mode') !== 'connect')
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

async function confirmGuess(page, country, { mobile, practice } = {}) {
  const confirm = page.locator('button.route-confirm');
  const reply = practice ? null : page.waitForResponse(response => isTravel(response.request()));
  if (mobile) await confirm.tap();
  else await confirm.press('Enter');
  if (reply) {
    const response = await reply;
    assert.equal(response.status(), 200);
    const round = await response.json();
    assert.ok(round.revealedCodes.includes(country));
    if (round.status === 0) {
      const known = new Set(round.revealedCodes);
      assert.ok(round.day.route.countries.every(land => land.borders.every(border => known.has(land.code) && known.has(border))));
      assert.equal(round.extraGuesses, null);
    }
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
  const daily = await api(null, roundPath + '/daily?mode=connect');
  const day = daily.route;
  assert.ok(day.countries.every(country => country.borders.length === 0));
  const boards = JSON.parse(await readFile(new URL('../../api/DailyGames/Data/route-regions.json', import.meta.url), 'utf8'));
  const region = boards.find(board => board.id === day.regionId);
  const shortest = shortestPath(day, region.countries);
  const interior = shortest.slice(1, -1);
  assert.ok(interior.length >= 3, 'Fixturen kræver et land midt på ruten uden kontakt til start eller mål');
  const middle = interior[Math.floor(interior.length / 2)];
  const extras = ['NZL', region.countries.find(country => !shortest.includes(country.code)
    && !country.borders.some(border => shortest.includes(border))).code];
  const endpoints = [day.startCode, day.goalCode];
  const crossingCount = shortest.length - 1;

  const guest = await player();
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Spil Dagens rute' }).click();
  await checkMap(guest, endpoints, day);
  const login = guest.getByRole('link', { name: 'Log ind og spil' });
  assert.equal(new URL(await login.getAttribute('href'), base).searchParams.get('returnUrl'), playPath);
  assert.equal(await picker(guest).count(), 0);
  assert.equal((await fetch(fixture + '/api' + roundPath + '/round?mode=connect')).status, 401);
  const pupil = accounts.pupil;
  const peer = accounts.peer;
  for (const account of [pupil, peer]) {
    const initial = await api(account, roundPath + '/round?mode=connect');
    assert.equal(initial.version, 0, 'Start en frisk lokal fixture');
    assert.deepEqual([...initial.revealedCodes].sort(), [...endpoints].sort());
    assert.equal(initial.extraGuesses, null);
  }

  await signIn(guest, 'pupil');
  await guest.goto(base + playPath);
  await picker(guest).waitFor();
  await checkCatalog(guest, day);
  let confirmed = 0;
  guest.on('request', request => { if (isTravel(request)) confirmed++; });
  const blank = await guest.locator('.route-map').innerHTML();
  await choose(guest, middle, day);
  assert.equal(await guest.locator('.route-map').innerHTML(), blank);
  assert.equal(confirmed, 0);
  const started = await confirmGuess(guest, middle);
  assert.equal(started.status, 0);
  await checkMap(guest, [...endpoints, middle], day);
  assert.equal(await guest.locator('.route-overlay').count(), 0);
  await checkLog(guest, [middle]);
  await checkLayout(guest, 'dagens-rute-midten');

  for (const code of [middle, day.goalCode]) {
    await choose(guest, code, day);
    await guest.locator('button.route-confirm').click();
    await guest.locator('.route-notice').filter({ hasText: 'allerede på kortet' }).waitFor();
  }
  assert.equal(confirmed, 1);
  await guess(guest, extras[0], day);
  await guest.locator('.route-map[data-view="world"] .land.guessed[data-country="' + extras[0] + '"]').waitFor();
  await visibleLabels(guest).filter({ hasText: nameOf(day, extras[0]) }).waitFor();
  await guest.reload();
  await guest.locator('.route-map[data-view="world"] .land.guessed[data-country="' + extras[0] + '"]').waitFor();
  await checkMap(guest, [...endpoints, middle, extras[0]], day);
  await guess(guest, extras[1], day);
  await guest.locator('.route-map[data-view="region"] .land.guessed[data-country="' + extras[1] + '"]').waitFor();
  await checkMap(guest, [...endpoints, middle, extras[1]], day);
  await guest.goto(base + '/games');
  await guest.locator('.daily-game-route').getByRole('link', { name: 'Fortsæt runden i Dagens rute' }).click();
  await checkLog(guest, [middle, ...extras]);

  // Build back from the goal. The final guess fills the gap next to the start.
  const rest = interior.filter(code => code !== middle).reverse();
  let official;
  for (const code of rest) {
    official = await guess(guest, code, day);
    if (code !== rest.at(-1)) {
      assert.equal(official.status, 0);
      await guest.locator('.route-overlay.discovered .trail-line').waitFor();
    }
  }
  await guest.getByRole('heading', { name: 'Ruten er forbundet!' }).waitFor();
  await itinerary(guest, shortest, day);
  await guest.locator('.route-overlay.complete').waitFor();
  await guest.locator('.route-map .land.guessed[data-country="' + extras[1] + '"]').waitFor();
  assert.deepEqual(official.routePath, shortest);
  assert.equal(official.status, 1);
  assert.equal(official.extraGuesses, 2);
  assert.equal(official.score, 100);
  assert.equal(confirmed, interior.length + 2);
  const history = await api(pupil, progressPath + '/history');
  assert.equal(history.completed, 1);
  assert.equal(history.streak, 1);
  assert.equal(history.entries[0].extraGuesses, 2);
  assert.equal(history.entries[0].crossings, crossingCount);
  await checkLayout(guest, 'dagens-rute-forbindelse');
  await guest.getByRole('button', { name: 'Start øverunde' }).click();
  await checkMap(guest, endpoints, day);
  await guess(guest, middle, day, { practice: true });
  await guest.reload();
  await checkMap(guest, [...endpoints, middle], day);
  for (const code of rest) await guess(guest, code, day, { practice: true });
  await guest.getByRole('button', { name: 'Start ny øverunde' }).waitFor();
  await itinerary(guest, shortest, day);
  const extraScore = guest.locator('.route-score div').filter({ has: guest.getByText('Ekstra gæt', { exact: true }) });
  assert.equal(await extraScore.locator('dd').textContent(), '0');
  await guest.getByRole('button', { name: 'Afslut øverunde' }).click();
  assert.equal(await extraScore.locator('dd').textContent(), '2');
  assert.equal(confirmed, interior.length + 2, 'Øverunden skal være lokal');
  assert.deepEqual(await api(pupil, progressPath + '/history'), history);

  const phone = await player(true);
  await signIn(phone, 'peer');
  await phone.goto(base + playPath);
  await picker(phone).waitFor();
  let best;
  for (const [index, code] of [...interior].reverse().entries()) {
    if (index === 0) {
      await phone.setViewportSize({ width: 320, height: 560 });
      await picker(phone).tap();
      await picker(phone).fill(nameOf(day, code));
      await phone.getByRole('option').and(phone.locator('[data-country-option="' + code + '"]')).waitFor();
      await checkMapWhileGuessing(phone);
      await checkLayout(phone, 'dagens-rute-mobil-forbindelse', false);
    }
    best = await guess(phone, code, day, { mobile: true });
    if (index === 0) await phone.setViewportSize({ width: 320, height: 800 });
  }
  await phone.getByRole('heading', { name: 'Ruten er forbundet!' }).waitFor();
  assert.equal(best.extraGuesses, 0);
  assert.deepEqual(best.routePath, shortest);
  for (const [account, name] of [[pupil, 'QA Rutegænger'], [peer, 'QA Stifinder']])
    restore.push([account, await enableRanking(account, name)]);
  const board = await api(pupil, progressPath + '/leaderboard?period=day');
  assert.deepEqual(board.entries.map(entry => [entry.rank, entry.crossings, entry.extraGuesses, entry.isMe]),
    [[1, crossingCount, 0, false], [2, crossingCount, 2, true]]);
  await guest.goto(base + '/games/fremskridt?game=dagens-rute');
  const log = guest.getByRole('table', { name: 'Dine runder i Dagens rute' });
  await log.getByText(new RegExp(crossingCount + ' grænsekryds')).first().waitFor();
  const ranking = guest.getByRole('table', { name: 'Placeringer i Dagens rute' });
  await ranking.getByRole('columnheader', { name: 'Grænsekryds' }).waitFor();
  await ranking.getByRole('columnheader', { name: 'Ekstra gæt' }).waitFor();
  assert.equal((await ranking.locator('tr.is-me td.player-extra').innerText()).trim(), '2');
  for (const [name, period] of [['Uge', 'week'], ['Måned', 'month']]) {
    const loaded = guest.waitForResponse(response => {
      const url = new URL(response.url());
      return url.pathname.endsWith(progressPath + '/leaderboard') && url.searchParams.get('period') === period;
    });
    await guest.getByRole('group', { name: 'Periode' }).getByRole('button', { name, exact: true }).click();
    const data = await (await loaded).json();
    assert.deepEqual(data.entries.map(entry => [entry.rank, entry.score, entry.extraGuesses]), [[1, 100, 0], [2, 100, 2]]);
    await ranking.getByRole('columnheader', { name: 'Point' }).waitFor();
  }
  assert.deepEqual(errors, []);
  assert.deepEqual(unfilteredRequests, []);
  console.log(nameOf(day, middle) + ' var første gæt. ' + shortest.map(code => nameOf(day, code)).join(' → ')
    + ': ' + crossingCount + ' grænsekryds for begge spillere. 0 ekstra gæt slog 2. Øverunde, mobil og ranglister bestået.');
} finally {
  try {
    for (const [account, visible] of restore)
      if (!visible) await api(account, settingsPath, 'PUT', { visible: false });
  } finally {
    await browser.close();
  }
}
