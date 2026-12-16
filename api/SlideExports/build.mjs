import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { copyFile, mkdir, readFile, readdir, stat, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import JSZip from 'jszip';
import { PDFArray, PDFDict, PDFDocument, PDFRawStream } from 'pdf-lib';
import { chromium } from 'playwright';
import PptxGenJS from 'pptxgenjs';

const [source, target, filter] = process.argv.slice(2);
assert(source && target, 'Brug node build.mjs <api/Slides> <output> [slug]');
const root = resolve(source);
const catalog = JSON.parse(await readFile(join(root, 'catalog.json'), 'utf8'));
const decks = catalog.filter(d => !filter || d.slug === filter);
assert(decks.length, 'Ingen matchende slidesæt');
assert.equal(new Set(decks.map(d => d.slug)).size, decks.length, 'Flere slidesæt har samme slug');
const workers = Number(process.env.SLIDE_EXPORT_WORKERS ?? 1);
assert(workers === 1 || workers === 2, 'SLIDE_EXPORT_WORKERS skal være 1 eller 2');
const cache = process.env.SLIDE_EXPORT_CACHE;
const files = ['final.pdf', 'steps.pdf', 'final.pptx', 'steps.pptx'];
const viewport = { width: 1600, height: 900 };

async function hashTree(hash, dir, prefix) {
    for (const name of (await readdir(dir)).sort()) {
        if (name === 'previews') continue;
        const path = join(dir, name);
        const id = prefix + '/' + name;
        if ((await stat(path)).isDirectory()) await hashTree(hash, path, id);
        else hash.update(id).update('\0').update(await readFile(path)).update('\0');
    }
}

async function cachePath(browser, deck) {
    const hash = createHash('sha256').update(JSON.stringify([
        browser.version(), process.version, process.platform, process.arch, deck.slug, deck.title,
        deck.slides.map(s => s.id)
    ]));
    for (const name of ['build.mjs', 'package.json', 'package-lock.json'])
        hash.update(await readFile(new URL(name, import.meta.url)));
    for (const dir of ['shared', deck.slug]) await hashTree(hash, join(root, dir), dir);
    return join(cache, hash.digest('hex'));
}

async function copyExports(from, to) {
    await mkdir(to, { recursive: true });
    for (const file of files) await copyFile(join(from, file), join(to, file));
}

async function createVariant(deck) {
    const pdf = await PDFDocument.create();
    pdf.setTitle(deck.title);
    pdf.setAuthor('LUP');
    const pptx = new PptxGenJS();
    pptx.layout = 'LAYOUT_WIDE';
    pptx.title = deck.title;
    pptx.author = 'LUP';
    return { pdf, pptx };
}

// Chromium medtager de samme skrifter og billeder i hvert enkelt udtræk.
// Del kun binært identiske ressourcer med ens PDF-ordbøger. Når ens masker
// deles i første runde, kan billeder med samme maske deles i anden runde.
function deduplicateStreams(pdf) {
    for (let pass = 0; pass < 2; pass++) {
        const streams = new Map(), duplicates = new Map();
        const objects = pdf.context.enumerateIndirectObjects();
        for (const [ref, stream] of objects) {
            if (!(stream instanceof PDFRawStream)) continue;
            const key = createHash('sha256').update(stream.dict.toString()).update(stream.getContents()).digest('hex');
            if (streams.has(key)) duplicates.set(ref, streams.get(key));
            else streams.set(key, ref);
        }
        if (!duplicates.size) return;
        function redirect(object) {
            if (object instanceof PDFRawStream) object = object.dict;
            if (!(object instanceof PDFDict || object instanceof PDFArray)) return;
            const entries = object instanceof PDFDict ? object.entries() : object.asArray().entries();
            for (const [key, value] of entries) {
                if (duplicates.has(value)) object.set(key, duplicates.get(value));
                else redirect(value);
            }
        }
        for (const [, object] of objects) redirect(object);
        for (const ref of duplicates.keys()) pdf.context.delete(ref);
    }
}

async function saveVariant({ pdf, pptx }, dir, name, count) {
    deduplicateStreams(pdf);
    const document = await pdf.save();
    assert.equal((await PDFDocument.load(document)).getPageCount(), count);
    await writeFile(join(dir, name + '.pdf'), document);
    const presentation = await pptx.write({ outputType: 'nodebuffer' });
    const archive = await JSZip.loadAsync(presentation);
    assert(archive.file('ppt/presentation.xml'));
    for (const folder of ['slides/slide', 'notesSlides/notesSlide']) {
        for (let i = 1; i <= count; i++) assert(archive.file('ppt/' + folder + i + '.xml'));
    }
    assert.equal(archive.file(/^ppt\/slides\/slide\d+\.xml$/).length, count);
    await writeFile(join(dir, name + '.pptx'), presentation);
}

async function capture(page, section, step, variants) {
    // Lad afspilleren styre synlighed og trin, også i sæt med deres egen renderStep.
    const text = await page.evaluate(async ({ id, step }) => {
        const stage = document.querySelector('#stage');
        const active = stage.querySelectorAll('[data-slide]:not([hidden])');
        if (active.length !== 1 || active[0].id !== id || Number(stage.dataset.step) !== step)
            throw new Error('Afspilleren nåede ikke ' + id + ' trin ' + step);
        await Promise.all([...active[0].querySelectorAll('img')].map(img => img.decode()));
        await document.fonts.ready;
        await new Promise(resolve => requestAnimationFrame(resolve));
        return active[0].innerText.trim();
    }, { id: section.id, step });
    assert(text, 'Tomt slide ' + section.id);
    const png = await page.screenshot({ animations: 'disabled' });
    const original = await PDFDocument.load(await page.pdf({ printBackground: true, preferCSSPageSize: true }));
    assert.equal(original.getPageCount(), 1, 'Uventet sideskift på ' + section.id);
    const { width, height } = original.getPage(0).getSize();
    assert(Math.abs(width - 1200) < 1 && Math.abs(height - 675) < 1, 'Forkert PDF-format');
    const data = 'data:image/png;base64,' + png.toString('base64');
    for (const { pdf, pptx } of variants) {
        const [sheet] = await pdf.copyPages(original, [0]);
        // Chromium afrunder sidestørrelsen til printerens opløsning.
        sheet.setSize(1200, 675);
        pdf.addPage(sheet);
        const slide = pptx.addSlide();
        slide.addImage({ data, x: 0, y: 0, w: '100%', h: '100%', altText: section.title });
        slide.addNotes(text);
    }
}

async function render(page, deck, dir, signal) {
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('requestfailed', request => errors.push(request.url()));
    await page.route(/^https?:/, route => route.abort());
    await page.emulateMedia({ media: 'screen' });
    await page.goto(pathToFileURL(join(root, deck.slug, 'index.html')).href);
    // Fjern afspillerens centrering, som ellers splitter Chromium-udskriften på to sider.
    await page.addStyleTag({ content: `
        @page { size: 1600px 900px; margin: 0; }
        * { print-color-adjust: exact !important; }
        html[data-player] #stage { position: relative; top: 0; left: 0; transform: none; }
    ` });
    await page.evaluate(() => Promise.all(Array.from(document.images, img => img.decode())));
    const sections = await page.locator('#stage > [data-slide]').evaluateAll(nodes =>
        nodes.map(n => ({ id: n.id, title: n.dataset.title, steps: Number(n.dataset.steps || 0) })));
    assert.deepEqual(sections.map(s => s.id), deck.slides.map(s => s.id), deck.slug);
    const final = await createVariant(deck);
    const steps = await createVariant(deck);
    let count = 0;
    for (const section of sections) {
        assert(Number.isInteger(section.steps) && section.steps >= 0);
        for (let step = 0; step <= section.steps; step++) {
            signal.throwIfAborted();
            if (count) await page.keyboard.press('PageDown');
            await capture(page, section, step, step === section.steps ? [steps, final] : [steps]);
            assert.deepEqual(errors, [], deck.slug);
            count++;
        }
    }
    await mkdir(dir, { recursive: true });
    await saveVariant(final, dir, 'final', sections.length);
    await saveVariant(steps, dir, 'steps', count);
    console.log(deck.slug + ': ' + sections.length + ' slides, ' + count + ' trin');
}

async function exportDeck(browser, deck, signal) {
    assert(/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(deck.slug) && deck.slug !== 'shared' && deck.slides.length);
    const dir = join(target, deck.slug);
    const saved = cache && await cachePath(browser, deck);
    if (saved && await stat(join(saved, 'ready')).catch(() => false)) {
        await copyExports(saved, dir);
        console.log(deck.slug + ': cache');
        return true;
    }
    const page = await browser.newPage({ viewport, reducedMotion: 'reduce', offline: true });
    try { await render(page, deck, dir, signal); }
    finally { await page.close(); }
    if (saved) {
        await copyExports(dir, saved);
        await writeFile(join(saved, 'ready'), '');
    }
    return false;
}

const started = performance.now();
const parallel = Math.min(workers, decks.length);
const browser = await chromium.launch();
const controller = new AbortController();
let next = 0, hits = 0;

async function worker() {
    while (!controller.signal.aborted && next < decks.length) {
        const deck = decks[next++];
        try {
            if (await exportDeck(browser, deck, controller.signal)) hits++;
        } catch (error) {
            // Stop ved næste trin, så begge sider kan lukke før den fælles browser.
            controller.abort(error);
        }
    }
}

try {
    await Promise.all(Array.from({ length: parallel }, worker));
    controller.signal.throwIfAborted();
} finally {
    await browser.close();
}
const seconds = ((performance.now() - started) / 1000).toFixed(1);
console.log(`Slideeksport på ${seconds}s (job=${parallel}, cache=${hits}/${decks.length}, genereret=${decks.length - hits})`);
