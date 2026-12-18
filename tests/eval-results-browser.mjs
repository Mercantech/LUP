// Run against a built LUP site. Every API call, including teacher identity,
// is intercepted. No actual evaluation or student response is requested.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { browserSeed, createCaptureFixtures } from '../release-news/fixtures.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5284').origin;
const readStatic = createStaticReader(new URL(baseUrl));
const browser = await chromium.launch();
const url = '/teacher/eval/evaluations/demo42/results';
try {
  for (const width of [1440, 375, 320]) {
    const page = await browser.newPage({ viewport: {width, height: 900}, hasTouch: width < 500,
      reducedMotion: width === 320 ? 'reduce' : 'no-preference', serviceWorkers: 'block' });
    const errors = [];
    let mode = 'sample';
    page.on('pageerror', err => errors.push(err.message));
    const fixture = createCaptureFixtures('eval-resultater');
    await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic, fixtures: async (target, method) => {
      const result = await fixture(target, method);
      const path = new URL(target).pathname;
      if (!path.startsWith('/api/teacher/eval/evaluations/demo42') || mode === 'sample') return result;
      if (mode === 'denied') return { status: 403, json: {message: 'Ingen adgang'} };
      if (mode === 'error') return { status: 503, json: {message: 'Simuleret fejl'} };
      const data = JSON.parse(result.body);
      if (mode === 'empty') {
        if (path.endsWith('summary')) return {status:200, json:{...data, totalResponses:0, questions:[]}};
        if (path.endsWith('responses')) return {status:200, json:[]};
      }
      if (mode === 'text' && path.endsWith('summary')) data.questions = data.questions.filter(q => q.type === 'TEXT');
      if (mode === 'sections') {
        if (path.endsWith('summary')) data.questions = Array.from({length:5}, (_, i) =>
          ({ ...data.questions[0], questionId: 'q' + i }));
        if (path.endsWith('demo42')) data.sections = Array.from({length:5}, (_, i) =>
          ({ id: 's'+i, title: 'Undervisning og praktiske opgaver ' + (i+1), questions:[{id:'q'+i}] }));
      }
      return { status: 200, json: data };
    }}));
    await page.addInitScript(seed => {
      localStorage.setItem('lup-theme', 'light');
      sessionStorage.setItem('mt_access_token', seed.token);
      sessionStorage.setItem('mt_expires_at', seed.expiresAt);
    }, browserSeed());
    await page.goto(baseUrl + url);
    const root = page.locator('.results-page');
    const el = selector => root.locator(selector);
    const btn = name => root.getByRole('button', {name, exact:true});
    const nav = title => el('.r-views').getByText(title, {exact:true}).click();
    const check = async selector => {
      await el(selector).first().waitFor();
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), selector);
      assert.doesNotMatch(await root.innerText(), /NaN|Infinity|undefined/);
    };
    await check('.r-statement');
    assert.deepEqual(await el('.r-metrics strong').allTextContents(), ['20','7,52','66%','16%','14']);
    assert.equal(await el('.r-metrics small').nth(1).textContent(), 'ud af 10');
    assert.deepEqual(await el('.r-histogram strong').allTextContents(), ['2','4','8','5','1']);
    assert.deepEqual(await el('.r-legend b').allTextContents(), ['5%','11%','18%','35%','31%']);
    assert.equal(await el('.r-ring strong').textContent(), '100');
    assert.deepEqual(await el('.r-statement strong').allTextContents(), ['5,80/10','7,00/10','7,70/10','8,20/10','8,90/10']);
    assert.deepEqual(await el('.r-other .results-card').nth(1).locator('.r-bar > span:last-child').allTextContents(), ['75%','55%','40%','30%']);
    const uenig = el('.r-legend button').nth(1);
    if (width < 500) await uenig.tap();
    else await uenig.press('Space');
    assert.equal(await uenig.getAttribute('aria-pressed'),'true');
    assert.equal(await el('.r-ring strong').textContent(), '11%');
    assert.deepEqual(await el('.r-count').allTextContents(), ['25%','15%','10%','0%','5%']);
    await uenig.press('Escape');
    await el('.r-statement').first().click();
    await check('.r-breakdown');
    assert.deepEqual(await el('.r-breakdown b').allTextContents(), ['3','5','5','5','2']);
    await root.getByLabel('Sortér udsagn').selectOption('high');
    assert.equal(await el('.r-statement strong').first().textContent(), '8,90/10');
    await nav('Spørgsmål');
    await el('.r-compare summary').first().click();
    await check('.r-compare .results-bars');
    assert.match(await el('.r-compare summary').first().textContent(), /Gns\. 8,90\/10/);
    await nav('Tekstsvar');
    await root.getByLabel('Søg i tekstsvar').fill('funktioner');
    assert.equal(await el('.results-quote').count(), 1);
    await nav('Besvarelser');
    await check('.reader-detail');
    await btn('Næste besvarelse').click();
    assert.equal(await el('.reader-detail h2').textContent(),'Svar #19');
    await root.getByLabel('Søg i besvarelser').fill('#3');
    assert.equal(await el('.reader-detail h2').textContent(),'Svar #3');
    await nav('Tekstsvar');
    assert.equal(await el('.results-quote').count(), 1);
    await nav('Overblik');
    await check('.r-breakdown');
    await root.getByRole('link', {name:'Fremlæg resultater'}).click();
    const next = page.getByRole('button', {name:'Næste', exact:true});
    await page.locator('.slideshow-title').waitFor();
    await next.click();
    await page.locator('.slideshow-pulse-grid').waitFor();
    assert.equal(await page.locator('.slideshow-big-number').first().textContent(), '7,52');
    assert.match(await page.locator('.slideshow-big-label').first().textContent(), /ud af 10/);
    await next.click();
    assert.equal(await page.locator('.slideshow-rank .results-avg').first().textContent(), '8,90/10');
    await next.click();
    await next.click();
    assert.match(await page.locator('.slideshow-avg-row').textContent(), /8,90\/10/);
    await page.getByRole('link', { name:'Luk', exact:true }).click();
    await check('.r-breakdown');
    mode = 'error';
    await btn('Opdatér resultater').click();
    await check('.error');
    assert.equal(await el('.r-statement strong').first().textContent(),'8,90/10');
    mode = 'sections';
    await btn('Opdatér resultater').click();
    const select = root.getByLabel('Afsnit i vurderinger');
    await select.waitFor();
    assert.equal(await select.inputValue(),'all');
    assert.equal(await el('.r-ring strong').textContent(),'500');
    await el('.r-statement').first().click();
    assert.equal(await select.inputValue(),'s0');
    assert.equal(await el('.r-ring strong').textContent(),'100');
    await select.selectOption('items');
    await btn('Vis alle 25 udsagn').click();
    assert.equal(await el('.r-line').count(),25);
    await check('.r-ranking');
    mode = 'text';
    await btn('Opdatér resultater').click();
    await el('.r-ranking').waitFor({state:'detached'});
    await check('.r-sample');
    mode = 'denied';
    await btn('Opdatér resultater').click();
    await check('.error');
    assert.equal(await el('.r-sample').count(),0);
    mode = 'empty';
    await btn('Opdatér resultater').click();
    await check('.results-empty');
    assert.equal(await el('.r-metrics').count(),0);
    assert.deepEqual(errors,[]);
    console.log(width, 'px — nøgletal, valg, grafer, afsnit, søgning, svar, fejl, fritekst og tom visning OK');
    await page.close();
  }
} finally { await browser.close(); }
