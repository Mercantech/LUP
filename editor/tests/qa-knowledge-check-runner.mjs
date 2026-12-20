// Run against the loopback notebook QA harness and a published web build.
import assert from 'node:assert/strict';
import { tmpdir } from 'node:os';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = `http://localhost:${process.env.NOTEBOOK_BROWSER_QA_WEB_PORT ?? 9098}`;
const api = `http://127.0.0.1:${process.env.NOTEBOOK_BROWSER_QA_API_PORT ?? 8088}`;
assert.equal((await (await fetch(api + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const pupil = (await (await fetch(api + '/_qa/identities')).json()).find(item => item.key === 'pupil');
assert.ok(pupil);

const { chromium } = await import(pathToFileURL(process.env.PLAYWRIGHT_MODULE
  || resolve(tmpdir(), 'mercantec-graph-qa/node_modules/playwright/index.mjs')).href);
const browser = await chromium.launch();
const publicationId = '11111111-1111-4111-8111-111111111111';
const attemptId = '22222222-2222-4222-8222-222222222222';
const path = '/api/knowledge-checks/publications/' + publicationId;
const attemptPath = path + '/attempts/' + attemptId;
const questions = [
  { id: 'a', kind: 'single', prompt: 'Hvad skriver løkken?\n```csharp\nConsole.WriteLine(2);\n```', options: ['1', '2'] },
  { id: 'b', kind: 'multiple', prompt: 'Hvilke værdier er lige?', options: ['2', '3', '4'] },
  { id: 'c', kind: 'boolean', prompt: 'Er 8 et lige tal?', options: ['Sandt', 'Falsk'] },
  { id: 'd', kind: 'short', prompt: 'Hvilket nøgleord afslutter en løkke?', options: [] },
];
const publication = {
  id: publicationId, title: 'Control Flow', description: 'Øv de fire spørgsmålstyper.', topic: 'GF2', estimatedMinutes: 4,
  questionCount: questions.length, holdId: '33333333-3333-4333-8333-333333333333', holdName: 'Testhold', feedbackMode: 'manual', maxAttempts: 1, isActive: true, attemptsUsed: 0,
  activeAttemptId: null, latestAttemptId: null,
};
const attempt = {
  id: attemptId, publicationId, status: 'started', revision: 1, questionIndex: 0, questions, answers: [], score: null, results: null,
};
const pageErrors = [];
let failNextLoad = true;
let submitted = 0;
let requests = 0;

try {
  const context = await browser.newContext({ viewport: { width: 390, height: 760 }, serviceWorkers: 'block' });
  await context.route('**/*', async route => {
    const request = route.request();
    const url = new URL(request.url());
    if (url.origin !== base) return route.abort('blockedbyclient');
    if (!url.pathname.startsWith(path)) return route.continue();
    requests += 1;
    assert.equal(request.headers().authorization, 'Bearer ' + pupil.token);

    if (url.pathname === path && request.method() === 'GET') {
      if (failNextLoad) {
        failNextLoad = false;
        return route.fulfill({ status: 503, json: {} });
      }
      return route.fulfill({ json: publication });
    }
    if (url.pathname === path + '/attempts') {
      assert.equal(request.method(), 'POST');
      assert.match(request.postDataJSON().requestId, /^[a-f0-9-]{36}$/i);
      publication.attemptsUsed = 1;
      publication.activeAttemptId = attemptId;
      return route.fulfill({ json: attempt });
    }
    if (url.pathname === attemptPath && request.method() === 'GET') return route.fulfill({ json: attempt });
    if (url.pathname === attemptPath && request.method() === 'PUT') {
      assert.equal(attempt.status, 'started');
      const body = request.postDataJSON();
      assert.equal(body.revision, attempt.revision);
      attempt.revision += 1;
      attempt.questionIndex = body.questionIndex;
      attempt.answers = body.answers;
      return route.fulfill({ json: attempt });
    }
    if (url.pathname === attemptPath + '/submit') {
      assert.equal(request.method(), 'POST');
      assert.equal(request.postDataJSON().revision, attempt.revision);
      assert.deepEqual(Object.fromEntries(attempt.answers.map(answer =>
        [answer.questionId, answer.text ?? answer.selectedOptions])), { a: [1], b: [0, 2], c: [0], d: 'break' });
      submitted += 1;
      publication.activeAttemptId = null;
      publication.latestAttemptId = attemptId;
      attempt.status = 'submitted';
      return route.fulfill({ json: attempt });
    }
    return route.fulfill({ status: 404, json: {} });
  });

  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  page.on('pageerror', error => pageErrors.push(error.message));
  await page.goto(base + '/_qa/login?user=pupil');
  await page.waitForURL(url => url.pathname === pupil.home);
  const pageUrl = base + '/videnstjek/' + publicationId;
  await page.goto(pageUrl);

  await page.getByRole('alert').filter({ hasText: 'Videnstjekket kunne ikke hentes.' }).waitFor();
  await page.getByRole('button', { name: 'Prøv igen', exact: true }).click();
  await page.getByRole('button', { name: 'Start videnstjek', exact: true }).click();
  await page.locator('.lup-knowledge-code').filter({ hasText: 'Console.WriteLine(2);' }).waitFor();
  const button = name => page.getByRole('button', { name, exact: true });
  const resultRows = page.locator('.lup-knowledge-review > li');
  const prompt = page.locator('.lup-knowledge-prompt');
  await button('Markér til senere').click();
  await button('Spørgsmål 3, ubesvaret').click();
  await page.getByRole('progressbar', { name: '0 af 4 besvaret' }).waitFor();
  await button('Næste markerede (1)').click();
  await prompt.press('b');
  assert.equal(await page.getByRole('radio', { name: '2', exact: true }).isChecked(), true);
  await button('Ryd valg').click();
  assert.equal(await page.getByRole('radio', { name: '2', exact: true }).isChecked(), false);
  await page.getByRole('progressbar', { name: '0 af 4 besvaret' }).waitFor();
  await prompt.press('b');
  await page.getByRole('button', { name: 'Næste', exact: true }).click();
  await page.getByRole('checkbox', { name: '2', exact: true }).check();
  await page.getByRole('checkbox', { name: '4', exact: true }).check();
  await page.getByText('2 valgt', { exact: true }).waitFor();
  await page.getByRole('status').filter({ hasText: /^Gemt$/ }).waitFor();
  await page.reload();
  await page.getByText('Spørgsmål 2 af 4', { exact: true }).waitFor();
  await button('Spørgsmål 1, besvaret, markeret').waitFor();
  await page.getByRole('progressbar', { name: '2 af 4 besvaret' }).waitFor();
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  assert.equal(await page.getByRole('checkbox', { name: '2', exact: true }).isChecked(), true);
  assert.equal(await page.getByRole('checkbox', { name: '4', exact: true }).isChecked(), true);
  await page.getByRole('button', { name: 'Næste', exact: true }).click();
  await page.getByRole('radio', { name: 'Sandt', exact: true }).check();
  await page.getByRole('button', { name: 'Næste', exact: true }).click();
  await page.getByRole('textbox', { name: 'Dit svar', exact: true }).fill('break');
  await page.getByRole('button', { name: 'Gå til aflevering', exact: true }).click();
  const summary = page.getByRole('list', { name: 'Dine svar før aflevering' });
  assert.equal(await summary.getByRole('listitem').count(), 4);
  assert.match(await summary.innerText(), /break/);
  assert.doesNotMatch(await summary.innerText(), /Facit|Forklaring/);
  await summary.getByRole('button', { name: 'Spørgsmål 2', exact: true }).click();
  assert.equal(await page.getByRole('checkbox', { name: '4', exact: true }).isChecked(), true);
  await button('Se aflevering').click();
  await button('Se markerede').click();
  await button('Se aflevering').click();
  await page.getByRole('button', { name: 'Aflever', exact: true }).click();
  await page.getByText('Venter på underviserens vurdering.', { exact: true }).waitFor();
  assert.equal(await page.getByRole('heading', { name: /point/ }).count(), 0);

  attempt.status = 'graded';
  await page.getByRole('button', { name: 'Opdatér resultat', exact: true }).click();
  await page.getByText('Facit og forklaringer vises, når underviseren frigiver dem.', { exact: true }).waitFor();
  assert.equal(await page.getByRole('heading', { name: /point/ }).count(), 0);

  assert.equal(await page.getByRole('button', { name: /^Øv fejl/ }).count(), 0);
  assert.equal(await resultRows.count(), 0);
  assert.equal(await page.locator('.lup-knowledge-compare').count(), 0);

  attempt.score = 4;
  attempt.results = questions.map((question, index) => ({
    questionId: question.id, correct: true, correctOptions: [[1], [0, 2], [0], []][index],
    acceptedAnswers: question.kind === 'short' ? ['break'] : [], explanation: 'En faglig forklaring.',
    learnMoreUrl: index <= 1 ? '/notion/33333333-3333-4333-8333-333333333333#loops' : null,
    learnMoreTitle: index === 0 ? 'Løkkernes dokumentation' : null,
    learnMoreDescription: index === 0 ? 'Beskriver, hvordan løkken udskriver to.' : null,
    optionExplanations: index === 0 ? ['Forklaringen til det første valg.', 'Forklaringen til det andet valg.'] : null,
    comment: question.kind === 'short' ? 'Godt forklaret.' : null,
  }));
  await page.getByRole('button', { name: 'Opdatér resultat', exact: true }).click();
  await page.getByRole('heading', { name: '4 af 4 point', exact: true }).waitFor();
  assert.equal(await resultRows.count(), 1);
  await resultRows.getByRole('button', { name: 'Kopiér kode' }).waitFor();
  const position = page.getByRole('progressbar', { name: 'Placering i gennemgangen' });
  assert.equal(await position.getAttribute('value'), '1');
  await prompt.press('ArrowRight');
  assert.equal(await position.getAttribute('value'), '2');
  await page.getByText('Hvilke værdier er lige?', { exact: true }).waitFor();
  await prompt.press('ArrowLeft');
  await button('Liste').click();
  assert.equal(await resultRows.count(), 4);
  assert.match(await page.getByRole('link', { name: 'Læs mere', exact: true }).getAttribute('href'), /#loops$/);
  assert.match(await page.getByRole('link', { name: 'Løkkernes dokumentation', exact: true }).getAttribute('href'), /#loops$/);
  assert.equal(await page.getByRole('link', { name: 'Løkkernes dokumentation', exact: true }).getAttribute('target'), '_blank');
  await page.getByText('Beskriver, hvordan løkken udskriver to.', { exact: true }).waitFor();
  const explanations = page.getByRole('list', { name: 'Forklaringer til svarmuligheder' });
  await explanations.getByRole('listitem').filter({ hasText: 'Forklaringen til det første valg.' }).waitFor();
  await explanations.getByRole('listitem').filter({ hasText: 'Forklaringen til det andet valg.' }).waitFor();
  assert.match(await page.locator('.lup-knowledge-feedback').innerText(), /Godt forklaret/);
  assert.equal(await page.getByRole('button', { name: 'Nyt forsøg', exact: true }).count(), 0);
  await button('Vis spørgsmål 3 alene').click();
  assert.equal(await resultRows.count(), 1);
  await page.getByText('Er 8 et lige tal?', { exact: true }).waitFor();
  await button('Kun forkerte (0)').click();
  await page.getByText('Du havde ingen forkerte svar.').waitFor();
  await button('Vis alle spørgsmål').click();
  await button('Spørgsmål 1, korrekt, markeret').click();
  assert.equal(await position.getAttribute('value'), '1');
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));

  await page.goto(pageUrl + '?forsog=' + attemptId);
  await page.getByRole('heading', { name: '4 af 4 point', exact: true }).waitFor();
  await button('Markerede (1)').click();
  assert.equal(await resultRows.count(), 1);
  assert.equal(await page.getByRole('button', { name: /^Øv fejl/ }).count(), 0);

  // The same reviewed questions with incorrect answers, including a manual short answer.
  attempt.answers = [
    { questionId: 'a', selectedOptions: [0] }, { questionId: 'b', selectedOptions: [1] },
    { questionId: 'c', selectedOptions: [1] }, { questionId: 'd', selectedOptions: [], text: 'continue' },
  ];
  attempt.score = 0;
  attempt.results = attempt.results.map(result => ({ ...result, correct: false, acceptedAnswers: [] }));
  await page.reload();
  await button('Spørgsmål 2, forkert').click();
  const comparison = page.locator('.lup-knowledge-compare');
  assert.match(await comparison.locator('.is-incorrect').innerText(), /Dit svar[\s\S]*3/);
  assert.match(await comparison.locator('.is-correct').innerText(), /Facit[\s\S]*2[\s\S]*4/);
  const beforeSingle = requests;
  await button('Øv dette spørgsmål').click();
  await prompt.press('a');
  await prompt.press('c');
  await button('Tjek svar').click();
  await button('Se resultat').click();
  await page.getByRole('heading', { name: '1 af 1 rigtige i øverunden' }).waitFor();
  await button('Tilbage til spørgsmålet').click();
  await page.getByText('Hvilke værdier er lige?', { exact: true }).waitFor();
  assert.equal(await position.getAttribute('value'), '2');
  assert.equal(requests, beforeSingle);
  await button('Spørgsmål 4, forkert').click();
  assert.equal(await button('Øv dette spørgsmål').count(), 0);
  await button('Markér til senere').click();
  await button('Markerede (2)').click();
  await button('Markeret').click();
  assert.equal(await resultRows.count(), 1);
  await button('Alle spørgsmål').click();
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  await button('Øv fejl (3)').click();
  const before = requests;
  await prompt.press('a');
  await prompt.press('Enter');
  await page.getByRole('heading', { name: 'Forkert', exact: true }).waitFor();
  await button('Næste').click();
  await prompt.press('c');
  await prompt.press('a');
  await button('Tjek svar').click();
  await page.getByRole('heading', { name: 'Korrekt', exact: true }).waitFor();
  await button('Næste').click();
  await page.getByRole('radio', { name: 'Sandt', exact: true }).check();
  await button('Tjek svar').click();
  await button('Se resultat').click();
  await page.getByRole('heading', { name: '2 af 3 rigtige i øverunden' }).waitFor();
  await button('Øv resten igen (1)').click();
  await prompt.press('b');
  await button('Tjek svar').click();
  await button('Se resultat').click();
  await page.getByRole('heading', { name: '1 af 1 rigtige i øverunden' }).waitFor();
  await button('Tilbage til resultatet').click();
  await page.getByRole('heading', { name: '0 af 4 point', exact: true }).waitFor();
  assert.equal(requests, before, 'En øverunde må ikke hente, gemme eller aflevere et nyt forsøg.');

  attempt.results[3].acceptedAnswers = ['break'];
  await page.reload();
  await button('Øv fejl (4)').click();
  for (const key of ['b', 'a', 'a']) {
    await prompt.press(key);
    await button('Tjek svar').click();
    await button('Næste').click();
  }
  await page.getByRole('textbox', { name: 'Dit svar' }).fill('  Break ');
  await button('Tjek svar').click();
  await page.getByRole('heading', { name: 'Korrekt', exact: true }).waitFor();
  assert.equal(await page.locator('.lup-knowledge-feedback').count(), 0);
  await button('Se resultat').click();
  await page.getByRole('heading', { name: '3 af 4 rigtige i øverunden' }).waitFor();
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  // Long published quizzes can be searched without revising the attempt.
  for (let i = 5; i <= 25; i++) {
    const id = 'q' + i;
    questions.push({ ...questions[2], id, prompt: 'Eksempel ' + i });
    attempt.answers.push({ questionId: id, selectedOptions: [0] });
    attempt.results.push({ ...attempt.results[2], questionId: id, correct: true });
  }
  publication.questionCount = questions.length;
  attempt.score = 21;
  await page.reload();
  await button('Liste').click();
  const search = page.getByRole('searchbox', { name: 'Søg i spørgsmål' });
  await search.fill('eksempel 2');
  assert.equal(await resultRows.count(), 6);
  await button('Vis spørgsmål 25 alene').click();
  assert.equal(await position.getAttribute('value'), '6');
  await button('Vis liste').click();
  assert.equal(await search.inputValue(), 'eksempel 2');
  assert.equal(await resultRows.count(), 6);
  await search.fill('intet resultat');
  await button('Vis alle spørgsmål').click();
  assert.equal(await resultRows.count(), 25);
  assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  assert.equal(submitted, 1);
  assert.deepEqual(pageErrors, []);
  console.log('Videnstjek på mobil bestod fire spørgsmålstyper, markeringer, genindlæsning, aflevering, frigivelse, gennemgang, søgning og lokale øverunder.');
} finally {
  await browser.close();
}
