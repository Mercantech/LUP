// Run after building the Blazor site and editor, or pass https://lup.dk.
// Only static files are requested from the server. All identities and API data are synthetic.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { browserSeed, fixtureResponse } from '../release-news/fixtures.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5280').origin;
const readStatic = createStaticReader(new URL(baseUrl));
const list = JSON.parse(fixtureResponse('/api/teacher/eval/evaluations').body);
const library = JSON.parse(fixtureResponse('/api/teacher/eval/templates').body);
const question = { id: 'scale', sectionId: 'one', type: 'SCALE', text: 'Hvordan var øvelserne?',
  stableKey: 'scale', scaleMin: 1, scaleMax: 4, choiceOptions: [], matrixItems: [], scaleLabels: [], order: 0, required: true };
const sections = [{ id: 'one', title: 'Undervisning', order: 0, stableKey: 'one', questions: [question] }];
const template = { id: 'intro', name: 'Introforløb', description: 'Den første uge', structure: sections, updatedAt: '2026-12-01' };
const summary = { ...list[0], evaluationId: 'netvaerk', totalResponses: 14, questions: [{ ...question,
  questionId: 'scale', answerCount: 14, average: 3.5, distribution: { 1: 0, 2: 0, 3: 7, 4: 7 } }] };
const browser = await chromium.launch();
try {
  for (const width of [1366, 390]) {
    const page = await browser.newPage({ viewport: {width, height: 860}, serviceWorkers: 'block' });
    const calls = [], errors = [];
    let created;
    page.on('pageerror', e => errors.push(e.message));
    page.setDefaultTimeout(15000);
    await page.route('**/*', createCaptureRouteHandler({baseUrl, readStatic, fixtures: (url, method, body) => {
      const path = new URL(url).pathname;
      if (!path.startsWith('/api/teacher/eval/')) return fixtureResponse(url, method);
      const endpoint = path.slice('/api/teacher/eval/'.length);
      calls.push(method + ' ' + endpoint);
      const reply = json => ({ status: 200, json });
      if (method === 'POST' && endpoint === 'evaluations') {
        created = { ...list[1], ...JSON.parse(body), id: 'created', sections };
        return reply(created);
      }
      if (endpoint === 'evaluations/created') return reply(created);
      if (endpoint === 'templates') return reply([template, ...library]);
      if (endpoint === 'evaluations/netvaerk') return reply({ ...list[0], sections });
      if (endpoint === 'evaluations/netvaerk/results/summary') return reply(summary);
      if (endpoint === 'evaluations/netvaerk/results/responses') return reply(Array.from({ length: 14 }, (_, i) =>
        ({ id: 'response-' + i, answers: [], submittedAt: '2026-12-01T10:00:00Z' })));
      return fixtureResponse(url, method);
    }}));
    await page.addInitScript(seed => {
      localStorage.setItem('lup-theme', 'light');
      Object.defineProperty(navigator, 'clipboard', { value: {
        writeText: async url => {
          if (window.denyClipboard) throw new Error('Afvist');
          window.copiedUrl = url;
        },
      }});
      sessionStorage.setItem('mt_access_token', seed.token);
      sessionStorage.setItem('mt_expires_at', seed.expiresAt);
    }, browserSeed());
    await page.goto(baseUrl + '/teacher/eval');
    const view = page.locator('.eval-teacher');
    const check = async selector => {
      await view.locator(selector).first().waitFor();
      const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
      assert.ok(overflow <= 1, selector + ' overflows by ' + overflow);
    };
    await check('.record-results');
    assert.equal(await view.locator('.eval-record').count(), 3);
    const search = view.getByRole('searchbox');
    const shareBase = ['127.0.0.1', 'localhost'].includes(new URL(baseUrl).hostname) ? baseUrl : 'https://lup.dk';
    await view.getByLabel('Sortér efter').selectOption('answers');
    assert.equal(await view.locator('.record-results strong').first().textContent(), '21 svar');
    await view.getByRole('button', {name: /Åbne/}).click();
    assert.equal(await view.locator('.eval-record').count(), 1);
    assert.match(await view.locator('.library-totals').innerText(), /14 svar i alt/);
    await search.fill('GF2');
    await view.getByRole('button', { name: 'Ryd filtre' }).click();
    assert.equal(await view.locator('.eval-record').count(), 3);
    await search.fill('kabel7');
    assert.equal(await view.locator('.eval-record').count(), 1);
    await view.locator('.record-copy').click();
    await view.getByText('Link kopieret').waitFor();
    assert.equal(await page.evaluate(() => window.copiedUrl), shareBase + '/eval/KABEL7');
    await page.evaluate(() => { window.denyClipboard = true; });
    await view.locator('.record-copy').click();
    assert.equal(await view.locator('.record-share input').inputValue(), shareBase + '/eval/KABEL7');
    await view.locator('.record-code').click();
    await check('.present-stage img[src^="data:image/png"]');
    assert.equal(await view.locator('.present-link').textContent(), shareBase + '/eval/KABEL7');
    await view.getByText('Luk skærm').click();
    await check('.editor-space');
    await view.getByText('Se resultater', {exact: false}).first().click();
    await view.locator('.r-statement').first().waitFor();
    assert.equal(await view.locator('.r-metrics strong').nth(1).textContent(), '8,75');
    assert.equal(await view.locator('.r-statement strong').first().textContent(), '8,75/10');
    await view.locator('.r-statement').first().click();
    await check('.results-bars');
    assert.match(await view.innerText(), /50%/);
    await view.locator('a[href="/teacher/eval"]').first().click();
    await check('.eval-record');
    assert.equal(await view.getByRole('searchbox').inputValue(), 'kabel7');
    assert.equal(await view.getByLabel('Sortér efter').inputValue(), 'answers');
    await view.getByRole('button', {name: /Åbne/}).click();
    await view.getByText('Fælles skabeloner').click();
    await check('.records');
    assert.equal(await view.locator('.template-record').count(), 4);
    await search.fill('ingen match');
    await view.getByRole('button', { name: 'Ryd filtre' }).click();
    await search.fill('afprøvet nye teknikker');
    assert.equal(await view.locator('.template-record').count(), 1);
    const preview = view.getByRole('button', { name: /Se spørgsmål/ });
    const beforePreview = calls.length;
    await preview.click();
    await check('dialog[open]');
    assert.equal(await view.locator('.template-questions section').count(), 3);
    assert.equal(await view.locator('.template-questions ol > li').count(), 8);
    assert.equal(await view.locator('.template-rows li').count(), 3);
    assert.match(await view.locator('.template-condition').innerText(), /gruppe.*Ja/);
    assert.equal(await view.locator('dialog .template-use').getAttribute('href'), '/teacher/eval/evaluations/new?templateId=afslutning');
    await page.keyboard.press('Escape');
    await view.locator('dialog').waitFor({state: 'detached'});
    assert.ok(await preview.evaluate(button => button === document.activeElement));
    assert.equal(calls.length, beforePreview);
    await view.getByText('Mine evalueringer').click();
    await check('.eval-record');
    assert.equal(await search.inputValue(), 'kabel7');
    assert.equal(await view.getByRole('button', {name: /Åbne/}).getAttribute('aria-pressed'), 'true');
    await view.getByText('Fælles skabeloner').click();
    await check('.records');
    assert.equal(await search.inputValue(), 'afprøvet nye teknikker');
    await search.fill('Introforløb');
    await view.getByText('Brug skabelon').click();
    await check('.template-option[aria-pressed=true]');
    await view.getByPlaceholder('Fx GF2').fill('H2');
    await view.getByRole('button', {name:'Opret fra skabelon'}).click();
    await check('.editor-space');
    assert.equal(created.title, template.name);
    assert.equal(created.templateId, template.id);
    assert.equal(created.classLabel, 'H2');
    assert.deepEqual(errors, []);
    console.log(width, 'px — filtre, deling, QR, resultater, forhåndsvisning og oprettelse OK.', calls.length, 'simulerede API-kald.');
    await page.close();
  }
} finally { await browser.close(); }
