// Run against Vite (npm --prefix editor run dev:eval) or a deployed build.
// Intercept every API call in the browser so this can never add live responses.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const origin = new URL(process.argv[2] || 'http://127.0.0.1:5173').origin;
const question = (id, type, text, props = {}) => ({
  id, stableKey: id, type, text, required: true, matrixItems: [], choiceOptions: [], scaleLabels: [], ...props,
});
const form = {
  code: 'AB23CD', open: true, status: 'OPEN', title: 'Midtvejsevaluering', classLabel: 'H1',
  sections: [
    { id: 'one', title: 'Undervisningen', questions: [
      question('rows', 'SCALE', 'Hvor enig er du?', {
        scaleMin: 1, scaleMax: 3, scaleLabels: ['Uenig', 'Hverken enig eller uenig', 'Enig'],
        matrixItems: ['Jeg kender målet.', 'Jeg får hjælp.'],
      }),
      question('extra', 'YES_NO', 'Savner du noget?', { choiceOptions: ['Ja', 'Nej'] }),
      question('why', 'TEXT', 'Hvad savner du?', { showWhen: { sourceKey: 'extra', op: 'choiceEquals', choiceIndexes: [0] } }),
    ] },
    { id: 'two', title: 'Dit udbytte', questions: [
      question('choice', 'SINGLE_CHOICE', 'Tempo', { choiceOptions: ['Langsomt', 'Tilpas', 'Hurtigt'] }),
      question('multi', 'MULTI_CHOICE', 'Hvad hjalp?', { choiceOptions: ['Øvelser', 'Video'] }),
      question('score', 'SCALE', 'Din vurdering', { scaleMin: 0, scaleMax: 10 }),
      question('text', 'TEXT', 'Andet?', { required: false }),
    ] },
  ],
};

const browser = await chromium.launch();
try {
  for (const width of [320, 390, 1366]) {
    const context = await browser.newContext({ viewport: { width, height: 800 }, serviceWorkers: 'block' });
    await context.addCookies([{ name: 'testSession', value: 'not-for-surveys', url: origin }]);
    const page = await context.newPage();
    page.setDefaultTimeout(7500);
    const errors = [], sent = [], api = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.route('**/*', async route => {
      const request = route.request();
      const url = new URL(request.url());
      if (url.origin !== origin || /blazor|auth-storage/.test(url.pathname)) {
        errors.push(url.pathname);
        return route.abort();
      }
      if (!url.pathname.startsWith('/api/') && request.method() === 'GET') return route.continue();
      api.push({ path: url.pathname, headers: await request.allHeaders() });
      if (url.pathname === '/api/eval/AB23CD' && request.method() === 'GET') return route.fulfill({ json: form });
      if (url.pathname === '/api/eval/AB23CD/responses' && request.method() === 'POST') {
        sent.push(request.postDataJSON());
        if (sent.length === 1) return route.fulfill({ status: 502 });
        return route.fulfill({ status: 201, json: { id: 'ok', submittedAt: new Date().toISOString() } });
      }
      const code = url.pathname.split('/').pop();
      if (code === 'DRAFT' || code === 'CLOSED') return route.fulfill({ json: { ...form, open: false, code, status: code } });
      if (code !== 'UKENDT') errors.push(url.pathname);
      return route.fulfill({ status: 404 });
    });
    const text = value => page.getByText(value, { exact: true });
    const checkWidth = async () => assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), width);
    await page.goto(origin + '/eval');
    await text('Du svarer anonymt').click();
    await text('Luk').click();
    await text('Åbn evaluering').click();
    await page.getByRole('alert').waitFor();
    assert.equal(api.length, 0);
    await page.locator('#eval-code').fill('ab 23-cd');
    await page.locator('#eval-code').press('Enter');
    await text('Undervisningen').waitFor();
    await checkWidth();
    await text('Næste').click();
    assert.match(await page.locator('#rows-0').getByRole('alert').innerText(), /kender målet/);
    await text('Enig').nth(0).click();
    await text('Næste').click();
    assert.match(await page.locator('#rows-1').getByRole('alert').innerText(), /får hjælp/);
    await text('Uenig').nth(1).click();
    await text('Ja').click();
    await page.locator('textarea').fill('Skal ikke med');
    await text('Næste').click();
    await text('Tilpas').click();
    await text('Øvelser').click();
    await text('Video').click();
    await text('0').click();
    await page.locator('textarea').fill('God time');
    await checkWidth();
    await text('Tilbage').click();
    assert.equal(await page.locator('textarea').inputValue(), 'Skal ikke med');
    await text('Nej').click();
    assert.equal(await page.locator('textarea').count(), 0);
    await text('Næste').click();
    await text('Send svar').click();
    await page.getByRole('alert').waitFor();
    assert.equal(sent.length, 1);
    assert.equal(await page.locator('textarea').inputValue(), 'God time');
    await text('Send svar').click();
    await text('Tak for dit svar!').waitFor();
    assert.equal(sent.length, 2);
    assert.deepEqual(sent[0], sent[1]);
    assert.deepEqual(sent[1], { answers: [
      { questionId: 'rows', matrixItemIndex: 0, scaleValue: 3 },
      { questionId: 'rows', matrixItemIndex: 1, scaleValue: 1 },
      { questionId: 'extra', choiceIndexes: [1] },
      { questionId: 'choice', choiceIndexes: [1] },
      { questionId: 'multi', choiceIndexes: [0, 1] },
      { questionId: 'score', scaleValue: 0 },
      { questionId: 'text', textValue: 'God time' },
    ] });
    assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0);
    for (const [path, title] of [['/eval/s/draft', 'Vent et øjeblik'], ['/eval?code=CLOSED', 'Der er lukket for svar'], ['/eval/ukendt', 'Hvad synes du?']]) {
      await page.goto(origin + path);
      await text(title).waitFor();
      await checkWidth();
    }
    for (const { headers } of api) {
      for (const name of ['cookie', 'authorization', 'referer']) assert.equal(headers[name], undefined, name);
    }
    assert.deepEqual(errors, []);
    console.log(`Eval at ${width}px: anonymous GET/POST, validation, branching, navigation, retry and status pages passed`);
    await context.close();
  }
} finally {
  await browser.close();
}
