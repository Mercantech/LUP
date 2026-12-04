const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/pixel-breaker-engine.js'), 'utf8');
const engine = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
const close = (actual, expected, tolerance = 0.00001) => assert.ok(Math.abs(actual - expected) < tolerance, actual + ' != ' + expected);

function putBall(game, x, y, vx, vy) {
    game.balls = [{ id: 1, x, y, vx, vy, radius: 7 }];
}
function oneRemaining(game) {
    const brick = game.bricks[0];
    for (const cell of game.bricks) cell.alive = cell === brick;
    game.remaining = 1;
    putBall(game, brick.x + 16, brick.y + brick.height + 9, 0, -game.ballSpeed);
    return brick;
}

test('the first frozen view contains the canonical 72-pixel LUP logo in the correct colors', async () => {
    const { createPixelBreaker, BREAKER_LOGO, BREAKER_COLORS, stepPixelBreaker } = await engine;
    const game = createPixelBreaker();
    assert.equal(game.status, 'ready');
    assert.equal(game.width, 600); assert.equal(game.height, 600);
    assert.equal(game.lives, 3); assert.equal(game.score, 0); assert.equal(game.level, 1);
    assert.equal(game.bricks.length, 72); assert.equal(game.remaining, 72);
    assert.deepEqual(['l', 'p', 'u'].map(ink => game.bricks.filter(brick => brick.ink === ink).length), [32, 20, 20]);
    assert.deepEqual(BREAKER_COLORS, { l: '#c39bff', u: '#63e3db', p: '#ffce75' });
    const rows = Array.from({ length: 10 }, () => Array(10).fill('.'));
    for (const brick of game.bricks) {
        rows[brick.row][brick.column] = brick.ink;
        assert.ok(brick.x >= 0 && brick.x + brick.width <= 600);
        assert.ok(brick.y >= 0 && brick.y + brick.height < game.paddle.y);
    }
    assert.deepEqual(rows.map(row => row.join('')), [...BREAKER_LOGO]);
    const ball = { ...game.balls[0] };
    stepPixelBreaker(game, 250, 1);
    assert.deepEqual(game.balls[0], ball); assert.equal(game.elapsedMs, 0);
});

test('actual delta time is frame-rate independent in free flight and delayed frames are bounded', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    const first = launchPixelBreaker(createPixelBreaker());
    const second = launchPixelBreaker(createPixelBreaker());
    stepPixelBreaker(first, 100);
    stepPixelBreaker(second, 40); stepPixelBreaker(second, 60);
    close(first.balls[0].x, second.balls[0].x); close(first.balls[0].y, second.balls[0].y);
    close(first.elapsedMs, 100);
    const delayed = launchPixelBreaker(createPixelBreaker());
    const bounded = launchPixelBreaker(createPixelBreaker());
    stepPixelBreaker(delayed, 50000); stepPixelBreaker(bounded, 250);
    close(delayed.balls[0].x, bounded.balls[0].x); close(delayed.balls[0].y, bounded.balls[0].y);
    close(delayed.elapsedMs, 250);
    const before = { ...delayed.balls[0] };
    for (const invalid of [NaN, Infinity, -1, 0]) stepPixelBreaker(delayed, invalid);
    assert.deepEqual(delayed.balls[0], before);
});

test('left, right and ceiling walls reflect balls back into the board at the same speed', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    for (const [x, y, vx, vy, positiveX, positiveY] of [
        [8, 460, -310, -50, true, false], [592, 460, 310, -50, false, false], [40, 8, 30, -310, true, true]
    ]) {
        const game = launchPixelBreaker(createPixelBreaker());
        putBall(game, x, y, vx, vy); stepPixelBreaker(game, 20);
        const ball = game.balls[0];
        assert.equal(ball.vx > 0, positiveX); assert.equal(ball.vy > 0, positiveY);
        assert.ok(ball.x >= 7 && ball.x <= 593 && ball.y >= 7);
        close(Math.hypot(ball.vx, ball.vy), game.ballSpeed);
    }
});

test('paddle hit position controls direction while center hits keep both velocity components nonzero', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    for (const offset of [-0.8, 0, 0.8]) {
        const game = launchPixelBreaker(createPixelBreaker());
        const center = game.paddle.x + game.paddle.width / 2;
        putBall(game, center + offset * game.paddle.width / 2, 530, 0, 310);
        stepPixelBreaker(game, 100);
        const ball = game.balls[0];
        assert.ok(ball.vy < 0 && ball.y < game.paddle.y - ball.radius);
        if (offset) assert.equal(Math.sign(ball.vx), Math.sign(offset));
        assert.ok(Math.abs(ball.vx) >= game.ballSpeed * 0.079);
        assert.ok(Math.abs(ball.vy) >= game.ballSpeed * 0.219);
        close(Math.hypot(ball.vx, ball.vy), game.ballSpeed);
    }
});

test('bounded substeps hit a 32-pixel brick at maximum speed without tunneling on a 250ms frame', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker, BREAKER_LIMITS } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    game.ballSpeed = BREAKER_LIMITS.maxSpeed;
    const brick = game.bricks.find(brick => brick.row === 9 && brick.column === 0);
    putBall(game, brick.x + 16, brick.y + brick.height + 15, 0, -10000);
    stepPixelBreaker(game, 250);
    assert.equal(brick.alive, false);
    assert.equal(game.score, 10); assert.equal(game.remaining, 71);
    assert.ok(game.balls[0].vy > 0);
    close(Math.hypot(game.balls[0].vx, game.balls[0].vy), BREAKER_LIMITS.maxSpeed);
});

test('a side impact reflects sideways and scores a brick exactly once', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    const brick = game.bricks.find(brick => brick.row === 9 && brick.column === 0);
    putBall(game, brick.x - 15, brick.y + 16, 310, 0);
    stepPixelBreaker(game, 60);
    assert.equal(brick.alive, false); assert.ok(game.balls[0].vx < 0);
    assert.equal(game.score, 10);
    stepPixelBreaker(game, 30);
    assert.equal(game.score, 10);
});

test('a life is lost only when every ball is gone, serves are frozen, and the third miss ends play', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    for (let remaining = 2; remaining >= 0; remaining--) {
        putBall(game, 40, 610, 30, 310); stepPixelBreaker(game, 16);
        assert.equal(game.lives, remaining);
        assert.equal(game.status, remaining ? 'serving' : 'gameover');
        const elapsed = game.elapsedMs;
        stepPixelBreaker(game, 250); assert.equal(game.elapsedMs, elapsed);
        if (remaining) {
            assert.equal(game.balls.length, 1); assert.equal(game.balls[0].vx, 0);
            launchPixelBreaker(game);
        } else assert.equal(game.balls.length, 0);
    }
    stepPixelBreaker(game, 250); assert.equal(game.lives, 0);
});

test('losing one multiball does not cost a life while another ball remains', async () => {
    const { createPixelBreaker, launchPixelBreaker, applyBreakerPowerUp, stepPixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    applyBreakerPowerUp(game, 'multi');
    assert.equal(game.balls.length, 3);
    game.balls[0].y = 610; game.balls[0].vy = 310;
    stepPixelBreaker(game, 10);
    assert.equal(game.balls.length, 2); assert.equal(game.lives, 3); assert.equal(game.status, 'running');
});

test('clearing a wave rebuilds the complete logo, awards a bonus and increases bounded speed without losing a life', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker, BREAKER_LIMITS } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    let lastSpeed = game.ballSpeed;
    for (let wave = 1; wave <= 20; wave++) {
        oneRemaining(game);
        const scoreBefore = game.score;
        stepPixelBreaker(game, 40);
        assert.equal(game.level, wave + 1); assert.equal(game.status, 'serving');
        assert.equal(game.score, scoreBefore + 10 + 250 * wave);
        assert.equal(game.remaining, 72); assert.equal(game.bricks.filter(brick => brick.alive).length, 72);
        assert.equal(game.lives, 3); assert.equal(game.balls.length, 1);
        assert.ok(game.ballSpeed >= lastSpeed && game.ballSpeed <= BREAKER_LIMITS.maxSpeed);
        lastSpeed = game.ballSpeed;
        launchPixelBreaker(game);
    }
    assert.equal(game.ballSpeed, BREAKER_LIMITS.maxSpeed);
});

test('wide and explosive boosts expire in active time and pause does not consume their duration', async () => {
    const { createPixelBreaker, launchPixelBreaker, applyBreakerPowerUp, stepPixelBreaker, pausePixelBreaker, resumePixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    applyBreakerPowerUp(game, 'wide'); applyBreakerPowerUp(game, 'blast');
    assert.equal(game.paddle.width, 170);
    assert.equal(game.boosts.wideUntil, 12000); assert.equal(game.boosts.blastUntil, 8000);
    game.elapsedMs = 11990;
    const center = game.paddle.x + game.paddle.width / 2;
    pausePixelBreaker(game); stepPixelBreaker(game, 50000, 1);
    assert.equal(game.elapsedMs, 11990); assert.equal(game.paddle.width, 170);
    resumePixelBreaker(game); stepPixelBreaker(game, 20);
    assert.equal(game.paddle.width, 108); close(game.paddle.x + game.paddle.width / 2, center);
    assert.ok(game.boosts.blastUntil < game.elapsedMs);
});

test('catching a falling bonus applies its effect and removes the drop', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    game.drops.push({ id: 1, kind: 'wide', x: 300, y: 536, size: 20, speed: 120 });
    stepPixelBreaker(game, 40);
    assert.equal(game.paddle.width, 170); assert.equal(game.drops.length, 0);
    assert.ok(game.events.some(event => event.type === 'boost' && event.kind === 'wide'));
});

test('explosive balls remove only neighboring logo pixels and award points without recursive chains', async () => {
    const { createPixelBreaker, launchPixelBreaker, applyBreakerPowerUp, stepPixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    const target = game.bricks.find(brick => brick.row === 1 && brick.column === 4);
    const neighbors = game.bricks.filter(brick => Math.abs(brick.row - target.row) <= 1 && Math.abs(brick.column - target.column) <= 1);
    applyBreakerPowerUp(game, 'blast');
    putBall(game, target.x + 16, target.y + 16, 100, -310);
    stepPixelBreaker(game, 1);
    assert.ok(neighbors.length > 1);
    assert.equal(game.bricks.filter(brick => !brick.alive).length, neighbors.length);
    assert.equal(game.score, neighbors.length * 10);
    assert.equal(game.events.filter(event => event.type === 'explosion').length, 1);
});

test('powerup, drop and ball resources stay bounded and a missed life clears temporary effects', async () => {
    const { createPixelBreaker, launchPixelBreaker, applyBreakerPowerUp, stepPixelBreaker, BREAKER_LIMITS } = await engine;
    const game = launchPixelBreaker(createPixelBreaker());
    for (let index = 0; index < 100; index++) applyBreakerPowerUp(game, 'multi');
    assert.equal(game.balls.length, BREAKER_LIMITS.balls);
    game.drops = Array.from({ length: 50 }, (_, index) => ({ id: index, kind: 'wide', x: 0, y: 0, size: 20, speed: 120 }));
    stepPixelBreaker(game, 16);
    assert.ok(game.drops.length <= BREAKER_LIMITS.drops);
    assert.ok(game.events.length <= BREAKER_LIMITS.events);
    applyBreakerPowerUp(game, 'wide'); applyBreakerPowerUp(game, 'blast');
    for (const ball of game.balls) { ball.y = 610; ball.vy = 310; }
    stepPixelBreaker(game, 16);
    assert.equal(game.lives, 2); assert.equal(game.paddle.width, 108);
    assert.deepEqual(game.boosts, { wideUntil: 0, multiUntil: 0, blastUntil: 0 }); assert.equal(game.drops.length, 0);
});

test('paddle bounds, pause and restart preserve a predictable frozen state', async () => {
    const { createPixelBreaker, moveBreakerPaddle, launchPixelBreaker, pausePixelBreaker, resumePixelBreaker, restartPixelBreaker, stepPixelBreaker } = await engine;
    const game = createPixelBreaker();
    moveBreakerPaddle(game, -999); assert.equal(game.paddle.x, 0); assert.equal(game.balls[0].x, 54);
    moveBreakerPaddle(game, 999); assert.equal(game.paddle.x, 492); assert.equal(game.balls[0].x, 546);
    launchPixelBreaker(game); stepPixelBreaker(game, 10);
    pausePixelBreaker(game);
    const frozen = structuredClone(game.balls); const x = game.paddle.x;
    moveBreakerPaddle(game, 50); stepPixelBreaker(game, 250, -1);
    assert.deepEqual(game.balls, frozen); assert.equal(game.paddle.x, x);
    resumePixelBreaker(game); assert.equal(game.status, 'running');
    game.score = 1234; game.level = 8; game.lives = 1;
    restartPixelBreaker(game);
    assert.equal(game.status, 'ready'); assert.equal(game.score, 0); assert.equal(game.level, 1); assert.equal(game.lives, 3);
    assert.equal(game.remaining, 72); assert.equal(game.balls.length, 1); assert.equal(game.elapsedMs, 0);
});


test('multiball lasts ten seconds of active time and expires to one ball without taking a life', async () => {
    const { createPixelBreaker, launchPixelBreaker, applyBreakerPowerUp, stepPixelBreaker, pausePixelBreaker, resumePixelBreaker } = await engine;
    const game = launchPixelBreaker(createPixelBreaker()); applyBreakerPowerUp(game, 'multi');
    assert.equal(game.boosts.multiUntil, 10000); assert.equal(game.balls.length, 3);
    game.elapsedMs = 9990; pausePixelBreaker(game); stepPixelBreaker(game, 250);
    assert.equal(game.balls.length, 3); assert.equal(game.elapsedMs, 9990);
    resumePixelBreaker(game); stepPixelBreaker(game, 20);
    assert.equal(game.balls.length, 1); assert.equal(game.boosts.multiUntil, 0); assert.equal(game.lives, 3);
});


test('seeded fixed-step replays reproduce the authoritative golden results over thirty waves and all boosts', async () => {
    const api = await engine;
    const fixtures = JSON.parse(fs.readFileSync(path.join(__dirname, 'Mercantec.Tech.Api.Tests/Fixtures/arcade-breaker-replays.json'), 'utf8'));
    assert.equal(fixtures.rulesVersion, api.PIXEL_BREAKER_RULES_VERSION);
    for (const fixture of fixtures.cases) {
        const game = api.createPixelBreaker({ seed: fixture.seed }); let axis = 0, index = 0;
        for (let step = 0; step <= fixture.replay.steps; step++) {
            while (index < fixture.replay.inputs.length && fixture.replay.inputs[index].step === step) {
                const input = fixture.replay.inputs[index++];
                if (input.action === 'launch') api.launchPixelBreaker(game);
                else if (input.action === 'paddle') api.moveBreakerPaddle(game, input.value / 10);
                else axis = input.value;
            }
            if (step < fixture.replay.steps) { assert.equal(game.status, 'running'); api.stepPixelBreaker(game, 20, axis); }
        }
        assert.equal(game.status, 'gameover'); assert.equal(game.score, fixture.expected.score); assert.equal(game.level, fixture.expected.level);
        assert.equal(fixture.replay.steps * 20, fixture.expected.durationMs);
    }
});

test('uint seeds produce deterministic launch variations and invalid seeds fail explicitly', async () => {
    const { createPixelBreaker, launchPixelBreaker, stepPixelBreaker } = await engine;
    const a = launchPixelBreaker(createPixelBreaker({ seed: 42 })); const b = launchPixelBreaker(createPixelBreaker({ seed: 42 }));
    const c = launchPixelBreaker(createPixelBreaker({ seed: 43 }));
    for (let step = 0; step < 10; step++) { stepPixelBreaker(a, 20); stepPixelBreaker(b, 20); stepPixelBreaker(c, 20); }
    assert.deepEqual(a.balls, b.balls); assert.notDeepEqual(a.balls, c.balls);
    assert.doesNotThrow(() => createPixelBreaker({ seed: 0xffffffff }));
    for (const seed of [-1, 0x100000000, 1.5, NaN, Infinity]) assert.throws(() => createPixelBreaker({ seed }), RangeError);
});
