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
    const fixture = createCaptureFixtures('olc-dashboard');
    let deploySettings;
    async function fixtures(url, ...args) {
        const response = await fixture(url, ...args);
        const path = new URL(url).pathname;
        if (!deploySettings || !['/api/olc/dashboard', '/api/olc/dashboard/settings'].includes(path))
            return response;
        const data = JSON.parse(response.body);
        if (path.endsWith('/settings')) {
            Object.assign(data, { extras: null, deploymentCount: 12 }, deploySettings);
        } else {
            const samples = data.deployments.data;
            data.deployments.data = Array.from({ length: 12 }, (_, i) => ({
                ...samples[i % samples.length],
                title: 'Vis de seneste projekter og deres status direkte på forsiden af elevens holdoversigt'
            }));
        }
        return { ...response, body: JSON.stringify(data) };
    }
    await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic: createStaticReader(baseUrl), fixtures }));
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

    // Measure the text itself. A clipped grid row can still have the correct outer height.
    const box = (x, y, w, h) => ({ x, y, w, h });
    const compact = { schedule: box(0,0,7,12), teachers: box(7,0,5,4),
        deployments: box(7,4,5,4), message: box(7,8,5,4) };
    const wide = { schedule: box(0,0,12,8), teachers: box(0,8,4,4),
        deployments: box(4,8,8,4) };
    for (const [settings, count] of [[{},4], [{layout:compact},4],
        [{layout:wide,message:null},6], [{showCommitMessages:false},4]]) {
        deploySettings = settings;
        await page.reload();
        await page.waitForFunction(n => document.querySelectorAll('.olc-change').length === n, count);
        await page.evaluate(() => document.fonts.ready);
        for (const [width, height] of [[1280,620], [1920,1080], [3840,2160]]) {
            await page.setViewportSize({ width, height });
            const checks = await page.evaluate(() => {
                const title = document.querySelector('.olc-deploy h2').getBoundingClientRect();
                return [...document.querySelectorAll('.olc-change')].map(row => {
                    const area = row.getBoundingClientRect();
                    const service = row.querySelector('.olc-commit b').getBoundingClientRect();
                    const message = row.querySelector('.olc-commit span')?.getBoundingClientRect();
                    return {
                        contained: service.top >= Math.max(area.top + 1, title.bottom)
                            && (message ?? service).bottom <= area.bottom - 1,
                        message: !!message && message.height > 0 && message.top >= service.bottom
                    };
                });
            });
            for (const check of checks) {
                assert.ok(check.contained, 'Dokploy text outside its row at ' + width);
                assert.equal(check.message, settings.showCommitMessages !== false);
            }
        }
        console.log('OK Dokploy', browser.version(), count, 'entries, commits', settings.showCommitMessages !== false);
    }
} finally {
    await browser.close();
}
