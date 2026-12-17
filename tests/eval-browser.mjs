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
const quick = {
  ...form, code: 'AUTO42',
  sections: [{ id: 'one', title: 'Undervisningen', questions: [
    question('agree', 'SCALE', 'Hvor enig er du?', {
      scaleMin: 1, scaleMax: 5, scaleLabels: ['Meget uenig', 'Uenig', 'Hverken eller', 'Enig', 'Meget enig'],
      matrixItems: ['Jeg kender målet.', 'Jeg får hjælp.'],
    }),
    question('more', 'YES_NO', 'Vil du øve mere?', { choiceOptions: ['Ja', 'Nej'] }),
    question('last', 'SINGLE_CHOICE', 'Tempo', { choiceOptions: ['Langsomt', 'Tilpas', 'Hurtigt'] }),
  ] }],
};

const browser = await chromium.launch();
try {
  for (const width of [320, 390, 1366]) {
    const touch = width === 390;
    const context = await browser.newContext({ viewport: { width, height: 800 }, hasTouch: touch, serviceWorkers: 'block' });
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
      if (url.pathname === '/api/eval/AUTO42' && request.method() === 'GET') return route.fulfill({ json: quick });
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
    const step = id => page.locator('fieldset#' + id);
    const choose = (id, value) => {
      const option = step(id).getByText(value, { exact: true });
      return touch ? option.tap() : option.click();
    };
    const next = async id => {
      await text('Næste').click();
      await step(id).waitFor();
      await checkWidth();
    };
    const review = page.locator('.review-item');
    const item = title => review.filter({ hasText: title });
    const auto = page.getByRole('checkbox', { name: 'Gå automatisk videre' });
    await page.goto(origin + '/eval');
    await text('Du svarer anonymt').click();
    await text('Luk').click();
    await text('Åbn evaluering').click();
    await page.getByRole('alert').waitFor();
    assert.equal(api.length, 0);
    await page.locator('#eval-code').fill('ab 23-cd');
    await page.locator('#eval-code').press('Enter');
    await step('rows-0').waitFor();
    assert.equal(await step('rows-1').count(), 0);
    assert.equal(await auto.isChecked(), true);
    await text('Gå automatisk videre').click();
    assert.equal(await auto.isChecked(), false);
    await checkWidth();
    await text('Næste').click();
    assert.match(await step('rows-0').getByRole('alert').innerText(), /kender målet/);
    await choose('rows-0', 'Enig');
    await next('rows-1');
    assert.equal(await auto.isChecked(), false);
    await text('Næste').click();
    assert.match(await step('rows-1').getByRole('alert').innerText(), /får hjælp/);
    await choose('rows-1', 'Uenig');
    await next('extra');
    await choose('extra', 'Ja');
    await next('why');
    await step('why').locator('textarea').fill('Skal ikke med');
    await next('choice');
    await text('Tilbage').click();
    assert.equal(await step('why').locator('textarea').inputValue(), 'Skal ikke med');
    await next('choice');
    await choose('choice', 'Tilpas');
    await next('multi');
    await choose('multi', 'Øvelser');
    await choose('multi', 'Video');
    await next('score');
    assert.equal(await step('score').locator('.rating-face').count(), 0);
    await choose('score', '0');
    await next('text');
    await step('text').locator('textarea').fill('God time');
    await text('Gennemse svar').click();
    await item('Skal ikke med').waitFor();
    await checkWidth();
    assert.equal(await review.count(), 8);
    assert.match(await item('Jeg kender målet.').innerText(), /Enig/);
    assert.match(await item('Jeg får hjælp.').innerText(), /Uenig/);
    assert.equal(sent.length, 0);

    // Cancel restores the entire draft, including the branch that would be hidden.
    await item('Savner du noget?').click();
    await choose('extra', 'Nej');
    await text('Fortryd').click();
    await item('Skal ikke med').waitFor();
    assert.match(await item('Savner du noget?').innerText(), /Ja/);

    // Keeping the edit removes its entire hidden branch.
    await item('Savner du noget?').click();
    await choose('extra', 'Nej');
    await text('Til oversigten').click();
    await item('God time').waitFor();
    assert.equal(await review.count(), 7);
    assert.equal(await item('Skal ikke med').count(), 0);
    assert.match(await item('Savner du noget?').innerText(), /Nej/);
    await text('Send svar').click();
    await page.getByRole('alert').waitFor();
    assert.equal(sent.length, 1);
    assert.match(await item('Andet?').innerText(), /God time/);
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

    // Opening a new form restores the default. Pointer choices advance one step
    // at a time, but keyboard selection, the last answer and review edits wait.
    await page.clock.install();
    await page.goto(origin + '/eval/AUTO42');
    await step('agree-0').waitFor();
    assert.equal(await auto.isChecked(), true);
    assert.equal(await step('agree-0').locator('.rating-face').count(), 5);
    await checkWidth();
    await choose('agree-0', 'Uenig');
    await text('Du svarer anonymt').click();
    await page.clock.fastForward(1000);
    await text('Luk').click();
    assert.equal(await step('agree-0').isVisible(), true);
    await choose('agree-0', 'Enig');
    await step('agree-1').waitFor();
    await step('agree-1').getByRole('radio').first().press('Space');
    await page.clock.fastForward(1000);
    assert.equal(await step('agree-1').getByRole('radio').first().isChecked(), true);
    await choose('agree-1', 'Uenig');
    await step('more').waitFor();
    await choose('more', 'Ja');
    await step('last').waitFor();
    await choose('last', 'Tilpas');
    await page.clock.fastForward(1000);
    assert.equal(await step('last').isVisible(), true);
    await text('Gennemse svar').click();
    await item('Jeg kender målet.').click();
    await choose('agree-0', 'Meget enig');
    await page.clock.fastForward(1000);
    await text('Til oversigten').click();
    assert.match(await item('Jeg kender målet.').innerText(), /Meget enig/);
    assert.match(await item('Jeg får hjælp.').innerText(), /Uenig/);
    assert.equal(sent.length, 2);
    assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0);
    for (const { headers } of api) {
      for (const name of ['cookie', 'authorization', 'referer']) assert.equal(headers[name], undefined, name);
    }
    assert.deepEqual(errors, []);
    console.log(`Eval at ${width}px: anonymous GET/POST, validation, branching, navigation, review, retry, auto-advance and status pages passed`);
    await context.close();
  }
} finally {
  await browser.close();
}
