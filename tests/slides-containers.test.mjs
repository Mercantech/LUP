// Same local Playwright installation as scripts/slides.mjs.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';

const { chromium } = createRequire(new URL('../release-news/package.json', import.meta.url))('playwright');
const shared = file => fileURLToPath(new URL('../api/Slides/shared/components/' + file, import.meta.url));
let browser;
before(async () => { browser = await chromium.launch(); });
after(async () => { await browser?.close(); });

async function example(t, language, source) {
    const page = await browser.newPage({ offline: true });
    t.after(() => page.close());
    await page.setContent('<pre></pre>');
    await page.addStyleTag({ path: shared('syntax.css') });
    await page.addScriptTag({ path: shared('syntax.js') });
    assert.equal(await page.evaluate(lang => SlideSyntax.supports(lang), language), false);
    await page.addScriptTag({ path: shared('containers.js') });
    const report = await page.locator('pre').evaluate((pre, [lang, src]) => {
        pre.dataset.syntax = lang;
        pre.textContent = src;
        SlideSyntax.highlight(pre);
        const first = pre.innerHTML;
        SlideSyntax.highlight(pre);
        return {
            unchanged: pre.innerHTML === first && pre.textContent === src,
            nested: pre.querySelectorAll('lup-token lup-token').length,
            tokens: [...pre.querySelectorAll('lup-token')].map(node => [node.textContent, node.dataset.token])
        };
    }, [language, source]);
    assert.ok(report.unchanged);
    assert.equal(report.nested, 0);
    return { page, roles: Object.fromEntries(report.tokens) };
}

test('Dockerfile instructions, multi-stage builds, exec arrays and flags', async t => {
    const { roles } = await example(t, 'dockerfile', [
        '# syntax=docker/dockerfile:1',
        'FROM mcr.microsoft.com/dotnet/sdk:10.0 AS publish',
        'ARG VERSION=2',
        'RUN dotnet publish \\',
        '    --no-restore -o /out',
        'from mcr.microsoft.com/dotnet/aspnet:10.0',
        'COPY --from=publish /out .',
        'ENV RELEASE="v${VERSION}"',
        'USER $APP_UID',
        'EXPOSE 8080',
        'ENTRYPOINT ["dotnet", "LoanDesk.dll"]'
    ].join('\r\n'));
    const expected = {
        '# syntax=docker/dockerfile:1': 'comment', FROM: 'keyword', AS: 'keyword', from: 'keyword',
        'mcr.microsoft.com/dotnet/sdk:10.0': 'type', '--no-restore': 'flow', '-o': 'flow',
        COPY: 'keyword', '--from': 'flow', VERSION: 'property', RELEASE: 'property',
        '${VERSION}': 'variable', $APP_UID: 'variable', '8080': 'number', '"LoanDesk.dll"': 'string'
    };
    for (const [word, kind] of Object.entries(expected)) assert.equal(roles[word], kind, word);
});

test('Compose YAML distinguishes URLs and port mappings from keys and comments', async t => {
    const { roles } = await example(t, 'yaml', [
        'services:',
        '  web:',
        '    image: loan:${TAG:-v2}',
        '    ports: ["127.0.0.1:5080:8080", 3000:3000]',
        '    environment: { ASPNETCORE_HTTP_PORTS: 8080, ENABLED: true }',
        '    labels:',
        '      - "endpoint=https://${DOMAIN}/v2#details"',
        '    url: https://loan.example:443/a#b # public',
        "    name: 'LoanDesk #2'",
        '    command: >-',
        '      # inside the command',
        '      echo $$HOSTNAME',
        '    restart: unless-stopped'
    ].join('\n'));
    const expected = {
        services: 'property', web: 'property', '${TAG:-v2}': 'variable', '${DOMAIN}': 'variable',
        '3000:3000': 'string', '"127.0.0.1:5080:8080"': 'string', ASPNETCORE_HTTP_PORTS: 'property',
        '8080': 'number', true: 'keyword', 'https://loan.example:443/a#b': 'string', '# public': 'comment',
        "'LoanDesk #2'": 'string', '>-': 'flow', '# inside the command': 'string',
        'echo $$HOSTNAME': 'string', restart: 'property'
    };
    for (const [word, kind] of Object.entries(expected)) assert.equal(roles[word], kind, word);
});

test('partial marks keep their identity, theme, click handler and nested controls', async t => {
    const { page } = await example(t, 'yaml', '');
    const markup = await page.locator('pre').evaluate(pre => {
        pre.dataset.syntaxTheme = 'dark';
        pre.innerHTML = 'image: "loan:<mark data-syntax-theme="light">${TAG}</mark>"\n<button data-syntax="text">Try</button>';
        const mark = pre.querySelector('mark');
        mark.onclick = () => { mark.dataset.clicked = 'yes'; };
        const before = pre.textContent;
        SlideSyntax.highlight(pre);
        SlideSyntax.highlight(pre);
        return [mark === pre.querySelector('mark'), pre.textContent === before,
            getComputedStyle(mark).colorScheme, getComputedStyle(pre).colorScheme];
    });
    assert.deepEqual(markup, [true, true, 'light', 'dark']);
    assert.equal(await page.locator('mark lup-token').getAttribute('data-token'), 'variable');
    assert.equal(await page.locator('button lup-token, lup-token lup-token').count(), 0);
    await page.locator('mark').click();
    assert.equal(await page.locator('mark').getAttribute('data-clicked'), 'yes');
});
