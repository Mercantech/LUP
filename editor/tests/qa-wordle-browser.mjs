// Run against the isolated notebook fixture, never against a deployed API.
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = 'http://localhost:9098';
const fixture = 'http://127.0.0.1:8088';
const health = await fetch(fixture + '/_qa/health');
assert.equal((await health.json()).fixture, 'fictional-notebook-browser-qa');
const identities = await (await fetch(fixture + '/_qa/identities')).json();
const pupil = identities.find(identity => identity.key === 'pupil');
const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const errors = [];
const screenshotFolder = process.env.WORDLE_QA_SCREENSHOTS;
if (screenshotFolder) await mkdir(screenshotFolder, { recursive: true });

async function newClient(options = {}) {
  const context = await browser.newContext({ serviceWorkers: 'block', ...options });
  await context.route('**/*', route => {
    const url = new URL(route.request().url());
    return ['blob:', 'data:'].includes(url.protocol) || ['localhost', '127.0.0.1'].includes(url.hostname)
      ? route.continue() : route.abort('blockedbyclient');
  });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  page.on('pageerror', error => errors.push(error.message));
  return page;
}

async function signIn(page, user) {
  await page.goto(base + '/_qa/login?user=' + user);
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await page.goto(base + '/games/wordle');
}

function cells(page) {
  return page.getByRole('textbox', { name: /^Bogstav [1-5] af 5$/ });
}

async function readCells(page) {
  return cells(page).evaluateAll(inputs => inputs.map(input => input.value));
}

async function guess(page, word) {
  await cells(page).first().click();
  await page.keyboard.type(word);
  assert.equal((await readCells(page)).join(''), word.toUpperCase());
  await page.evaluate(() => { window.wordleDocumentOpen = true; });
  const response = page.waitForResponse(res => res.url().endsWith('/api/games/wordle/guess'));
  await page.keyboard.press('Enter');
  const result = await response;
  assert.equal(await page.evaluate(() => window.wordleDocumentOpen), true);
  return result;
}

try {
  const guest = await newClient();
  await guest.goto(base + '/games');
  await guest.getByRole('link', { name: 'Spil dagens Wordle' }).click();
  await guest.getByRole('heading', { name: 'Dagens Wordle', exact: true }).waitFor();
  const login = guest.getByRole('link', { name: 'Log ind og spil' });
  const loginUrl = new URL(await login.getAttribute('href'), base);
  assert.equal(loginUrl.searchParams.get('returnUrl'), '/games/wordle');
  assert.equal(await guest.getByRole('textbox').count(), 0);
  assert.equal(await guest.getByText('Dagens vært', { exact: true }).isVisible(), true);
  const metadata = await (await guest.request.get(base + '/api/games/wordle/daily')).json();
  assert.equal('answer' in metadata, false);
  assert.equal((await guest.request.get(base + '/api/games/wordle/round')).status(), 401);

  const desktop = await newClient({ viewport: { width: 1440, height: 1000 } });
  await signIn(desktop, 'pupil');
  await desktop.getByText('0 af 6 forsøg').waitFor();
  await cells(desktop).nth(3).click();
  await desktop.keyboard.insertText('æ');
  assert.deepEqual(await readCells(desktop), ['', '', '', 'Æ', '']);
  assert.equal(await desktop.getByRole('button', { name: 'Gæt', exact: true }).isEnabled(), false);
  await desktop.reload();
  await desktop.waitForFunction(() => document.querySelectorAll('[data-cell]')[3]?.value === 'Æ');
  assert.deepEqual(await readCells(desktop), ['', '', '', 'Æ', '']);
  await cells(desktop).last().click();
  await desktop.keyboard.press('Backspace');
  assert.deepEqual(await readCells(desktop), ['', '', '', '', '']);
  await desktop.evaluate(() => {
    const clipboardData = new DataTransfer();
    clipboardData.setData('text/plain', 'nøgle');
    document.activeElement.dispatchEvent(new ClipboardEvent('paste', { bubbles: true, cancelable: true, clipboardData }));
  });
  await desktop.waitForFunction(() => document.querySelector('[data-guess]').value === 'NØGLE');
  await desktop.keyboard.press('Home');
  await desktop.keyboard.press('ArrowRight');
  await desktop.keyboard.type('å');
  assert.deepEqual(await readCells(desktop), ['N', 'Å', 'G', 'L', 'E']);
  assert.equal((await guess(desktop, 'ZZZZZ')).status(), 422);
  await desktop.getByText('Ordet er ikke i ordlisten.', { exact: false }).waitFor();
  assert.equal(await desktop.getByText('0 af 6 forsøg').isVisible(), true);
  assert.deepEqual(await readCells(desktop), ['Z', 'Z', 'Z', 'Z', 'Z']);

  let firstResult;
  for (const word of ['tabel', 'scene', 'model', 'input', 'pixel', 'nøgle']) {
    const response = await guess(desktop, word);
    assert.equal(response.status(), 200, word);
    const saved = await fetch(fixture + '/api/games/wordle/round', {
      headers: { Authorization: 'Bearer ' + pupil.token }
    });
    assert.ok(saved.ok);
    const round = await saved.json();
    await desktop.getByText(`${round.guesses.length} af 6 forsøg`).waitFor();
    if (!firstResult) {
      firstResult = round;
      if (round.status === 0) {
        assert.equal(round.answer, null);
        assert.equal(round.explanation, null);
        await desktop.getByText('1 af 6 forsøg').waitFor();
        await desktop.reload();
        await desktop.getByText('1 af 6 forsøg').waitFor();
        assert.deepEqual(await readCells(desktop), ['', '', '', '', '']);
        if (screenshotFolder) await desktop.screenshot({ path: resolve(screenshotFolder, 'desktop.png'), fullPage: true });
      }
    }
    if (round.status !== 0) {
      assert.ok(round.answer && round.explanation);
      assert.equal(round.streak, 1);
      await desktop.getByText('Dagens ord var', { exact: false }).waitFor();
      await desktop.getByText(round.explanation, { exact: true }).waitFor();
      await desktop.reload();
      await desktop.getByText(round.explanation, { exact: true }).waitFor();
      break;
    }
  }

  for (const width of [390, 320]) {
    const mobile = await newClient({ viewport: { width, height: 844 }, isMobile: true, hasTouch: true });
    await signIn(mobile, 'peer');
    await mobile.getByText('0 af 6 forsøg').waitFor();
    assert.equal(await mobile.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
    await cells(mobile).first().tap();
    assert.equal(await cells(mobile).first().getAttribute('inputmode'), 'text');
    await mobile.keyboard.insertText('n');
    await mobile.getByRole('button', { name: 'Å', exact: true }).tap();
    await mobile.getByRole('button', { name: 'Slet bogstav' }).tap();
    for (const key of ['Ø', 'G', 'L', 'E']) await mobile.getByRole('button', { name: key, exact: true }).tap();
    assert.deepEqual(await readCells(mobile), ['N', 'Ø', 'G', 'L', 'E']);
    if (width === 390 && screenshotFolder)
      await mobile.screenshot({ path: resolve(screenshotFolder, 'mobile.png'), fullPage: true });
    if (width === 320) {
      await mobile.getByRole('button', { name: 'Gæt', exact: true }).tap();
      await mobile.getByText('1 af 6 forsøg').waitFor();
    }
  }

  assert.deepEqual(errors, []);
  console.log('Wordle: gæstevisning, fiktivt login, desktop, mobil 390/320, genåbning og kontoadskillelse bestod.');
} finally {
  await browser.close();
}
