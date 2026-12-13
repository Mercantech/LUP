// dotnet run --project web --no-launch-profile --urls http://127.0.0.1:5328
// node tests/slides-browser.mjs [local origin]. Auth & API are isolated browser fixtures.
import assert from 'node:assert/strict';
import { readFile, mkdir, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { browserSeed, createCaptureFixtures } from '../release-news/fixtures.mjs';

const origin = new URL(process.argv[2] ?? 'http://127.0.0.1:5328').origin;
assert.ok(['localhost','127.0.0.1'].includes(new URL(origin).hostname));
const {chromium} = createRequire(new URL('../release-news/package.json',import.meta.url))('playwright');
const files = new URL('../api/Slides/',import.meta.url);
const catalog = JSON.parse(await readFile(new URL('catalog.json', files), 'utf8'));
const dest = new URL('../.tools/slides-qa/',import.meta.url);
await mkdir(dest,{recursive:true});
const browser = await chromium.launch();
const context = await browser.newContext({serviceWorkers:'block', viewport:{width:1380,height:850}});
const page = await context.newPage();
const seed = browserSeed();
const fixtures = createCaptureFixtures();
const errors = [];
page.on('pageerror', e => errors.push(e.message));
page.on('console', m => {
    if (m.text().includes('Unhandled exception rendering component')) errors.push(m.text().slice(0,320));
    if (m.type() === 'error' && !m.text().startsWith('Failed to load resource')) console.log(m.text().slice(0,320));
});
page.setDefaultTimeout(15000);
await page.addInitScript(s => {
    if (window !== parent) return;
    sessionStorage.setItem('mt_access_token',s.token);
    sessionStorage.setItem('mt_expires_at',s.expiresAt);
    localStorage.setItem('lup-theme','light');
},seed);
await page.route('**/*',async route=>{
    const req = route.request(), url = new URL(req.url());
    if (url.origin !== origin) return route.abort();
    if (/^\/appsettings.*\.json$/.test(url.pathname)) return route.fulfill({ json:{
        ApiBaseUrl:origin+'/api/', Auth:{ClientId:'fixture',Authority:'https://invalid.example',RedirectPath:'/auth/callback'}
    }});
    if (url.pathname.startsWith('/api/slides')){
        if (req.headers().authorization !== 'Bearer '+seed.token) return route.fulfill({status:401});
        const path = url.pathname.slice('/api/slides/'.length);
        const download = /^([a-z0-9-]+)\/download\/(final|steps)\.(pdf|pptx)$/.exec(path);
        if (download) {
            const [,slug,variant,ext] = download;
            const name = slug + (variant === 'steps' ? '-alle-trin' : '') + '.' + ext;
            return route.fulfill({
                body: 'fixture ' + path,
                headers: { 'Content-Disposition': 'attachment; filename="' + name + '"' },
                contentType: ext === 'pdf' ? 'application/pdf' :
                    'application/vnd.openxmlformats-officedocument.presentationml.presentation'
            });
        }
        const file = path ? path.replace(/\/document$/,'/index.html').replace('/files/','/') : 'catalog.json';
        const ref = new URL(file,files);
        assert.ok(ref.href.startsWith(files.href));
        return route.fulfill({body:await readFile(ref), contentType:file.endsWith('webp')?'image/webp':
            file.endsWith('json')?'application/json':'application/octet-stream'});
    }
    if (url.pathname.startsWith('/api/') || url.pathname.startsWith('/hubs/'))
        return route.fulfill(await fixtures(req.url(),req.method()) ?? {status:404});
    return route.continue();
});
const snap = async name=>page.screenshot({path:new URL(name+'.png',dest).pathname.replace(/^\/(?=[A-Z]:)/i,'')});
const key = k=>page.keyboard.press(k);
const frame=page.frameLocator('iframe[title]');
const at = (id,step)=>frame.locator('#stage[data-slide-id="'+id+'"][data-step="'+step+'"]').waitFor();
const deck = slug => page.locator('article.deck').filter({has:page.locator(`a.open-index[href^="/slides/${slug}/oversigt"]`)});
const coversReady = () => page.waitForFunction(count =>
    [...document.querySelectorAll('article.deck .slide-preview img')].filter(i => i.naturalWidth).length === count,
    catalog.length);
try {
    await page.goto(origin+'/slides',{waitUntil:'domcontentloaded'});
    await page.locator('.slide-preview img').first().waitFor({timeout:60000});
    await coversReady();
    await snap('gallery');
    const dialog = page.getByRole('dialog',{ name: 'Download slides' });
    const trigger = deck('sql-joins').locator('.download-trigger');
    await trigger.click();
    await dialog.waitFor();
    const save = async format => {
        const [file] = await Promise.all([
            page.waitForEvent('download'),
            dialog.getByRole('button',{name:'Download ' + format}).click()
        ]);
        await dialog.waitFor({state:'hidden'});
        return file;
    };
    const pdf = await save('PDF');
    assert.equal(pdf.suggestedFilename(),'sql-joins.pdf');
    assert.equal(await readFile(await pdf.path(),'utf8'),'fixture sql-joins/download/final.pdf');
    await trigger.click();
    await dialog.getByRole('radio',{name:'PowerPoint'}).check();
    await dialog.getByRole('radio',{name:/Alle kliktrin/}).check();
    const pptx = await save('PowerPoint');
    assert.equal(pptx.suggestedFilename(),'sql-joins-alle-trin.pptx');
    assert.equal(await readFile(await pptx.path(),'utf8'),'fixture sql-joins/download/steps.pptx');
    await trigger.click();
    await dialog.getByRole('radio',{name:'HTML'}).check();
    const html = await save('HTML');
    assert.equal(html.suggestedFilename(),'sql-joins.html');
    const offline = await readFile(await html.path(),'utf8');
    assert.ok(offline.includes('sandbox="allow-scripts"') && !offline.includes(seed.token));
    const capture = await page.locator('.slide-library').screenshot();
    const webp = await page.evaluate(async data=>{
        const img=new Image();
        img.src='data:image/png;base64,'+data;
        await img.decode();
        const canvas=document.createElement('canvas');
        canvas.width=img.width;canvas.height=img.height;
        canvas.getContext('2d').drawImage(img,0,0);
        return canvas.toDataURL('image/webp',.9).split(',')[1];
    },capture.toString('base64'));
    await writeFile(new URL('gallery.webp',dest),Buffer.from(webp,'base64'));
    const search=page.getByRole('searchbox',{name:'Søg i Slides'});
    await search.fill('ukendt-fag-123');
    await page.getByText('Nulstil søgning og filtre').click();
    await page.getByLabel('Fag',{exact:true}).selectOption('Database');
    await page.getByLabel('Hovedforløb').selectOption('H1');
    await search.pressSequentially('LEFT JOIN',{delay:50});
    await deck('sql-joins').locator('.open-index').click();
    await page.waitForFunction(count=>document.querySelectorAll('.overview img').length===count,
        catalog.find(d=>d.slug==='sql-joins').slides.length);
    await snap('index');
    await page.locator('a[href$="#left-join"]').click();
    await at('left-join',0);
    assert.ok(await frame.locator('body').evaluate(()=>{try{void parent.document;return false}catch{return true}}));
    await key('PageDown');
    await at('left-join',1);
    await key('PageDown');
    await page.waitForTimeout(740);
    await at('left-join',1);
    assert.equal(await frame.locator('#left-join tbody tr:visible').count(),4);
    await page.locator('.player-bar .download-trigger').click();
    await dialog.waitFor();
    assert.notEqual(await dialog.evaluate(el => getComputedStyle(el).backgroundColor), 'rgba(0, 0, 0, 0)');
    await key('ArrowRight');
    await key('Escape');
    await dialog.waitFor({state:'hidden'});
    await at('left-join',1);
    await key('ArrowRight');
    await at('left-join',2);
    await page.waitForTimeout(650);
    await snap('compare');
    assert.equal(await frame.locator('#left-join table:visible').count(),2);
    await key('PageUp'); await at('left-join',1);
    await key('PageUp'); await at('left-join',0);
    await key('PageUp'); await at('inner-join',3);
    await page.locator('[data-action=fullscreen]').click();
    await page.waitForFunction(()=>!!document.fullscreenElement);
    await page.evaluate(()=>document.exitFullscreen());
    await page.locator('.player-bar a').first().click();
    await search.waitFor();
    assert.equal(await search.inputValue(),'LEFT JOIN');
    await deck('sql-joins').locator('.start').click();
    await at('sql-joins',0);
    await key('PageDown');await at('minicafeen',0);
    await key('ArrowLeft');await at('sql-joins',0);
    await page.locator('.player-bar a').first().click();
    await search.fill('ORDER BY');
    await deck('order-by').locator('.start').click();
    await at('order-by',0);
    await page.locator('.player-bar a').first().click();
    await search.fill('Tredje normalform');
    await deck('normalformer').locator('.open-index').click();
    await page.locator('.overview a[href$="#tredje-normalform"]').click();
    await at('tredje-normalform',0);
    await page.locator('[data-action=fullscreen]').click();
    await page.waitForFunction(()=>!!document.fullscreenElement);
    await frame.locator('#stage img:visible').evaluateAll(images=>Promise.all(images.map(image=>image.decode())));
    await snap('tredje-normalform');
    await key('PageDown');await at('tredje-normalform',1);
    assert.deepEqual(await frame.locator('#tredje-normalform .piece:visible').allTextContents(), ['Bon','Kunde','By']);
    await key('PageUp');await at('tredje-normalform',0);
    await page.evaluate(()=>document.exitFullscreen());
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'Tredje normalform');
    await search.fill('');
    await page.getByLabel('Fag',{exact:true}).selectOption('');
    await page.getByLabel('Hovedforløb').selectOption('');
    await search.fill('idempotens');
    await deck('idempotency').locator('.open-index').click();
    await page.locator('.overview a[href$="#samme-ordre"]').click();
    await at('samme-ordre',0);
    const stock = frame.locator('#samme-ordre .jar:not(.gone)');
    assert.equal(await stock.count(),5);
    await key('PageDown');await at('samme-ordre',1);
    await key('PageUp');await at('samme-ordre',0);
    assert.equal(await stock.count(),5);
    await key('PageDown');await at('samme-ordre',1);
    await key('PageDown');await page.waitForTimeout(720);await at('samme-ordre',1);
    assert.equal(await stock.count(),3);
    await key('PageDown');await at('samme-ordre',2);
    assert.equal(await stock.count(),3);
    assert.equal(await frame.locator('#samme-ordre .orders strong:visible').count(),2);
    await page.locator('.player-bar a').first().click();
    await search.fill('oninput');
    await page.getByLabel('Fag',{exact:true}).selectOption('Programmering');
    await page.getByLabel('Hovedforløb').selectOption('H1');
    await deck('blazor-bind').locator('.open-index').click();
    await page.locator('.overview a[href$="#oninput"]').click();
    await at('oninput',0);
    const nameValue = frame.locator('#oninput [data-state="navn"]:visible');
    const readName = async () => (await nameValue.innerText()).trim().replace(/^"|"$/g,'');
    assert.equal(await readName(),'Iben');
    await page.locator('[data-action=fullscreen]').click();
    await page.waitForFunction(()=>!!document.fullscreenElement);
    await key('PageDown');await at('oninput',1);
    await frame.locator('#stage').evaluate(stage=>Promise.all([
        ...stage.getAnimations({subtree:true})
            .filter(a=>a.playState==='running' && a.playbackRate && Number.isFinite(a.effect?.getComputedTiming().endTime))
            .map(a=>a.finished),
        ...[...stage.querySelectorAll('img')].filter(i=>i.getClientRects().length).map(i=>i.decode())
    ]));
    assert.equal(await readName(),'Ibena');
    await snap('blazor-bind');
    await key('PageDown');await at('oninput',2);
    assert.equal(await readName(),'Ibena');
    await key('PageUp');await at('oninput',1);
    await key('PageUp');await at('oninput',0);
    assert.equal(await readName(),'Iben');
    await page.evaluate(()=>document.exitFullscreen());
    await page.locator('.player-bar a[href*="/oversigt"]').click();
    await page.locator('.overview a[href$="#proev-selv"]').click();
    await at('proev-selv',0);
    const lab = frame.locator('#proev-selv');
    await lab.getByRole('slider').fill('65');
    assert.equal(await lab.locator('output').innerText(),'65 %');
    await lab.getByRole('checkbox').click();
    assert.equal(await lab.locator('output').innerText(),'0 %');
    assert.equal(await lab.locator('[data-state=lys]').innerText(),'65');
    await lab.getByRole('checkbox').click();
    assert.equal(await lab.locator('output').innerText(),'65 %');
    await lab.getByRole('button').click();
    assert.equal(await lab.locator('output').innerText(),'20 %');
    await key('PageDown');await at('proev-selv',1);
    await page.locator('.player-bar a[href*="/oversigt"]').click();
    await page.locator('.overview a[href$="#navneskilt"]').click();
    await at('navneskilt',0);
    const names = frame.locator('#navneskilt input');
    const greetings = frame.locator('#navneskilt .greeting');
    await names.first().fill('Liv');
    assert.equal(await greetings.first().innerText(),'Hej Iben');
    await key('Tab');
    assert.equal(await greetings.first().innerText(),'Hej Liv');
    await names.last().fill('Emil');
    assert.equal(await greetings.last().innerText(),'Hej Emil');
    await key('PageDown');await at('navneskilt',1);
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'oninput');
    await search.fill('');
    await page.getByLabel('Fag',{exact:true}).selectOption('');
    await page.getByLabel('Hovedforløb').selectOption('');
    await search.fill('Entity Framework Core');
    await deck('orm-ef-core').locator('.open-index').click();
    await page.locator('.overview a[href$="#linq"]').click();
    await at('linq',0);
    const where = frame.locator('#linq pre [data-token="method"]').filter({hasText:'Where'});
    const ink = node => node.evaluate(el => getComputedStyle(el).color);
    const initialInk = await ink(where);
    assert.notEqual(initialInk, await ink(frame.locator('#linq pre [data-token="keyword"]').first()));
    await key('PageDown');await at('linq',1);
    assert.notEqual(await ink(where), initialInk);
    await key('PageUp');await at('linq',0);
    assert.equal(await ink(where), initialInk);
    await page.locator('.player-bar a[href*="/oversigt"]').click();
    await page.locator('.overview a[href$="#gem"]').click();
    await at('gem',0);
    const savedStock = frame.locator('#gem .two-books > div:last-child strong:visible');
    assert.equal(await savedStock.innerText(),'5 glas');
    await key('PageDown');await at('gem',1);
    await page.waitForTimeout(650);
    assert.equal(await savedStock.innerText(),'5 glas');
    await key('PageDown');await at('gem',2);
    assert.equal(await savedStock.innerText(),'3 glas');
    await key('PageUp');await at('gem',1);
    assert.equal(await savedStock.innerText(),'5 glas');
    await page.locator('.player-bar a').first().click();
    await search.fill('SELECT i SQL');
    await deck('sql-select').locator('.open-index').click();
    await page.locator('.overview a[href$="#viborg"]').click();
    await at('viborg',0);
    const viborg = frame.locator('#viborg');
    const finishStep = () => frame.locator('#stage').evaluate(stage =>
        Promise.all(stage.getAnimations({subtree:true}).filter(a=>a.playState==='running').map(a=>a.finished)));
    await page.locator('[data-action=fullscreen]').click();
    await page.waitForFunction(()=>!!document.fullscreenElement);
    for (let step=1;step<=3;step++) {
        assert.equal(await viborg.locator('.result').count(),0);
        await key('PageDown');await at('viborg',step);await finishStep();
    }
    assert.deepEqual(await viborg.locator('.result tbody td').allTextContents(),['Anna Jensen','Clara Holm','Freja Olsen']);
    assert.equal(await viborg.locator('.source tbody tr').count(),6);
    await snap('sql-select');
    await key('PageUp');await at('viborg',2);
    assert.equal(await viborg.locator('.result').count(),0);
    await page.evaluate(()=>document.exitFullscreen());
    await page.locator('.player-bar a[href*="/oversigt"]').click();
    await page.locator('.overview a[href$="#proev-selv"]').click();
    await at('proev-selv',0);
    const cafe = frame.locator('#proev-selv');
    await cafe.getByLabel('Vælg kolonner').selectOption('city, name');
    await cafe.getByLabel('Vælg by').selectOption('Aalborg');
    await cafe.getByRole('button',{name:'Kør'}).click();
    assert.deepEqual(await cafe.locator('.result tbody td').allTextContents(),['Aalborg','David Lund']);
    await cafe.getByLabel('Vælg by').selectOption('Odense');
    await cafe.getByRole('button',{name:'Kør'}).click();
    assert.equal(await cafe.locator('.result tbody tr').count(),0);
    assert.deepEqual(await cafe.locator('.result th').allTextContents(),['city','name']);
    await finishStep();
    await key('PageDown');await at('proev-selv',1);
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'SELECT i SQL');
    await search.fill('');
    await search.fill('scopes');
    await deck('scopes-csharp').locator('.open-index').click();
    await page.locator('.overview a[href$="#koe"]').click();
    await at('koe',0);
    const queue = frame.locator('#koe');
    const time = () => queue.locator('.answer').innerText();
    await queue.getByLabel('Fragt pr. kald').selectOption('180');
    await key('PageDown');await at('koe',1);await finishStep();
    assert.equal(await time(),'C venter 200 ms og er færdig efter 400 ms.');
    await key('PageDown');await at('koe',2);await finishStep();
    assert.equal(await time(),'C venter 20 ms og er færdig efter 220 ms.');
    await key('PageUp');await at('koe',1);
    assert.equal(await queue.locator('select').inputValue(),'180');
    assert.equal(await time(),'C venter 200 ms og er færdig efter 400 ms.');
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'scopes');
    await search.fill('Næsebladet');
    await deck('http-mqtt-amqp').locator('.open-index').click();
    await page.locator('.overview a[href$="#kapitler"]').click();
    await at('kapitler',0);
    const jump = id => frame.locator('#kapitler button[data-slide-jump="'+id+'"]').click();
    await jump('finale');
    await at('finale',0);
    const garage = frame.locator('#finale');
    const simulate = action => garage.locator('[data-g="'+action+'"]').click();
    for (const action of ['sign','worker','drive','fetch']) await simulate(action);
    assert.equal(await garage.locator('.g-sign strong').innerText(),'Optaget · 17');
    assert.equal(await garage.locator('.g-app strong').innerText(),'Ledig · 18');
    assert.equal(await garage.locator('.g-queue strong').innerText(),'1 i kø');
    for (const action of ['sign','crash','worker','worker']) await simulate(action);
    assert.equal(await garage.locator('.g-sign strong').innerText(),'Ledig · 18');
    assert.equal(await garage.locator('.g-worker small').innerText(),'2 leveringer');
    assert.equal(await garage.locator('.g-worker strong').innerText(),'1 bogført');
    await garage.locator('.sign').click();
    await at('kapitler',0);
    await jump('h3');
    await at('h3',0);
    await frame.locator('#h3 .sign').click();
    await jump('finale');
    await at('finale',0);
    assert.equal(await garage.locator('.g-worker strong').innerText(),'1 bogført');
    await simulate('reset');
    assert.equal(await garage.locator('.g-worker strong').innerText(),'0 bogført');
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'Næsebladet');
    await search.fill('');
    await search.fill('MoSCoW');
    await deck('moscow').locator('.open-index').click();
    await page.locator('.overview a[href$="#tidspres"]').click();
    await at('tidspres',0);
    const checkPlan = async (board,hours,qr,dark) => {
        await finishStep();
        assert.equal(await board.getAttribute('data-planned'),String(hours));
        for (const [id,lane] of [[7,qr],[8,dark]]) {
            const card = board.locator(`.ticket[data-id="${id}"]:visible`);
            assert.equal(await card.getAttribute('data-priority'),lane);
            assert.equal(await card.evaluate(el=>el.closest('.lane').dataset.lane),lane);
        }
    };
    const plan = frame.locator('#tidspres .board[data-planned]:visible');
    await page.locator('[data-action=fullscreen]').click();
    await page.waitForFunction(()=>!!document.fullscreenElement);
    await checkPlan(plan,40,'Could','Could');
    await key('PageDown');await at('tidspres',1);
    await checkPlan(plan,36,'Won’t','Could');
    await key('PageDown');await at('tidspres',2);
    await checkPlan(plan,32,'Won’t','Won’t');
    await snap('moscow');
    await key('PageUp');await at('tidspres',1);
    await checkPlan(plan,36,'Won’t','Could');
    await page.evaluate(()=>document.exitFullscreen());
    await page.locator('.player-bar a[href*="/oversigt"]').click();
    await page.locator('.overview a[href$="#proev-selv"]').click();
    await at('proev-selv',0);
    const practice = frame.locator('#proev-selv .board[data-planned]:visible');
    await checkPlan(practice,40,'Could','Could');
    await practice.locator('button.ticket[data-id="7"]').click();
    await checkPlan(practice,36,'Won’t','Could');
    await practice.locator('button.ticket[data-id="8"]').dragTo(practice.locator('.lane[data-lane="Won’t"]'));
    await checkPlan(practice,32,'Won’t','Won’t');
    await practice.locator('button.ticket[data-id="7"]').click();
    await checkPlan(practice,36,'Could','Won’t');
    await page.locator('.player-bar a').first().click();
    assert.equal(await search.inputValue(),'MoSCoW');
    await search.fill('');
    await page.setViewportSize({width:375,height:820});
    await coversReady();
    await snap('mobile');
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth));
    assert.deepEqual(errors,[]);
    console.log('Slides OK: download i tre formater, galleri, filter, oversigt, isolering, dobbelttryk, sammenligning, tilbage, fuldskærm, direkte start, ORDER BY, tredje normalform, idempotens, Blazor-binding, EF Core, SELECT, scopes, kapitelskift, genlevering, MoSCoW og mobil.');
} catch (e) {
    await snap('failed');
    console.log(page.url(),(await page.locator('body').innerText()).slice(0,450),errors.slice(0,4));
    throw e;
} finally { await browser.close(); }
