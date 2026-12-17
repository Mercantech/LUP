// Run from the repository root with node tests/reinforcement-learning-slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const deck = new URL('../api/Slides/reinforcement-learning/index.html', import.meta.url);
const browser = await chromium.launch();
const page = await browser.newPage({ reducedMotion: 'reduce', viewport: { width: 1600, height: 900 } });
const errors = [];
page.on('pageerror', error => errors.push(error.message));
page.setDefaultTimeout(5000);
const get = selector => page.locator(selector);
const click = selector => get(selector).click();
const text = selector => get(selector).innerText();
const next = () => page.keyboard.press('PageDown');
const back = () => page.keyboard.press('PageUp');
const state = async (id, step = 0) => {
    assert.equal(await get('#stage').getAttribute('data-slide-id'), id);
    assert.equal(await get('#stage').getAttribute('data-step'), String(step));
};
const open = async id => {
    await page.goto(deck.href + '#' + id);
    await get(`#stage[data-slide-id="${id}"]`).waitFor();
    await state(id);
};
const moving = () => page.evaluate(() => document.getAnimations().some(animation =>
    animation.playState === 'running' && Number.isFinite(animation.effect.getComputedTiming().endTime)));
const checkBounds = () => page.evaluate(() => {
    const section = document.querySelector('section:not([hidden])');
    // URL fields scroll internally, and the scaled slider thumb extends 4px at its endpoint.
    const bottom = section.querySelector('footer')?.getBoundingClientRect().top ?? 850;
    for (const el of section.querySelectorAll('button, [role=status], input, output, pre, .lesson, .field')) {
        const rect = el.getBoundingClientRect();
        if (!rect.width) continue;
        if (rect.bottom > bottom + 1 || rect.top < 0 || rect.right > 1601 || rect.left < -1 ||
            (!el.matches('input[readonly], input[type=range]') && el.scrollWidth > el.clientWidth + 1)) throw new Error(section.id + ' overflow: ' + el.innerText);
    }
});

const route = [4, 8, 9, 10, 11, 7];
const actions = [2, 1, 1, 1, 0];
async function checkModel() {
    // Use fixed examples so a mistake shared by the demo and its model cannot validate itself.
    const result = await page.evaluate(() => {
        const {step, table, update, follow, route, discounted, guided, moves, trainer} = window.garden;
        const Q = table();
        Q[11][0] = 5;
        Q[7][0] = 100; // Even a stale estimate in a terminal row must never be bootstrapped.
        const first = update(Q, step(10, 1));
        const last = update(Q, step(11, 0));
        const wave = [1, 2, 30].map(n => {
            const values = guided(n);
            return moves.map((a, i) => +values[route.path[i]][a].toFixed(4));
        });
        const training = [0.2, 0.8].map(epsilon => {
            const learner = trainer(epsilon, 7);
            learner.run(200);
            const {history, visits, water, result} = learner.run(300);
            return [history.length, visits.reduce((a, b) => a + b), water, result.path];
        });
        return {
            route, first, last, wave, training,
            returns: [0, 0.5, 0.8, 0.9, 1].map(g => +discounted(route.rewards, g).toFixed(3)),
            blocked: [[4, 1], [4, 3], [3, 1], [2, 0], [8, 2]].map(([s, a]) => step(s, a)),
            cutoff: follow(() => 3), trap: step(10, 0)
        };
    });
    assert.deepEqual(result.route.path, route);
    assert.deepEqual(result.route.rewards, [-1, -1, -1, -1, 10]);
    assert.equal(result.route.total, 6);
    assert.deepEqual(result.returns, [-1, -1.25, 1.144, 3.122, 6]);
    assert.deepEqual(result.first, {old:0, target:3.5, error:3.5, value:1.75});
    assert.deepEqual(result.last, {old:5, target:10, error:5, value:7.5});
    assert.deepEqual(result.wave, [
        [-0.5, -0.5, -0.5, -0.5, 5],
        [-0.75, -0.75, -0.75, 1.5, 7.5],
        [3.1218, 4.58, 6.2, 8, 10]
    ]);
    assert.deepEqual(result.training, [[500, 637, 0, [4, 0]], [500, 4018, 144, route]]);
    assert.ok(result.blocked.every(t => t.next === t.state && t.reward === -1 && !t.done));
    assert.deepEqual([result.cutoff.end, result.cutoff.total, result.cutoff.rewards.length], [4, -30, 30]);
    assert.deepEqual(result.trap, {state:10, action:0, next:6, reward:-6, done:true});
}

async function checkArena() {
    await open('gemmeleg');
    const scores = () => get('[data-slide]:visible .rewards strong').allTextContents();
    for (let i = 0; i < 6; i++) {
        if (i) await next();
        await state('gemmeleg', i);
        assert.equal(await moving(), false);
        assert.deepEqual(await scores(), i % 2 ? ['−1', '+1'] : ['+1', '−1']);
        assert.equal(await get('#arena .hs-ramp-lock').count(), Number(i >= 3));
        assert.equal(await get('#arena .hs-box-lock').count(), Number(i === 5));
        await checkBounds();
    }
    await next();
    await state('modtraek');
    assert.deepEqual(await scores(), ['0', '0']);
    for (const i of [0, 2, 1]) {
        await click(`#tactics button[data-choice="${i}"]`);
        assert.equal(await get('#tactics .response').getAttribute('data-result'), i === 1 ? 'correct' : 'incorrect');
        assert.deepEqual(await scores(), i === 1 ? ['−1', '+1'] : ['+1', '−1']);
        await checkBounds();
    }
    await back();
    await next();
    assert.equal(await get('#tactics [aria-pressed=true]').getAttribute('data-choice'), '1');
    await click('#tactics .reset');
    assert.deepEqual(await scores(), ['0', '0']);

    // The clicker finishes an in-flight animation before continuing to another phase.
    await back();
    await back();
    await state('gemmeleg', 4);
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await click('#arena .replay');
    assert.ok(await moving());
    await next();
    await state('gemmeleg', 4);
    assert.equal(await moving(), false);
    await next();
    assert.ok(await moving());
    await back();
    await state('gemmeleg', 4);
    assert.equal(await moving(), false);
    await next();
    await page.evaluate(() => Promise.all(document.getAnimations().map(animation => animation.finished)));
    await state('gemmeleg', 5);
    assert.deepEqual(await scores(), ['−1', '+1']);
    await page.emulateMedia({ reducedMotion: 'reduce' });
}

const number = async selector => Number((await text(selector)).trim().replace('−', '-').replace(',', '.'));
const slider = async (id, value) => {
    const input = get('#' + id);
    await input.evaluate((node, n) => {
        node.value = String(n);
        node.dispatchEvent(new Event('input', {bubbles:true}));
    }, value);
    assert.equal(await input.inputValue(), String(value));
};

async function checkLinks() {
    const video = 'https://www.youtube.com/watch?v=kopoLzvh5jY';
    const notebook = 'https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/reinforcement-learning/reinforcement_learning.ipynb';
    await click('#reinforcement-learning button[data-slide-jump=video]');
    for (const [id, file, url] of [['video','video',video], ['gensyn','video',video], ['python','colab',notebook]]) {
        if (id !== 'video') await open(id);
        await state(id);
        const qr = get('#' + id + ' img.qr');
        assert.equal(await qr.getAttribute('src'), 'assets/' + file + '.png');
        assert.ok(await qr.evaluate(async img => {
            await img.decode();
            return img.naturalWidth === img.naturalHeight && img.naturalWidth >= 300;
        }));
        await click('#' + id + ' .select');
        const selected = await get('#' + id + ' input[readonly]').evaluate(el =>
            document.activeElement === el ? el.value.slice(el.selectionStart, el.selectionEnd) : '');
        assert.equal(selected, url);
        await checkBounds();
    }
}

async function checkGreenhouse() {
    await open('kapitler');
    await click('#kapitler nav [data-slide-jump=drivhus]');
    await state('drivhus');
    const move = i => click(`#drivhus button[data-move="${i}"]`);
    const status = async (location, steps, points) => {
        assert.equal(await number('#drivhus output.state-id'), location);
        assert.equal(await number('#drivhus output.steps-taken'), steps);
        assert.equal(await number('#drivhus output.total'), points);
        await checkBounds();
    };
    await status(4, 0, 0);
    await move(1);
    await status(4, 1, -1); // The stone consumes a step, even though the agent stays in place.
    await click('#drivhus .undo');
    await status(4, 0, 0);
    await move(0);
    await status(0, 1, 2);
    await click('#drivhus .reset');
    for (const key of ['s','d','d','w']) await page.keyboard.press(key);
    await status(6, 4, -9);
    await click('#drivhus .reset');
    for (const [i, action] of actions.entries()) {
        await move(action);
        await status(route[i+1], i+1, [-1,-2,-3,-4,6][i]);
    }
    await next();
    await state('episode');
    await back();
    await status(7, 5, 6);
    await click('#drivhus .undo');
    await status(11, 4, -4);
    await click('#drivhus .reset');
    for (let i = 0; i < 31; i++) await page.keyboard.press('a');
    await status(4, 30, -30);
    assert.equal(await get('#drivhus [data-move]:enabled').count(), 0);
    await click('#drivhus .undo');
    await status(4, 29, -29);
}

async function checkPolicy() {
    await open('politik');
    const turn = field => click(`#politik [data-tile="${field}"]`);
    const run = async pattern => {
        await click('#politik .run');
        assert.match(await text('#politik [role=status]'), pattern);
        await checkBounds();
    };
    await run(/bær/i);
    await turn(4);
    await turn(4);
    await run(/30|ring|gentag/i);
    for (const tile of [8, 9, 10]) await turn(tile);
    for (let i = 0; i < 4; i++) await turn(11); // A full turn must end pointing up.
    await run(/vand/i);
    assert.equal(await get('#politik .current').getAttribute('data-tile'), '7');
    await next();
    await back();
    await run(/vand/i);
    await click('#politik .reset');
    await run(/bær/i);
}

async function checkSliders() {
    await open('gamma');
    for (const [value, expected, winner] of [[84, /1,840$/, /bær/i], [85, /2,033$/, /vand/i], [90, /3,122$/, /vand/i]]) {
        await slider('gamma-value', value);
        assert.match(await text('#gamma .discount-chart > div:nth-child(2) span'), expected);
        assert.match(await text('#gamma [role=status]'), winner);
        await checkBounds();
    }
    assert.match(await text('#gamma .weighted'), /6,561$/);
    await get('#gamma-value').press('Home');
    assert.match(await text('#gamma .discount-chart > div:nth-child(2) span'), /[−-]1/);
    await get('#gamma-value').press('End');
    assert.match(await text('#gamma .discount-chart > div:nth-child(2) span'), /6/);
    await click('#gamma .reset');
    assert.equal(await get('#gamma-value').inputValue(), '90');

    await open('alfa');
    for (const [rate, repeat, expected] of [[50, 2, /7,500$/], [50, 4, /9,375$/], [100, 1, /10,000$/], [0, 12, / 0,000$/]]) {
        await slider('alpha', rate);
        await slider('repeat', repeat);
        assert.match(await text('#alfa .learn-output'), expected);
        await checkBounds();
    }
    await click('#alfa .reset');
    assert.equal(await get('#alpha').inputValue(), '50');
    assert.equal(await get('#repeat').inputValue(), '2');

    await open('boelge');
    for (const [n, first, last] of [[0, 0, 0], [1, -0.5, 5], [2, -0.75, 7.5], [30, 3.122, 10]]) {
        await click(`#boelge [data-pass="${n}"]`);
        assert.equal(await get('#passes').inputValue(), String(n));
        assert.equal(await number('#boelge .wave > div:first-child strong'), first);
        assert.equal(await number('#boelge .wave > div:last-child strong'), last);
        await checkBounds();
    }
    await slider('passes', 12);
    assert.ok(await number('#boelge .wave > div:first-child strong') < 2);
    await get('#passes').press('ArrowRight');
    assert.ok(await number('#boelge .wave > div:first-child strong') > 2);

    await open('epsilon');
    for (const [value, odds] of [[0, 100], [20, 85], [100, 25]]) {
        await slider('eps', value);
        await click('#epsilon .sample');
        assert.ok((await text('#epsilon .odds')).includes(String(odds)));
        assert.equal(await get('#epsilon .draws > *').count(), 100);
        await checkBounds();
    }
    await open('bonus');
    await slider('bonus-value', 3);
    await click('#bonus .hit');
    assert.match(await text('#bonus .bonus-score'), /10/);
    await checkBounds();

    await open('udsyn');
    const scores = () => get('#udsyn .team-score b').allTextContents();
    const start = ['Blå −1', 'Rød +1'];
    assert.deepEqual(await scores(), start);
    await slider('wall', 50);
    assert.deepEqual(await scores(), ['Blå +1', 'Rød −1']);
    await click('#udsyn .prep');
    assert.deepEqual(await scores(), ['Blå 0', 'Rød 0']);
    await click('#udsyn .reset');
    assert.deepEqual(await scores(), start);
}

async function checkTraining() {
    await open('traening');
    const epsilon = get('#train-e');
    for (const [value, water, destination] of [[20, 0, /bær/i], [80, 144, /vand/i]]) {
        if (value === 80) for (let i = 0; i < 3; i++) await epsilon.press('ArrowRight');
        assert.equal(await epsilon.inputValue(), String(value));
        assert.equal(await number('#traening output.episodes'), 0);
        await click('#traening button[data-batch="500"]');
        assert.equal(await number('#traening output.episodes'), 500);
        assert.equal(await number('#traening output.water'), water);
        assert.equal(await number('#traening .estimate'), value === 20 ? -0.28 : 3.122);
        await click('#traening .run');
        assert.match(await text('#traening [role=status]'), destination);
        await checkBounds();
    }
    await next();
    await state('besoeg');
    await back();
    assert.equal(await number('#traening output.water'), 144);
    await click('#traening .reset');
    assert.equal(await number('#traening output.episodes'), 0);
    assert.equal(await number('#traening output.water'), 0);
    await open('besoeg');
    for (const [rate, visits] of [[20, 0], [60, 167], [80, 350]]) {
        await click(`#besoeg [data-visits="${rate}"]`);
        assert.equal(await number('#besoeg [data-tile="11"] .visit'), visits);
    }
    await open('flere');
    for (const [rate, winners] of [[20, 0], [60, 5], [80, 8], [100, 8]]) {
        await get('#flere [data-experiment]').filter({ hasText: new RegExp('^' + rate + ' *%$') }).click();
        assert.equal(await get('#flere .seeds-grid .water').count(), winners);
        assert.equal(await get('#flere .seeds-grid > div').count(), 8);
        await checkBounds();
    }
}

async function checkPairExperiment() {
    await open('forsog');
    const rows = get('#forsog tr:has(.guess)');
    const trials = [[0,0,'Bær'], [20,0,'Bær'], [60,91,'Vand'], [80,144,'Vand'], [100,44,'Vand']];
    assert.equal(await rows.count(), trials.length);
    // Compare both predictions for each starting condition. The training counts must stay identical.
    for (const guess of ['Bær', 'Vand']) {
        for (const [i, [rate, water, destination]] of trials.entries()) {
            const row = rows.nth(i);
            assert.deepEqual(await row.locator('td:nth-child(n+3)').allTextContents(), ['…', '…']);
            const button = row.getByRole('button', { name: 'Gæt ' + guess.toLowerCase() + ' ved ' + rate + ' %' });
            await button.click();
            assert.equal(await button.getAttribute('aria-pressed'), 'true');
            assert.equal(await row.locator('button:enabled').count(), 0);
            assert.deepEqual(await row.locator('td:nth-child(n+3)').allTextContents(), [water + ' af 500', destination]);
            assert.equal(await row.locator('td:last-child').getAttribute('class'), guess === destination ? 'right' : 'wrong');
            assert.match(await text('#forsog [role=status]'), destination === 'Vand' ? /6 point/ : /2 point/);
            await checkBounds();
        }
        await next();
        await back();
        assert.equal(await get('#forsog .guess [aria-pressed=true]').count(), 5);
        await click('#forsog .reset');
        assert.equal(await get('#forsog .guess button:enabled').count(), 10);
        assert.equal(await get('#forsog .guess [aria-pressed=true]').count(), 0);
        assert.deepEqual(await rows.locator('td:nth-child(n+3)').allTextContents(), Array(10).fill('…'));
    }
}

async function checkExercises() {
    for (const id of ['fort', 'genvej', 'chance', 'opdag', 'tid', 'snyd', 'maaling']) {
        await open(id);
        const prompt = await text('#' + id + ' [role=status]');
        for (const option of await get('#' + id + ' [data-reply]').all()) {
            await option.click();
            assert.equal(await text('#' + id + ' [role=status]'), await option.getAttribute('data-reply'));
            const result = await option.getAttribute('data-correct') === null ? 'wrong' : 'right';
            assert.ok(await get('#' + id + ' [role=status].' + result).isVisible());
            await checkBounds();
        }
        await click('#' + id + ' .reset');
        assert.equal(await text('#' + id + ' [role=status]'), prompt);
    }
    await open('regn');
    const answer = get('#regn input');
    for (const [value, result] of [['1,7,5','wrong'], ['3,5','wrong'], ['1.75','right'], ['1,75','right']]) {
        await answer.fill(value);
        await answer.press('Enter');
        await state('regn');
        assert.ok(await get('#regn [role=status].' + result).isVisible(), value);
        await checkBounds();
    }
    await next();
    await state('regel');
    await back();
    assert.equal(await answer.inputValue(), '1,75');
    await click('#regn .reset');
    assert.equal(await answer.inputValue(), '');

    await open('byg');
    const line = i => click(`#byg button[data-line="${i}"]`);
    const program = () => get('#byg .assembled').textContent();
    const empty = await program();
    await line(3);
    assert.ok(await get('#byg [role=status].wrong').isVisible());
    assert.equal(await program(), empty);
    await line(0);
    await click('#byg .undo');
    assert.equal(await program(), empty);
    for (const i of [0, 1, 2, 3, 4]) await line(i);
    const code = await program();
    assert.match(code, /choose_action\([\s\S]*step\(state, action\)[\s\S]*update\([\s\S]*state = next_state[\s\S]*if done:/);
    assert.ok(await get('#byg [role=status].right').isVisible());
    await checkBounds();
    await next();
    await back();
    assert.equal(await program(), code);
    await click('#byg .reset');
    assert.equal(await program(), empty);
    assert.equal(await get('#byg button[data-line]:enabled').count(), 5);

    await open('proeve');
    const cause = i => click(`#proeve [data-cause="${i}"]`);
    await cause(0);
    assert.ok(await get('#proeve [role=status].wrong').isVisible());
    for (const i of [1, 0, 2]) {
        await cause(i);
        assert.ok(await get('#proeve [role=status].right').isVisible());
        await checkBounds();
    }
    assert.equal(await get('#proeve [data-cause]:enabled').count(), 0);
    await click('#proeve .reset');
    assert.equal(await get('#proeve [data-cause]:enabled').count(), 3);
}

try {
    await open('reinforcement-learning');
    const ids = await get('[id]').evaluateAll(nodes => nodes.map(n => n.id));
    assert.deepEqual(ids.filter((id,i) => ids.indexOf(id) !== i), []);
    const targets = await get('[data-slide-jump]').evaluateAll(nodes => nodes.map(n => n.dataset.slideJump));
    assert.deepEqual(targets.filter(id => !ids.includes(id)), []);
    await checkModel();
    await checkLinks();
    await checkGreenhouse();
    await checkPolicy();
    await checkSliders();
    await checkTraining();
    await checkPairExperiment();
    await checkExercises();
    await checkArena();
    assert.deepEqual(errors, []);
    console.log('Reinforcement learning passed: links, model, route, policy, sliders, training, pair experiment, exercises, arena, feedback, motion and replay.');
} finally {
    await browser.close();
}
