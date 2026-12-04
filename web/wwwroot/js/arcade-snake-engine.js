const vectors = Object.freeze({
    up: { x: 0, y: -1 },
    down: { x: 0, y: 1 },
    left: { x: -1, y: 0 },
    right: { x: 1, y: 0 }
});

const opposites = Object.freeze({ up: "down", down: "up", left: "right", right: "left" });

export const SNAKE_RULES_VERSION = "logo-colors-1";

const logoRows = [
    "llpppp..uu",
    "llpppp..uu",
    "ll..pp..uu",
    "ll..pp..uu",
    "llpppp..uu",
    "llpppp..uu",
    "ll......uu",
    "ll......uu",
    "lllllllluu",
    "lllllllluu"
];

// Every filled logo pixel occurs once in this continuous path through the target.
// Its color blocks fix the segment colors: P (1-20), L (21-52), U (53-72).
const logoPath = [
    52, 42, 43, 53, 54, 55, 45, 44, 34, 35,
    25, 24, 14, 15, 5, 4, 3, 13, 12, 2,
    1, 0, 10, 11, 21, 20, 30, 31, 41, 40,
    50, 51, 61, 60, 70, 71, 81, 80, 90, 91,
    92, 82, 83, 93, 94, 84, 85, 95, 96, 86,
    87, 97,
    98, 99, 89, 88, 78, 79, 69, 68, 58, 59,
    49, 48, 38, 39, 29, 28, 18, 19, 9, 8
];

/** A repeatable source of random numbers for replays and tests. */
export function createSeededRandom(seed) {
    let value = seed >>> 0;
    return () => {
        value = (Math.imul(value, 1664525) + 1013904223) >>> 0;
        return value / 4294967296;
    };
}

/** Create a stationary game. Rendering and elapsed time belong to the caller. */
export function createSnakeGame({ width = 20, height = 20, random = Math.random, formation = "classic" } = {}) {
    if (!Number.isSafeInteger(width) || width < 3 || !Number.isSafeInteger(height) || height < 2) {
        throw new RangeError("Snake needs an integer board at least 3 cells wide and 2 cells high.");
    }
    if (typeof random !== "function") throw new TypeError("random must be a function.");
    if (formation !== "classic" && formation !== "logo") throw new RangeError("Unknown snake formation.");
    if (formation === "logo" && (width < 14 || height < 14)) {
        throw new RangeError("The logo challenge needs a board at least 14 by 14 cells.");
    }

    const headX = Math.max(2, Math.floor(width / 2));
    const headY = Math.floor(height / 2);
    const logoTarget = formation === "logo" ? createLogoTarget(width, height) : null;
    const snake = Array.from({ length: 3 }, (_, index) => {
        const cell = { x: headX - index, y: headY };
        if (logoTarget) cell.ink = logoTarget[index].ink;
        return cell;
    });
    return {
        width,
        height,
        random,
        formation,
        snake,
        logoTarget,
        targetLength: logoTarget?.length ?? null,
        phase: logoTarget ? "growing" : null,
        matchedCells: logoTarget ? countMatchedCells(snake, logoTarget) : 0,
        matchedColors: logoTarget ? countMatchedColors(snake, logoTarget) : 0,
        food: chooseFood(width, height, snake, random),
        direction: "right",
        queuedDirections: [],
        score: 0,
        intervalMs: logoTarget ? 180 : 150,
        steps: 0,
        elapsedMs: 0,
        status: "ready",
        collision: null
    };
}

function createLogoTarget(width, height) {
    const offsetX = Math.floor((width - 10) / 2);
    const offsetY = Math.floor((height - 10) / 2);
    return logoPath.map(pixel => {
        const x = pixel % 10;
        const y = Math.floor(pixel / 10);
        return { x: offsetX + x, y: offsetY + y, ink: logoRows[y][x] };
    });
}

function countMatchedCells(snake, target) {
    const occupied = new Set(snake.map(cell => `${cell.x},${cell.y}`));
    return target.filter(cell => occupied.has(`${cell.x},${cell.y}`)).length;
}

function countMatchedColors(snake, target) {
    const occupied = new Map(snake.map(cell => [`${cell.x},${cell.y}`, cell.ink]));
    return target.filter(cell => occupied.get(`${cell.x},${cell.y}`) === cell.ink).length;
}

function chooseFood(width, height, snake, random) {
    const occupied = new Set(snake.map(cell => cell.y * width + cell.x));
    const available = [];
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            if (!occupied.has(y * width + x)) available.push({ x, y });
        }
    }
    if (available.length === 0) return null;

    const sample = random();
    if (!Number.isFinite(sample) || sample < 0 || sample >= 1) {
        throw new RangeError("random must return a finite number from 0 up to, but excluding, 1.");
    }
    return available[Math.floor(sample * available.length)];
}

export function startGame(state) {
    if (state.status === "ready") state.status = "running";
    return state;
}

/** Buffer two valid turns so quick cornering cannot reverse the snake. */
export function queueDirection(state, direction) {
    if (state.status !== "running" || !Object.hasOwn(vectors, direction) || state.queuedDirections.length >= 2) {
        return state;
    }
    const planned = state.queuedDirections.at(-1) ?? state.direction;
    if (direction !== planned && direction !== opposites[planned]) state.queuedDirections.push(direction);
    return state;
}

export function stepGame(state) {
    if (state.status !== "running") return state;

    const direction = state.queuedDirections[0] ?? state.direction;
    const vector = vectors[direction];
    const head = { x: state.snake[0].x + vector.x, y: state.snake[0].y + vector.y };
    const canGrow = state.formation !== "logo" || state.phase === "growing";
    const growing = canGrow && state.food !== null && head.x === state.food.x && head.y === state.food.y;
    const body = growing ? state.snake : state.snake.slice(0, -1);
    const outside = head.x < 0 || head.x >= state.width || head.y < 0 || head.y >= state.height;
    const selfCollision = body.some(cell => cell.x === head.x && cell.y === head.y);

    if (outside || selfCollision) {
        state.steps++;
        state.elapsedMs += state.intervalMs;
        state.direction = direction;
        state.queuedDirections.length = 0;
        state.status = "gameover";
        state.collision = outside ? "wall" : "self";
        return state;
    }

    let snake = [head, ...state.snake];
    if (!growing) snake.pop();
    if (state.formation === "logo") {
        snake = snake.map((cell, index) => ({
            x: cell.x,
            y: cell.y,
            ink: state.snake[index]?.ink ?? state.logoTarget[index].ink
        }));
    }
    // Choose the next food before committing a step, so an invalid RNG cannot partly change a game.
    const targetReached = state.formation === "logo" && snake.length === state.targetLength;
    let food = state.food;
    if (targetReached) food = null;
    else if (growing) food = chooseFood(state.width, state.height, snake, state.random);
    state.steps++;
    state.elapsedMs += state.intervalMs;
    state.snake = snake;
    state.food = food;
    state.direction = direction;
    state.queuedDirections.shift();
    if (growing) {
        state.score += 10;
        state.intervalMs = state.formation === "logo"
            ? Math.max(120, 180 - state.score / 10 * 2)
            : Math.max(75, 150 - state.score / 10 * 4);
        if (food === null && state.formation !== "logo") state.status = "won";
    }
    if (state.formation === "logo") {
        state.matchedCells = countMatchedCells(snake, state.logoTarget);
        state.matchedColors = countMatchedColors(snake, state.logoTarget);
        if (targetReached) {
            state.phase = "forming";
            state.intervalMs = 220;
            if (state.matchedCells === state.targetLength && state.matchedColors === state.targetLength) {
                state.phase = "complete";
                state.status = "won";
            }
        }
    }
    return state;
}

export function pauseGame(state) {
    if (state.status === "running") state.status = "paused";
    return state;
}

export function resumeGame(state) {
    if (state.status === "paused") state.status = "running";
    return state;
}

export function restartGame(state) {
    const fresh = createSnakeGame({
        width: state.width,
        height: state.height,
        random: state.random,
        formation: state.formation
    });
    Object.assign(state, fresh);
    return state;
}
