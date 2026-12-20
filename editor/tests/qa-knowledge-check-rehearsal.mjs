// Run after qa-knowledge-check-catalog on the loopback Notebook.BrowserQa fixture.
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { randomUUID } from 'node:crypto';

const origin = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || '9098');
const fixture = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || '8088');
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const identities = await (await fetch(fixture + '/_qa/identities')).json();
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE
  ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
  : new URL('../../release-news/node_modules/playwright/index.mjs', import.meta.url).href);
const images = process.env.KNOWLEDGE_QA_IMAGES;
if (images) await mkdir(images, { recursive: true });

async function api(user, route, body, method = body === undefined ? 'GET' : 'POST') {
  const identity = identities.find(item => item.key === user);
  const response = await fetch(fixture + '/api/knowledge-checks' + route, {
    method, headers: { Authorization: 'Bearer ' + identity.token, 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  assert.ok(response.ok, route + ' returned ' + response.status);
  return response.json();
}

const topic = 'Data ' + randomUUID().slice(0, 6);
const samples = [
  ['Vælg en nøgle', 'Hvad identificerer én række?', 'Primærnøgle', 'Tabelnavn', 6],
  ['Forbind tabeller', 'Hvilket nøgleord kobler to tabeller?', 'JOIN', 'LIMIT', 12],
  ['Sorter rækker', 'Hvilke ord styrer rækkefølgen?', 'ORDER BY', 'GROUP BY', 8],
];
for (const [title, prompt, right, wrong, minutes] of samples) {
  const id = randomUUID();
  const draft = await api('teacher', '', { title, topic, description: 'Grundlæggende SQL', estimatedMinutes: minutes,
    questions: [{ id, kind: 'single', prompt, options: [right, wrong], correctOptions: [0],
      acceptedAnswers: [], explanation: 'Det rigtige svar er ' + right + '.' }] });
  const quiz = await api('teacher', '/' + draft.id + '/publish', { feedbackMode: 'after-submit' });
  const path = '/publications/' + quiz.id + '/attempts';
  const attempt = await api('peer', path, {});
  const saved = await api('peer', path + '/' + attempt.id, {
    revision: attempt.revision, questionIndex: 0,
    answers: [{ questionId: id, selectedOptions: [minutes === 8 ? 0 : 1], text: null }],
  }, 'PUT');
  await api('peer', path + '/' + attempt.id + '/submit', { revision: saved.revision });
}

const before = await api('peer', '');
const browser = await chromium.launch();
const errors = [];
try {
  const page = await browser.newPage({ viewport: { width: 1400, height: 960 }, serviceWorkers: 'block' });
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(15000);
  await page.route('**/*', route => route.request().url().startsWith(origin + '/') ? route.continue() : route.abort());
  const capture = async name => {
    await page.evaluate(() => document.fonts.ready);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), name);
    if (images) await page.screenshot({ path: resolve(images, name + '.png') });
  };
  await page.goto(origin + '/_qa/login?user=peer&screen=videnstjek&theme=light');
  await page.getByRole('link', { name: 'Øv mine fejl' }).waitFor();
  await capture('oversigt');
  const search = page.getByLabel('Søg i øvelser');
  await search.fill(topic);
  await page.getByText('3 quizzer', { exact: true }).waitFor();
  const duration = page.getByRole('combobox', { name: 'Varighed' });
  await duration.selectOption('10');
  await page.getByText('2 quizzer', { exact: true }).waitFor();
  await page.getByRole('combobox', { name: 'Sortér efter' }).selectOption('tid');
  assert.equal(await page.locator('.knowledge-card h3').first().innerText(), samples[0][0]);
  await duration.selectOption('');
  await page.getByRole('link', { name: /2 Med fejl/ }).click();
  await page.getByText('2 quizzer', { exact: true }).waitFor();
  await page.getByRole('link', { name: 'Øv mine fejl' }).click();
  const seen = new Set();
  for (let i = 0; i < 2; i++) {
    await page.getByText('Spørgsmål ' + (i + 1) + ' af 2').waitFor();
    const title = await page.locator('.lup-knowledge-origin').innerText();
    seen.add(title);
    if (!i) await capture('traening');
    await page.getByRole('radio').first().check();
    await page.getByRole('button', { name: 'Tjek svar' }).click();
    await page.getByRole('heading', { name: 'Korrekt', exact: true }).waitFor();
    await page.getByRole('button', { name: i ? 'Se resultat' : 'Næste' }).click();
  }
  assert.deepEqual(seen, new Set(samples.slice(0, 2).map(([title]) => title)));
  await page.getByText('2 af 2 rigtige i øverunden').waitFor();
  await page.getByRole('button', { name: 'Tilbage til Videnstjek' }).click();
  await page.getByText('2 quizzer', { exact: true }).waitFor();
  assert.equal(await search.inputValue(), topic);
  assert.deepEqual((await api('peer', '')).history, before.history);
  await page.getByRole('button', { name: 'Ryd filtre' }).click();
  await page.waitForURL(url => !url.searchParams.has('q'));
  for (const width of [320, 390, 768, 1024, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    await capture('katalog-' + width);
  }
  await search.fill(topic);
  await duration.selectOption('10');
  await page.getByRole('link', { name: /1 Med fejl/ }).click();
  await page.getByRole('button', { name: 'Start tilfældig quiz' }).click();
  await page.getByText('Spørgsmål 1 af 1', { exact: true }).waitFor();
  await page.getByRole('link', { name: 'Alle videnstjek' }).click();
  await page.getByText('Ingen øvelser matcher din søgning.').waitFor();
  assert.equal(await duration.inputValue(), '10');
  await page.getByRole('link', { name: /1 I gang/ }).click();
  await page.getByRole('link', { name: /^Fortsæt Vælg en nøgle/ }).waitFor();
  assert.deepEqual(errors, []);
  console.log('Personligt katalog, varighed, status, sortering, træning på tværs, uændret historik, tilfældig start og returlink bestod.');
} finally {
  await browser.close();
}
