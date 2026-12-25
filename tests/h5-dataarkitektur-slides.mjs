// Run with Node 24 and the Playwright installation in release-news.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { DatabaseSync } from 'node:sqlite';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const root = new URL('../api/Slides/h5-dataarkitektur/', import.meta.url);
const file = async name => (await readFile(new URL('data/' + name,root),'utf8')).trim().replaceAll('\r','');
const raw = await file('readings.jsonl');
const rows = raw.split('\n').map(line => JSON.parse(line));
assert.deepEqual(rows.map(row => row.temp_c),[4.1,4.4,8.2,8.6,4.7,4.6]);
const db = new DatabaseSync(':memory:');
db.exec(`CREATE TABLE deliveries(event_id TEXT, sensor_id TEXT, measured_at TEXT, temp_c REAL);
    CREATE TABLE trips(trip_id TEXT, truck_id TEXT, sensor_id TEXT, start_utc TEXT, end_utc TEXT);
    CREATE TABLE FactExpense(expense_id TEXT, trip_id TEXT, amount_dkk INTEGER);`);
for (const id of [101,102,104,104,103,105,106]) {
    const row = rows.find(row => row.event_id === 'm-' + id);
    db.prepare('INSERT INTO deliveries VALUES (?,?,?,?)').run(row.event_id,row.sensor_id,row.measured_at,row.temp_c);
}
for (const [table, name] of [['trips','trips.csv'], ['FactExpense','expenses.csv']]) {
    for (const line of (await file(name)).split('\n').slice(1)) {
        const values = line.split(',');
        db.prepare(`INSERT INTO ${table} VALUES (${values.map(() => '?')})`).run(...values);
    }
}
db.exec(`CREATE VIEW FactReading AS
    SELECT DISTINCT trip_id, d.* FROM deliveries d JOIN trips t USING(sensor_id)
    WHERE d.measured_at >= start_utc AND d.measured_at < end_utc`);
const control = db.prepare(`SELECT COUNT(*) AS n, SUM(temp_c > 8) AS hot,
    MIN(CASE WHEN temp_c > 8 AND prev > 8 AND gap = 60 THEN measured_at END) AS alarm
    FROM (SELECT *, LAG(temp_c) OVER w AS prev,
        unixepoch(measured_at) - LAG(unixepoch(measured_at)) OVER w AS gap
        FROM FactReading WINDOW w AS (PARTITION BY sensor_id ORDER BY measured_at))`).get();
assert.deepEqual({...control},{n:6, hot:2, alarm:'2027-03-17T08:03:00Z'});

const browser = await chromium.launch();
try {
    const page = await browser.newPage({viewport:{width:1600,height:900}});
    page.setDefaultTimeout(6000);
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
    await page.context().setOffline(true);
    await page.goto(new URL('index.html',root).href);
    const jump = async id => {
        await page.evaluate(id => location.hash = id, id);
        await page.waitForSelector('#' + id + ':not([hidden])');
    };
    const click = selector => page.locator(selector).click();
    const text = selector => page.locator(selector).innerText();
    const key = name => page.keyboard.press(name);
    const press = name => page.getByRole('button',{name,exact:true}).click();
    const choose = (name,value) => page.selectOption('[data-choice="' + name + '"]:visible',value);
    const step = () => page.getAttribute('#stage','data-step');
    const reset = () => press('Nulstil');
    const place = id => click('[data-value="' + id + '"]');
    for (const [index,name] of ['readings.jsonl','trips.csv','expenses.csv'].entries()) {
        if (!index) await jump('files');
        await press(name);
        assert.equal(await page.textContent('#file-data'),await file(name));
    }

    await jump('map');
    await press('Følg data');
    assert.match(await text('#map .error'), /transformation/);
    await place('2-0');
    await press('Følg data');
    assert.match(await text('#map .feedback'), /6 målinger.*: 1/);
    for (const id of ['0-1','1-1','2-1']) await place(id);
    await press('Følg data');
    assert.match(await text('#map .feedback'), /: 0/);
    await key('PageDown');
    assert.equal(await step(),'0');
    await key('PageDown');
    await key('PageUp');
    assert.match(await text('#map .feedback'), /: 0/);
    await reset();
    assert.equal(await page.locator('#map button[aria-pressed=true]').count(),3);

    await jump('arrivals');
    await key('PageDown');
    await key('PageUp');
    assert.equal(await step(),'0');
    await key('PageDown');
    await key('PageDown');
    assert.equal(await step(),'1');
    await key('PageDown');
    assert.deepEqual(await page.locator('.tile b').allTextContents(), rows.map(r => r.event_id));
    await jump('alarm');
    await page.fill('#prediction','08.02');
    await key('ArrowLeft');
    await key('Enter');
    assert.equal(await step(),'0');
    await press('Tjek mit bud');
    assert.match(await text('#alarm .cue'),/Tjek det andet/);
    await page.fill('#prediction','08.03');
    await press('Tjek mit bud');
    assert.match(await text('#alarm .cue'),/Korrekt/);
    await reset();
    assert.equal(await page.inputValue('#prediction'),'');

    await jump('model');
    await choose('key','sensor_id');
    await press('Tilføj økonomi');
    assert.match(await text('#model .error'), /ingen sensor_id/);
    await choose('key','trip_id');
    assert.match(await text('.fresh'),/FactExpense.*120/s);
    await press('Inmon');
    assert.match(await text('.fresh'),/Datamart.*120/s);
    assert.match(await text('.reuse'),/Expense/);
    await reset();
    assert.equal(await text('.pending'),'Afventer økonomi');
    for (const [id,expected] of [['multiplication',{total_dkk:720}],['sql',{trip_id:'T-42',readings:6,total_dkk:120}]]) {
        await jump(id);
        const query = await page.textContent('#' + id + ' code');
        assert.deepEqual({...db.prepare(query).get()},expected);
    }
    await jump('contract');
    const counts = () => page.locator('.value strong').allTextContents();
    assert.deepEqual(await counts(),['?','?']);
    await press('Beregn');
    assert.deepEqual(await counts(),['2','1']);
    const storage = await text('.store-bar');
    await press('Domæner');
    assert.deepEqual(await counts(),['2','1']);
    assert.equal(await text('.store-bar'),storage);
    await choose('rule','events');
    assert.deepEqual(await counts(),['2','2']);
    await choose('rule','alarms');
    assert.deepEqual(await counts(),['1','1']);
    await choose('limit','8.2');
    assert.deepEqual(await counts(),['0','0']);
    await choose('rule','events');
    assert.deepEqual(await counts(),['1','1']);
    await reset();
    assert.deepEqual(await counts(),['?','?']);
    await page.emulateMedia({reducedMotion:'reduce'});
    await jump('brief');
    await page.fill('#notes','T-42');
    await key('PageDown');
    assert.equal(await page.getAttribute('#stage','data-slide-id'),'brief');
    await page.locator('#notes').blur();
    await key('PageDown');
    await key('PageUp');
    assert.equal(await page.inputValue('#notes'),'T-42');
    await jump('q-contract');
    await click('#q-contract [data-guess="0"]');
    assert.equal(await text('#q-contract .verdict'),'');
    await press('Vis forklaring');
    assert.match(await text('#q-contract .verdict'),/lake/);
    await click('#q-contract [data-guess="1"]');
    assert.equal(await step(),'0');
    await press('Vis forklaring');
    assert.match(await text('#q-contract .verdict'),/Aftal/);
    await jump('pipeline');
    await key('PageDown');
    assert.equal(await page.evaluate(() => document.getAnimations().length),0);
    assert.deepEqual(errors,[]);
    console.log('ColdChain: SQL control, three labs, reset, navigation, input, quiz and reduced motion passed.');
} finally {
    db.close();
    await browser.close();
}
