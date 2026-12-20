// Use LUP's actual assets with isolated synthetic evaluations, draft saves and credentials.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { browserSeed, fixtureResponse } from '../release-news/fixtures.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5296').origin;
const readStatic = createStaticReader(new URL(baseUrl));
const endpoint = '/api/teacher/eval/evaluations/byg42';
const browser = await chromium.launch();
try {
  for (const width of [1366, 390]) {
    const page = await browser.newPage({ viewport: {width, height: 900}, serviceWorkers:'block' });
    page.setDefaultTimeout(40000);
    const errors = [], writes = [];
    let evaluation = JSON.parse(fixtureResponse(endpoint).body);
    let template;
    page.on('pageerror', err => errors.push(err.message));
    await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic, fixtures: (url, method, body) => {
      const path = new URL(url).pathname;
      if (!path.startsWith('/api/teacher/eval/')) return fixtureResponse(url, method);
      const reply = json => ({ status: 200, json });
      if (method !== 'GET') writes.push(method + ' ' + path);
      if (path === endpoint) return reply(evaluation);
      if (method === 'PUT' && path === endpoint + '/structure') {
        const {sections} = JSON.parse(body);
        evaluation = {...evaluation, sections, questions: sections.flatMap(s => s.questions)};
        return reply(evaluation);
      }
      if (method === 'POST' && path.endsWith('/templates')) {
        const {name, description, sections} = JSON.parse(body);
        template = {id:'made', name, description, structure:sections};
        return reply(template);
      }
      if (path.endsWith('/templates/made')) return reply(template);
      return fixtureResponse(url, method);
    }}));
    await page.addInitScript(seed => {
      localStorage.setItem('lup-theme', 'light');
      sessionStorage.setItem('mt_access_token', seed.token);
      sessionStorage.setItem('mt_expires_at', seed.expiresAt);
    }, browserSeed());
    const view = page.locator('.eval-teacher');
    const btn = name => view.getByRole('button', {name, exact:true});
    const tabs = view.locator('.editor-tabs');
    const tab = name => tabs.getByText(name, {exact:false}).click();
    const check = async selector => {
      await view.locator(selector).first().waitFor();
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), selector);
    };
    const add = async type => {
      if (width > 800) await view.locator('.builder-palette [data-type="' + type + '"]').click();
      else {
        await view.locator('.mobile-tools .btn').click();
        await view.locator('.builder-dialog [data-type="' + type + '"]').click();
      }
    };
    await page.goto(baseUrl + '/teacher/eval/evaluations/byg42');
    await check('.builder-question');
    await tab('Afprøv');
    await check('.trial-run');
    const hidden = view.locator('.trial-jump:disabled');
    assert.equal(await hidden.count(), 2);
    await view.locator('.trial-jump').filter({ hasText: 'Arbejdede du' }).click();
    await view.locator('.trial-sheet').getByText('Ja', {exact:true}).click();
    assert.equal(await hidden.count(), 0);
    await view.locator('.trial-sheet').getByText('Nej', {exact:true}).click();
    assert.equal(await hidden.count(), 2);
    await tab('Forgreninger');
    await check('.br-saved');
    await btn('Liste').click();
    await check('.br-list');
    await btn('Graf').click();
    await btn('Hele grafen').click();
    await check('.react-flow__node');
    await btn('Fuld skærm').click();
    await check('.br-full');
    await page.keyboard.press('Escape');
    await view.locator('.br-full').waitFor({state:'detached'});
    await tab('Spørgsmål');
    await add('YES_NO');
    const prompt = view.locator('.prompt-input');
    await prompt.fill('Vil du øve mere?');
    await btn('Tilføj opfølgning').click();
    await view.locator('.builder-dialog [data-type="TEXT"]').click();
    await check('.branch-dialog');
    await btn('Annuller').click();
    assert.equal(await view.locator('.builder-question').count(), 4);
    await btn('Tilføj opfølgning').click();
    await view.locator('.builder-dialog [data-type="TEXT"]').click();
    await view.getByRole('combobox', {name:'Svar', exact:true}).selectOption('1');
    await btn('Gem betingelser').click();
    await prompt.fill('Hvad skal vi lave i stedet?');
    await btn('Flyt op').click();
    assert.match(await view.getByRole('alert').innerText(), /efter/);
    await btn('Gem evaluering').click();
    await view.getByText('Evalueringen er gemt.').waitFor();
    assert.deepEqual(writes, ['PUT ' + endpoint + '/structure']);
    const [first, second] = evaluation.sections;
    assert.equal(first.questions.length, 5);
    assert.deepEqual(first.questions[4].showWhen, {sourceKey:first.questions[3].stableKey,op:'choiceEquals',choiceIndexes:[1]});
    assert.equal(second.showWhen.sourceKey, first.questions[2].stableKey);
    await page.reload();
    await check('.builder-question');
    await tab('Afprøv');
    await view.locator('.trial-jump').filter({hasText:'Vil du øve mere?'}).click();
    const extra = view.locator('.trial-jump').filter({hasText:'Hvad skal vi lave i stedet?'});
    assert.ok(await extra.isDisabled());
    await view.locator('.trial-sheet').getByText('Nej', {exact:true}).click();
    assert.ok(await extra.isEnabled());
    assert.equal(writes.length, 1);
    await page.goto(baseUrl + '/teacher/eval/templates');
    await view.getByText('Ny skabelon').click();
    await check('.builder-empty');
    await view.locator('#form-title').fill('Næste forløb');
    await add('MULTI_CHOICE');
    await prompt.fill('Vælg aktiviteter');
    await view.getByLabel('Svarmulighed 1', {exact:true}).fill('Oplæg');
    await view.getByLabel('Svarmulighed 2', {exact:true}).fill('Quiz');
    await btn('Tilføj svarmulighed').click();
    await view.getByLabel('Svarmulighed 3', {exact:true}).fill('Øvelser');
    await btn('Duplikér spørgsmål').click();
    await prompt.fill('Hvilke aktiviteter vil du dele?');
    await btn('Vis kun hvis…').click();
    const options = view.locator('.br-options input');
    await options.nth(2).check();
    await options.nth(0).uncheck();
    await btn('Gem betingelser').click();
    await view.locator('.question-toggle').first().click();
    await btn('Fjern svarmulighed 3').click();
    assert.match(await view.getByRole('alert').innerText(), /forgrening/);
    await btn('Fjern svarmulighed 1').click();
    await btn('Gem skabelon').click();
    await view.getByRole('heading', {name:'Næste forløb'}).waitFor();
    assert.equal(writes.length, 2);
    const [source, target] = template.structure[0].questions;
    assert.deepEqual(source.choiceOptions,['Quiz','Øvelser']);
    assert.equal(target.showWhen.sourceKey,source.stableKey);
    assert.deepEqual(target.showWhen.choiceIndexes,[1]);
    assert.notEqual(source.stableKey,target.stableKey);
    assert.deepEqual(errors, []);
    console.log(width, 'px — afprøvning, graf, opfølgning, gem og genåbn, skabelon, duplikering og forskydning af svar OK');
    await page.close();
  }
} finally { await browser.close(); }
