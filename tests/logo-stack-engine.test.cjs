const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../web/wwwroot/js/logo-stack-engine.js'), 'utf8');
const engine = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function setPiece(state, shapes, kind, x, y) {
    state.active = { kind, cells: shapes[kind].map(cell => ({ ...cell })), x, y };
}

test('fixed simulation ticks count active time and reset gravity when a new piece locks', async () => {
    const E = await engine;
    const game = E.createLogoStack({ random: E.createStackRandom(42) });
    E.stepStack(game);
    assert.equal(game.steps, 0);
    E.startStack(game);
    const y = game.active.y;
    for (let i = 0; i < 39; i++) E.stepStack(game);
    assert.equal(game.active.y, y);
    E.stepStack(game);
    assert.equal(game.active.y, y + 1);
    assert.equal(game.elapsedMs, 800);
    E.pauseStack(game);
    E.stepStack(game);
    assert.equal(game.steps, 40);
    E.resumeStack(game);
    E.stepStack(game);
    assert.equal(game.gravityMs, 20);
    E.hardDropStack(game);
    assert.equal(game.gravityMs, 0);
    assert.equal(game.steps, 41);
    E.restartStack(game);
    assert.deepEqual([game.steps, game.elapsedMs, game.gravityMs], [0, 0, 0]);
});

test('JavaScript reproduces shared C# fixtures for terminal actions, gravity and colored row bonuses', async () => {
    const E = await engine;
    const fixtures = JSON.parse(fs.readFileSync(path.join(__dirname, 'Mercantec.Tech.Api.Tests/Fixtures/arcade-stack-replays.json'), 'utf8'));
    assert.equal(fixtures.rulesVersion, E.STACK_RULES_VERSION);
    assert.ok(fixtures.cases.some(fixture => fixture.expected.level > 1));
    for (const fixture of fixtures.cases) {
        const game = E.createLogoStack({ random: E.createStackRandom(fixture.seed) });
        E.startStack(game);
        let input = 0;
        for (let step = 0; step <= fixture.replay.steps; step++) {
            while (input < fixture.replay.inputs.length && fixture.replay.inputs[input].step === step) {
                assert.equal(game.status, 'running');
                const action = fixture.replay.inputs[input++].action;
                if (action === 'left') E.moveStack(game, -1);
                if (action === 'right') E.moveStack(game, 1);
                if (action === 'rotate') E.rotateStack(game);
                if (action === 'down') E.softDropStack(game);
                if (action === 'drop') E.hardDropStack(game);
            }
            if (step < fixture.replay.steps) {
                assert.equal(game.status, 'running');
                E.stepStack(game);
            }
        }
        assert.equal(game.status, 'gameover', fixture.name);
        assert.equal(input, fixture.replay.inputs.length);
        assert.deepEqual({ score: game.score, durationMs: game.elapsedMs, level: game.level }, fixture.expected, fixture.name);
    }
});

test('new Logo Stack is stationary with all three recognizable letter shapes', async () => {
    const { createLogoStack, tickStack, startStack, STACK_SHAPES } = await engine;
    const game = createLogoStack({ random: () => 0 });
    assert.equal(game.width, 10);
    assert.equal(game.height, 20);
    assert.equal(game.status, 'ready');
    assert.equal(game.level, 1);
    assert.equal(game.dropIntervalMs, 800);
    assert.deepEqual(Object.values(STACK_SHAPES).map(cells => cells.length), [4, 5, 5]);
    const before = structuredClone(game.active);
    tickStack(game);
    assert.deepEqual(game.active, before);
    startStack(game);
    tickStack(game);
    assert.equal(game.active.y, before.y + 1);
});

test('a seeded shuffle is repeatable and each three-piece bag contains L U and P', async () => {
    const { createLogoStack, createStackRandom, startStack, hardDropStack } = await engine;
    function sequence(seed) {
        const game = startStack(createLogoStack({ random: createStackRandom(seed) }));
        const kinds = [];
        for (let index = 0; index < 18; index++) {
            kinds.push(game.active.kind);
            hardDropStack(game);
            game.board = Array.from({ length: 20 }, () => Array(10).fill(null));
        }
        return kinds;
    }
    const kinds = sequence(42);
    assert.deepEqual(kinds, sequence(42));
    assert.notDeepEqual(kinds, sequence(9));
    for (let index = 0; index < kinds.length; index += 3) {
        assert.deepEqual(kinds.slice(index, index + 3).sort(), ['l', 'p', 'u']);
    }
});

test('walls and settled blocks stop horizontal movement', async () => {
    const { createLogoStack, startStack, moveStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    setPiece(game, STACK_SHAPES, 'l', 0, 3);
    moveStack(game, -1);
    assert.equal(game.active.x, 0);
    game.board[3][1] = 'u';
    moveStack(game, 1);
    assert.equal(game.active.x, 0);
    game.board[3][1] = null;
    moveStack(game, 1);
    assert.equal(game.active.x, 1);
});

test('rotation uses a wall kick when the L would extend through the right edge', async () => {
    const { createLogoStack, startStack, rotateStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    setPiece(game, STACK_SHAPES, 'l', 8, 5);
    rotateStack(game);
    assert.equal(game.active.x, 7);
    assert.equal(Math.max(...game.active.cells.map(cell => cell.x)), 2);
    assert.equal(new Set(game.active.cells.map(cell => `${cell.x},${cell.y}`)).size, 4);
});

test('blocked rotation leaves the valid existing piece untouched', async () => {
    const { createLogoStack, startStack, rotateStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    game.board = Array.from({ length: 20 }, () => Array(10).fill('p'));
    setPiece(game, STACK_SHAPES, 'l', 4, 5);
    for (const cell of game.active.cells) game.board[5 + cell.y][4 + cell.x] = null;
    const before = structuredClone(game.active);
    rotateStack(game);
    assert.deepEqual(game.active, before);
});

test('ghost predicts hard drop without advancing the random bag', async () => {
    const { createLogoStack, startStack, getStackGhostY, hardDropStack, STACK_SHAPES } = await engine;
    let samples = 0;
    const game = startStack(createLogoStack({ random: () => { samples++; return 0; } }));
    setPiece(game, STACK_SHAPES, 'l', 3, 0);
    const before = samples;
    assert.equal(getStackGhostY(game), 17);
    assert.equal(getStackGhostY(game), 17);
    assert.equal(samples, before);
    hardDropStack(game);
    assert.equal(game.score, 34);
    assert.equal(game.piecesPlaced, 1);
    assert.equal(game.board.flat().filter(Boolean).length, 4);
    assert.equal(game.board[19][4], 'l');
    assert.equal(game.active.kind, 'p');
});

test('soft drop awards one point per free row and automatic gravity awards none', async () => {
    const { createLogoStack, startStack, softDropStack, tickStack } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    softDropStack(game);
    assert.equal(game.score, 1);
    const y = game.active.y;
    tickStack(game);
    assert.equal(game.active.y, y + 1);
    assert.equal(game.score, 1);
});

test('a full row clears and a three-color clear awards the fixed 250-point logo bonus', async () => {
    const { createLogoStack, startStack, tickStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    game.board[19] = ['u', 'p', 'l', null, null, 'u', 'p', 'l', 'u', 'p'];
    setPiece(game, STACK_SHAPES, 'l', 3, 17);
    tickStack(game);
    assert.equal(game.lines, 1);
    assert.equal(game.lastClear, 1);
    assert.equal(game.lastLogoBonus, true);
    assert.equal(game.score, 350);
    assert.equal(game.board.length, 20);
    assert.ok(game.board[0].every(cell => cell === null));
    assert.equal(game.board.flat().filter(Boolean).length, 2);
});

test('multiple rows clear together and ten lines raise the level and fall speed', async () => {
    const { createLogoStack, startStack, tickStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    game.lines = 9;
    for (const y of [17, 18, 19]) game.board[y] = Array(10).fill('l');
    for (const [x, y] of [[3, 17], [4, 17], [3, 18], [4, 18], [3, 19]]) game.board[y][x] = null;
    setPiece(game, STACK_SHAPES, 'p', 3, 17);
    tickStack(game);
    assert.equal(game.lines, 12);
    assert.equal(game.lastClear, 3);
    assert.equal(game.lastLogoBonus, false);
    assert.equal(game.score, 500);
    assert.equal(game.level, 2);
    assert.equal(game.dropIntervalMs, 735);
    assert.ok(game.board.flat().every(cell => cell === null));
});

test('locking a piece above the board tops out without writing clipped cells', async () => {
    const { createLogoStack, startStack, tickStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    setPiece(game, STACK_SHAPES, 'u', 3, -1);
    game.board[1][4] = 'p';
    const board = structuredClone(game.board);
    tickStack(game);
    assert.equal(game.status, 'gameover');
    assert.equal(game.piecesPlaced, 0);
    assert.deepEqual(game.board, board);
});

test('a blocked spawn also ends the game', async () => {
    const { createLogoStack, startStack, tickStack, STACK_SHAPES } = await engine;
    const game = startStack(createLogoStack({ random: () => 0 }));
    game.nextKind = 'u';
    game.board[0][4] = 'p';
    setPiece(game, STACK_SHAPES, 'l', 3, 17);
    tickStack(game);
    assert.equal(game.piecesPlaced, 1);
    assert.equal(game.status, 'gameover');
});

test('pause blocks every movement and restart produces a fresh stationary board', async () => {
    const { createLogoStack, startStack, pauseStack, resumeStack, restartStack, moveStack, rotateStack, softDropStack, hardDropStack, tickStack } = await engine;
    const game = createLogoStack({ random: () => 0 });
    pauseStack(game);
    assert.equal(game.status, 'ready');
    startStack(game);
    pauseStack(game);
    const active = structuredClone(game.active);
    for (const action of [() => moveStack(game, 1), () => rotateStack(game), () => softDropStack(game), () => hardDropStack(game), () => tickStack(game)]) action();
    assert.deepEqual(game.active, active);
    assert.equal(game.score, 0);
    resumeStack(game);
    hardDropStack(game);
    assert.equal(game.piecesPlaced, 1);
    restartStack(game);
    assert.equal(game.status, 'ready');
    assert.equal(game.score, 0);
    assert.equal(game.lines, 0);
    assert.equal(game.level, 1);
    assert.equal(game.piecesPlaced, 0);
    assert.ok(game.board.flat().every(cell => cell === null));
});

test('configuration and random samples are validated', async () => {
    const { createLogoStack } = await engine;
    for (const input of [{ width: 3 }, { height: 5 }, { width: 4.5 }, { height: NaN }]) {
        assert.throws(() => createLogoStack(input), RangeError);
    }
    assert.throws(() => createLogoStack({ random: null }), TypeError);
    for (const value of [NaN, -0.5, 1, Infinity]) assert.throws(() => createLogoStack({ random: () => value }), RangeError);
});
