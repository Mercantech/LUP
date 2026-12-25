// Run from the repository root with node tests/h5-datamodellering-slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile } from 'node:fs/promises';

const require = createRequire(new URL('../release-news/package.json', import.meta.url));
const { chromium } = require('playwright');
const folder = new URL('../api/Slides/h5-datamodellering/', import.meta.url);
const browser = await chromium.launch();
try {
  const page = await browser.newPage({ viewport: {width: 1600, height: 900}, reducedMotion:'reduce' });
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('requestfailed', r => errors.push(r.url()));
  await page.context().setOffline(true);
  await page.goto(new URL('index.html', folder).href);
  const slide = page.locator('[data-slide]:visible');
  const at = selector => slide.locator(selector);
  const click = selector => at(selector).click();
  const text = selector => at(selector).innerText();
  const jump = async id => {
    await page.evaluate(id => { location.hash = id; }, id);
    await page.waitForSelector('#' + id + ':visible');
  };
  const reset = () => click('[data-reset]');
  const step = () => slide.getAttribute('data-step');
  const key = name => page.keyboard.press(name);
  for (const [file, value] of Object.entries(await page.evaluate(() => window.coldLab))) {
    const source = await readFile(new URL('data/'+file, folder), 'utf8');
    assert.equal(value.trim().replaceAll('\r',''), source.trim().replaceAll('\r',''), file);
  }
  await jump('grain');
  await click('[data-grain=trip]');
  assert.equal(await at('.bin').count(),1);
  assert.match(await text('.bin'), /6 målinger.*2 over grænsen/);
  await click('[data-grain=hour]');
  assert.match(await text('.bin'), /TC-07/);
  await click('[data-grain=event]');
  assert.equal(await at('.bin').count(),6);
  await reset();
  assert.equal(await step(),'0');
  await jump('temperatur');
  await click('[data-calc=AVG]');
  assert.match(await text('.wrong'), /Gennemsnittet/);
  await click('[data-calc=MAX]');
  assert.equal(await text('.metric'),'8,6 °C');
  await reset();
  assert.equal(await text('.metric'),'34,6 °C');
  await jump('alarm');
  await click('[data-run]');
  assert.match(await text('.feedback'),/ingen alarm/);
  await at('input').fill('x');
  await key('Enter');
  assert.match(await text('.wrong'), /decimal/);
  await at('input').fill('8,2');
  await key('Enter');
  assert.match(await text('.feedback'),/6 målinger · 2 overskridelser · alarm kl. 08.03 UTC/);
  await key('PageDown');
  assert.equal(await slide.getAttribute('id'),'alarm');
  await reset();
  assert.equal(await at('input').inputValue(),'8,0');

  await jump('byg-stjernen');
  await click('[data-pick=sensor_id]');
  await click('[data-place=dim_trip]');
  assert.match(await text('.sc-note'), /Prøv igen/);
  await click('[data-place=dim_sensor]');
  await click('[data-inspect=sensor_id]');
  assert.equal(await at('[data-inspect=sensor_key].sc-link').count(),2);
  await click('[data-pick=temp_c]');
  await click('[data-place=fact_reading]');
  await key('PageDown'); await key('PageUp');
  assert.equal(await at('[data-inspect=temp_c]').count(),1);
  await click('.sc-reset');
  assert.equal(await at('.sc-empty').count(),4);
  await jump('snefnug');
  assert.equal(await at('.sc-result').count(),0);
  await click('[data-calculate]');
  assert.match(await text('.sc-result'),/Central\s+2/);
  await click('[data-mode=snow]');
  assert.equal((await text('pre')).match(/JOIN/g).length,3);
  assert.match(await text('.sc-result'),/Central\s+2/);
  await click('[data-mode=star]');
  assert.equal((await text('pre')).match(/JOIN/g).length,1);
  await click('.sc-reset');
  assert.equal(await at('.sc-result').count(),0);

  await jump('leverancer');
  for (const n of [6,12]) {
    await click('[data-add]');
    await click('[data-join]');
    assert.match(await text('.wrong'),/Giv et gæt/);
    await at('input').fill(String(n)); await key('ArrowLeft');
    assert.equal(await step(),'1');
    await click('[data-join]');
    assert.equal(await at('.trace').count(),2);
    await click('[data-all]');
    assert.equal(await at('.pair').count(),12);
    assert.match(await text('.delivery-row'),/12 par · 4 over/);
    assert.equal(await at(n===6?'.wrong':'.right').count(),1);
    await key('PageDown'); await key('PageUp');
    assert.equal(await at('input').inputValue(),String(n));
    await reset();
    assert.equal(await at('input').inputValue(),'');
  }
  await jump('ret-join');
  const counts = () => at('.report b').allTextContents();
  assert.deepEqual(await counts(),['T-42','12','4']);
  await click('[data-method=exists]');
  assert.deepEqual(await counts(),['T-42','6','2']);
  await at('#quantity').selectOption('0');
  assert.equal(await text('.report'),'0 rows');
  await at('#purpose').selectOption('both');
  await click('[data-method=group]');
  assert.deepEqual(await counts(),['T-42','6','2','0']);
  await key('PageDown'); await key('PageUp');
  assert.deepEqual(await counts(),['T-42','6','2','0']);
  await reset();
  assert.deepEqual(await counts(),['T-42','12','4']);
  await jump('distinct');
  await click('[data-projection=value]');
  assert.equal(await at('.unique span').count(),6);
  await click('#same');
  assert.equal(await at('.unique span').count(),5);
  await click('[data-projection=event]');
  assert.equal(await at('.unique span').count(),6);
  await jump('startfiler');
  for (const f of ['trips.csv','readings.jsonl','setup.sql']) {
    await click('[data-file="'+f+'"]');
    await click('[data-select]');
    assert.equal(await page.evaluate(()=>getSelection().toString().trim()),(await at('pre').textContent()).trim());
  }
  await jump('svar-par');
  await click('[data-answer="1"]');
  assert.equal(await at('.correct').count(),0);
  await click('[data-slide-step="1"]');
  assert.match(await text('.wrong'),/EXISTS/);
  await key('PageUp');
  assert.equal(await at('[data-answer="1"]').getAttribute('aria-pressed'),'true');
  await reset();

  await page.emulateMedia({reducedMotion:'no-preference'});
  for (const id of ['grain','byg-stjernen','leverancer']) {
    await jump(id);
    const result = await page.evaluate(() => {
      const stage = document.querySelector('#stage');
      const press = key => window.dispatchEvent(new KeyboardEvent('keydown',{key}));
      const running = () => stage.getAnimations({subtree:true}).some(a=>a.playState==='running');
      press('PageDown');
      const initial = running();
      press('PageDown');
      const stopped = !running() && stage.dataset.step==='1';
      press('PageDown'); press('PageUp');
      return [initial,stopped,stage.dataset.step,running()];
    });
    assert.deepEqual(result,[true,true,'1',false],id);
  }
  assert.deepEqual(errors,[]);
  console.log('Passed offline data, grain, alarm, schema, JOIN, source selection, quiz and animation checks.');
} finally {
  await browser.close();
}
