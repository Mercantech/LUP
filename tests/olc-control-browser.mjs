// node tests/olc-control-browser.mjs http://127.0.0.1:5366
// Only static files come from the server. All identities, screens and writes are local fixtures.
import assert from 'node:assert/strict';
import { chromium } from '../release-news/node_modules/playwright/index.mjs';
import { createCaptureRouteHandler, createStaticReader } from '../release-news/capture.mjs';
import { browserSeed, createCaptureFixtures, FIXED_TIME } from '../release-news/fixtures.mjs';

const baseUrl = new URL(process.argv[2] || 'http://127.0.0.1:5366').origin;
const readStatic = createStaticReader(baseUrl);
const browser = await chromium.launch({ executablePath: process.env.OLC_CHROMIUM });
try {
    for (const [width, height] of [[1440, 900], [1366, 768], [1024, 768], [390, 844], [320, 680]]) {
        const mobile = width < 500;
        const page = await browser.newPage({ viewport: { width, height }, hasTouch: mobile,
            locale: 'da-DK', timezoneId: 'Europe/Copenhagen', reducedMotion: 'reduce', serviceWorkers: 'block' });
        const fixture = createCaptureFixtures('olc-musik');
        const initial = JSON.parse((await fixture('/api/olc/control')).body);
        const writes = [], errors = [];
        page.on('pageerror', error => errors.push(error.message));
        await page.routeWebSocket('**/*', socket => socket.close());
        await page.route('**/*', createCaptureRouteHandler({ baseUrl, readStatic, fixtures(url, method, body) {
            if (method !== 'PUT' || new URL(url).pathname !== '/api/olc/control') return fixture(url, method, body);
            const settings = JSON.parse(body);
            writes.push(settings);
            return { status: 200, json: { ...settings, revision: settings.revision + 1 } };
        } }));
        await page.clock.setFixedTime(new Date(FIXED_TIME));
        await page.addInitScript(seed => {
            localStorage.setItem('lup-theme', seed.theme);
            sessionStorage.setItem('mt_access_token', seed.token);
            sessionStorage.setItem('mt_expires_at', seed.expiresAt);
        }, browserSeed());
        await page.goto(baseUrl + '/OLC/Styring');
        const root = page.locator('.olc-control');
        const message = root.locator('#olc-message');
        const preview = root.locator('.olc-preview');
        const publish = root.locator('.control-actions .action');
        const undo = root.getByRole('button', { name: 'Fortryd', exact: true });
        const openSection = async name => {
            const tab = root.locator('#olc-tab-' + name);
            if (mobile) await tab.tap();
            else await tab.press('Enter');
        };
        const checkWidth = async section => {
            const overflow = await root.evaluate(el => Math.max(
                el.scrollWidth - el.clientWidth, document.documentElement.scrollWidth - innerWidth));
            assert.ok(overflow <= 1, `${section} at ${width}px overflows by ${overflow}px`);
        };
        await root.locator('#olc-devices .screen-row').first().waitFor();
        await preview.waitFor();
        await page.evaluate(() => document.fonts.ready);
        await checkWidth('Layout');
        const action = await publish.boundingBox();
        assert.ok(action.y >= 0 && action.y + action.height <= height, `Publish outside viewport at ${width}px`);
        assert.equal(await root.locator('.device-count').textContent(), '1 online');
        assert.equal(await preview.locator('.designer-tile').count(), 9);
        assert.equal(await preview.getAttribute('data-palette'), initial.theme);
        assert.ok(await undo.isDisabled());
        assert.ok(await message.isHidden());

        await root.locator('.placement-toggle').click();
        await root.locator('#olc-active-panel').selectOption('Timer');
        await root.locator('.designer-tile[data-panel="Timer"][data-active]').waitFor();
        await checkWidth('Placering');
        await root.locator('.placement-toggle').click();
        await root.locator('.adjust[aria-controls="olc-show-qr-options"]').click();
        const link = root.locator('#olc-qr-url');
        await link.fill('ugyldigt');
        await root.locator('.extra-options [role=alert]').waitFor();
        assert.ok(await publish.isDisabled());
        await link.fill(initial.extras.qrUrl);
        await root.locator('.adjust[aria-controls="olc-show-timer-options"]').click();
        await root.locator('#olc-timer-title').waitFor();
        assert.ok(await link.isHidden());
        await checkWidth('Fokusur');
        await root.locator('.paging summary').click();
        await root.locator('#olc-seconds').waitFor();
        await checkWidth('Sideskift');

        const draft = 'Fælles opsamling kl. 12.30';
        await root.locator('.message-link').click();
        await page.waitForFunction(() => document.activeElement?.id === 'olc-message');
        await message.fill('Hej alle 👋');
        await message.evaluate(el => el.setSelectionRange(4, 8));
        await root.locator('.emoji-picker-toggle').click();
        const emoji = root.locator('.emoji-picker-option[title=":vatson:"]');
        await emoji.waitFor();
        const picker = await root.locator('.emoji-picker-panel').boundingBox();
        assert.ok(picker.x >= 0 && picker.x + picker.width <= width + 1);
        await emoji.click();
        await page.waitForFunction(() => document.querySelector('#olc-message').value === 'Hej :vatson: 👋');
        await message.press('Control+z');
        assert.equal(await message.inputValue(), 'Hej alle 👋');
        await message.fill('Brug <kode>');
        await root.locator('.message-settings [role=alert]').waitFor();
        assert.ok(await publish.isDisabled());
        await message.fill(draft);
        await root.locator('#olc-duration').selectOption('15');
        await preview.locator('.message-text').filter({ hasText: draft }).waitFor();
        await checkWidth('Fællesbesked');
        await openSection('theme');
        await root.locator('#olc-theme-choices [aria-label="Mørkt"]').click();
        await root.locator('.olc-preview[data-palette=dark]').waitFor();
        assert.equal(await page.evaluate(() => document.documentElement.dataset.theme), 'light');
        await checkWidth('Tema');
        await openSection('content');
        await root.locator('#olc-show-schedule').waitFor();
        assert.ok(await root.locator('#olc-timer-title').isVisible());
        assert.ok(await root.locator('#olc-seconds').isVisible());
        assert.ok(await message.isHidden());
        assert.equal(writes.length, 0);

        // A direct music command must use the published settings and leave the draft editable.
        await root.locator('.device-link').click();
        assert.ok(await root.locator('#olc-devices').evaluate(el => el === document.activeElement));
        await root.locator('.room-audio[data-enabled=true] .power').click();
        await root.locator('.room-audio[data-enabled=false]').waitFor();
        await checkWidth('Musik');
        assert.equal(writes.length, 1);
        assert.equal(writes[0].extras.audio.enabled, false);
        assert.equal(writes[0].theme, initial.theme);
        assert.equal(writes[0].message, initial.message);
        assert.equal(writes[0].messageUntil, null);
        await openSection('message');
        await message.waitFor();
        assert.equal(await message.inputValue(), draft);
        assert.equal(await root.locator('#olc-duration').inputValue(), '15');
        assert.equal(await preview.getAttribute('data-palette'), 'dark');

        await undo.click();
        await root.locator('.olc-preview[data-palette=christmas]').waitFor();
        assert.equal(await message.inputValue(), initial.message);
        assert.ok(await undo.isDisabled());
        assert.equal(writes.length, 1);
        await message.fill(draft);
        await publish.click();
        await root.locator('.control-status').filter({ hasText: /gemt/i }).waitFor();
        assert.equal(writes.length, 2);
        assert.equal(writes[1].revision, initial.revision + 1);
        assert.equal(writes[1].message, draft);
        assert.equal(writes[1].extras.audio.enabled, false);
        assert.deepEqual(errors, []);
        console.log('OK OLC-styring', width, 'px — kladde, tema, musik, fortryd og udgivelse');
        await page.close();
    }
} finally {
    await browser.close();
}
