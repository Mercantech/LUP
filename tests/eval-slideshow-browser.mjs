// Static app files only. Evaluation data and login are synthetic, including on lup.dk.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { browserSeed, createCaptureFixtures } from '../release-news/fixtures.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5284').origin;
const readStatic = createStaticReader(new URL(baseUrl));
const browser = await chromium.launch();
const url = baseUrl + '/teacher/eval/evaluations/demo42/results/slideshow';
try {
  for (const width of [1366, 320]) {
    const page = await browser.newPage({ viewport: { width, height: 768 }, serviceWorkers: 'block',
      reducedMotion: width === 320 ? 'reduce' : 'no-preference' });
    const fixture = createCaptureFixtures('eval-slideshow');
    const errors = [], calls = [];
    let numeric = false;
    page.on('pageerror', err => errors.push(err.message));
    await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic, fixtures: async (target, method) => {
      const result = await fixture(target, method);
      const path = new URL(target).pathname;
      if (path.startsWith('/api/teacher/eval/evaluations/')) calls.push(path);
      if (numeric && path.endsWith('/results/summary')) return { status: 200, json: {
        ...JSON.parse(result.body), questions: [{
          questionId: 'rating', type: 'SCALE', text: 'Giv forløbet en samlet vurdering', scaleMin: 0, scaleMax: 10,
          average: 6.6, answerCount: 20, distribution: { 0:1, 1:0, 2:0, 3:1, 4:1, 5:2, 6:3, 7:4, 8:5, 9:1, 10:2 },
        }],
      } };
      return result;
    }}));
    await page.addInitScript(seed => {
      localStorage.setItem('lup-theme', 'light');
      sessionStorage.setItem('mt_access_token', seed.token);
      sessionStorage.setItem('mt_expires_at', seed.expiresAt);
    }, browserSeed());
    const deck = page.locator('.slideshow-shell');
    const query = selector => deck.locator(selector);
    const jump = index => deck.getByLabel('Vælg dias').selectOption({ index });
    const check = async kind => {
      await query('.slideshow-slide[data-kind="' + kind + '"]').waitFor();
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), kind);
      assert.doesNotMatch(await deck.innerText(), /NaN|Infinity|undefined/);
    };
    await page.goto(url);
    await check('title');
    assert.deepEqual(await query('.deck-totals strong').allTextContents(), ['20', '5', '14']);
    assert.equal(await query('.deck-donut strong').textContent(), '100');
    assert.deepEqual(await query('.deck-legend b').allTextContents(), ['5','11','18','35','31']);
    assert.equal(await query('.rating-face').count(), 5);
    assert.equal(await query('option').count(), 13);
    const consent = deck.getByLabel('Vis tekstsvar');
    assert.equal(await consent.isChecked(), false);
    await query('.slideshow-stage').press('Space');
    await check('pulse');
    assert.equal(await query('.slideshow-big-number').textContent(), '7,52');
    assert.deepEqual(await query('.slideshow-bar b').allTextContents(), ['66','18','16']);
    await page.keyboard.press('PageDown');
    await check('highlights');
    assert.deepEqual(await query('.results-avg').allTextContents(), ['8,90/10','8,20/10','7,70/10']);
    await jump(4);
    await check('scale');
    assert.deepEqual(await query('.slideshow-bar b').allTextContents(), ['0','1','1','6','12']);
    await jump(10);
    await check('choices');
    assert.deepEqual(await query('.slideshow-bar > span:last-child').allTextContents(), ['75%','55%','40%','30%']);
    await page.keyboard.press('End');
    await check('end');
    assert.equal(await query('blockquote').count(), 0);
    await page.keyboard.press('Home');
    await consent.check();
    await jump(12);
    await check('quotes');
    assert.equal(await query('blockquote').count(), 3);
    await consent.uncheck();
    await check('end');
    assert.equal(await query('blockquote').count(), 0);
    await deck.getByRole('button', {name:'Fuldskærm', exact:true}).click();
    await page.locator('.slideshow-shell.is-expanded').waitFor();
    await page.keyboard.press('ArrowLeft');
    await check('choices');
    await deck.getByRole('button', {name:'Afslut fuldskærm'}).click();
    await page.locator('.slideshow-shell.is-expanded').waitFor({state:'detached'});
    numeric = true;
    await page.reload();
    await check('title');
    await jump(3);
    await check('scale');
    assert.equal(await query('.rating-face').count(), 0);
    assert.equal(await query('.deck-numeric .slideshow-bar').count(), 11);
    assert.match(await query('.slideshow-avg-row').textContent(), /6,60\/10/);
    assert.ok(!calls.some(path => path.endsWith('/responses')), 'must never load individual submissions');
    assert.deepEqual(errors, []);
    console.log(width, 'px — overblik, skalaer, valg, fritekst, tastatur og fuldskærm OK');
    await page.close();
  }
} finally { await browser.close(); }
