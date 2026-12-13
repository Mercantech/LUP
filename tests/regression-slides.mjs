// node tests/regression-slides.mjs · samme Playwright-installation som scripts/slides.mjs
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const deck = new URL('../api/Slides/regression/index.html', import.meta.url);
const browser = await chromium.launch();
const page = await browser.newPage({ reducedMotion: 'reduce', viewport: { width: 1600, height: 900 } });
const errors = [];
page.on('pageerror', e => errors.push(e.message));
const tasks = [
    ['regn-gennemsnit', '2,5', /summen/, '1,25'],
    ['regn-bud', '1.200.000', /startbeløbet/, '1 900 000 kr.'],
    ['regn-mse', '0,28', /fem salg/, '0.056'],
    ['regn-fejl', '0,22', /fortegn/, '−0,22'],
    ['regn-mae', '-40000', /fortegn/, '140.000'],
    ['regn-validering', '-8601', /byttet om/, '8.601']
];

async function open(id) {
    await page.goto(deck.href + '#' + id);
    await page.locator('#stage[data-slide-id="' + id + '"]').waitFor();
}

try {
    for (const [id, mistake, tip, answer] of tasks) {
        await open(id);
        const task = page.locator('#' + id);
        const input = task.locator('input');
        const feedback = task.locator('[role=status]');
        const expectResult = async kind => assert.equal(await feedback.getAttribute('data-result'), kind, id);
        await expectResult(null);
        for (const value of ['', '1,2,3', '2+3']) {
            await input.fill(value);
            await input.press('Enter');
            await expectResult('invalid');
        }
        await input.fill(mistake);
        await input.press('Enter');
        await expectResult('incorrect');
        assert.match(await feedback.innerText(), tip);
        await task.getByRole('button', { name: 'Få et tip', exact: true }).click();
        await expectResult('hint');
        await task.getByRole('button', { name: 'Vis løsning', exact: true }).click();
        await expectResult('solution');
        await input.fill(answer);
        await expectResult(null);
        await task.getByRole('button', { name: 'Tjek svar', exact: true }).click();
        await expectResult('correct');
        await page.keyboard.press('PageDown');
        assert.ok(!await task.isVisible());
        await page.keyboard.press('PageUp');
        assert.equal(await input.inputValue(), answer);
        await expectResult('correct');
        await task.getByRole('button', { name: 'Nulstil', exact: true }).click();
        assert.equal(await input.inputValue(), '');
        await expectResult(null);
    }

    await open('store-fejl');
    const measures = page.locator('.measures strong');
    await page.getByRole('button', { name: 'Del lige', exact: true }).click();
    assert.deepEqual(await measures.allInnerTexts(), ['140.000 kr.', '0,0196 (mio. kr.)²', '140.000 kr.']);
    for (const key of ['Home', 'End']) {
        await page.locator('#share').press(key);
        assert.deepEqual(await measures.allInnerTexts(), ['140.000 kr.', '0,0392 (mio. kr.)²', '197.990 kr.']);
    }
    assert.deepEqual(errors, []);
    console.log('OK · Seks opgaver med feedback, navigation, nulstilling og fordeling af fejl.');
} finally {
    await browser.close();
}
