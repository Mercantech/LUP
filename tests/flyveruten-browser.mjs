// Start the web project, then run node tests/flyveruten-browser.mjs [local origin].
import assert from "node:assert/strict";
import {createRequire} from "node:module";

const {chromium} = createRequire(new URL("../release-news/package.json",import.meta.url))("playwright");
const url = new URL("/flyveruten",process.argv[2] ?? "http://127.0.0.1:5387");
const browser = await chromium.launch();

async function checkGaze(page) {
    const pilot = await page.locator(".pilot").boundingBox();
    for (const [dx,dy] of [[1,0],[-1,0],[0,-1],[0,1]]) {
        await page.mouse.move(pilot.x+pilot.width*(.42+.45*dx),pilot.y+pilot.height*(.35+.6*dy));
        // Compare rendered centres so the plane's own drift cannot pass as eye movement.
        await page.waitForFunction(([dx,dy]) => {
            const eyes = [...document.querySelectorAll(".pilot .eye")];
            return eyes.length === 2 && eyes.every(eye => {
                const pupil = eye.querySelector(".pupil");
                if (!pupil?.checkVisibility({opacityProperty:true,visibilityProperty:true})) return false;
                const e = eye.getBoundingClientRect(), p = pupil.getBoundingClientRect();
                const x = (p.x+p.width/2-e.x)/e.width-.5, y = (p.y+p.height/2-e.y)/e.height-.5;
                return x*dx+y*dy > .1 && Math.abs(x)+p.width/(2*e.width) <= .51
                    && Math.abs(y)+p.height/(2*e.height) <= .51;
            });
        },[dx,dy],{timeout:3000});
    }
}

// Measure against the moving island so drift and mobile scaling do not affect the test.
const gameLanded = page => page.waitForFunction(() => {
    const visible = node => node?.checkVisibility({opacityProperty:true,visibilityProperty:true});
    const island = document.querySelector("#game-design .island");
    const plane = document.querySelector(".pilot img");
    if (!visible(plane) || !visible(island) || !island.classList.contains("parked") || visible(island.querySelector(".host"))) return false;
    const p = plane.getBoundingClientRect(), i = island.getBoundingClientRect();
    const x = (p.x+p.width/2-i.x)/i.width, y = (p.y+p.height/2-i.y)/i.height;
    return x > .18 && x < .40 && y > .36 && y < .51 && p.bottom > i.y+i.height*.48;
},null,{timeout:3000});

async function check(width,height) {
    const mobile = width === 390;
    const page = await browser.newPage({
        viewport:{width,height}, isMobile:mobile, hasTouch:mobile, serviceWorkers:"block",
        reducedMotion:"no-preference"
    });
    try {
        const errors = [];
        page.on("pageerror",error => errors.push(error.message));
        // Headless Chromium can have a zero-width gutter even without the route's CSS.
        const scrollbarHidden = () => page.evaluate(() => {
            const root = document.documentElement;
            return getComputedStyle(root).scrollbarWidth === "none"
                || getComputedStyle(root,"::-webkit-scrollbar").display === "none";
        });
        await page.goto(url.href);
        await page.locator(".atlas.flying .controls").waitFor();
        assert.ok(await scrollbarHidden(),"Hide the viewport scrollbar during flight");
        if (!mobile) await checkGaze(page);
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
        // Visit the actual stops, including the compact dioramas on the map.
        const map = page.locator(".atlas dialog");
        const destinations = await map.locator("[data-go]").evaluateAll(links => links.map(a => a.dataset.go));
        assert.equal(destinations.length,9);
        for (const id of destinations) {
            await page.locator(".atlas .map-open").click();
            await map.locator(`[data-go="${id}"]`).click();
            await page.locator(`.waypoints [data-go="${id}"][aria-current]`).waitFor();
            const scene = page.locator(`.atlas #${id}`);
            await scene.locator("img").evaluateAll(images => Promise.all(images.map(img => img.decode())));
            if (id === "game-design") {
                await gameLanded(page);
                // Follow the same plane from the grass to the previous stop and back.
                await page.evaluate(() => {
                    const plane = document.querySelector(".pilot img"), heights = [];
                    let frame;
                    function sample() {
                        const p = plane.getBoundingClientRect();
                        heights.push(plane.checkVisibility({opacityProperty:true,visibilityProperty:true})
                            ? p.y+p.height/2 : null);
                        frame = requestAnimationFrame(sample);
                    }
                    sample();
                    window.routeTest.heights = heights;
                    window.routeTest.finish = () => { cancelAnimationFrame(frame); return heights; };
                });
                await choose("deploy-or-die");
                await land(6);
                const turn = await page.evaluate(() => window.routeTest.heights.length-1);
                await choose("game-design");
                await land(7);
                await gameLanded(page);
                const heights = await page.evaluate(() => window.routeTest.finish());
                assert.ok(!heights.includes(null),"The pilot disappeared during the flight");
                const peak = heights[turn], descent = heights.at(-1)-peak;
                assert.ok(heights[0]-peak > height*.07 && descent > height*.07,"The plane never took off");
                assert.ok(heights.slice(turn).some(y =>
                    y > peak+descent*.3 && y < peak+descent*.7),"Missing approach to the grass");
                continue;
            }
            const host = await scene.locator(".host").boundingBox();
            const pilot = await page.locator(".pilot").boundingBox();
            assert.ok(host.width > 0 && host.y > 0 && host.y + host.height < height,id);
            assert.ok(pilot.y + pilot.height <= host.y,`Plane obscures the host at ${id}`);
        }
        await page.evaluate(() => window.scrollTo({top:7.32*window.routeTest.unit(),behavior:"instant"}));
        await land(7);
        await gameLanded(page);
        await page.goto("about:blank");
        await page.goto(url.href+"#game-design");
        await page.locator(".atlas.flying").waitFor();
        await gameLanded(page);
        await page.emulateMedia({reducedMotion:"reduce"});
        await page.locator(".atlas:not(.flying)").waitFor();
        assert.ok(await page.locator("#game-design .host").evaluate(node =>
            node.checkVisibility({opacityProperty:true,visibilityProperty:true})));
        assert.ok(await page.locator(".pilot img").isVisible());
        assert.ok(await page.locator(".pilot .eye").evaluateAll(eyes =>
            eyes.every(eye => !eye.checkVisibility({opacityProperty:true,visibilityProperty:true}))));
        assert.ok(await scrollbarHidden(),"Hide the viewport scrollbar with reduced motion");
        const top = await page.evaluate(() => {
            window.scrollTo({top:innerHeight*1.35,behavior:"instant"});
            return scrollY;
        });
        assert.ok(top > 0);
        await page.waitForTimeout(850);
        assert.equal(await page.evaluate(() => scrollY),top);
        await page.keyboard.press("PageDown");
        await page.waitForFunction(y => scrollY > y,top);
        await page.locator('.atlas footer a[href="/uden-panik"]').click();
        await page.locator("main.journey").waitFor();
        assert.equal(await scrollbarHidden(),false,"Restore the scrollbar when leaving Flyveruten");
        if (!mobile) {
            await page.emulateMedia({reducedMotion:"no-preference"});
            await page.locator(".journey.flying").waitFor();
            await checkGaze(page);
        }
        assert.deepEqual(errors,[]);
        console.log(`OK Flyveruten ${width} × ${height}`);
    } finally { await page.close(); }
}

try {
    await Promise.all([check(1440,900),check(390,844)]);
} finally { await browser.close(); }
