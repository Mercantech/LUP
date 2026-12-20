// Run against qa-notebook-harness.mjs. Only Knud's quiz API is simulated, per browser context.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir, readFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const origin = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || '9098');
const fixture = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || '8088');
assert.equal((await (await fetch(fixture + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE
  ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
  : new URL('../../release-news/node_modules/playwright/index.mjs', import.meta.url).href);
const images = process.env.KNOWLEDGE_QA_IMAGES;
if (images) await mkdir(images, { recursive: true });

const { drafts } = JSON.parse(await readFile(new URL('../../api/KnowledgeChecks/CharacterTemplates.json', import.meta.url)));
const { draft, characterSlug, intro, difficulty } = drafts.find(item => item.key === 'knud-fra-terminal-til-drift');
const [first, second] = draft.questions;
assert.equal(first.kind, 'single');
const right = first.correctOptions[0];
const wrong = first.options.findIndex((_, index) => !first.correctOptions.includes(index));

const browser = await chromium.launch();
try {
  await mission(1377, 962, 'light', right);
  await mission(390, 844, 'dark', wrong);
  console.log('Knuds øvelse bestod med hint, udelukkelse, korrekt og forkert svar, reaktioner, navigation og genindlæsning.');
} finally {
  await browser.close();
}

async function mission(width, height, theme, choice) {
  const page = await browser.newPage({ viewport: { width, height }, serviceWorkers: 'block', reducedMotion: 'reduce' });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(20000);
  const { publication, attempt } = await quizFixture(page);
  const button = name => page.getByRole('button', { name, exact: true });
  const answers = page.locator('.lup-knowledge-options').getByRole('radio');
  const question = text => page.getByText(text, { exact: true }).waitFor();
  const reaction = async mood => {
    const image = page.locator('.kc-companion img[data-mood="' + mood + '"]');
    await image.waitFor();
    await image.evaluate(img => img.decode());
    return image.getAttribute('src');
  };
  const capture = async name => {
    await page.evaluate(() => document.fonts.ready);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert.ok(overflow <= 1, name + ' exceeds the viewport by ' + overflow + 'px');
    if (!images) return;
    const filename = resolve(images, 'knud-' + page.viewportSize().width + '-' + name);
    await page.screenshot({ path: filename + '.png', animations: 'disabled' });
    if (await page.evaluate(() => document.documentElement.scrollHeight > innerHeight))
      await page.screenshot({ path: filename + '-hel.png', animations: 'disabled', fullPage: true });
  };

  await page.goto(origin + '/_qa/login?user=pupil&screen=quiz&publication=' + publication.id + '&theme=' + theme);
  await page.waitForURL(url => url.pathname === '/videnstjek/' + publication.id);
  await button('Start videnstjek').waitFor();
  assert.equal(await page.locator('html').getAttribute('data-theme'), theme);
  await capture('start-' + theme);
  await button('Start videnstjek').click();
  await question(first.prompt);
  await page.getByRole('link', { name: 'Vært: Knud Kernal', exact: true }).waitFor();
  const thinking = await reaction('thinking');
  assert.equal(await answers.count(), first.options.length);
  assert.ok(await button('Tjek svar').isDisabled());
  await capture('besvar-' + theme);

  if (width === 390) {
    await page.setViewportSize({ width: 320, height: 710 });
    await capture('besvar-' + theme);
    await page.setViewportSize({ width, height });
  }
  await page.evaluate(() => window.lupTheme.set('christmas'));
  assert.equal(await page.locator('html').getAttribute('data-theme'), 'christmas');
  await capture('besvar-christmas');
  if (width === 390) {
    const last = button('Udeluk svar D');
    assert.ok(await last.evaluate(node => {
      const { x, y, width, height } = node.getBoundingClientRect();
      return node.contains(document.elementFromPoint(x + width / 2, y + height / 2));
    }), 'The Christmas shortcut must leave the last answer accessible');
    await last.click();
    await button('Gendan svar D').click();
  }
  await page.evaluate(value => window.lupTheme.set(value), theme);

  await button('Få et hint').click();
  const hint = page.locator('.kc-hint');
  await hint.waitFor();
  assert.match(await hint.innerText(), /kolde fødder/);
  await reaction('hint');
  await capture('hint');
  await button('Skjul hint').click();
  await hint.waitFor({ state: 'hidden' });
  await reaction('thinking');

  await button('Udeluk svar A').click();
  await page.locator('.lup-knowledge-prompt').focus();
  await page.keyboard.press('a');
  assert.ok(await answers.first().isDisabled());
  assert.ok(await button('Tjek svar').isDisabled());
  await capture('udelukket');
  await button('Spring over').click();
  await question(second.prompt);
  assert.ok(await answers.first().isEnabled());
  await button('Forrige').click();
  await question(first.prompt);
  assert.ok(await answers.first().isDisabled());
  await button('Gendan svar A').click();
  assert.ok(await answers.first().isEnabled());

  await answers.nth(choice).check();
  await reaction('ready');
  assert.ok(await button('Udeluk svar ' + String.fromCharCode(65 + choice)).isDisabled());
  assert.ok(await button('Tjek svar').isEnabled());
  await capture('valgt');
  await button('Tjek svar').click();
  const correct = choice === right;
  const feedback = page.getByRole('heading', { name: correct ? 'Korrekt' : 'Forkert', exact: true });
  await feedback.waitFor();
  assert.deepEqual(attempt.answers[0].selectedOptions, [choice]);
  assert.ok(await answers.nth(choice).isDisabled());
  assert.notEqual(await reaction(correct ? 'correct' : 'retry'), thinking);
  await capture(correct ? 'korrekt' : 'forkert');

  await button('Næste').click();
  await question(second.prompt);
  await reaction('thinking');
  const saved = page.waitForResponse(response => response.request().method() === 'PUT'
    && response.url().endsWith('/attempts/' + attempt.id) && response.request().postDataJSON().questionIndex === 0);
  await button('Forrige').click();
  assert.ok((await saved).ok());
  await feedback.waitFor();
  await page.reload();
  await question(first.prompt);
  await feedback.waitFor();
  await reaction(correct ? 'correct' : 'retry');
  assert.ok(await answers.nth(choice).isDisabled());
  assert.ok(await answers.nth(choice).isChecked());
  const score = page.locator('.kc-score');
  assert.equal((await score.innerText()).trim(), correct ? '1 rigtigt' : '0 rigtige');
  if (width === 1377) {
    await button('Knuds iglo').click();
    const scene = page.getByRole('dialog');
    await scene.getByText('Tjek alle dine svar', { exact: false }).waitFor();
    await page.keyboard.press('Escape');
    for (const q of draft.questions.slice(1)) {
      await button('Næste').click();
      await question(q.prompt);
      await answers.nth(q.correctOptions[0]).check();
      await button('Tjek svar').click();
      await page.getByRole('heading', { name: 'Korrekt', exact: true }).waitFor();
    }
    assert.equal((await score.innerText()).trim(), '6 rigtige');
    await button('Kig indenfor').click();
    await scene.locator('img[src$="/inside.webp"]').evaluate(img => img.decode());
    await scene.getByRole('button', { name: 'Se huset udefra' }).click();
    await scene.locator('img[src$="/outside.webp"]').evaluate(img => img.decode());
    await page.keyboard.press('Escape');
    await button('Gå til aflevering').click();
    await reaction('complete');
  }
  assert.deepEqual(errors, []);
  await page.close();
}

async function quizFixture(page) {
  const { title, description, topic, estimatedMinutes } = draft;
  const publication = {
    id: randomUUID(), title, description, topic, estimatedMinutes, questionCount: draft.questions.length,
    holdId: null, holdName: null, feedbackMode: 'after-submit', maxAttempts: null, isActive: true,
    activeAttemptId: null, latestAttemptId: null, attemptsUsed: 0, characterHost: { slug: characterSlug, intro, difficulty },
  };
  const attempt = {
    id: randomUUID(), publicationId: publication.id, status: 'started', revision: 1, questionIndex: 0,
    questions: draft.questions.map(({ id, kind, prompt, options }) => ({ id, kind, prompt, options })),
    answers: [], checkedResults: [], score: null, results: null,
  };
  const path = '/api/knowledge-checks/publications/' + publication.id;
  const attemptPath = path + '/attempts/' + attempt.id;
  await page.route('**/*', route => {
    const request = route.request();
    const url = new URL(request.url());
    if (url.origin !== origin && url.protocol !== 'data:') return route.abort();
    if (!url.pathname.startsWith(path)) return route.continue();
    if (url.pathname === path && request.method() === 'GET') return route.fulfill({ json: publication });
    if (url.pathname === path + '/attempts' && request.method() === 'POST') {
      publication.activeAttemptId = publication.latestAttemptId = attempt.id;
      publication.attemptsUsed++;
    } else if (url.pathname === attemptPath && request.method() === 'PUT') {
      const body = request.postDataJSON();
      assert.equal(body.revision, attempt.revision);
      attempt.revision++;
      attempt.questionIndex = body.questionIndex;
      attempt.answers = body.answers;
    } else if (url.pathname === attemptPath + '/check' && request.method() === 'POST') {
      const { revision, answer } = request.postDataJSON();
      assert.equal(revision, attempt.revision);
      attempt.revision++;
      const current = draft.questions[attempt.questionIndex];
      assert.equal(answer.questionId, current.id);
      assert.deepEqual(answer, attempt.answers.find(item => item.questionId === current.id));
      const { correctOptions, acceptedAnswers, explanation, learnMoreUrl, learnMoreTitle } = current;
      attempt.checkedResults.push({ questionId: current.id, correct: answer.selectedOptions[0] === correctOptions[0],
        correctOptions, acceptedAnswers, explanation, learnMoreUrl, learnMoreTitle });
    } else if (url.pathname !== attemptPath || request.method() !== 'GET') {
      return route.fulfill({ status: 404, json: {} });
    }
    return route.fulfill({ json: attempt });
  });
  return { publication, attempt };
}
