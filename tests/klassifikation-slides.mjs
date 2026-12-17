// Run from the repository root with node tests/klassifikation-slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const deck = new URL('../api/Slides/klassifikation/index.html', import.meta.url);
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
    const bottom = section.querySelector('footer')?.getBoundingClientRect().top ?? 850;
    for (const el of section.querySelectorAll('button, [role=status], .stats, .letters, .verdict, pre, #pixel-lab')) {
        const rect = el.getBoundingClientRect();
        if (!rect.width) continue;
        if (rect.bottom > bottom + 1 || rect.top < 0 || rect.right > 1601 || rect.left < -1 ||
            el.scrollWidth > el.clientWidth + 1) throw new Error(section.id + ' overflow: ' + el.innerText);
    }
});
const neighbours = async (id, order, votes, label) => {
    const numbers = (await get('#' + id + ' .neighbours span').allTextContents()).map(s => Number(s.slice(1)));
    assert.deepEqual(numbers, order);
    assert.equal(await get('#' + id + ' .guide').count(), order.length);
    assert.match(await text('#' + id + ' .verdict'), new RegExp(votes + ' af ' + order.length + '.*' + label, 'i'));
};
const model = async (x, y, order, votes, label) => {
    assert.equal(await text('#x-val'), x + ' mm');
    assert.equal(await text('#y-val'), y + ' mm');
    assert.equal(await get('#din-model button[data-k][aria-pressed=true]').getAttribute('data-k'), String(order.length));
    await neighbours('din-model', order, votes, label);
    await checkBounds();
};

try {
    await open('klassifikation');
    await click('#klassifikation [data-slide-jump=blade]');
    for (let step = 0; step < 4; step++) {
        if (step) await click(`#blade .story [data-slide-step="${step}"]`);
        await state('blade', step);
        assert.equal(await get('#blade .story [data-at]:visible').getAttribute('data-at'), String(step));
        assert.equal(await moving(), false);
    }
    await back();
    await state('blade', 2);
    await click('#blade [data-tray=right]');
    await state('blade', 3);
    assert.match(await text('#blade .decision'), /kant/);
    await back();
    await click('#blade [data-tray=left]');
    assert.match(await text('#blade .decision'), /Samme valg/);
    await open('kapitler');
    await click('#kapitler nav [data-slide-jump=naboer]');
    await state('naboer');
    const orderA = [6, 5, 8, 9, 7, 4, 3];
    for (const [k, votes, label] of [[1, 0, 'Marguerit'], [3, 1, 'Marguerit'], [5, 3, 'Tulipan']]) {
        await next();
        await neighbours('naboer', orderA.slice(0, k), votes, label);
    }
    await open('din-model');
    await click('#din-model .boundary');
    const canvas = get('#din-model canvas');
    const regionA = new Map();
    for (const [k, votes, label] of [[1, 0, 'Marguerit'], [3, 1, 'Marguerit'], [5, 3, 'Tulipan'], [7, 3, 'Marguerit']]) {
        await click(`#din-model button[data-k="${k}"]`);
        await model(25, 9, orderA.slice(0, k), votes, label);
        assert.ok(await canvas.isVisible());
        assert.equal(await canvas.getAttribute('data-k'), String(k));
        regionA.set(k, await canvas.evaluate(node => [...node.getContext('2d').getImageData(75, 55, 1, 1).data]));
    }
    assert.deepEqual(regionA.get(1), regionA.get(3));
    assert.notDeepEqual(regionA.get(1), regionA.get(5));
    // At (23, 11), training points 6 and 7 are both 3 mm away. The lower ID breaks the tie.
    await click('#din-model button[data-k="1"]');
    for (let i = 0; i < 2; i++) {
        await get('#length').press('ArrowLeft');
        await get('#width').press('ArrowUp');
    }
    await model(23, 11, [6], 0, 'Marguerit');
    await click('#din-model button[data-k="7"]');
    await get('#length').press('Home');
    await get('#width').press('Home');
    await model(10, 0, [1, 3, 2, 5, 4, 8, 7], 2, 'Marguerit');
    await click('#din-model .reset');
    assert.ok(await canvas.isHidden());
    await model(25, 9, orderA.slice(0, 5), 3, 'Tulipan');

    // Drag A to (36, 13) using the actual SVG scale inside the player.
    const [start, end] = await get('#din-model svg').evaluate(svg =>
        [[394, 246], [614, 166]].map(([x, y]) => {
            const point = new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
            return [point.x, point.y];
        }));
    await page.mouse.move(...start);
    await page.mouse.down();
    await page.mouse.move(...end, { steps: 8 });
    await page.mouse.up();
    await model(36, 13, [12, 11, 10, 9, 6], 4, 'Tulipan');
    await click('#din-model button[data-k="3"]');
    await click('#din-model .boundary');
    await next();
    await state('graense');
    await back();
    await model(36, 13, [12, 11, 10], 3, 'Tulipan');
    assert.ok(await canvas.isVisible());

    for (const id of ['tal-eller-klasse', 'laekage', 'score', 'overfoer']) {
        await open(id);
        const initial = await text('#' + id + ' [role=status]');
        for (const option of await get('#' + id + ' [data-reply]').all()) {
            await option.click();
            const outcome = await option.getAttribute('data-correct') === null ? 'wrong' : 'right';
            assert.ok(await get('#' + id + ' [role=status].' + outcome).isVisible());
            assert.equal(await text('#' + id + ' [role=status]'), await option.getAttribute('data-reply'));
            await checkBounds();
        }
        await click('#' + id + ' .reset');
        assert.equal(await text('#' + id + ' [role=status]'), initial);
    }

    // Independent validation scores A–J are 60, 100, 0, 40, 80, 60, 20, 60, 40, 60.
    // Each pair of thresholds shares TN, FP, FN, TP and accuracy, precision, recall, F1.
    const expected = [
        [[1, 4, 0, 5], ['60 %', '55,6 %', '100 %', '71,4 %']],
        [[2, 3, 0, 5], ['70 %', '62,5 %', '100 %', '76,9 %']],
        [[3, 2, 1, 4], ['70 %', '66,7 %', '80 %', '72,7 %']],
        [[5, 0, 3, 2], ['70 %', '100 %', '40 %', '57,1 %']],
        [[5, 0, 4, 1], ['60 %', '100 %', '20 %', '33,3 %']]
    ];
    await open('taerskel');
    const threshold = get('#threshold');
    const errorsByPair = ['FGIJ', 'FIJ', 'DFJ', 'ADH', 'ADEH'];
    for (let i = 0; i < 10; i++) {
        await threshold.press(i === 0 ? 'Home' : 'ArrowRight');
        const value = (i + 1) * 10;
        const [counts, metrics] = expected[Math.floor(i / 2)];
        assert.equal(await threshold.inputValue(), String(value));
        assert.equal(await text('#taerskel .cut-value'), (value / 100).toFixed(1).replace('.', ','));
        const wrong = await get('#taerskel .score-bars b.wrong').allTextContents();
        assert.equal(wrong.map(label => label[0]).join(''), errorsByPair[Math.floor(i / 2)]);
        assert.deepEqual((await get('#taerskel .counts [data-count]').allTextContents()).map(Number), counts, 'counts at ' + value);
        assert.deepEqual(await get('#taerskel .stats strong').allTextContents(), metrics, 'metrics at ' + value);
        await checkBounds();
    }
    await next();
    await state('pris');
    await back();
    assert.equal(await threshold.inputValue(), '100');
    await click('#taerskel .reset');
    assert.equal(await threshold.inputValue(), '50');

    await open('pris');
    await next();
    assert.deepEqual(await get('#pris .cost-grid strong:last-child').allTextContents(),
        ['3 + 4 × 0 = 3', '2 + 4 × 1 = 6', '0 + 4 × 3 = 12']);
    await next();
    assert.equal(await text('#pris .best strong:first-child'), 'Tærskel 0,4');
    await click('#pris .swap');
    assert.equal(await text('#pris .best strong:first-child'), 'Tærskel 0,8');
    assert.deepEqual(await get('#pris .cost-grid strong:last-child').allTextContents(),
        ['4 × 3 + 0 = 12', '4 × 2 + 1 = 9', '4 × 0 + 3 = 3']);
    await click('#pris .swap');
    assert.equal(await text('#pris .best strong:first-child'), 'Tærskel 0,4');

    // With k and threshold now fixed, the six held-out scores are 0, 40, 60, 80, 20, 40 percent.
    await open('test');
    assert.ok(await get('#test .matrix').isHidden());
    await next();
    assert.ok(await get('#test .matrix').isVisible());
    assert.deepEqual(await get('#test [data-count]').allTextContents(), ['2', '1', '0', '3']);
    await next();
    assert.match(await text('#test .test-answer'), /5 af 6/);

    await open('sorter');
    const card = () => text('#sorter .sort-card');
    const first = await card();
    await click('#sorter [data-answer=TN]');
    assert.equal(await card(), first);
    assert.ok(await get('#sorter [role=status].wrong').isVisible());
    for (const key of ['FN', 'FP', 'TP', 'TN']) {
        const previous = await card();
        await click(`#sorter [data-answer=${key}]`);
        assert.notEqual(await card(), previous);
        assert.ok(await get('#sorter [role=status].right').isVisible());
        await checkBounds();
    }
    assert.equal(await get('#sorter [data-answer]:enabled').count(), 0);
    await click('#sorter .reset');
    assert.equal(await card(), first);
    assert.equal(await get('#sorter [data-answer]:enabled').count(), 4);
    await next();
    await state('optalt');
    for (const [key, letters] of [['TN', 'CGI'], ['TP', 'ABEH'], ['FN', 'D'], ['FP', 'FJ']]) {
        await click(`#optalt button[data-key=${key}]`);
        assert.equal((await get('#optalt .letters b').allTextContents()).join(''), letters);
        await checkBounds();
    }
    await next();
    await back();
    assert.equal((await get('#optalt .letters b').allTextContents()).join(''), 'FJ');

    await open('regn');
    const answer = get('#regn input');
    for (const [value, result] of [['-1', 'wrong'], ['0,4', 'wrong'], ['100', 'wrong'], ['40,0', 'right']]) {
        await answer.fill(value);
        await answer.press('Enter');
        await state('regn');
        assert.ok(await get('#regn [role=status].' + result).isVisible());
        await checkBounds();
    }
    await next();
    await state('taerskel');
    await back();
    assert.equal(await answer.inputValue(), '40,0');
    await click('#regn .reset');
    assert.equal(await answer.inputValue(), '');

    await open('byg');
    const line = i => click(`#byg .scramble button[data-line="${i}"]`);
    const program = () => get('#byg .assembled').textContent();
    const empty = await program();
    await line(2);
    assert.ok(await get('#byg [role=status].wrong').isVisible());
    assert.equal(await program(), empty);
    await line(0);
    await click('#byg .undo');
    assert.equal(await program(), empty);
    for (const i of [0, 1, 2, 3]) await line(i);
    const code = await program();
    assert.match(code, /\.fit\(X_train, y_train\)[\s\S]*\.predict_proba\(X_val\)[\s\S]*>= 0\.4[\s\S]*confusion_matrix/);
    assert.ok(await get('#byg [role=status].right').isVisible());
    await checkBounds();
    await next();
    await back();
    assert.equal(await program(), code);
    await click('#byg .reset');
    assert.equal(await program(), empty);
    assert.equal(await get('#byg .scramble button:enabled').count(), 4);

    await open('pixel');
    const products = get('#pixel .px-products > div');
    assert.deepEqual(await products.allTextContents(), Array(9).fill('?'));
    await next();
    assert.deepEqual(await products.allTextContents(), Array(3).fill(['0', '0', '+1']).flat());
    assert.equal(await get('#pixel .px-sum').count(), 0);
    await next();
    assert.equal(await text('#pixel .px-sum strong'), '+3');
    const bits = get('#pixel .px-bit');
    await bits.nth(19).click();
    assert.equal(await text('#pixel .px-sum strong'), '−3');
    assert.equal(await moving(), false);
    await next();
    await state('billeder');
    await back();
    assert.equal(await text('#pixel .px-sum strong'), '−3');
    await bits.nth(17).click();
    assert.equal(await text('#pixel .px-sum strong'), '0');
    await checkBounds();

    await back();
    await back();
    await state('pixel');
    await page.emulateMedia({ reducedMotion: 'no-preference' });
    await next();
    assert.ok(await moving());
    await next();
    await state('pixel', 1);
    assert.equal(await moving(), false);
    await next();
    assert.ok(await moving());
    await back();
    await state('pixel', 1);
    assert.equal(await moving(), false);
    assert.equal(await get('#pixel .px-sum').count(), 0);
    await next();
    await page.evaluate(() => Promise.all(document.getAnimations().map(animation => animation.finished)));
    await state('pixel', 2);
    assert.equal(await text('#pixel .px-sum strong'), '0');
    assert.deepEqual(errors, []);
    console.log('Classification passed: intro, k-NN, drag, sliders, quizzes, thresholds, matrix, recall, Python, pixels and motion.');
} finally {
    await browser.close();
}
