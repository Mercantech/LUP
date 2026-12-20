// Run against the loopback Notebook.BrowserQa fixture with the published web build.
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const origin = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT ?? '9098');
const fixture = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT ?? '8088');
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE
  ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
  : new URL('../../release-news/node_modules/playwright/index.mjs', import.meta.url).href);
const images = process.env.KNOWLEDGE_EDITOR_QA_IMAGES;
if (images) await mkdir(images, { recursive: true });

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1366, height: 900 }, serviceWorkers: 'block' });
page.setDefaultTimeout(30000);
await page.route('**/*', route => route.request().url().startsWith(origin + '/') ? route.continue() : route.abort());
const failures = [];
page.on('pageerror', error => failures.push(error.message));
page.on('request', request => {
  if (request.method() === 'POST' && request.url().endsWith('/publish'))
    failures.push('Ugyldige kladder må ikke udgives.');
});
const button = name => page.getByRole('button', { name, exact: true });
const field = name => page.getByLabel(name, { exact: true });
const selected = position => page.getByRole('heading', { name: 'Spørgsmål ' + position, exact: true }).waitFor();
const capture = async name => {
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth
    && [...document.querySelectorAll('.knowledge-editor .panel, .knowledge-editor button, .knowledge-editor select')]
      .every(el => el.getBoundingClientRect().right <= window.innerWidth + 1)), name);
  if (images) await page.screenshot({ path: resolve(images, name + '.png'), fullPage: true });
};

try {
  await page.goto(origin + '/_qa/login?user=teacher&screen=videnstjek');
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await page.goto(origin + '/videnstjek/rediger/ny?eksempel=sprog');
  await selected('1 af 3');
  assert.equal(await page.getByRole('heading', { name: /^Spørgsmål \d+$/ }).count(), 3);
  assert.equal(await field('Svarmulighed 1').inputValue(), 'Python');
  await capture('sprog');

  await button('Duplikér').click();
  await selected('2 af 4');
  await field('Titel').fill('Programmering og databaser');
  await field('Spørgsmål').fill('Hvilke to er programmeringssprog?');
  await field('Forklaring efter aflevering').fill('Python og JavaScript kan begge bruges til at skrive programmer. HTML beskriver strukturen på en webside.');
  await page.getByLabel('Spørgsmålstype').selectOption('multiple');
  await button('Ret spørgsmål 2').waitFor();
  await page.getByLabel('Korrekt svar 2').check();
  await field('Svarmulighed 3').fill('HTML');
  await page.getByText('4 af 4 spørgsmål klar').waitFor();
  await page.getByLabel('Spørgsmålstype').selectOption('single');
  await page.getByLabel('Spørgsmålstype').selectOption('multiple');
  assert.equal(await page.getByLabel('Korrekt svar 2').isChecked(), true);
  await page.getByLabel('Spørgsmålstype').selectOption('short');
  await page.getByLabel('Accepterede svar').fill('Python\nJavaScript');
  await page.getByLabel('Spørgsmålstype').selectOption('multiple');
  assert.equal(await field('Svarmulighed 3').inputValue(), 'HTML');
  assert.equal(await page.getByLabel('Korrekt svar 2').isChecked(), true);

  await page.getByText('Forklaringer til svarmuligheder', { exact: true }).click();
  await page.getByLabel('Forklaring til svar 3').fill('HTML beskriver dokumentets struktur.');
  await button('Flyt spørgsmål 2 ned').click();
  await selected('3 af 4');
  await button('Fjern spørgsmål 3').click();
  await selected('3 af 3');
  await button('Fortryd fjernelse').click();
  await selected('3 af 4');
  assert.equal(await field('Spørgsmål').inputValue(), 'Hvilke to er programmeringssprog?');
  await button('Spørgsmål 1').click();
  assert.equal(await field('Svarmulighed 3').inputValue(), 'SQL');
  await button('Spørgsmål 3').click();
  await button('Prøv som elev').click();
  await button('Tilbage til kladden').click();
  await selected('3 af 4');
  await capture('redigering');

  await button('Tilføj spørgsmål').click();
  await selected('5 af 5');
  await button('Spørgsmål 1').click();
  await button('Udgiv').click();
  await selected('5 af 5');
  await page.getByRole('alert').filter({ hasText: 'Skriv et spørgsmål' }).waitFor();
  await field('Spørgsmål').fill('Hvilket sprog bruges til at hente data i en relationel database?');
  await field('Svarmulighed 1').fill('SQL');
  await field('Svarmulighed 2').fill(' sql ');
  await page.getByLabel('Korrekt svar 1').check();
  await page.locator('.knowledge-question-footer').getByText('Gør svarmulighederne forskellige.').waitFor();
  await field('Svarmulighed 2').fill('HTML');
  await field('Link til stoffet').fill('http://usikker.test');
  await button('Gem kladde').click();
  await page.getByRole('alert').filter({ hasText: 'Brug et link' }).waitFor();
  await field('Link til stoffet').fill('/notion');
  await page.getByText('5 af 5 spørgsmål klar').waitFor();

  const dialog = page.waitForEvent('dialog');
  const leaving = page.locator('.knowledge-editor .breadcrumbs a').click();
  const confirm = await dialog;
  assert.equal(confirm.type(), 'confirm');
  await confirm.dismiss();
  await leaving;
  await selected('5 af 5');
  const save = page.waitForResponse(response => response.url().endsWith('/api/knowledge-checks')
    && response.request().method() === 'POST');
  await button('Gem kladde').click();
  const response = await save;
  assert.ok(response.ok());
  const draft = await response.json();
  assert.equal(new Set(draft.questions.map(q => q.id)).size, 5);
  assert.deepEqual(draft.questions[2].correctOptions, [0, 1]);
  assert.equal(draft.questions[2].optionExplanations[2], 'HTML beskriver dokumentets struktur.');
  assert.equal(draft.questions[0].optionExplanations ?? null, null);
  assert.equal(draft.questions[4].learnMoreUrl, '/notion');
  await page.waitForURL(url => url.pathname.endsWith(draft.id));
  await page.reload();
  await selected('1 af 5');
  await page.setViewportSize({ width: 360, height: 800 });
  await field('Vælg spørgsmål').selectOption('2');
  await selected('3 af 5');
  assert.equal(await field('Svarmulighed 3').inputValue(), 'HTML');
  await capture('mobil');
  await page.setViewportSize({ width: 320, height: 700 });
  await button('Forhåndsvis').click();
  await page.getByText('Forhåndsvisning · Spørgsmål 3 af 5').waitFor();
  await capture('mobil-visning');

  await page.goto(origin + '/_qa/login?user=teacher&screen=videnstjek&theme=dark');
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  await page.goto(origin + '/videnstjek/rediger/ny');
  await selected('1 af 1');
  await button('Fjern spørgsmål 1').click();
  await page.getByText('Byg dit første spørgsmål').waitFor();
  await button('Fortryd fjernelse').click();
  await selected('1 af 1');
  await field('Titel').fill('Databaser');
  await page.getByLabel('Spørgsmålstype').selectOption('short');
  await field('Spørgsmål').fill('Hvilken kommando henter data fra en tabel?');
  await page.getByLabel('Vurder svaret manuelt').check();
  await button('Udgiv').click();
  await page.getByRole('alert').filter({ hasText: 'Vælg et hold' }).waitFor();
  await page.getByLabel('Målgruppe').selectOption({ index: 1 });
  assert.equal(await page.locator('.knowledge-save-state [role="alert"]').count(), 0);
  assert.equal(await page.locator('html').getAttribute('data-theme'), 'dark');
  await capture('mobil-hold');
  assert.deepEqual(failures, []);
  console.log('Videnstjek-editoren bestod validering, kopiering, flytning, fortrydelse, prøve, gem og genåbning på desktop og mobil.');
} catch (error) {
  if (images) await page.screenshot({ path: resolve(images, 'error.png'), fullPage: true }).catch(() => {});
  if (failures.length > 0) console.error(failures);
  throw error;
} finally {
  await browser.close();
}
