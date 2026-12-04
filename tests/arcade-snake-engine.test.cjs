const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/arcade-snake-engine.js'), 'utf8');
const engine = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

test('a new game is visible and stationary until started', async () => {
    const { createSnakeGame, stepGame, startGame } = await engine;
    const state = createSnakeGame({ random: () => 0 });
    assert.equal(state.width, 20);
    assert.equal(state.height, 20);
    assert.equal(state.status, 'ready');
    assert.equal(state.direction, 'right');
    assert.equal(state.snake.length, 3);
    assert.equal(state.steps, 0);
    assert.equal(state.elapsedMs, 0);
    assert.deepEqual(state.food, { x: 0, y: 0 });
    const initial = structuredClone(state.snake);
    stepGame(state);
    assert.deepEqual(state.snake, initial);
    startGame(state);
    stepGame(state);
    assert.equal(state.snake[0].x, initial[0].x + 1);
    assert.equal(state.snake.length, 3);
});

test('quick direction sequences execute in order and cannot reverse or overfill the queue', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ random: () => 0 }));
    queueDirection(state, 'left');
    queueDirection(state, 'right');
    queueDirection(state, 'constructor');
    assert.deepEqual(state.queuedDirections, []);
    queueDirection(state, 'up');
    queueDirection(state, 'down');
    queueDirection(state, 'left');
    queueDirection(state, 'down');
    assert.deepEqual(state.queuedDirections, ['up', 'left']);
    stepGame(state);
    assert.deepEqual(state.snake[0], { x: 10, y: 9 });
    stepGame(state);
    assert.deepEqual(state.snake[0], { x: 9, y: 9 });
});

test('eating grows once, awards ten points and places food on a free cell', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 5, height: 4, random: () => 0 }));
    state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
    stepGame(state);
    assert.equal(state.snake.length, 4);
    assert.equal(state.score, 10);
    assert.equal(state.intervalMs, 146);
    assert.ok(!state.snake.some(cell => cell.x === state.food.x && cell.y === state.food.y));
});

test('moving into the departing tail is allowed, but another body cell ends the game', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const tailGame = startGame(createSnakeGame({ width: 5, height: 4, random: () => 0 }));
    tailGame.snake = [{ x: 1, y: 1 }, { x: 1, y: 2 }, { x: 2, y: 2 }, { x: 2, y: 1 }];
    tailGame.direction = 'up';
    tailGame.food = { x: 0, y: 0 };
    queueDirection(tailGame, 'right');
    stepGame(tailGame);
    assert.equal(tailGame.status, 'running');
    assert.deepEqual(tailGame.snake[0], { x: 2, y: 1 });

    const bodyGame = startGame(createSnakeGame({ width: 5, height: 4, random: () => 0 }));
    bodyGame.snake = [
        { x: 2, y: 2 }, { x: 2, y: 3 }, { x: 1, y: 3 }, { x: 1, y: 2 },
        { x: 1, y: 1 }, { x: 2, y: 1 }, { x: 3, y: 1 }, { x: 3, y: 2 }
    ];
    bodyGame.direction = 'right';
    bodyGame.food = { x: 0, y: 0 };
    queueDirection(bodyGame, 'up');
    const before = structuredClone(bodyGame.snake);
    stepGame(bodyGame);
    assert.equal(bodyGame.status, 'gameover');
    assert.equal(bodyGame.collision, 'self');
    assert.deepEqual(bodyGame.snake, before);
});

test('hitting a wall ends play and further ticks cannot move the snake', async () => {
    const { createSnakeGame, startGame, stepGame, resumeGame } = await engine;
    const state = startGame(createSnakeGame({ width: 3, height: 2, random: () => 0 }));
    const before = structuredClone(state.snake);
    stepGame(state);
    assert.equal(state.status, 'gameover');
    assert.equal(state.collision, 'wall');
    assert.equal(state.steps, 1);
    assert.equal(state.elapsedMs, 150);
    resumeGame(state);
    stepGame(state);
    assert.deepEqual(state.snake, before);
    assert.equal(state.steps, 1);
    assert.equal(state.elapsedMs, 150);
});

test('the last free cell is a win and never requires a random retry', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 3, height: 2, random: () => 0 }));
    state.snake = [{ x: 1, y: 0 }, { x: 0, y: 0 }, { x: 0, y: 1 }, { x: 1, y: 1 }, { x: 2, y: 1 }];
    state.food = { x: 2, y: 0 };
    state.random = () => { throw new Error('A full board must not ask for randomness'); };
    stepGame(state);
    assert.equal(state.status, 'won');
    assert.equal(state.snake.length, 6);
    assert.equal(state.food, null);
    assert.equal(state.score, 10);
});

test('pause is stationary and restart clears progress and buffered turns', async () => {
    const { createSnakeGame, startGame, queueDirection, pauseGame, resumeGame, stepGame, restartGame } = await engine;
    const state = createSnakeGame({ random: () => 0 });
    pauseGame(state);
    assert.equal(state.status, 'ready');
    startGame(state);
    queueDirection(state, 'up');
    pauseGame(state);
    const before = structuredClone(state.snake);
    queueDirection(state, 'left');
    stepGame(state);
    assert.deepEqual(state.snake, before);
    assert.deepEqual(state.queuedDirections, ['up']);
    resumeGame(state);
    stepGame(state);
    assert.equal(state.snake[0].y, before[0].y - 1);
    state.score = 50;
    state.intervalMs = 130;
    queueDirection(state, 'left');
    restartGame(state);
    assert.equal(state.status, 'ready');
    assert.equal(state.score, 0);
    assert.equal(state.intervalMs, 150);
    assert.equal(state.snake.length, 3);
    assert.equal(state.direction, 'right');
    assert.deepEqual(state.queuedDirections, []);
});

test('speed increases with food but remains bounded at 75 milliseconds', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 100, height: 4, random: () => 0 }));
    for (let index = 0; index < 30; index++) {
        state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
        stepGame(state);
        assert.ok(state.intervalMs >= 75 && state.intervalMs <= 150);
    }
    assert.equal(state.status, 'running');
    assert.equal(state.score, 300);
    assert.equal(state.intervalMs, 75);
});

test('seeded games produce repeatable food and invalid configuration fails explicitly', async () => {
    const { createSnakeGame, createSeededRandom } = await engine;
    const first = createSnakeGame({ random: createSeededRandom(42) });
    const second = createSnakeGame({ random: createSeededRandom(42) });
    assert.deepEqual(first.food, second.food);
    for (const options of [{ width: 2 }, { width: 4.5 }, { height: 1 }, { height: NaN }]) {
        assert.throws(() => createSnakeGame(options), RangeError);
    }
    assert.throws(() => createSnakeGame({ random: null }), TypeError);
    for (const sample of [NaN, -1, 1, Infinity]) {
        assert.throws(() => createSnakeGame({ random: () => sample }), RangeError);
    }
});

test('an invalid food RNG leaves a growth step wholly uncommitted', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ random: () => 0 }));
    queueDirection(state, 'up');
    state.food = { x: state.snake[0].x, y: state.snake[0].y - 1 };
    state.random = () => 1;
    const before = { snake: structuredClone(state.snake), food: { ...state.food }, direction: state.direction, queue: [...state.queuedDirections] };
    assert.throws(() => stepGame(state), RangeError);
    assert.deepEqual(state.snake, before.snake);
    assert.deepEqual(state.food, before.food);
    assert.equal(state.direction, before.direction);
    assert.deepEqual(state.queuedDirections, before.queue);
    assert.equal(state.score, 0);
    assert.equal(state.steps, 0);
    assert.equal(state.elapsedMs, 0);
});

test('the logo challenge starts small and exposes a neutral target covering the canonical 72 logo pixels', async () => {
    const { createSnakeGame } = await engine;
    const state = createSnakeGame({ formation: 'logo', random: () => 0 });
    const expectedRows = [
        'llpppp..uu', 'llpppp..uu', 'll..pp..uu', 'll..pp..uu', 'llpppp..uu',
        'llpppp..uu', 'll......uu', 'll......uu', 'lllllllluu', 'lllllllluu'
    ];
    const actual = Array.from({ length: 10 }, () => Array(10).fill('.'));
    assert.equal(state.status, 'ready');
    assert.equal(state.direction, 'right');
    assert.equal(state.phase, 'growing');
    assert.equal(state.intervalMs, 180);
    assert.equal(state.targetLength, 72);
    assert.equal(state.snake.length, 3);
    assert.deepEqual(state.snake.map(cell => cell.ink), ['p', 'p', 'p']);
    assert.equal(state.logoTarget.length, 72);
    assert.equal(new Set(state.logoTarget.map(cell => `${cell.x},${cell.y}`)).size, 72);
    for (const [index, cell] of state.logoTarget.entries()) {
        actual[cell.y - 5][cell.x - 5] = cell.ink;
        if (index > 0) {
            const previous = state.logoTarget[index - 1];
            assert.equal(Math.abs(previous.x - cell.x) + Math.abs(previous.y - cell.y), 1);
        }
    }
    assert.deepEqual(actual.map(row => row.join('')), expectedRows);
    assert.equal(state.matchedCells, 3);
    assert.equal(state.matchedColors, 3);
    assert.deepEqual(state.logoTarget.map(cell => cell.ink), [
        ...Array(20).fill('p'), ...Array(32).fill('l'), ...Array(20).fill('u')
    ]);
    assert.ok(!state.snake.some(cell => cell.x === state.food.x && cell.y === state.food.y));
});

test('food can occupy the logo target and the template never acts as a wall', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ formation: 'logo', random: () => 105.5 / 397 }));
    assert.deepEqual(state.food, { x: 5, y: 5 });
    assert.ok(state.logoTarget.some(cell => cell.x === state.food.x && cell.y === state.food.y));
    // The filled P pixel above the small snake is a normal playable cell.
    queueDirection(state, 'up');
    stepGame(state);
    assert.equal(state.status, 'running');
    assert.deepEqual(state.snake[0], { x: 10, y: 9, ink: 'p' });
    assert.ok(state.logoTarget.some(cell => cell.x === 10 && cell.y === 9));
});

test('the last growth reaches exactly 72 cells without asking for more food', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 100, height: 20, formation: 'logo', random: () => 0 }));
    state.snake = Array.from({ length: 71 }, (_, index) => ({ x: 72 - index, y: 2 }));
    state.food = { x: 73, y: 2 };
    state.score = 680;
    state.random = () => { throw new Error('The last growth must not create more food'); };
    stepGame(state);
    assert.equal(state.status, 'running');
    assert.equal(state.snake.length, 72);
    assert.equal(state.phase, 'forming');
    assert.equal(state.food, null);
    assert.equal(state.intervalMs, 220);
    assert.equal(state.score, 690);
    stepGame(state);
    assert.equal(state.snake.length, 72);
    assert.equal(state.food, null);
    assert.equal(state.phase, 'forming');
    assert.equal(state.score, 690);
});

test('logo growth uses the slower bounded interval before the precision phase', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 100, height: 20, formation: 'logo', random: () => 0 }));
    for (let index = 0; index < 35; index++) {
        state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
        stepGame(state);
        assert.ok(state.intervalMs >= 120 && state.intervalMs <= 180);
    }
    assert.equal(state.status, 'running');
    assert.equal(state.phase, 'growing');
    assert.equal(state.snake.length, 38);
    assert.equal(state.intervalMs, 120);
});

test('new segments change ink exactly at lengths 21 and 53 and keep their color while moving', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ width: 140, height: 20, formation: 'logo', random: () => 0 }));
    function eat() {
        state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
        stepGame(state);
    }
    while (state.snake.length < 20) eat();
    assert.deepEqual(state.snake.map(cell => cell.ink), Array(20).fill('p'));
    eat();
    assert.equal(state.snake.length, 21);
    assert.equal(state.snake.at(-1).ink, 'l');
    while (state.snake.length < 52) eat();
    assert.deepEqual(state.snake.map(cell => cell.ink), [...Array(20).fill('p'), ...Array(32).fill('l')]);
    eat();
    assert.equal(state.snake.length, 53);
    assert.equal(state.snake.at(-1).ink, 'u');
    const inks = state.snake.map(cell => cell.ink);
    queueDirection(state, 'up');
    stepGame(state);
    assert.equal(state.status, 'running');
    assert.deepEqual(state.snake.map(cell => cell.ink), inks);
});

test('a legal 72-step approach fills the target with the correct colors and only complete coverage wins', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ formation: 'logo', random: () => 0 }));
    // Lay a continuous 72-cell body outside the target, with its head directly above the entry.
    const approach = [];
    for (let x = 13; x >= 0; x--) approach.push({ x, y: 4 });
    for (let y = 3; y >= 0; y--) {
        const leftToRight = y % 2 === 1;
        for (let index = 0; index < 20; index++) {
            approach.push({ x: leftToRight ? index : 19 - index, y });
        }
    }
    state.snake = approach.slice(0, 72).map((cell, index) => ({ ...cell, ink: state.logoTarget[index].ink }));
    state.phase = 'forming';
    state.food = null;
    state.intervalMs = 220;
    state.matchedCells = 0;
    state.matchedColors = 0;
    state.random = () => { throw new Error('The forming phase must not create food'); };
    assert.equal(new Set(state.snake.map(cell => `${cell.x},${cell.y}`)).size, 72);
    for (let index = 1; index < state.snake.length; index++) {
        const before = state.snake[index - 1];
        const cell = state.snake[index];
        assert.equal(Math.abs(before.x - cell.x) + Math.abs(before.y - cell.y), 1);
    }

    let matched = 0;
    for (const cell of [...state.logoTarget].reverse()) {
        const head = state.snake[0];
        const direction = cell.x > head.x ? 'right' : cell.x < head.x ? 'left' : cell.y > head.y ? 'down' : 'up';
        queueDirection(state, direction);
        stepGame(state);
        matched++;
        assert.equal(state.matchedCells, matched);
        assert.ok(state.matchedColors <= state.matchedCells);
        assert.equal(state.snake.length, 72);
        assert.equal(state.status, matched === 72 ? 'won' : 'running');
        assert.equal(state.phase, matched === 72 ? 'complete' : 'forming');
    }
    assert.equal(state.food, null);
    assert.equal(state.matchedColors, 72);
    const finished = structuredClone(state.snake);
    stepGame(state);
    assert.deepEqual(state.snake, finished);
});

test('a legal closing step that fills the right shape with reversed color blocks does not win', async () => {
    const { createSnakeGame, startGame, queueDirection, stepGame } = await engine;
    const state = startGame(createSnakeGame({ formation: 'logo', random: () => 0 }));
    const reversedTarget = [...state.logoTarget].reverse();
    const firstTarget = state.logoTarget[0];
    // The reverse traversal is a valid shape, but it places P segments over U pixels and vice versa.
    const approach = [
        ...reversedTarget.slice(1),
        { x: firstTarget.x, y: firstTarget.y + 1 }
    ];
    state.snake = approach.map((cell, index) => ({ x: cell.x, y: cell.y, ink: state.logoTarget[index].ink }));
    state.phase = 'forming';
    state.food = null;
    state.direction = 'up';
    state.intervalMs = 220;
    const originalInks = state.snake.map(cell => cell.ink);
    queueDirection(state, 'left');
    stepGame(state);
    assert.equal(state.matchedCells, 72);
    assert.equal(state.matchedColors, 32);
    assert.equal(state.status, 'running');
    assert.equal(state.phase, 'forming');
    assert.deepEqual(state.snake.map(cell => cell.ink), originalInks);
});

test('pause and restart restore a three-cell growing challenge with the same target', async () => {
    const { createSnakeGame, startGame, stepGame, pauseGame, restartGame } = await engine;
    const state = createSnakeGame({ width: 18, height: 16, formation: 'logo', random: () => 0 });
    const original = structuredClone(state.snake);
    const target = structuredClone(state.logoTarget);
    startGame(state);
    state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
    stepGame(state);
    assert.equal(state.score, 10);
    pauseGame(state);
    const paused = structuredClone(state.snake);
    stepGame(state);
    assert.deepEqual(state.snake, paused);
    restartGame(state);
    assert.equal(state.formation, 'logo');
    assert.equal(state.status, 'ready');
    assert.equal(state.phase, 'growing');
    assert.equal(state.score, 0);
    assert.equal(state.intervalMs, 180);
    assert.equal(state.steps, 0);
    assert.equal(state.elapsedMs, 0);
    assert.deepEqual(state.snake, original);
    assert.deepEqual(state.logoTarget, target);
    assert.equal(state.snake.length, 3);
    assert.notEqual(state.food, null);
    assert.equal(state.direction, 'right');
});

test('logo board requirements are explicit and a 14-cell board supports the initial challenge', async () => {
    const { createSnakeGame, startGame, stepGame } = await engine;
    assert.throws(() => createSnakeGame({ width: 13, formation: 'logo' }), RangeError);
    assert.throws(() => createSnakeGame({ height: 13, formation: 'logo' }), RangeError);
    assert.throws(() => createSnakeGame({ formation: 'missing' }), RangeError);
    const state = startGame(createSnakeGame({ width: 14, height: 14, formation: 'logo', random: () => 0 }));
    stepGame(state);
    assert.equal(state.status, 'running');
    assert.deepEqual(state.snake[0], { x: 8, y: 7, ink: 'p' });
});

test('step accounting uses the interval before each actual tick and ignores paused or completed calls', async () => {
    const { createSnakeGame, startGame, pauseGame, resumeGame, stepGame, SNAKE_RULES_VERSION } = await engine;
    assert.equal(SNAKE_RULES_VERSION, 'logo-colors-1');
    const state = createSnakeGame({ random: () => 0 });
    stepGame(state);
    assert.equal(state.steps, 0);
    assert.equal(state.elapsedMs, 0);
    startGame(state);
    state.food = { x: state.snake[0].x + 1, y: state.snake[0].y };
    stepGame(state);
    assert.equal(state.steps, 1);
    assert.equal(state.elapsedMs, 150);
    assert.equal(state.intervalMs, 146);
    pauseGame(state);
    stepGame(state);
    assert.equal(state.steps, 1);
    assert.equal(state.elapsedMs, 150);
    resumeGame(state);
    stepGame(state);
    assert.equal(state.steps, 2);
    assert.equal(state.elapsedMs, 296);
    state.snake = [{ x: 19, y: 10 }, { x: 18, y: 10 }, { x: 17, y: 10 }, { x: 16, y: 10 }];
    stepGame(state);
    assert.equal(state.status, 'gameover');
    assert.equal(state.steps, 3);
    assert.equal(state.elapsedMs, 442);
    stepGame(state);
    assert.equal(state.steps, 3);
    assert.equal(state.elapsedMs, 442);
});
