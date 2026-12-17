// Run from the repo root. Optionally supply the standalone HTML exported from LUP.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const offline = process.argv[2];
const url = offline ? pathToFileURL(offline) : new URL('../api/Slides/visma/index.html', import.meta.url);
const browser = await chromium.launch();
try {
    const page = await browser.newPage({ offline: true, reducedMotion: 'reduce', viewport: { width: 1366, height: 768 } });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    page.on('request', request => { if (/^https?:/.test(request.url())) errors.push('Unexpected request'); });
    page.setDefaultTimeout(15000);
    await page.goto(url.href);
    const scope = offline ? page.frameLocator('iframe') : page;
    const get = selector => scope.locator(selector);
    const click = selector => get(selector).click();
    const includes = async (selector, phrase) => {
        const value = await get(selector).textContent();
        assert.ok(value.includes(phrase), value + ' does not contain ' + phrase);
    };
    const open = async id => {
        if (offline) await page.locator('#jump').selectOption(id);
        else await page.goto(url.href+'#'+id);
        await get('#stage[data-slide-id="'+id+'"][data-step="0"]').waitFor();
    };
    const step = n => click('section:not([hidden]) header [data-slide-step="'+n+'"]');

    await click('#visma [data-slide-jump="resultater"]');
    await includes('#comparison','88,24 %');
    await includes('#comparison','88,54 %');
    await click('#zoomScale');
    await includes('#comparison','80–95 %');
    await step(1);
    await includes('#comparison','Random Forest fører med 0,17 procentpoint');
    await step(2);
    await includes('#comparison','91,21 %');
    await step(3);
    await includes('#comparison','86,61 %');

    await open('testmatrix');
    for (const [i, measures] of [[0,['92,84','7,16','17,38','82,62']], [1,['93,51','6,49','17,55','82,45']]]) {
        await step(i);
        for (const [k,v] of Object.entries(measures)) {
            const cell = get('[data-cell]').nth(Number(k));
            await cell.click();
            await includes('#cellText', v+' %');
            assert.equal(await cell.getAttribute('aria-pressed'),'true');
        }
    }
    await open('fejlpris');
    await step(1);
    for (const [cost, phrase] of [[1,'XGBoost'],[5,'Samme fejlpris'],[8,'Random Forest']]) {
        await click('[data-cost="'+cost+'"]');
        await includes('#preference',phrase);
    }
    await open('koersler');
    await includes('#runs','85,54 %');
    await step(1);
    await includes('#runs','0,9369');
    await includes('#runs','0,9512');
    await open('konklusion');
    await click('[data-answer="future"]');
    await includes('#konklusion [role=status]','recall');
    await click('[data-answer="history"]');
    await includes('#konklusion [role=status]','historisk status');

    await open('beslutningstrae');
    await step(3);
    await includes('#leafVerdict','alle stoppet');
    await click('#beslutningstrae [data-case=G]');
    await includes('#leafVerdict','alle aktive');
    await open('deling');
    await click('[data-best]');
    await includes('#cutReadout','4');
    await step(1);
    await get('#cutValue').fill('35');
    await includes('#cutResult','0,171');
    await click('[data-best]');
    await includes('#cutReadout','40');
    await includes('#cutResult','Fuld adskillelse');
    await step(0);
    await includes('#cutReadout','4');
    await open('gini');
    await step(1);
    await includes('#purity','0,317');
    await step(3);
    await includes('#purity','0,000');
    await open('dybde');
    await step(3);
    await includes('#surface','K');
    await open('skov');
    await step(2);
    await includes('#forestMath','66,7 %');
    await click('#skov [data-case=B]');
    await includes('#forestMath','13,3 %');
    await open('boost');
    await click('#boost [data-case=I]');
    for (const [i,p] of [[1,'62,25'],[2,'55,16'],[3,'64,21']]) {
        await step(i);
        await includes('#boostMath',p+' %');
    }
    await open('sigmoid');
    await click('[data-raw="0"]');
    await includes('#sigmoidReadout','50,00 %');
    await get('#rawScore').fill('0.5');
    await includes('#sigmoidReadout','62,25 %');
    await open('laeringsrate');
    await step(1);
    await includes('#lossText','0,289');
    await open('score');
    await includes('#dial','25,38 %');
    await step(1);
    await includes('#dial','74,62 %');
    await open('graense');
    await click('[data-limit="60"]');
    await step(1);
    await includes('#totals','3 af 4');
    await click('[data-limit="70"]');
    await includes('#totals','1 af 4');
    assert.deepEqual(errors,[]);
    console.log('Passed: trees, boosting, report metrics, notebook runs, error costs and original threshold exercise.');
} finally {
    await browser.close();
}
