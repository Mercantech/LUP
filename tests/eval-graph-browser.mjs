// Load real LUP assets. Intercept every API call, including template saves, in this browser context.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { browserSeed, createCaptureFixtures } from '../release-news/fixtures.mjs';
import { createCaptureRouteHandler, createStaticReader, scenarios } from '../release-news/capture.mjs';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5298').origin;
const readStatic = createStaticReader(new URL(baseUrl));
const scenario = scenarios.find(s => s.id === 'eval-forgreninger');
const endpoint = '/api' + scenario.route;
const browser = await chromium.launch();
try {
  for (const width of [1366, 390]) {
    const page = await browser.newPage({ viewport: { width, height: 850 }, hasTouch: width < 500, serviceWorkers: 'block' });
    page.setDefaultTimeout(40000);
    const errors = [], writes = [];
    page.on('pageerror', err => errors.push(err.message));
    const fixtures = createCaptureFixtures(scenario.id);
    let template = JSON.parse((await fixtures(endpoint)).body);
    const [plan, followUp, longQuestion] = template.structure[0].questions;
    const section = template.structure[1];
    await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic, fixtures: (url, method, body) => {
      const path = new URL(url).pathname;
      if (path.startsWith('/api/teacher/eval/') && method !== 'GET') writes.push(method + ' ' + path);
      if (path === endpoint && method === 'PUT') {
        const { name, description, sections } = JSON.parse(body);
        template = { ...template, name, description, structure: sections };
      }
      if (path === endpoint && (method === 'PUT' || method === 'GET')) return { status: 200, json: template };
      return fixtures(url, method, body);
    }}));
    await page.addInitScript(seed => {
      localStorage.setItem('lup-theme', 'light');
      sessionStorage.setItem('mt_access_token', seed.token);
      sessionStorage.setItem('mt_expires_at', seed.expiresAt);
    }, browserSeed(scenario));

    const view = page.locator('.eval-teacher');
    const tab = name => view.locator('.editor-tabs').getByText(name).click();
    const button = name => view.getByRole('button', { name, exact: true });
    const sources = view.locator('.br-choose-source');
    const targets = view.locator('.br-choose-target');
    const saved = view.locator('.br-saved');
    const add = button('Tilføj forgrening');
    const field = name => view.locator('.br-route').getByRole('combobox', { name, exact: true });
    const checkLayout = async locator => {
      await locator.first().waitFor();
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), String(locator));
    };
    const chooseMatrix = async () => {
      const start = sources.filter({ hasText: plan.text });
      if (width < 500) await start.tap();
      else await start.press('Enter');
      await checkLayout(targets);
      assert.equal(await targets.filter({ hasText: plan.text }).count(), 0);
      await view.getByRole('radio', { name: plan.matrixItems[0] }).check();
      assert.equal(await view.locator('.br-reading li').count(), 2);
      await field('Skalatrin').selectOption('1');
      assert.deepEqual(await view.locator('.br-reading li').allTextContents(), ['1 · Helt uenig']);
      await targets.filter({ hasText: followUp.text }).click();
    };

    await page.goto(baseUrl + scenario.route);
    await tab('Forgreninger');
    await button('Graf').click();
    await checkLayout(sources);
    await button('Hele grafen').click();
    const nodes = view.locator('.react-flow__node');
    await checkLayout(nodes);
    assert.equal(await nodes.count(), template.structure.reduce((n, s) => n + 1 + s.questions.length, 0));
    const last = template.structure.at(-1);
    await view.getByLabel('Gå til afsnit').selectOption(last.stableKey);
    await page.waitForFunction(title => {
      const card = [...document.querySelectorAll('.br-node.br-section')].find(el => el.textContent.includes(title));
      const bounds = card.closest('.br-canvas').getBoundingClientRect();
      const box = card.getBoundingClientRect();
      return box.left >= bounds.left && box.left < bounds.left + 60 && box.right <= bounds.right;
    }, last.title);
    assert.ok(await nodes.evaluateAll(cards => {
      const boxes = cards.map(card => card.getBoundingClientRect());
      return boxes.every((box, i) => box.width >= 200 && box.width >= cards[i].offsetWidth - 1 &&
        boxes.slice(i + 1).every(other => box.right <= other.left || other.right <= box.left ||
          box.bottom <= other.top || other.bottom <= box.top));
    }), 'Grafen vises i læsbar størrelse uden overlappende spørgsmål');
    await button('Tilbage').click();
    const longCard = sources.filter({ hasText: longQuestion.text });
    assert.ok(await longCard.locator('strong').evaluate(el =>
      el.scrollHeight <= el.clientHeight + 1 && el.scrollWidth <= el.clientWidth + 1 &&
      parseFloat(getComputedStyle(el).fontSize) >= 15), 'Hele spørgsmålet kan læses uden zoom');
    const search = view.locator('.branch-editor').getByRole('searchbox');
    await search.fill(plan.matrixItems[0]);
    assert.equal(await sources.count(), 1);
    await search.clear();
    await chooseMatrix();
    await add.click();
    await checkLayout(saved);
    await saved.getByRole('button', { name: /^Redigér/ }).first().click();
    await checkLayout(view.locator('.branch-dialog'));
    await page.keyboard.press('Escape');
    await view.locator('.branch-dialog').waitFor({ state: 'detached' });

    // The same condition must be rejected, but a second statement is a valid alternative.
    await button('Ny forgrening').click();
    await chooseMatrix();
    assert.match(await view.locator('.br-route').getByRole('alert').innerText(), /findes allerede/);
    assert.ok(await add.isDisabled());
    await view.getByRole('radio', { name: plan.matrixItems[1] }).check();
    await add.click();
    await button('Ny forgrening').click();
    await sources.filter({ hasText: plan.text }).click();
    await button('Skift spørgsmål').click();
    await sources.filter({ hasText: followUp.text }).click();
    await targets.first().waitFor();
    assert.equal(await targets.filter({ hasText: plan.text }).count(), 0);
    assert.equal(await targets.filter({ hasText: followUp.text }).count(), 0);
    await targets.filter({ hasText: longQuestion.text }).click();
    await button('Skift valg').click();
    await search.fill(section.title);
    await targets.filter({ hasText: section.title }).click();
    await add.click();
    await button('Ny forgrening').click();
    await sources.first().click();
    await button('Annuller').click();
    await checkLayout(saved);
    assert.deepEqual(writes, []);

    await button('Gem skabelon').click();
    await view.getByText('Skabelonen er gemt.').waitFor();
    assert.deepEqual(writes, ['PUT ' + endpoint]);
    assert.deepEqual(template.structure[0].questions[1].showWhen, {
      anyOf: [0, 1].map(matrixItemIndex => ({ sourceKey: plan.stableKey, op: 'scaleLte', scaleValue: 1, matrixItemIndex })),
    });
    assert.deepEqual(template.structure[1].showWhen, { sourceKey: followUp.stableKey, op: 'answered' });
    await page.reload();
    await tab('Forgreninger');
    await button('Graf').click();
    await checkLayout(saved);
    await button('Hele grafen').click();
    await checkLayout(view.locator('.react-flow__node'));
    await button('Fuld skærm').click();
    await checkLayout(view.locator('.br-full'));
    await page.keyboard.press('Escape');
    await view.locator('.br-full').waitFor({ state: 'detached' });

    // Check actual pupil visibility after reload, including removal of answers on a hidden path.
    await tab('Afprøv');
    const jump = text => view.locator('.trial-jump').filter({ hasText: text });
    const rating = text => view.locator('.trial-sheet').getByText(text, { exact: true }).click();
    const extra = jump(followUp.text);
    const inSection = jump(section.questions[0].matrixItems[0]);
    assert.ok(await extra.isDisabled());
    await rating('Helt uenig');
    await extra.click();
    assert.ok(await inSection.isDisabled());
    await view.locator('.trial-sheet textarea').fill('I starten af ugen.');
    assert.ok(await inSection.isEnabled());
    await jump(plan.matrixItems[0]).click();
    await rating('Helt enig');
    assert.ok(await extra.isDisabled());
    assert.ok(await inSection.isDisabled());
    await jump(plan.matrixItems[1]).click();
    await rating('Helt uenig');
    assert.ok(await extra.isEnabled());
    assert.ok(await inSection.isDisabled());
    assert.deepEqual(writes, ['PUT ' + endpoint]);
    assert.deepEqual(errors, []);
    console.log(width, 'px — graf, matrix, alternativ, afsnit, gem, genåbn og afprøv OK');
    await page.close();
  }
} finally { await browser.close(); }
