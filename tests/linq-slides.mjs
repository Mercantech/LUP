// Run from the repository root with node tests/linq-slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const deck = new URL('../api/Slides/linq/index.html', import.meta.url);
const browser = await chromium.launch();
const page = await browser.newPage({ reducedMotion:'reduce', viewport:{width:1600,height:900} });
const errors = [];
page.on('pageerror', e => errors.push(e.message));
const get = selector => page.locator(selector);
const open = async id => {
    await page.goto(deck.href + '#' + id);
    await get('#stage[data-slide-id="'+id+'"]').waitFor();
};
const key = k => page.keyboard.press(k);
const jars = selector => get(selector + ' .item').evaluateAll(nodes=>nodes.map(n=>n.dataset.name));
const state = async (id, step) => {
    assert.equal(await get('#stage').getAttribute('data-slide-id'), id);
    assert.equal(await get('#stage').getAttribute('data-step'), String(step));
};
const checkBounds = () => page.evaluate(() => {
    const section = document.querySelector('section:not([hidden])');
    const bottom = section.querySelector('footer').getBoundingClientRect().top;
    for (const node of section.querySelectorAll('.item, button, .result, .feedback, .output, pre')) {
        const rect = node.getBoundingClientRect();
        if (rect.bottom > bottom+1 || rect.top < 0 || rect.right > 1600 || rect.left < 0 || node.scrollWidth > node.clientWidth+1)
            throw new Error(section.id + ' overflow: ' + node.innerText);
    }
});
try {
    await open('linq');
    await get('#linq .title [data-slide-jump=overblik]').click();
    await get('#overblik nav [data-slide-jump=boden]').click();
    await get('#boden .item').first().click();
    await key('PageDown');
    assert.deepEqual(await jars('#boden'),['Blackberry','Strawberry','Blueberry']);
    await key('PageUp');
    assert.equal(await get('#boden .picked').count(),1);

    await open('skriv');
    const input = get('#predicate');
    for (const [value,result] of [
        ['','invalid'],['j.stock == 0','invalid'],['j.Stock = 0','invalid'],['j.Stock == 0;','invalid'],
        ['j.Stock > 9','incorrect'],['j.Stock <= 8','incorrect'],['j.Stock < 1','close'],['j.Stock == 0','correct']
    ]) {
        await input.fill(value);
        await input.press('Enter');
        assert.equal(await get('#skriv .feedback').getAttribute('data-result'),result,value);
        await checkBounds();
    }
    assert.deepEqual(await jars('#skriv'),['Raspberry']);
    await input.press('PageDown');
    await state('select',0);
    await key('PageUp');
    assert.equal(await input.inputValue(),'j.Stock == 0');
    await get('#hint').click();
    assert.match(await get('#skriv .feedback').innerText(),/==/);
    await get('#skriv .reset').click();
    assert.equal(await input.inputValue(),'');

    await open('proev-pilen');
    const output = () => get('#proev-pilen .output code').allTextContents();
    assert.deepEqual(await output(),['true','bool']);
    await get('#next-jam').click();
    assert.deepEqual(await output(),['false','bool']);
    await get('[data-expression="1"]').click();
    assert.deepEqual(await output(),['"Raspberry"','string']);
    await checkBounds();
    await get('[data-expression="2"]').click();
    assert.deepEqual(await output(),['0','int']);
    await get('#proev-pilen .reset').click();
    assert.deepEqual(await output(),['true','bool']);

    for (const id of ['faelde','valg']) {
        await open(id);
        const feedback = get('#'+id+' .feedback');
        for (const option of await get('#'+id+' [data-feedback]').all()) {
            await option.click();
            assert.equal(await feedback.getAttribute('data-result'),await option.getAttribute('data-correct')===null?'incorrect':'correct');
            await checkBounds();
        }
        await get('#'+id+' .reset').click();
        assert.equal(await feedback.getAttribute('data-result'),'');
    }

    await open('byt');
    await get('#byt .tools [data-slide-step="2"]').click();
    assert.deepEqual(await jars('[data-mode=early]'),['Blackberry','Strawberry']);
    assert.deepEqual(await jars('[data-mode=late]'),['Blueberry','Blackberry']);
    await open('vaerksted');
    const slider = async (id,value)=>get('#'+id).evaluate((node,n)=>{
        node.value=String(n);
        node.dispatchEvent(new Event('input'));
    },value);
    const sorted = [['Blueberry',8],['Blackberry',5],['Strawberry',2],['Apricot',1],['Raspberry',0]];
    for (const descending of [true,false]) {
        if (!descending) await get('#order').click();
        for (let min=0;min<=9;min++) {
            await slider('minimum',min);
            for (let max=1;max<=5;max++) {
                await slider('limit',max);
                const order = descending ? sorted : [...sorted].reverse();
                const expected = order.filter(([,n])=>n>=min).slice(0,max).map(([name])=>name);
                assert.deepEqual(await jars('#vaerksted'),expected);
                assert.equal(await get('#vaerksted .result').innerText(),expected.join(', ') || 'Tom liste');
                const source = await get('#live-code').textContent();
                assert.ok(source.includes('>= '+min+')') && source.includes('Take('+max+')'));
                assert.equal(source.includes('OrderByDescending'),descending);
                await checkBounds();
            }
        }
    }
    await get('#vaerksted .reset').click();
    assert.deepEqual(await jars('#vaerksted'),['Blueberry','Blackberry']);

    await open('byg');
    const line = i=>get('#byg [data-index="'+i+'"]').click();
    await line(2);
    assert.match(await get('#byg .feedback').innerText(),/Blueberry/);
    await line(0);
    await get('#byg .undo').click();
    assert.equal(await get('#byg pre').textContent(),'var names = jams');
    for(let i=0;i<5;i++) await line(i);
    await checkBounds();
    assert.equal(await get('#byg pre').textContent(),await get('#kaede pre').textContent());
    await key('PageDown'); await key('PageUp');
    assert.equal(await get('#byg .feedback').getAttribute('data-result'),'correct');
    await get('#byg .reset').click();
    assert.equal(await get('#byg .puzzle button:enabled').count(),5);

    await open('tid');
    for (let i=0;i<4;i++) await key('PageDown');
    assert.deepEqual(await get('.timeline b').allTextContents(),['6','4','3']);
    await open('transport');
    await page.emulateMedia({reducedMotion:'no-preference'});
    const running = () => page.evaluate(()=>document.getAnimations().some(a=>a.playState==='running'));
    await key('PageDown');
    assert.ok(await running());
    await key('PageDown');
    await state('transport',1);
    assert.ok(!await running());
    assert.equal(await get('.received div').count(),5);
    await key('PageDown'); await key('PageUp');
    await state('transport',1);
    assert.ok(!await running());
    await key('PageDown');
    await page.evaluate(()=>Promise.all(document.getAnimations().map(a=>a.finished)));
    await state('transport',2);
    assert.deepEqual(await get('.received div').allTextContents(),['Blueberry','Blackberry']);
    assert.deepEqual(errors,[]);
    console.log('LINQ passed: input, type changes, quizzes, 100 filter/sort combinations, puzzle, snapshot, motion and replay.');
} finally {
    await browser.close();
}
