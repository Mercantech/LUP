const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/birthday-cake-engine.js'), 'utf8');
const engine = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

test('a new cake is stationary and only Start begins movement', async () => {
    const e = await engine, game = e.createCakeGame(), x = game.active.x;
    e.stepCakeGame(game, 100); e.dropCakeLayer(game);
    assert.equal(game.status, 'ready'); assert.equal(game.active.x, x); assert.equal(game.score, 0);
    e.startCakeGame(game); e.stepCakeGame(game, 100);
    assert.ok(game.active.x > x); assert.equal(game.elapsedMs, 100);
});
test('moving layers bounce at the edges without leaving the bounded travel range', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 194; game.active.direction = 1; game.active.speed = 325;
    e.stepCakeGame(game, 250);
    assert.equal(game.active.direction, -1); assert.ok(game.active.x <= 195); assert.ok(game.active.x >= -55);
    game.active.x = -54; game.active.direction = -1; e.stepCakeGame(game, 250);
    assert.equal(game.active.direction, 1); assert.ok(game.active.x >= -55);
});
test('perfect alignment preserves the entire cake width and awards a bounded combo bonus', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    for (let i = 0; i < 12; i++) { game.active.x = game.layers.at(-1).x; e.dropCakeLayer(game); }
    assert.equal(game.stacked, 12); assert.equal(game.perfect, 12); assert.equal(game.layers.at(-1).width, 220);
    assert.equal(game.lastDrop.kind, 'perfect'); assert.equal(game.lastDrop.points, 70);
    assert.ok(game.score > 12 * 10);
});
test('overhanging cake is cut from either side and the next layer uses the remaining overlap', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 100; e.dropCakeLayer(game);
    assert.equal(game.layers.at(-1).x, 100); assert.equal(game.layers.at(-1).width, 190);
    assert.equal(game.active.width, 190); assert.equal(game.score, 10); assert.equal(game.slices[0].width, 30);
    game.active.x = 80; e.dropCakeLayer(game);
    assert.equal(game.layers.at(-1).x, 100); assert.equal(game.layers.at(-1).width, 170);
    assert.equal(game.combo, 0); assert.equal(game.slices.at(-1).width, 20);
});
test('a complete miss ends the run without adding points or another layer', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 305; e.dropCakeLayer(game);
    assert.equal(game.status, 'gameover'); assert.equal(game.score, 0); assert.equal(game.stacked, 0); assert.equal(game.active, null);
    assert.equal(game.lastDrop.kind, 'miss'); e.dropCakeLayer(game); assert.equal(game.layers.length, 1);
});
test('a sliver smaller than the minimum overlap cannot keep a run alive', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 280; e.dropCakeLayer(game);
    assert.equal(game.status, 'gameover');
});
test('pause freezes movement, elapsed time and falling slices and resume continues', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 100; e.dropCakeLayer(game); e.stepCakeGame(game, 100); e.pauseCakeGame(game);
    const before = JSON.stringify(game); e.stepCakeGame(game, 250); e.dropCakeLayer(game);
    assert.equal(JSON.stringify(game), before);
    e.resumeCakeGame(game); e.stepCakeGame(game, 100); assert.equal(game.elapsedMs, 200);
});
test('difficulty increases while speed, layer history and falling slices stay bounded', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    for (let i = 0; i < 200; i++) { game.active.x = game.layers.at(-1).x; e.dropCakeLayer(game); }
    assert.equal(game.stacked, 200); assert.equal(game.active.speed, e.CAKE_LIMITS.maxSpeed);
    assert.equal(game.layers.length, e.CAKE_LIMITS.layers); assert.equal(game.layers.at(-1).index, 200);
    assert.equal(game.layers[0].index, 137);
    assert.ok(e.cakeSpeed(1) > e.cakeSpeed(0));
    for (let i = 0; i < 30; i++) { game.active.x = game.layers.at(-1).x + 6; e.dropCakeLayer(game); }
    assert.equal(game.slices.length, e.CAKE_LIMITS.slices);
});
test('falling pieces settle after a miss without advancing active game time', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 305; e.dropCakeLayer(game);
    for (let i = 0; i < 5; i++) e.stepCakeGame(game, 250);
    assert.equal(game.slices.length, 0); assert.equal(game.elapsedMs, 0); assert.equal(game.status, 'gameover');
});
test('invalid time is ignored and a delayed frame is clamped', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    const before = JSON.stringify(game);
    for (const delta of [NaN, Infinity, -10, 0]) e.stepCakeGame(game, delta);
    assert.equal(JSON.stringify(game), before); e.stepCakeGame(game, 100000);
    assert.equal(game.elapsedMs, e.CAKE_LIMITS.maxDeltaMs);
});
test('restart clears the old tower, score and effects and waits for Start', async () => {
    const e = await engine, game = e.startCakeGame(e.createCakeGame());
    game.active.x = 100; e.dropCakeLayer(game); e.stepCakeGame(game, 100); e.restartCakeGame(game);
    assert.deepEqual(game, e.createCakeGame());
});
