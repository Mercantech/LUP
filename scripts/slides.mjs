// From the repo root: npm ci --prefix release-news, then install Playwright Chromium.
// "thumbnails <slug>" refreshes one entry's previews and ordered slide list.
// "code <slug>" lists rendered snippets for language review as they appear.
// "check" exercises every forward/backward step using the same offline files as the player.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile, mkdir, writeFile } from 'node:fs/promises';
import { pathToFileURL, fileURLToPath } from 'node:url';
import { join } from 'node:path';

const [command, selected] = process.argv.slice(2);
const require = createRequire(new URL('../release-news/package.json', import.meta.url));
const root = fileURLToPath(new URL('../api/Slides/', import.meta.url));
const catalogPath = join(root, 'catalog.json');
const catalog = JSON.parse(await readFile(catalogPath, 'utf8'));
const valid = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const generate = command === 'thumbnails';
const review = command === 'code';
assert.ok(generate || review ? selected && catalog.some(d => d.slug === selected) : command === 'check' && !selected,
    'Usage: node scripts/slides.mjs check | thumbnails <slug> | code <slug>');
assert.ok(catalog.length > 0);
assert.equal(new Set(catalog.map(d => d.slug)).size, catalog.length, 'Dublet i kataloget');
const { chromium } = require('playwright');
const browser = await chromium.launch();

async function visit(page, item) {
    const actual = await page.locator('#stage').evaluate(stage => {
        const slide = stage.querySelector('[data-slide]:not([hidden])');
        const context = slide.id + ' trin ' + stage.dataset.step;
        for (const code of slide.querySelectorAll('pre,code')) {
            if (!code.closest('[data-syntax]') && !code.querySelector('[data-syntax]')) {
                throw new Error('Mangler data-syntax på ' + context + ' ved ' + code.textContent.trim().slice(0, 40));
            }
        }
        for (const block of slide.querySelectorAll('[data-syntax]')) {
            const language = block.dataset.syntax;
            if (language === 'text') continue;
            if (!window.SlideSyntax?.supports(language)) throw new Error('Ukendt sprog eller manglende script på ' + context + ' (' + language + ')');
            if (!getComputedStyle(block).getPropertyValue('--syntax-keyword')) throw new Error('Mangler syntax.css på ' + context);
        }
        if (slide.querySelector('lup-token lup-token')) throw new Error('Dobbelt syntaksfarvning på ' + context);
        return [slide.id, Number(stage.dataset.step), slide.innerText.trim(),
            slide.scrollWidth - slide.clientWidth, slide.scrollHeight - slide.clientHeight];
    });
    const [id, step, text, dx, dy] = actual;
    assert.deepEqual([id, step], [item.id, item.step]);
    assert.ok(text, 'Tomt slide ' + id);
    assert.ok(dx <= 2 && dy <= 2, 'Indhold uden for tavlen på ' + id + ' trin ' + step);
    return text;
}

async function reportCode(page, item, seen) {
    const snippets = await page.locator('#stage > [data-slide]:not([hidden])').evaluate(slide => {
        const selector = 'pre,code,[data-syntax]';
        return [...slide.querySelectorAll(selector)]
            .filter(el => !el.parentElement.closest(selector) && el.getClientRects().length)
            .map(el => (el.matches('textarea,input') ? el.value : el.innerText).trim())
            .filter(Boolean);
    });
    for (const snippet of snippets) {
        const key = item.id + '\0' + snippet;
        if (seen.has(key)) continue;
        seen.add(key);
        console.log(`[${item.id} · step ${item.step + 1}] ${snippet}`);
    }
}

async function savePreview(page, path) {
    const png = await page.screenshot({ animations: 'disabled' });
    const image = await page.evaluate(async data => {
        const input = new Image();
        input.src = 'data:image/png;base64,' + data;
        await input.decode();
        const canvas = document.createElement('canvas');
        canvas.width = 800;
        canvas.height = 450;
        const ctx = canvas.getContext('2d');
        ctx.imageSmoothingQuality = 'high';
        ctx.drawImage(input, 0, 0, 800, 450);
        return canvas.toDataURL('image/webp', .88).split(',')[1];
    }, png.toString('base64'));
    await writeFile(path, Buffer.from(image, 'base64'));
}

try {
    for (const deck of catalog.filter(d => command === 'check' || d.slug === selected)) {
        const { slug } = deck;
        assert.ok(valid.test(slug) && slug !== 'shared');
        for (const key of ['title','subject','level','description']) assert.ok(deck[key]?.trim(), slug + ' mangler ' + key);
        assert.ok(Array.isArray(deck.keywords) && deck.keywords.every(k => typeof k === 'string'));
        if ('characterSlugs' in deck) {
            assert.ok(Array.isArray(deck.characterSlugs) && deck.characterSlugs.every(id => typeof id === 'string' && valid.test(id))
                && new Set(deck.characterSlugs).size === deck.characterSlugs.length, slug + ' har ugyldige eller gentagne karakter-id’er');
        }
        const folder = join(root, slug);
        const page = await browser.newPage({ viewport: { width:1600, height:900 }, reducedMotion:'reduce' });
        const errors = [];
        page.on('pageerror', e => errors.push(e.message));
        page.on('requestfailed', r => errors.push(r.url()));
        await page.route(/^https?:/, route => route.abort());
        await page.goto(pathToFileURL(join(folder, 'index.html')).href);
        const sections = await page.locator('#stage > [data-slide]').evaluateAll(nodes => nodes.map(n => ({
            id:n.id, title:n.dataset.title, steps:Number(n.dataset.steps || 0),
            preview:Number(n.dataset.preview || 0)
        })));
        assert.ok(sections.length && new Set(sections.map(s => s.id)).size === sections.length);
        const entries = [];
        for (const s of sections) {
            assert.ok(valid.test(s.id) && s.title?.trim(), 'Ugyldigt slide-id eller titel');
            assert.ok(Number.isInteger(s.steps) && s.steps >= 0 && Number.isInteger(s.preview) && s.preview >= 0 && s.preview <= s.steps);
            entries.push({ id:s.id, title:s.title, thumbnail:'previews/' + s.id + '.webp' });
        }
        const invalid = await page.evaluate(() => {
            const deps = [...document.querySelectorAll('script,link,img,video,source,audio')];
            return deps.filter(el => {
                const ref = el.getAttribute('src') || el.getAttribute('href') || '';
                return !/^(?:\.\.\/shared\/|\.\/)?(?:[\w-][\w.-]*\/)*[\w-][\w.-]*\.(?:css|js|webp|png|jpg|jpeg|gif|avif|svg|mp3|webm|mp4)$/i.test(ref)
                    || (el.tagName === 'IMG' && !el.naturalWidth);
            }).map(el => el.outerHTML.slice(0,120));
        });
        assert.deepEqual(invalid, [], 'Kontrollér lokale filer og brug eksterne scriptfiler i mappen');
        if (generate) {
            await mkdir(join(folder, 'previews'), {recursive:true});
            deck.slides = entries;
            deck.cover = entries[0].thumbnail;
        } else {
            assert.deepEqual(deck.slides,entries,'Opdatér miniaturebilleder for ' + slug);
            assert.equal(deck.cover,entries[0].thumbnail);
            for (const {thumbnail} of entries)
                assert.equal((await readFile(join(folder, thumbnail))).toString('ascii',8,12),'WEBP');
        }
        const stops = sections.flatMap(s => Array.from({length:s.steps+1},(_,step)=>({...s,step})));
        const seenCode = new Set();
        for (let i=0;i<stops.length;i++) {
            if (i) await page.keyboard.press('PageDown');
            const item = stops[i];
            item.text = await visit(page,item);
            if (review) await reportCode(page, item, seenCode);
            if (generate && item.step === item.preview)
                await savePreview(page,join(folder,'previews',item.id+'.webp'));
        }
        await page.keyboard.press('ArrowRight');
        await visit(page, stops.at(-1));
        for (const item of stops.slice(0,-1).reverse()) {
            await page.keyboard.press('ArrowLeft');
            assert.equal(await visit(page,item),item.text,'Tilbage ændrer indholdet på ' + item.id);
        }
        assert.deepEqual(errors,[]);
        console.log(slug + ': ' + entries.length + ' slides, ' + stops.length + ' trin frem og tilbage');
        await page.close();
    }
    if (generate) await writeFile(catalogPath,JSON.stringify(catalog,null,2)+'\n');
} finally { await browser.close(); }
