// Run with node --test tests/slides-syntax.test.mjs after the same setup as scripts/slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const shared = file => fileURLToPath(new URL('../api/Slides/shared/' + file, import.meta.url));
let browser;
before(async () => { browser = await chromium.launch(); });
after(async () => { await browser?.close(); });

async function fixture(t, html) {
    const page = await browser.newPage({ offline: true, reducedMotion: 'reduce' });
    t.after(() => page.close());
    await page.setContent(html);
    await page.addStyleTag({ path: shared('components/syntax.css') });
    for (const file of ['syntax.js', 'razor.js']) await page.addScriptTag({ path: shared('components/' + file) });
    return page;
}

test('data-syntax preserves source text and assigns language-specific roles', async t => {
    const page = await fixture(t, '<pre></pre>');
    const examples = {
        csharp: ['var jam = await db.Jams.FindAsync(1L);\nvoid Vis(scoped ReadOnlySpan<int> tal) { }',
            { var: 'keyword', await: 'flow', Jams: 'property', FindAsync: 'method', '1L': 'number', scoped: 'keyword', ReadOnlySpan: 'type' }],
        sql: ['SELECT COUNT(*) FROM "Jams" WHERE id = @id', { SELECT: 'keyword', COUNT: 'method', '@id': 'variable' }],
        json: ['{"name":"Brombær","ok":true}', { '"name"': 'property', '"Brombær"': 'string', true: 'keyword' }],
        http: ['POST /api/jams HTTP/1.1\n\n{"qty":2}', { POST: 'keyword', '/api/jams': 'string', '"qty"': 'property' }],
        python: ['from sklearn import metrics\nmodel.fit(X, y)', { from: 'keyword', fit: 'method' }],
        shell: ['docker compose up --build', { docker: 'keyword', compose: 'method', '--build': 'flow' }],
        html: ['<input value="Ida">', { input: 'keyword', value: 'property' }],
        razor: ['<InputText @bind-Value="name" />\n@code { string name = "Ida"; }', { InputText: 'type', '@bind-Value': 'flow', string: 'keyword' }]
    };
    for (const [language, [source, expected]] of Object.entries(examples)) {
        const { text, roles } = await page.locator('pre').evaluate((el, [lang, src]) => {
            el.dataset.syntax = lang;
            el.textContent = src;
            SlideSyntax.highlight(el);
            const tokens = [...el.querySelectorAll('lup-token')];
            return { text: el.textContent, roles: Object.fromEntries(tokens.map(x => [x.textContent, x.dataset.token])) };
        }, [language, source]);
        assert.equal(text, source, language);
        for (const [word, role] of Object.entries(expected)) assert.equal(roles[word], role, language + ': ' + word);
    }
});

function luminance(rgb) {
    const [r, g, b] = rgb.match(/[\d.]+/g).map(n => n / 255)
        .map(n => n <= 0.04045 ? n / 12.92 : ((n + 0.055) / 1.055) ** 2.4);
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

test('step navigation keeps marks, controls, listeners and theme contrast intact', async t => {
    const page = await fixture(t, `<main id="stage"><section id="demo" data-slide data-steps="1">
        <pre data-syntax="sql" data-syntax-theme="dark" style="background:#123b34">SELECT <mark data-syntax-theme="light" style="background:#ffd17a">'Brom</mark>bær'
        <span data-from="1">FROM jams</span><button data-syntax="text">SELECT</button></pre>
    </section></main>`);
    await page.evaluate(() => {
        const mark = document.querySelector('mark'), button = document.querySelector('button');
        mark.onclick = () => { mark.dataset.clicked = 'yes'; };
        button.onclick = () => { button.disabled = true; };
        window.renderStep = ({ slide, step }) => { slide.querySelector('[data-from]').hidden = !step; };
    });
    await page.addScriptTag({ path: shared('navigation.js') });
    const pre = page.locator('pre'), next = pre.locator('[data-from]');
    assert.equal(await next.isVisible(), false);
    const first = await pre.innerHTML();
    await page.keyboard.press('PageDown');
    assert.equal(await next.isVisible(), true);
    await page.keyboard.press('PageUp');
    assert.equal(await pre.innerHTML(), first);
    assert.equal(await pre.locator('lup-token lup-token, button lup-token').count(), 0);
    const strings = pre.locator('lup-token[data-token="string"]');
    assert.deepEqual(await strings.allTextContents(), ["'Brom", "bær'"]);
    const colours = await strings.evaluateAll(nodes => nodes.map(n =>
        [getComputedStyle(n).color, getComputedStyle(n.parentElement).backgroundColor]));
    for (const [fg, bg] of colours) {
        const [low, high] = [luminance(fg), luminance(bg)].sort((a, b) => a - b);
        assert.ok((high + 0.05) / (low + 0.05) >= 4.5, 'Low contrast: ' + fg + ' on ' + bg);
    }
    await strings.first().click();
    assert.equal(await pre.locator('mark').getAttribute('data-clicked'), 'yes');
    await pre.locator('button').click();
    assert.equal(await pre.locator('button').isDisabled(), true);
});
