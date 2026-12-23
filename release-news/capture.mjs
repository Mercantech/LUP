import { readFileSync } from 'node:fs';
import { mkdir, realpath, rename, unlink, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { randomUUID } from 'node:crypto';
import { pathToFileURL } from 'node:url';
import { browserSeed, fixtureResponse, createCaptureFixtures, FIXED_TIME } from './fixtures.mjs';

export const scenarios = Object.freeze(JSON.parse(readFileSync(new URL('./scenarios.json', import.meta.url), 'utf8'))
  .map(scenario => Object.freeze(scenario)));
const byId = new Map(scenarios.map(scenario => [scenario.id, scenario]));
const navigationPaths = new Set(scenarios.map(scenario => new URL(scenario.route, 'http://fixture.invalid').pathname));
export const MAX_IMAGE_BYTES = 2 * 1024 * 1024;
export const VIEWPORT = Object.freeze({ width: 1440, height: 1100 });
const ROUTE_TIMEOUT = 25_000;
const WHOLE_TIMEOUT = 280_000;
const MAX_STATIC_BYTES = 48 * 1024 * 1024;
const STATIC_CACHE_BYTES = 128 * 1024 * 1024;
const knownReasons = new Set(['capture_unavailable', 'capture_timeout', 'capture_not_ready', 'image_too_large', 'capture_budget_exhausted']);

class CaptureFailure extends Error {
  constructor(code) { super(code); this.code = code; }
}

/** Inspect launch diagnostics locally; return only an allowlisted code, never the diagnostic itself. */
export function browserLaunchFailure(error) {
  const message = typeof error?.message === 'string' ? error.message : '';
  return /\b(?:EACCES|EROFS)\b|read[- ]only|not writable|crashpad/i.test(message)
    ? 'browser_cache_not_writable' : 'browser_launch_failed';
}

export function captureBase(value) {
  let url;
  try { url = new URL(value); } catch { throw new TypeError('A capture base must be an HTTP origin.'); }
  if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password || url.pathname !== '/' || url.search || url.hash)
    throw new TypeError('A capture base must be an HTTP origin.');
  return url;
}

/** No request headers, cookies, API keys or browser tokens are ever forwarded to the web host. */
export function classifyCaptureRequest({ url: input, method = 'GET', navigation = false }, baseUrl) {
  const base = captureBase(baseUrl);
  let url;
  try { url = new URL(input); } catch { return 'blocked'; }
  if (url.origin !== base.origin || url.username || url.password || url.hash || /[\\%]/.test(url.pathname)) return 'blocked';
  if (/^\/api(?:\/|$)/i.test(url.pathname) || /^\/hubs(?:\/|$)/i.test(url.pathname)) return 'fixture';
  if (/^\/appsettings(?:\.[A-Za-z0-9_-]+)?\.json$/.test(url.pathname)) return 'settings';
  if (!['GET', 'HEAD'].includes(method)) return 'blocked';
  if (/^\/service-worker(?:-assets|\.published)?\.js$/i.test(url.pathname)) return 'blocked';
  if (navigation) return navigationPaths.has(url.pathname) ? 'static' : 'blocked';
  const prefix = /^\/(?:_framework|_content|css|js|images|lup|assets|fonts|lib|notion-editor|image-tools|content)\//;
  const extension = /\.(?:js|mjs|css|json|wasm|dll|pdb|dat|bin|woff2?|ttf|otf|svg|png|jpe?g|gif|webp|ico|avif|md|txt|html)$/i;
  const rootAsset = /^\/(?:[A-Za-z0-9_.-]+\.styles\.css|favicon\.(?:png|ico)|icon-\d+\.png|manifest\.webmanifest)$/;
  if (!(prefix.test(url.pathname) && extension.test(url.pathname)) && !rootAsset.test(url.pathname)) return 'blocked';
  // Cache-busting is sufficient for static assets; access-token or arbitrary query channels are not forwarded.
  for (const [key, value] of url.searchParams) if (!['v', 'version', 'hash'].includes(key) || !/^[A-Za-z0-9_.-]{0,256}$/.test(value)) return 'blocked';
  return 'static';
}

async function limitedBody(response) {
  if (Number(response.headers.get('content-length')) > MAX_STATIC_BYTES) throw new CaptureFailure('capture_unavailable');
  if (!response.body?.getReader) {
    const body = Buffer.from(await response.arrayBuffer());
    if (body.length > MAX_STATIC_BYTES) throw new CaptureFailure('capture_unavailable');
    return body;
  }
  const reader = response.body.getReader(), chunks = [];
  let size = 0;
  try {
    while (true) {
      const { value, done } = await reader.read();
      if (done) break;
      size += value.length;
      if (size > MAX_STATIC_BYTES) { await reader.cancel(); throw new CaptureFailure('capture_unavailable'); }
      chunks.push(Buffer.from(value));
    }
  } finally { reader.releaseLock(); }
  return Buffer.concat(chunks, size);
}

export function createStaticReader(baseUrl, fetchImpl = fetch) {
  const cache = new Map();
  let cachedBytes = 0;
  return async url => {
    // This is a second gate, including fixture images which name a public static source.
    if (classifyCaptureRequest({ url, method: 'GET', navigation: navigationPaths.has(new URL(url).pathname) }, baseUrl) !== 'static')
      throw new CaptureFailure('capture_unavailable');
    if (cache.has(url)) return cache.get(url);
    const pending = (async () => {
      const response = await fetchImpl(url, { method: 'GET', redirect: 'error', credentials: 'omit',
        headers: { 'accept-encoding': 'identity', accept: '*/*' }, signal: AbortSignal.timeout(8_000) });
      if (!response.ok) throw new CaptureFailure('capture_unavailable');
      const body = await limitedBody(response);
      cachedBytes += body.length;
      while (cachedBytes > STATIC_CACHE_BYTES && cache.size > 1) {
        const oldest = cache.keys().next().value;
        const old = cache.get(oldest);
        cache.delete(oldest);
        old.then(value => { cachedBytes -= value.body.length; }).catch(() => {});
      }
      return { status: response.status, contentType: response.headers.get('content-type') || 'application/octet-stream',
        headers: { 'cache-control': 'no-store' }, body };
    })();
    cache.set(url, pending);
    try { return await pending; } catch (error) { cache.delete(url); throw error; }
  };
}

export function createCaptureRouteHandler({ baseUrl, readStatic, fixtures = fixtureResponse }) {
  const base = captureBase(baseUrl);
  return async route => {
    try {
      const request = route.request();
      const url = request.url(), method = request.method();
      const kind = classifyCaptureRequest({ url, method, navigation: request.isNavigationRequest() }, base);
      if (kind === 'blocked') return await route.abort('blockedbyclient');
      if (kind === 'settings') return await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({
        ApiBaseUrl: `${base.origin}/api/`, Auth: { ClientId: 'capture-fixture-only', Authority: 'https://invalid.example', RedirectPath: '/auth/callback' }
      }) });
      if (kind === 'fixture') {
        const value = await fixtures(url, method, request.postData?.() || null);
        if (value?.staticPath) {
          const source = new URL(value.staticPath, base);
          if (classifyCaptureRequest({ url: source.href, method: 'GET' }, base) !== 'static') return await route.abort('blockedbyclient');
          const asset = await readStatic(source.href);
          const github = value.headers?.['X-LUP-Project-GitHub'];
          const basis = ['readme', 'repository', 'none'].includes(github) ? { headers: { 'X-LUP-Project-GitHub': github } } : {};
          return await route.fulfill({ status: value.status, contentType: value.contentType, body: asset.body, ...basis });
        }
        return await route.fulfill(value || { status: 404, contentType: 'application/json', body: '{"error":"capture_fixture_route_missing"}' });
      }
      return await route.fulfill(await readStatic(url));
    } catch {
      // Network errors and closed pages must not expose a URL, token, header or stack to release content.
      try { await route.abort('failed'); } catch { /* The page may have closed at its route deadline. */ }
    }
  };
}

export function captureBounds(rect, viewport = VIEWPORT, heightLimit = viewport.height) {
  if (!rect || ![rect.x, rect.y, rect.width, rect.height].every(Number.isFinite) || rect.width <= 0 || rect.height <= 0)
    throw new CaptureFailure('capture_not_ready');
  const x = Math.max(0, Math.floor(rect.x)), y = Math.max(0, Math.floor(rect.y));
  const right = Math.min(viewport.width, Math.ceil(rect.x + rect.width));
  const bottom = Math.min(viewport.height, Math.ceil(rect.y + rect.height), y + Math.floor(heightLimit));
  if (right - x < 120 || bottom - y < 80) throw new CaptureFailure('capture_not_ready');
  return { x, y, width: right - x, height: bottom - y };
}

export function pngDimensions(buffer) {
  if (!Buffer.isBuffer(buffer) || buffer.length < 33 || !buffer.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))
    || buffer.toString('ascii', 12, 16) !== 'IHDR') throw new CaptureFailure('capture_not_ready');
  const width = buffer.readUInt32BE(16), height = buffer.readUInt32BE(20);
  if (!width || !height || width > VIEWPORT.width || height > VIEWPORT.height) throw new CaptureFailure('capture_not_ready');
  return { width, height };
}

function initializeBrowser(seed) {
  localStorage.clear(); sessionStorage.clear();
  localStorage.setItem('lup-theme', seed.theme);
  localStorage.setItem('lup-course', seed.course);
  if (seed.token) {
    sessionStorage.setItem('mt_access_token', seed.token);
    sessionStorage.setItem('mt_refresh_token', '');
    sessionStorage.setItem('mt_expires_at', seed.expiresAt);
  }
  let state = 424242;
  Math.random = () => { state ^= state << 13; state ^= state >>> 17; state ^= state << 5; return (state >>> 0) / 4294967296; };
}

async function prepare(page, id) {
  if (id === 'lup-city') {
    // Sample the real delivery midway between the plantation, kitchen and shop.
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await page.locator('.city-app .courier.en-route .wagon').first().waitFor();
    await page.locator('.city-app .terrain').evaluate(map => {
      for (const animation of map.getAnimations({ subtree: true })) {
        animation.pause();
        animation.currentTime = 1550;
      }
    });
  }
  if (id === 'eval-forgreninger') {
    await page.locator('.editor-tabs').getByRole('button', { name: 'Forgreninger', exact: true }).click();
    const graph = page.locator('.branch-editor');
    await graph.getByRole('button', { name: 'Graf', exact: true }).click();
    await graph.locator('.br-choose-source').first().click();
    await graph.locator('.br-choose-target').first().waitFor({ state: 'visible' });
    await page.mouse.move(0, 0);
  }
  if (id === 'olc-message') {
    await page.locator('#olc-tab-message').click();
    await page.locator('.message-sample img.custom-emoji').first().waitFor();
  }
  if (id === 'olc-musik') {
    await page.locator('.room-audio .state').filter({ hasText: 'Tændt på Infoskærm ved tavlen' }).waitFor();
  }
  if (id === 'nyhedsbjaelke') {
    await page.locator('.achievement-news .expand').click();
    await page.locator('#achievement-list li').filter({ hasText: 'Fancy Friday' }).waitFor();
  }
  if (id === 'olc-skaermadgang') {
    await page.locator('#olc-code').fill('demo');
    await page.getByRole('button', { name: 'Åbn dashboard' }).click();
    await page.locator('.olc-screen[data-olc-ready=true] .olc-health').filter({ hasText: 'Midlertidig adgang' }).waitFor();
  }
  if (id === 'flyveruten') {
    await page.locator('.atlas .map-open').click();
    await page.locator('.atlas dialog [data-go="game-design"]').click();
    await page.mouse.move(VIEWPORT.width - 160, 280);
    await page.locator('#game-design .island.parked').waitFor({ state: 'visible' });
  }
  if (id === 'project-deployments') {
    const dashboard = page.locator('.deployment-dashboard');
    await dashboard.locator('.spotlight .release-title').filter({ hasText: 'Klimastation' }).waitFor({ state: 'visible' });
    await dashboard.locator('.attempt').filter({ hasText: 'Værktøjsudlån' }).first().waitFor({ state: 'visible' });
  }
  if (id === 'project-quests') {
    await page.locator('.quest-toast .close-rewards').click();
    await page.locator('.my-quests .my-row.ready .claim-button').waitFor();
  }
  if (id === 'hold-setup') {
    await page.getByRole('button', { name: 'Nyt hold', exact: true }).click();
    const guide = page.locator('#hold-guide');
    await guide.getByRole('button', { name: 'Næste', exact: true }).waitFor({ state: 'visible' });
    await guide.getByLabel('Holdnavn', { exact: true }).fill('H3 · Fra sensor til dashboard');
    await guide.getByLabel('Klasse', { exact: true }).fill('26A');
    await guide.getByLabel('Startdato', { exact: true }).fill('2026-11-09');
    await guide.getByLabel('Slutdato', { exact: true }).fill('2026-11-20');
    await guide.getByLabel('Slutdato', { exact: true }).blur();
  }
  if (id === 'hold-project-names') {
    await page.getByRole('button', { name: 'Nyt hold', exact: true }).click();
    const guide = page.locator('#hold-guide');
    await guide.getByRole('button', { name: 'Fortsæt kladde', exact: true }).click();
    await guide.getByRole('heading', { name: 'Offentlige repos i Mercantec-GHC' }).waitFor({ state: 'visible' });
    await guide.locator('.repo-name').filter({ hasText: 'Mercantec-GHC/programmering-raske-oddere-' }).waitFor({ state: 'visible' });
  }
  if (id === 'group-git-template') {
    await page.getByRole('button', { name: 'Opret manuelt', exact: true }).click();
    const members = page.locator('.hold-members-table input[type=checkbox]');
    await members.nth(0).check();
    await members.nth(1).check();
    const form = page.locator('.hold-group-form.with-repository');
    const name = form.locator('.hold-group-name input');
    await name.fill('Raske ræve');
    await name.blur();
    await form.locator('.repository-select').selectOption('Mercantec-GHC/sensor-start');
    await form.locator('.repository-tree .repository-file').filter({ hasText: 'README.md' }).waitFor({ state: 'visible' });
    await form.locator('.save-group:enabled').waitFor({ state: 'visible' });
  }
  if (id === 'project-git' || id === 'project-repo-name') {
    await page.locator("main.project [aria-label='Projektets Git-repository'] .repo-visibility.public")
      .filter({ hasText: 'Offentligt repo' }).waitFor({ state: 'visible' });
  }
  if (id === 'project-git') {
    // The file list and README load independently.
    await page.locator('.project-git .git-files .entry').filter({ hasText: 'Klima.slnx' }).waitFor({ state: 'visible' });
  }
  if (id === 'project-repo-name') {
    await page.getByRole('button', { name: 'Omdøb repo', exact: true }).click();
    const input = page.getByLabel('Nyt navn på GitHub', { exact: true });
    await input.fill('programmering-klima-i-klasselokalet');
    await input.blur();
    await page.locator('#repo-name-help code').filter({ hasText: 'Mercantec-GHC/programmering-klima-i-klasselokalet' })
      .waitFor({ state: 'visible' });
  }
  if (id === 'project-notes-editor') {
    await page.getByRole('button', { name: 'Historik', exact: true }).click();
    await page.locator('.history li button').first().click();
    await page.locator('.history pre').waitFor({ state: 'visible' });
    await page.locator('.nb-editor-root .bn-editor').first().waitFor({ state: 'visible' });
  }
  if (id === 'velkommen-til-lup') {
    await page.getByRole('button', { name: 'Se onboarding for undervisere', exact: true }).click();
    const dialog = page.locator('dialog.home-onboarding[open]');
    await dialog.getByRole('heading', { name: 'Velkommen til LUP' }).waitFor({ state: 'visible' });
    await dialog.locator('img.speaker').waitFor({ state: 'visible' });
  }
  if (id === 'teacher-updates-more') {
    const footer = page.locator('.updates-more');
    await footer.scrollIntoViewIfNeeded();
    await footer.getByText('Viser 12 af 12 opdateringer', { exact: true }).waitFor({ state: 'visible' });
  }
  if (id.endsWith('-atmosphere')) {
    await page.locator('[data-seasonal-garlands]:not([hidden])').waitFor({ state: 'visible' });
  }
  if (id === 'easter-hare-roaming') {
    await page.locator('.library-content').waitFor({ state: 'visible' });
    await page.evaluate(() => document.fonts.ready);
    await page.waitForFunction(() => {
      const hare = document.querySelector('.seasonal-hare:not([hidden])');
      if (!hare) return false;
      const rect = hare.getBoundingClientRect();
      return rect.width > 0 && rect.y < innerHeight * .68
        && parseFloat(hare.style.getPropertyValue('--hare-lift')) < -12;
    });
  }
  if (id === 'birthday-cake') {
    await page.bringToFront();
    await page.locator('[data-cake-open]').click();
    await page.locator('[data-cake-dialog][open]').waitFor({ state: 'visible' });
    // Click through the real surface: an open but covered fullscreen dialog is not a valid capture.
    await page.locator('[data-cake-start]').click();
    for (const delay of [900, 1100, 1100]) {
      await page.waitForTimeout(delay);
      if (await page.locator('[data-cake-drop]').isDisabled()) break;
      await page.locator('[data-cake-drop]').click();
    }
    await page.locator('[data-cake-layers]').filter({ hasText: /[1-9]/ }).waitFor({ state: 'visible' });
  }
  if (id === 'birthday-cake-highscores') {
    await page.bringToFront();
    await page.locator('[data-cake-open]').click();
    await page.locator('[data-cake-dialog][open]').waitFor({ state: 'visible' });
    await page.locator('[data-cake-highscores-open]').click();
    await page.locator('[data-cake-ranking] tbody tr').first().waitFor({ state: 'visible' });
  }
  if (id === 'valentine-date') {
    await page.locator('.valentine-launcher').click();
    await page.locator('[data-valentine-character="lupp"]').click();
    await page.locator('[data-valentine-scene]').waitFor({ state: 'visible' });
  }
  if (id === 'easter-hunt') {
    await page.locator('[data-easter-egg]').waitFor({ state: 'visible' });
    await page.locator('[data-easter-open]').click();
    await page.locator('.easter-egg-card-counts').first().waitFor({ state: 'visible' });
    await page.locator('.easter-player-eggs [data-rarity="golden"]').first().waitFor({ state: 'visible' });
  }
  if (id === 'arcade-result') {
    await page.bringToFront();
    if (!await page.locator('[data-arcade-dialog]').evaluate(dialog => dialog.open))
      await page.locator('[data-arcade-open]').click();
    await page.locator('[data-arcade-game="stack"]').click();
    const stack = page.locator('[data-arcade-play="stack"]');
    await stack.locator('[data-stack-start]').click();
    await stack.locator('[data-stack-pause]').waitFor({ state: 'visible' });
    // Play the real round. Eight or slightly more normal drops reach the top;
    // the UI then calls its ordinary autosave bridge and renders the result.
    const result = stack.locator('[data-arcade-result]');
    for (let drop = 0; drop < 16 && !await result.isVisible(); drop++)
      await stack.locator('[data-stack-action="drop"]').click();
    await result.waitFor({ state: 'visible' });
    await stack.locator('[data-result-status]').filter({ hasText: /Personlig rekord|Gemt på highscore/ }).waitFor({ state: 'visible' });
  }
  if (id === 'editor') await page.locator('.notion-editor-root').getByText('Forbind sensoren, send målingen med MQTT', { exact: false }).waitFor();
  if (id === 'lectio') await page.getByRole('tab', { name: 'Elever', exact: true }).click();
  if (id === 'lectio-linking') {
    await page.getByRole('tab', { name: 'Kobling', exact: true }).click();
    await page.getByRole('heading', { name: 'Manuel Auth ↔ Lectio-kobling', exact: true }).waitFor();
    const columns = page.locator('.lectio-link-col');
    await columns.nth(0).getByPlaceholder('Søg i elevlisten eller indtast Lectio-id').fill('Anna');
    await columns.nth(0).locator('.lectio-pick').filter({ hasText: 'Anna Nielsen' }).click();
    await columns.nth(1).getByPlaceholder('Søg navn eller e-mail').fill('Anna');
    await columns.nth(1).locator('.lectio-pick').filter({ hasText: 'Anna Nielsen' }).click();
  }
  if (id === 'notebook-graph') {
    const graph = page.getByRole('button', { name: 'Åbn forbindelser og graf', exact: true });
    if (!await graph.isVisible()) {
      await page.locator('#notion-sidebar summary').filter({ hasText: 'Notesbogsværktøjer' }).click();
    }
    await graph.click();
  }
  if (id === 'notebook-graph' || id === 'page-graph') {
    await page.locator('.reference-canvas canvas').waitFor({ state: 'visible' });
    for (let index = 0; index < 3; index++) await page.getByRole('button', { name: 'Zoom ind', exact: true }).click();
  }
  if (id === 'assignment-feedback') {
    const detail = page.locator('.assignment-revision').first();
    if (!await detail.evaluate(element => element.open)) await detail.locator('summary').click();
  }
}

async function regionReady(page, selector) {
  const locator = page.locator(selector).first();
  await locator.waitFor({ state: 'visible' });
  await locator.evaluate(element => window.scrollTo(0, Math.max(0, window.scrollY + element.getBoundingClientRect().top - 12)));
  await page.evaluate(async () => {
    await Promise.race([document.fonts.ready, new Promise(resolve => setTimeout(resolve, 500))]);
    const visible = [...document.images].filter(image => { const rect = image.getBoundingClientRect(); return rect.top < innerHeight && rect.bottom > 0; });
    await Promise.race([Promise.all(visible.map(image => image.decode().catch(() => {}))), new Promise(resolve => setTimeout(resolve, 1_500))]);
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
  });
  await page.waitForFunction(selector => {
    const element = document.querySelector(selector);
    if (!element) return false;
    const statuses = [...element.querySelectorAll('[role=status], .updates-message, .nb-loading')];
    return !statuses.some(status => /^(?:Indlæser|Henter|Forbinder|Åbner)(?:\b|…|\.)/i.test(status.textContent.trim()));
  }, selector);
  const invalid = await locator.evaluate(element => {
    const text = element.innerText || '';
    const denied = /Du (?:skal være|er ikke) logget ind|Log ind som underviser|Denne side er kun for undervisere|Adgang nægtet|An unhandled error has occurred/i.test(text);
    const visible = node => { const r = node.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
    return denied || [...element.querySelectorAll('[role=alert], .callout.bad, .nb-error, .notion-error')].some(node => visible(node) && node.textContent.trim())
      || [...element.querySelectorAll('img')].some(image => { const r = image.getBoundingClientRect(); return r.width > 0 && r.height > 0 && r.top < innerHeight && r.bottom > 0 && (!image.complete || !image.naturalWidth); });
  });
  if (invalid || await page.locator('#blazor-error-ui').isVisible().catch(() => false)) throw new CaptureFailure('capture_not_ready');
  return locator;
}

async function saveImage(page, locator, outputDir, id) {
  const region = await locator.boundingBox();
  let clip = captureBounds(region);
  let bytes;
  for (let attempt = 0; attempt < 5; attempt++) {
    bytes = await page.screenshot({ type: 'png', clip, animations: id === 'lup-city' ? 'allow' : 'disabled', caret: 'hide', scale: 'css' });
    pngDimensions(bytes);
    if (bytes.length <= MAX_IMAGE_BYTES) break;
    if (clip.height <= 180) throw new CaptureFailure('image_too_large');
    clip = { ...clip, height: Math.max(180, Math.floor(clip.height * 0.7)) };
  }
  if (bytes.length > MAX_IMAGE_BYTES) throw new CaptureFailure('image_too_large');
  const destination = path.join(outputDir, `${id}.png`), temporary = path.join(outputDir, `.${id}-${randomUUID()}.png`);
  try { await writeFile(temporary, bytes, { flag: 'wx' }); await rename(temporary, destination); }
  finally { await unlink(temporary).catch(() => {}); }
  return destination;
}

async function boundedClose(value) {
  if (!value) return;
  await Promise.race([value.close().catch(() => {}), new Promise(resolve => setTimeout(resolve, 2_000))]);
}

async function captureOne(browser, scenario, base, outputDir, readStatic, timeout) {
  let context, timer;
  const work = async () => {
    context = await browser.newContext({ viewport: VIEWPORT, deviceScaleFactor: 1, locale: 'da-DK', timezoneId: 'Europe/Copenhagen',
      serviceWorkers: 'block', reducedMotion: scenario.id === 'flyveruten' ? 'no-preference' : 'reduce', colorScheme: 'light' });
    await context.route('**/*', createCaptureRouteHandler({ baseUrl: base, readStatic, fixtures: createCaptureFixtures(scenario.id) }));
    if (typeof context.routeWebSocket !== 'function') throw new CaptureFailure('capture_unavailable');
    await context.routeWebSocket('**/*', socket => socket.close());
    // Ambient decorations are public and need no account/avatar fixture.
    await context.addInitScript(initializeBrowser, browserSeed({
      guest: scenario.guest === true || scenario.id === 'public-home' || scenario.id.endsWith('-atmosphere') || scenario.id === 'easter-hare-roaming',
      pupil: scenario.pupil, theme: scenario.theme
    }));
    const page = await context.newPage();
    page.setDefaultTimeout(Math.min(timeout, ROUTE_TIMEOUT));
    page.setDefaultNavigationTimeout(Math.min(timeout, ROUTE_TIMEOUT));
    if (!page.clock?.setFixedTime) throw new CaptureFailure('capture_unavailable');
    await page.clock.setFixedTime(new Date(FIXED_TIME));
    await page.goto(new URL(scenario.route, base).href, { waitUntil: 'domcontentloaded' });
    await page.locator(scenario.ready || scenario.selector).first().waitFor({ state: 'visible' });
    await prepare(page, scenario.id);
    const locator = await regionReady(page, scenario.selector);
    const destination = await saveImage(page, locator, outputDir, scenario.id);
    if (scenario.id === 'birthday-cake' || scenario.id === 'birthday-cake-highscores') {
      await page.locator('[data-cake-close]').click();
      await page.waitForFunction(() => !document.fullscreenElement);
    }
    return { path: destination, alt: `Skærmbillede af ${scenario.title}. Optaget med isolerede testdata.`, ok: true };
  };
  try {
    return await Promise.race([work(), new Promise((_, reject) => { timer = setTimeout(() => reject(new CaptureFailure('capture_timeout')), timeout); })]);
  } catch (error) {
    return { ok: false, reason: knownReasons.has(error?.code) ? error.code : error?.name === 'TimeoutError' ? 'capture_timeout' : 'capture_not_ready' };
  } finally { clearTimeout(timer); await boundedClose(context); }
}

/** Captures only registered, real UI scenarios. A failed or unknown scenario never supplies a substitute image. */
export async function captureScenarios({ baseUrl, outputDir, scenarioIds } = {}) {
  const requested = scenarioIds === undefined ? scenarios.map(scenario => scenario.id) : Array.isArray(scenarioIds) ? [...new Set(scenarioIds)] : [];
  const result = Object.create(null);
  for (const id of requested) if (typeof id === 'string') result[id] = { ok: false, reason: byId.has(id) ? 'capture_unavailable' : 'unsupported_scenario' };
  const selected = requested.filter(id => typeof id === 'string' && byId.has(id)).map(id => byId.get(id));
  if (!selected.length) return result;
  const deadline = Date.now() + WHOLE_TIMEOUT;
  let browser;
  try {
    const base = captureBase(baseUrl);
    if (typeof outputDir !== 'string' || !outputDir.trim()) throw new CaptureFailure('capture_unavailable');
    await mkdir(outputDir, { recursive: true });
    const directory = await realpath(outputDir);
    const module = process.env.PLAYWRIGHT_MODULE
      ? await import(pathToFileURL(path.resolve(process.env.PLAYWRIGHT_MODULE)).href) : await import('playwright');
    try {
      browser = await module.chromium.launch({ headless: true, args: ['--no-proxy-server'],
        ...(process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE ? { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE } : {}) });
    } catch (error) { throw new CaptureFailure(browserLaunchFailure(error)); }
    const readStatic = createStaticReader(base);
    // Fullscreen and real game input need an exclusive foreground page. Let the
    // ordinary captures share workers only after these contexts have closed.
    const exclusive = selected.filter(scenario => scenario.exclusive === true);
    const ordinary = selected.filter(scenario => scenario.exclusive !== true);
    for (const scenario of exclusive) {
      const remaining = deadline - Date.now() - 3_000;
      result[scenario.id] = remaining < 1_000 ? { ok: false, reason: 'capture_budget_exhausted' }
        : await captureOne(browser, scenario, base, directory, readStatic, Math.min(ROUTE_TIMEOUT, remaining));
    }
    let next = 0;
    const run = async () => {
      while (next < ordinary.length) {
        const scenario = ordinary[next++];
        const remaining = deadline - Date.now() - 3_000;
        result[scenario.id] = remaining < 1_000 ? { ok: false, reason: 'capture_budget_exhausted' }
          : await captureOne(browser, scenario, base, directory, readStatic, Math.min(ROUTE_TIMEOUT, remaining));
      }
    };
    await Promise.all([run(), run()]);
  } catch (error) {
    const reason = ['browser_cache_not_writable', 'browser_launch_failed'].includes(error?.code) ? error.code : 'capture_unavailable';
    for (const scenario of selected) if (result[scenario.id].reason === 'capture_unavailable') result[scenario.id] = { ok: false, reason };
  }
  finally { await boundedClose(browser); }
  return result;
}
