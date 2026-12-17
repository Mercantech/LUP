// node tests/olc-dashboard-browser.mjs http://127.0.0.1:5396
// Set OLC_CHROMIUM to a display browser executable to exercise its native CSS parser.
import assert from 'node:assert/strict';
import { chromium } from '../release-news/node_modules/playwright/index.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';
import { createCaptureFixtures, FIXED_TIME } from '../release-news/fixtures.mjs';

const baseUrl = process.argv[2] || 'http://127.0.0.1:5396';
const browser = await chromium.launch({ executablePath: process.env.OLC_CHROMIUM });
try {
    const page = await browser.newPage({ serviceWorkers: 'block', reducedMotion: 'reduce',
        locale: 'da-DK', timezoneId: 'Europe/Copenhagen' });
    await page.route('**/*', createCaptureRouteHandler({
        baseUrl, readStatic: createStaticReader(baseUrl), fixtures: createCaptureFixtures('olc-dashboard')
    }));
    await page.routeWebSocket('**/*', socket => socket.close());
    await page.clock.setFixedTime(new Date(FIXED_TIME));
    await page.goto(baseUrl + '/OLC/Dashboard');
    await page.waitForFunction(() => !!document.querySelector('.olc-screen[data-olc-ready]'));
    await page.evaluate(async () => {
        await document.fonts.ready;
        // Even current browsers must place the cards without range media queries.
        const sheet = [...document.styleSheets].find(s => s.href?.includes('/lup-olc.css'));
        for (let i = sheet.cssRules.length - 1; i >= 0; i--) {
            const rule = sheet.cssRules[i];
            if (rule instanceof CSSMediaRule && /aspect-ratio\s*>/.test(rule.conditionText))
                sheet.deleteRule(i);
        }
    });
    for (const [width, height] of [[1280,620], [1920,1080], [3840,2160], [1200,1000], [390,844]]) {
        await page.setViewportSize({ width, height });
        // Let ResizeObserver and its scheduled text fitting run before measuring.
        await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
        await page.waitForFunction(() => {
            const text = document.querySelector('.olc-message .message-text');
            if (!text?.textContent.includes('Byt roller')) return false;
            const space = text.parentElement.getBoundingClientRect();
            return text.clientHeight > 10 && text.clientHeight <= Math.ceil(space.height)
                && text.scrollWidth <= Math.ceil(space.width);
        }, null, { timeout: 5000 });
        const tiles = await page.evaluate(() => {
            const grid = document.querySelector('.olc-panels');
            const { width, height } = grid.getBoundingClientRect();
            const style = getComputedStyle(grid);
            const gap = parseFloat(style.columnGap);
            return [...grid.children].map(card => {
                const box = card.getBoundingClientRect();
                const units = key => Number(card.style.getPropertyValue('--' + key));
                return { name: card.className, width: box.width, height: box.height,
                    expectedWidth: (width + gap) * units('w') / 12 - gap,
                    expectedHeight: (height + gap) * units('h') / 12 - gap,
                    gridWidth: width, top: box.top, bottom: box.bottom };
            });
        });
        assert.equal(tiles.length, 9);
        if (width / height > 1.2) {
            for (const tile of tiles) {
                assert.ok(Math.abs(tile.width - tile.expectedWidth) < 1, tile.name);
                assert.ok(Math.abs(tile.height - tile.expectedHeight) < 1, tile.name);
                assert.ok(tile.top > 0 && tile.bottom < height, tile.name);
            }
        } else {
            tiles.sort((a,b) => a.top - b.top);
            for (const [i,tile] of tiles.entries()) {
                assert.ok(Math.abs(tile.width - tile.gridWidth) < 1, tile.name);
                if (i) assert.ok(tile.top >= tiles[i-1].bottom, tile.name);
            }
        }
        console.log('OK OLC', browser.version(), width, height);
    }
} finally {
    await browser.close();
}
