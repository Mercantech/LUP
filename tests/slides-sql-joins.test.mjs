import assert from 'node:assert/strict';
import test from 'node:test';
import { readFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { pathToFileURL, fileURLToPath } from 'node:url';
import { join } from 'node:path';

const require = createRequire(new URL('../release-news/package.json', import.meta.url));
const { chromium } = require('playwright');
const root = fileURLToPath(new URL('../', import.meta.url));
const read = file => readFile(join(root, file), 'utf8');
const cases = JSON.parse(await read('docs/slides/sql-joins/visualize/cases.json')).cases;

test('JOIN diagram matches PostgreSQL and keeps slideshow navigation in sync', async t => {
  const browser = await chromium.launch();
  t.after(() => browser.close());
  const page = await browser.newPage({ viewport: { width: 1600, height: 900 }, reducedMotion: 'reduce' });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('requestfailed', request => errors.push(request.url()));
  await page.route(/^https?:/, route => route.abort());
  await page.goto(pathToFileURL(join(root, 'api/Slides/sql-joins/index.html')).href + '#join-kort');
  const lab = page.locator('#join-kort');
  const stage = page.locator('#stage');
  assert.equal(await lab.locator('.ec-stage-node').count(), 7);
  for (const { join: kind, customerId, rows } of cases) {
    await lab.locator('[data-owner="' + (customerId ?? 0) + '"]').click();
    await lab.locator('[data-mode="' + kind + '"]').click();
    const actual = await lab.locator('tbody tr').evaluateAll(trs =>
      trs.map(tr => [...tr.cells].map(cell => cell.textContent === 'NULL' ? null : cell.textContent)));
    assert.deepEqual(actual, rows.map(row => row.map(v => v === null ? null : String(v))));
    assert.equal(await lab.locator('.ec-arc-link').count(), customerId ? 4 : 3);
    assert.equal(await lab.locator('.ec-stage-node[data-id="o13"] text').last().textContent(), String(customerId ?? 'NULL'));
    const step = ['INNER','LEFT','RIGHT','FULL'].indexOf(kind);
    assert.equal(await stage.getAttribute('data-step'), String(step));
    assert.equal(await lab.locator('.cue:visible').getAttribute('data-when'), String(step));
  }
  await lab.getByRole('button', { name: 'Vis grupper' }).click();
  assert.match(await lab.locator('.zones').innerText(), /Clara · 13/);
  await lab.getByRole('button', { name: 'Vis forbindelser' }).click();
  await page.keyboard.press('PageDown');
  assert.equal(await stage.getAttribute('data-slide-id'), 'antal-raekker');
  await page.keyboard.press('PageUp');
  assert.equal(await lab.locator('[data-owner="3"]').getAttribute('aria-pressed'), 'true');
  await page.keyboard.press('ArrowLeft');
  assert.equal(await lab.locator('[data-mode="RIGHT"]').getAttribute('aria-pressed'), 'true');
  await lab.getByRole('button', { name: 'Ingen' }).click();
  await lab.locator('[data-mode="INNER"]').click();
  await page.keyboard.press('PageUp');
  assert.equal(await stage.getAttribute('data-slide-id'), 'full-join');
  assert.deepEqual(errors, []);
});
