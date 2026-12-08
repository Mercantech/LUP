export const CAKE_RULES_VERSION = 'birthday-cake-1';
export const CAKE_STEP_MS = 20;
export const CAKE_WORLD_WIDTH = 360;
export const CAKE_LAYER_HEIGHT = 28;
export const CAKE_LIMITS = Object.freeze({ layers: 64, slices: 8, maxDeltaMs: 250, maxSpeed: 325, minOverlap: 18 });

const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
export const cakeSpeed = stacked => Math.min(CAKE_LIMITS.maxSpeed, 100 + Math.max(0, stacked) * 9);
export function createCakeRandom(seed) {
    let state = (seed >>> 0) || 0x6d2b79f5;
    return () => { state ^= state << 13; state ^= state >>> 17; state ^= state << 5; return (state >>> 0) / 4294967296; };
}
const movingLayer = (width, index, random = null) => {
    const direction = index % 2 === 1 ? 1 : -1;
    const min = -width / 4, max = CAKE_WORLD_WIDTH - width * .75;
    return { x: random ? min + random() * (max - min) : direction > 0 ? min : max,
        width, index, flavor: index % 4, direction, speed: cakeSpeed(index - 1) };
};

export function createCakeGame({ seed = null } = {}) {
    const random = Number.isInteger(seed) && seed >= 0 && seed <= 0xffffffff ? createCakeRandom(seed) : null;
    return { status: 'ready', random, score: 0, stacked: 0, perfect: 0, combo: 0, elapsedMs: 0,
        layers: [{ x: 70, width: 220, index: 0, flavor: 0, perfect: true }],
        active: movingLayer(220, 1, random), slices: [], lastDrop: null };
}
export function startCakeGame(game) { if (game.status === 'ready') game.status = 'running'; return game; }
export function pauseCakeGame(game) { if (game.status === 'running') game.status = 'paused'; return game; }
export function resumeCakeGame(game) { if (game.status === 'paused') game.status = 'running'; return game; }
export function restartCakeGame(game) { Object.assign(game, createCakeGame()); return game; }

function slice(game, x, width, index, flavor, direction) {
    if (width <= .1) return;
    if (game.slices.length >= CAKE_LIMITS.slices) game.slices.shift();
    game.slices.push({ x, width, index, flavor, direction, offsetY: 0, age: 0 });
}

export function dropCakeLayer(game) {
    if (game.status !== 'running' || !game.active) return game;
    const active = game.active, top = game.layers[game.layers.length - 1];
    const left = Math.max(active.x, top.x), right = Math.min(active.x + active.width, top.x + top.width);
    const overlap = Math.max(0, right - left);
    const perfect = Math.abs(active.x - top.x) <= Math.max(2.5, 5 - game.stacked * .07);
    if (overlap < CAKE_LIMITS.minOverlap) {
        slice(game, active.x, active.width, active.index, active.flavor, active.direction);
        game.active = null;
        game.status = 'gameover';
        game.lastDrop = { kind: 'miss', points: 0 };
        return game;
    }
    let x = left, width = overlap, points = 10;
    if (perfect) {
        x = top.x; width = top.width; game.perfect++; game.combo++;
        points = 20 + Math.min(game.combo, 10) * 5;
    } else {
        game.combo = 0;
        if (active.x < left) slice(game, active.x, left - active.x, active.index, active.flavor, -1);
        if (active.x + active.width > right) slice(game, right, active.x + active.width - right, active.index, active.flavor, 1);
    }
    game.stacked++;
    game.score += points;
    game.layers.push({ x, width, index: game.stacked, flavor: active.flavor, perfect });
    if (game.layers.length > CAKE_LIMITS.layers) game.layers.shift();
    game.active = movingLayer(width, game.stacked + 1, game.random);
    game.lastDrop = { kind: perfect ? 'perfect' : 'stacked', points };
    return game;
}

export function stepCakeGame(game, milliseconds) {
    if (!Number.isFinite(milliseconds) || milliseconds <= 0 || !['running', 'gameover'].includes(game.status)) return game;
    const delta = Math.min(milliseconds, CAKE_LIMITS.maxDeltaMs), seconds = delta / 1000;
    if (game.status === 'running' && game.active) {
        game.elapsedMs += delta;
        const active = game.active, min = -active.width / 4, max = CAKE_WORLD_WIDTH - active.width * .75;
        active.x += active.direction * active.speed * seconds;
        if (active.x > max) { active.x = max - (active.x - max); active.direction = -1; }
        if (active.x < min) { active.x = min + (min - active.x); active.direction = 1; }
        active.x = clamp(active.x, min, max);
    }
    for (const piece of game.slices) {
        piece.age += delta;
        piece.x += piece.direction * seconds * 38;
        piece.offsetY = .00055 * piece.age * piece.age;
    }
    game.slices = game.slices.filter(piece => piece.age < 1100);
    return game;
}
