// Run against the local fictional notebook fixture (tests/Notebook.BrowserQa).
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE
  ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href : '../../release-news/node_modules/playwright/index.mjs');
const api = 'http://127.0.0.1:' + (process.env.NOTEBOOK_BROWSER_QA_API_PORT || 8088);
const base = 'http://localhost:' + (process.env.NOTEBOOK_BROWSER_QA_WEB_PORT || 9098);
assert.equal((await (await fetch(api + '/_qa/health')).json()).fixture, 'fictional-notebook-browser-qa');
const pupil = (await (await fetch(api + '/_qa/identities')).json()).find(identity => identity.key === 'pupil');
async function create(path, body) {
  const response = await fetch(api + path, { method: 'POST', headers: {
    Authorization: 'Bearer ' + pupil.token, 'Content-Type': 'application/json',
  }, body: JSON.stringify(body) });
  assert.ok(response.ok, String(response.status));
  return response.json();
}
const notebook = await create('/api/notebooks/mine', {});
const browser = await chromium.launch({executablePath: process.env.CHROME_PATH});
try {
  const context = await browser.newContext({viewport:{width:1280,height:800},serviceWorkers:'block',
    permissions:['clipboard-read','clipboard-write']});
  await context.route('**/*', route => {
    const url = new URL(route.request().url());
    return ['localhost', '127.0.0.1'].includes(url.hostname) || ['data:', 'blob:'].includes(url.protocol)
      ? route.continue() : route.abort();
  });
  const page = await context.newPage();
  page.on('pageerror', error => console.error(error.message));
  page.setDefaultTimeout(15000);
  await page.goto(base + '/_qa/login?user=pupil');
  await page.waitForURL(url => !url.pathname.startsWith('/_qa/'));
  const field = page.locator('.bn-editor[contenteditable="true"]');
  async function openNote(title) {
    const note = await create('/api/notebooks/' + notebook.id + '/pages', {title});
    await page.goto(base + '/notebook/' + note.id);
    await field.waitFor();
    await field.click();
  }
  const png = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 32;
    const paint = canvas.getContext('2d');
    paint.fillStyle = '#2452e8';
    paint.fillRect(0,0,32,32);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  const images = page.locator('.notion-media-block img');
  async function imageCount(count) {
    await page.waitForFunction(n => [...document.querySelectorAll('.notion-media-block img')]
      .filter(image => image.complete && image.naturalWidth > 0).length === n, count);
  }
  async function paste() {
    await page.evaluate(async png => {
      const bytes = Uint8Array.from(atob(png), c => c.charCodeAt(0));
      await navigator.clipboard.write([new ClipboardItem({'image/png':new Blob([bytes],{type:'image/png'})})]);
    }, png);
    await page.keyboard.press('Control+v');
  }
  async function command(name) {
    await page.keyboard.type('/');
    await page.getByRole('option').filter({has:page.getByText(name,{exact:true})}).click();
  }
  async function dropImage(target) {
    await target.scrollIntoViewIfNeeded();
    await target.evaluate((element, png) => {
      const dataTransfer = new DataTransfer();
      dataTransfer.items.add(new File([Uint8Array.from(atob(png), c => c.charCodeAt(0))], 'trukket.png', {type:'image/png'}));
      const rect = element.getBoundingClientRect();
      element.dispatchEvent(new DragEvent('drop', {bubbles:true,cancelable:true,dataTransfer,clientX:rect.left+3,clientY:rect.top+3}));
    }, png);
  }
  await openNote('Billeder i notesbogen');
  await paste();
  await imageCount(1);
  await dropImage(field.locator('.bn-inline-content').last());
  await imageCount(2);
  await field.locator('.bn-inline-content').last().click();
  await command('Indsæt billede');
  if (process.env.NOTEBOOK_IMAGE_QA_CAPTURE)
    await page.locator('[data-image-input]').screenshot({path:process.env.NOTEBOOK_IMAGE_QA_CAPTURE});
  await page.locator('[data-image-input] input[type="file"]').setInputFiles({
    name:'valgt.png', mimeType:'image/png', buffer:Buffer.from(png,'base64'),
  });
  await imageCount(3);
  await field.locator('.bn-inline-content').last().click();
  await command('Indsæt billede');
  await page.locator('[data-image-input]').focus();
  await paste();
  await imageCount(4);
  assert.equal(await page.locator('[data-image-input]').count(),0);
  await field.locator('.bn-inline-content').last().click();
  await command('Indsæt billede');
  await dropImage(page.locator('[data-image-input]'));
  await imageCount(5);
  assert.equal(await page.locator('[data-image-input]').count(),0);
  await page.locator('.nb-save.saved, .nb-save.synced').waitFor();
  await page.reload();
  await imageCount(5);
  assert.equal(await images.count(),5);
  await openNote('Læsevenlige slides');
  await page.keyboard.type('Kort tekst');
  await page.keyboard.press('Enter');
  await command('Slidegrænse');
  await field.locator('.bn-inline-content').last().click();
  await page.keyboard.insertText('Her er en længere tekst med flere linjer, som skal kunne læses helt til slut. '.repeat(16));
  await page.getByRole('button',{name:'Præsenter',exact:true}).click();
  const slide = page.locator('.notion-slide-body');
  await slide.waitFor();
  const metrics = () => slide.evaluate(body => {
    const paper = body.parentElement;
    const line = body.querySelector('p.bn-inline-content');
    return {size:parseFloat(getComputedStyle(line).fontSize),align:getComputedStyle(line).textAlign,
      overflow:paper.scrollHeight-paper.clientHeight,
      center:Math.abs(body.getBoundingClientRect().top + body.offsetHeight/2 - paper.getBoundingClientRect().top - paper.clientHeight/2)};
  });
  const short = await metrics();
  assert.equal(short.align,'center');
  assert.ok(short.center < 3 && short.size > 40, JSON.stringify(short));
  await page.getByRole('button',{name:'Næste'}).click();
  await slide.getByText(/Her er en længere tekst/).waitFor();
  const long = await metrics();
  assert.ok(long.size < short.size && long.overflow < 3, JSON.stringify(long));
  await page.setViewportSize({width:750,height:600});
  await page.waitForFunction(n => parseFloat(getComputedStyle(document.querySelector('.notion-slide-body p')).fontSize) < n, long.size);
  console.log('Passed clipboard, drop, file picker, paste in image block, reload, slide centering, fitting and resize.');
} finally {
  await browser.close();
}
