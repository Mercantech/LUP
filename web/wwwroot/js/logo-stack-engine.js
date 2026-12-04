export const STACK_SHAPES = Object.freeze({
    l: Object.freeze([{ x: 0, y: 0 }, { x: 0, y: 1 }, { x: 0, y: 2 }, { x: 1, y: 2 }]),
    u: Object.freeze([{ x: 0, y: 0 }, { x: 2, y: 0 }, { x: 0, y: 1 }, { x: 1, y: 1 }, { x: 2, y: 1 }]),
    p: Object.freeze([{ x: 0, y: 0 }, { x: 1, y: 0 }, { x: 0, y: 1 }, { x: 1, y: 1 }, { x: 0, y: 2 }])
});

export const STACK_RULES_VERSION = 'logo-stack-1';
export const STACK_STEP_MS = 20;

const kicks = [[0, 0], [-1, 0], [1, 0], [-2, 0], [2, 0], [0, -1], [0, -2]];
const rowPoints = [0, 100, 300, 500, 800];

export function createStackRandom(seed) {
    let value = seed >>> 0;
    return () => {
        value = (Math.imul(value, 1664525) + 1013904223) >>> 0;
        return value / 4294967296;
    };
}

export function createLogoStack({ width = 10, height = 20, random = Math.random } = {}) {
    if (!Number.isSafeInteger(width) || width < 4 || !Number.isSafeInteger(height) || height < 6) {
        throw new RangeError("Logo Stack needs an integer board at least 4 by 6 cells.");
    }
    if (typeof random !== "function") throw new TypeError("random must be a function.");
    const state = {
        width,
        height,
        random,
        board: emptyRows(width, height),
        bag: [],
        active: null,
        nextKind: null,
        score: 0,
        lines: 0,
        level: 1,
        dropIntervalMs: 800,
        piecesPlaced: 0,
        lastClear: 0,
        lastLogoBonus: false,
        steps: 0,
        elapsedMs: 0,
        gravityMs: 0,
        status: "ready"
    };
    state.nextKind = takeKind(state);
    spawnNext(state);
    return state;
}

function emptyRows(width, count) {
    return Array.from({ length: count }, () => Array(width).fill(null));
}

function takeKind(state) {
    if (state.bag.length === 0) {
        state.bag = ["l", "u", "p"];
        for (let index = state.bag.length - 1; index > 0; index--) {
            const sample = state.random();
            if (!Number.isFinite(sample) || sample < 0 || sample >= 1) {
                throw new RangeError("random must return a finite number from 0 up to, but excluding, 1.");
            }
            const swap = Math.floor(sample * (index + 1));
            [state.bag[index], state.bag[swap]] = [state.bag[swap], state.bag[index]];
        }
    }
    return state.bag.shift();
}

function spawnNext(state) {
    const kind = state.nextKind;
    const cells = STACK_SHAPES[kind].map(cell => ({ ...cell }));
    const width = Math.max(...cells.map(cell => cell.x)) + 1;
    state.active = { kind, cells, x: Math.floor((state.width - width) / 2), y: -1 };
    state.nextKind = takeKind(state);
    if (!canPlace(state, state.active)) state.status = "gameover";
}

function canPlace(state, piece) {
    return piece.cells.every(cell => {
        const x = piece.x + cell.x;
        const y = piece.y + cell.y;
        return x >= 0 && x < state.width && y < state.height && (y < 0 || state.board[y][x] === null);
    });
}

function lockPiece(state) {
    state.gravityMs = 0;
    const piece = state.active;
    if (piece.cells.some(cell => piece.y + cell.y < 0)) {
        state.status = "gameover";
        state.lastClear = 0;
        state.lastLogoBonus = false;
        return;
    }
    for (const cell of piece.cells) state.board[piece.y + cell.y][piece.x + cell.x] = piece.kind;
    state.piecesPlaced++;

    const fullRows = state.board.filter(row => row.every(cell => cell !== null));
    const colors = new Set(fullRows.flat());
    state.lastClear = fullRows.length;
    state.lastLogoBonus = colors.has("l") && colors.has("u") && colors.has("p");
    if (fullRows.length > 0) {
        state.score += rowPoints[Math.min(fullRows.length, 4)] * state.level;
        if (state.lastLogoBonus) state.score += 250;
        state.lines += fullRows.length;
        state.level = 1 + Math.floor(state.lines / 10);
        state.dropIntervalMs = Math.max(100, 800 - (state.level - 1) * 65);
        state.board = [
            ...emptyRows(state.width, fullRows.length),
            ...state.board.filter(row => row.some(cell => cell === null))
        ];
    }
    spawnNext(state);
}

export function startStack(state) {
    if (state.status === "ready") state.status = "running";
    return state;
}

export function pauseStack(state) {
    if (state.status === "running") state.status = "paused";
    return state;
}

export function resumeStack(state) {
    if (state.status === "paused") state.status = "running";
    return state;
}

export function restartStack(state) {
    Object.assign(state, createLogoStack({ width: state.width, height: state.height, random: state.random }));
    return state;
}

export function moveStack(state, direction) {
    if (state.status !== "running" || (direction !== -1 && direction !== 1)) return state;
    const candidate = { ...state.active, x: state.active.x + direction };
    if (canPlace(state, candidate)) state.active = candidate;
    return state;
}

export function rotateStack(state) {
    if (state.status !== "running") return state;
    const height = Math.max(...state.active.cells.map(cell => cell.y)) + 1;
    const cells = state.active.cells.map(cell => ({ x: height - 1 - cell.y, y: cell.x }));
    for (const [x, y] of kicks) {
        const candidate = { ...state.active, cells, x: state.active.x + x, y: state.active.y + y };
        if (canPlace(state, candidate)) {
            state.active = candidate;
            break;
        }
    }
    return state;
}

export function getStackGhostY(state) {
    let y = state.active.y;
    while (canPlace(state, { ...state.active, y: y + 1 })) y++;
    return y;
}

function dropOne(state, awardPoint) {
    if (state.status !== "running") return state;
    const candidate = { ...state.active, y: state.active.y + 1 };
    if (canPlace(state, candidate)) {
        state.active = candidate;
        if (awardPoint) state.score++;
    } else {
        lockPiece(state);
    }
    return state;
}

export function tickStack(state) {
    return dropOne(state, false);
}

// Replays advance in fixed 20 ms ticks. Pauses and rendering never advance this clock.
export function stepStack(state) {
    if (state.status !== 'running') return state;
    state.steps++;
    state.elapsedMs += STACK_STEP_MS;
    state.gravityMs += STACK_STEP_MS;
    if (state.gravityMs >= state.dropIntervalMs) {
        state.gravityMs -= state.dropIntervalMs;
        tickStack(state);
    }
    return state;
}

export function softDropStack(state) {
    return dropOne(state, true);
}

export function hardDropStack(state) {
    if (state.status !== "running") return state;
    const y = getStackGhostY(state);
    state.score += (y - state.active.y) * 2;
    state.active = { ...state.active, y };
    lockPiece(state);
    return state;
}
