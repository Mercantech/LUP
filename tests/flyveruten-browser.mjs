// Start the web project, then run node tests/flyveruten-browser.mjs [local origin].
import assert from "node:assert/strict";
import {createRequire} from "node:module";

const {chromium} = createRequire(new URL("../release-news/package.json",import.meta.url))("playwright");
const url = new URL("/flyveruten",process.argv[2] ?? "http://127.0.0.1:5387");
const browser = await chromium.launch();

async function check(width,height) {
    const mobile = width === 390;
    const page = await browser.newPage({
        viewport:{width,height}, isMobile:mobile, hasTouch:mobile, serviceWorkers:"block",
        reducedMotion:"no-preference"
    });
    try {
        const errors = [];
        page.on("pageerror",error => errors.push(error.message));
        await page.goto(url.href);
        await page.locator(".atlas.flying .controls").waitFor();
        await page.evaluate(async () => {
            await document.fonts.ready;
            const runway = document.querySelector(".runway");
            const stage = runway.querySelector(".stage");
            const stops = [...stage.querySelectorAll(".scene")];
            const unit = () => (runway.offsetHeight-stage.clientHeight)/(stops.length-1);
            const current = () => -runway.getBoundingClientRect().top/unit();
            const visits = new Set();
            function record() {
                const stop = stops[Math.round(current())];
                const copy = stop.querySelector(".copy");
                if (!copy.inert && Number(copy.style.opacity) > .95) visits.add(stop.id);
            }
            window.addEventListener("scroll",record);
            window.routeTest = {current,visits,unit,record};
        });
        const land = index => page.waitForFunction(i => Math.abs(window.routeTest.current()-i) < .002,
            index,{timeout:15000});
        const choose = async id => {
            const link = page.locator(`.waypoints [data-go="${id}"]`);
            if (mobile) await link.tap();
            else await link.click();
        };
        // A far destination must still show every intermediate lesson.
        const start = Date.now();
        await choose("h4");
        await land(4);
        assert.ok(Date.now()-start > 3400);
        const visits = await page.evaluate(() => {
            window.removeEventListener("scroll",window.routeTest.record);
            return [...window.routeTest.visits];
        });
        assert.deepEqual(visits.filter(id => id !== "start"),["h1","h2","h3","h4"]);

        // Stop on either side of the midpoint, then check for a delayed second snap.
        for (const [offset,target] of [[3.46,3],[3.62,4]]) {
            await page.evaluate(u => window.scrollTo({top:u*window.routeTest.unit(),behavior:"instant"}),offset);
            await land(target);
            await page.waitForTimeout(360);
            assert.ok(Math.abs(await page.evaluate(() => window.routeTest.current())-target)<.002);
        }
        if (!mobile) {
            await page.mouse.wheel(0,100);
            await land(5);
            await page.mouse.wheel(0,-100);
            await land(4);
        }
        await choose("h6");
        await page.waitForFunction(() => window.routeTest.current()>5.35);
        await page.keyboard.press("Escape");
        await page.waitForTimeout(1400);
        const rest = await page.evaluate(() => window.routeTest.current());
        assert.ok([5,6].some(i => Math.abs(rest-i)<.002),`Interrupted at ${rest}`);
        await page.emulateMedia({reducedMotion:"reduce"});
        await page.locator(".atlas:not(.flying)").waitFor();
        const top = await page.evaluate(() => {
            window.scrollTo({top:innerHeight*1.35,behavior:"instant"});
            return scrollY;
        });
        await page.waitForTimeout(850);
        assert.equal(await page.evaluate(() => scrollY),top);
        assert.deepEqual(errors,[]);
        console.log(`OK Flyveruten ${width} × ${height}`);
    } finally { await page.close(); }
}

try {
    await Promise.all([check(1440,900),check(390,844)]);
} finally { await browser.close(); }
