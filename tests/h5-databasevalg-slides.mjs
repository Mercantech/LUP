// node tests/h5-databasevalg-slides.mjs
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const root = new URL('../api/Slides/h5-databasevalg/', import.meta.url);
const browser = await chromium.launch();
try {
    const page = await browser.newPage({ reducedMotion: 'reduce', viewport: { width: 1600, height: 900 } });
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.goto(new URL('index.html#lager', root).href);

    // Data in the offline frame must stay in sync with all four copyable files.
    const files = await page.evaluate(() => window.coldFiles);
    for (const name of ['readings.jsonl', 'trips.csv', 'start.sql', 'solutions.sql']) {
        const original = await readFile(new URL('data/' + name, root), 'utf8');
        assert.equal(files[name], original.replaceAll('\r', '').trimEnd());
    }

    const click = selector => page.locator(selector).click();
    const jump = async id => {
        await page.evaluate(target => { location.hash = target; }, id);
        await page.locator('#stage[data-slide-id="' + id + '"]').waitFor();
    };
    await click('[data-need="1"]');
    await click('[data-model="2"]');
    await click('#store-lab .primary');
    await click('#store-lab .primary');
    assert.match(await page.innerText('.feedback'), /Kun 1 af 4/);
    await click('[data-model="0"]');
    assert.match(await page.innerText('.feedback'), /4 rækker/);

    await jump('interval');
    await click('[data-access="blocks"]');
    await page.selectOption('#range-from', '1');
    await click('#range-next');
    await click('#range-next');
    assert.equal(await page.locator('.candidate').count(), 8);
    assert.deepEqual(await page.locator('.range-out:not(:empty)').allTextContents(), ['4,4', '8,2', '8,6']);
    assert.ok(await page.locator('.range-grid').evaluate(grid =>
        [...grid.querySelectorAll('span')].every(cell => cell.getBoundingClientRect().right <= grid.getBoundingClientRect().right + 1)));
    await click('[data-access="both"]');
    assert.equal(await page.locator('.candidate').count(), 3);

    await jump('aggregation');
    await click('.ag-next');
    await click('[data-guess="unknown"]');
    await click('.ag-next');
    assert.match(await page.innerText('.ag-question'), /Korrekt/);
    assert.deepEqual(await page.locator('.ag-caption strong').allTextContents(), ['Alarm 08.03', 'Ingen alarm']);
    await click('[data-reset]');
    await click('[data-mode="raw"]');
    await click('.ag-next');
    await click('[data-guess="2"]');
    await click('.ag-next');
    assert.match(await page.innerText('.ag-question'), /Korrekt/);
    assert.deepEqual(errors, []);
    console.log('ColdChain offline data and three interactive scenes OK');
} finally {
    await browser.close();
}
