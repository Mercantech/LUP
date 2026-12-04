export const PIXEL_BREAKER_RULES_VERSION = 'pixel-breaker-1';
export const PIXEL_BREAKER_STEP_MS = 20;
export const PIXEL_BREAKER_REPLAY_LIMITS = Object.freeze({ steps: 180000, inputs: 50000 });
export const BREAKER_SIZE = 600;
export const BREAKER_COLORS = Object.freeze({ l: '#c39bff', u: '#63e3db', p: '#ffce75' });
export const BREAKER_LIMITS = Object.freeze({ balls: 3, drops: 10, events: 100, maxDeltaMs: 250, maxSpeed: 760 });
export const BREAKER_LOGO = Object.freeze([
    'llpppp..uu', 'llpppp..uu', 'll..pp..uu', 'll..pp..uu', 'llpppp..uu',
    'llpppp..uu', 'll......uu', 'll......uu', 'lllllllluu', 'lllllllluu'
]);
const basePaddleWidth = 108;
const ballRadius = 7;
const clamp = (value, min, max) => Math.max(min, Math.min(max, value));
const speedForLevel = level => Math.min(BREAKER_LIMITS.maxSpeed, 310 + (level - 1) * 32);
const inkForDrop = ['wide', 'multi', 'blast'];

function logoBricks() {
    const bricks = [];
    for (let row = 0; row < 10; row++) for (let column = 0; column < 10; column++) {
        const ink = BREAKER_LOGO[row][column];
        if (ink !== '.') bricks.push({ id: row * 10 + column, row, column, ink,
            x: 122 + column * 36, y: 64 + row * 36, width: 32, height: 32, alive: true });
    }
    return bricks;
}

function attachedBall(state) {
    return { id: state.nextBallId++, x: state.paddle.x + state.paddle.width / 2,
        y: state.paddle.y - ballRadius - 2, vx: 0, vy: 0, radius: ballRadius };
}

export function createPixelBreaker({ seed = 0 } = {}) {
    if (!Number.isInteger(seed) || seed < 0 || seed > 0xffffffff) throw new RangeError('Invalid Pixel Breaker seed.');
    const state = {
        width: BREAKER_SIZE, height: BREAKER_SIZE, status: 'ready', resumeStatus: null,
        level: 1, score: 0, lives: 3, elapsedMs: 0, ballSpeed: speedForLevel(1),
        paddle: { x: (BREAKER_SIZE - basePaddleWidth) / 2, y: 548, width: basePaddleWidth, height: 14, speed: 500 },
        bricks: logoBricks(), remaining: 72, balls: [], drops: [], events: [],
        boosts: { wideUntil: 0, multiUntil: 0, blastUntil: 0 }, nextBallId: 1, nextDropId: 1,
        destroyed: 0, serveReason: 'start', seed, launchSign: seed & 1 ? -1 : 1,
        launchRatio: 0.28 + (((seed >>> 1) + 7) % 15) / 100, dropOffset: (seed >>> 8) % 3
    };
    state.balls.push(attachedBall(state));
    return state;
}

function emit(state, event) {
    if (state.events.length < BREAKER_LIMITS.events) state.events.push(event);
}

export function moveBreakerPaddle(state, center) {
    if (!Number.isFinite(center) || state.status === 'paused' || state.status === 'gameover') return state;
    state.paddle.x = clamp(center - state.paddle.width / 2, 0, state.width - state.paddle.width);
    if (state.status === 'ready' || state.status === 'serving') {
        for (const ball of state.balls) ball.x = state.paddle.x + state.paddle.width / 2;
    }
    return state;
}

function normalizeVelocity(ball, speed) {
    const length = Math.hypot(ball.vx, ball.vy);
    if (!Number.isFinite(length) || length < 0.001) { ball.vx = speed * 0.35; ball.vy = -speed * Math.sqrt(1 - 0.35 ** 2); return; }
    let x = ball.vx / length;
    let y = ball.vy / length;
    // Both components stay nonzero: no indefinitely horizontal or vertical loops.
    if (Math.abs(y) < 0.22) { y = Math.sign(y || -1) * 0.22; x = Math.sign(x || 1) * Math.sqrt(1 - y * y); }
    if (Math.abs(x) < 0.08) { x = Math.sign(x || 1) * 0.08; y = Math.sign(y || -1) * Math.sqrt(1 - x * x); }
    ball.vx = x * speed; ball.vy = y * speed;
}

export function launchPixelBreaker(state) {
    if (state.status !== 'ready' && state.status !== 'serving') return state;
    state.status = 'running';
    for (const ball of state.balls) {
        ball.vx = state.ballSpeed * state.launchRatio * state.launchSign;
        ball.vy = -state.ballSpeed * Math.sqrt(1 - state.launchRatio ** 2);
    }
    state.launchSign *= -1;
    return state;
}

export function pausePixelBreaker(state) {
    if (state.status === 'running') {
        state.resumeStatus = state.status; state.status = 'paused';
    }
    return state;
}

export function resumePixelBreaker(state) {
    if (state.status === 'paused') { state.status = state.resumeStatus || 'serving'; state.resumeStatus = null; }
    return state;
}

export function restartPixelBreaker(state, seed = state.seed) {
    Object.assign(state, createPixelBreaker({ seed }));
    return state;
}

export function applyBreakerPowerUp(state, kind) {
    if (state.status !== 'running') return state;
    if (kind === 'wide') {
        const center = state.paddle.x + state.paddle.width / 2;
        state.boosts.wideUntil = state.elapsedMs + 12000;
        state.paddle.width = 170;
        moveBreakerPaddle(state, center);
    } else if (kind === 'blast') {
        state.boosts.blastUntil = state.elapsedMs + 8000;
    } else if (kind === 'multi' && state.balls.length > 0) {
        state.boosts.multiUntil = state.elapsedMs + 10000;
        const source = state.balls[0];
        for (const angle of [-0.38, 0.38]) {
            if (state.balls.length >= BREAKER_LIMITS.balls) break;
            const ball = { ...source, id: state.nextBallId++,
                vx: source.vx * Math.cos(angle) - source.vy * Math.sin(angle),
                vy: source.vx * Math.sin(angle) + source.vy * Math.cos(angle) };
            normalizeVelocity(ball, state.ballSpeed);
            state.balls.push(ball);
        }
    } else return state;
    emit(state, { type: 'boost', kind });
    return state;
}

function circleContact(ball, rectangle) {
    if (ball.x + ball.radius < rectangle.x || ball.x - ball.radius > rectangle.x + rectangle.width
        || ball.y + ball.radius < rectangle.y || ball.y - ball.radius > rectangle.y + rectangle.height) return null;
    const nearestX = clamp(ball.x, rectangle.x, rectangle.x + rectangle.width);
    const nearestY = clamp(ball.y, rectangle.y, rectangle.y + rectangle.height);
    const dx = ball.x - nearestX, dy = ball.y - nearestY;
    const distance = Math.hypot(dx, dy);
    if (distance > ball.radius) return null;
    if (distance > 0.0001) return { nx: dx / distance, ny: dy / distance, penetration: ball.radius - distance };
    const edges = [
        { nx: -1, ny: 0, distance: ball.x - rectangle.x },
        { nx: 1, ny: 0, distance: rectangle.x + rectangle.width - ball.x },
        { nx: 0, ny: -1, distance: ball.y - rectangle.y },
        { nx: 0, ny: 1, distance: rectangle.y + rectangle.height - ball.y }
    ];
    const edge = edges.reduce((best, item) => item.distance < best.distance ? item : best);
    return { nx: edge.nx, ny: edge.ny, penetration: ball.radius + edge.distance };
}

function destroyBrick(state, brick) {
    if (!brick.alive) return;
    brick.alive = false; state.remaining--; state.destroyed++; state.score += 10;
    emit(state, { type: 'brick', x: brick.x + brick.width / 2, y: brick.y + brick.height / 2, ink: brick.ink });
    if (state.destroyed % 6 === 0 && state.drops.length < BREAKER_LIMITS.drops) {
        state.drops.push({ id: state.nextDropId++, kind: inkForDrop[(state.destroyed / 6 - 1 + state.dropOffset) % inkForDrop.length],
            x: brick.x + brick.width / 2, y: brick.y + brick.height / 2, size: 20, speed: 120 });
    }
}

function hitBrick(state, brick) {
    destroyBrick(state, brick);
    if (state.boosts.blastUntil > state.elapsedMs) {
        for (const neighbor of state.bricks) if (neighbor.alive
            && Math.abs(neighbor.row - brick.row) <= 1 && Math.abs(neighbor.column - brick.column) <= 1) destroyBrick(state, neighbor);
        emit(state, { type: 'explosion', x: brick.x + 16, y: brick.y + 16 });
    }
}

function nextWave(state) {
    const bonus = 250 * state.level;
    state.score += bonus; state.level++; state.ballSpeed = speedForLevel(state.level);
    state.bricks = logoBricks(); state.remaining = state.bricks.length; state.drops = [];
    state.status = 'serving'; state.serveReason = 'wave'; state.balls = [attachedBall(state)];
    emit(state, { type: 'wave', level: state.level, bonus });
}

function loseLife(state) {
    state.lives = Math.max(0, state.lives - 1); state.drops = [];
    state.boosts.wideUntil = 0; state.boosts.multiUntil = 0; state.boosts.blastUntil = 0;
    const center = state.paddle.x + state.paddle.width / 2;
    state.paddle.width = basePaddleWidth;
    state.paddle.x = clamp(center - basePaddleWidth / 2, 0, state.width - basePaddleWidth);
    state.status = state.lives ? 'serving' : 'gameover'; state.serveReason = 'life';
    state.balls = state.lives ? [attachedBall(state)] : [];
    emit(state, { type: 'life', lives: state.lives });
}

function expireBoosts(state) {
    if (state.boosts.multiUntil > 0 && state.boosts.multiUntil <= state.elapsedMs) {
        state.boosts.multiUntil = 0;
        if (state.balls.length > 1) state.balls = state.balls.slice(0, 1);
    }
    if (state.paddle.width !== basePaddleWidth && state.boosts.wideUntil <= state.elapsedMs) {
        const center = state.paddle.x + state.paddle.width / 2;
        state.paddle.width = basePaddleWidth; moveBreakerPaddle(state, center);
    }
}

/** Advance actual active time in bounded substeps; a 250ms delayed frame never tunnels through a pixel. */
export function stepPixelBreaker(state, deltaMs, direction = 0) {
    if (state.status !== 'running' || !Number.isFinite(deltaMs) || deltaMs <= 0) return state;
    const seconds = Math.min(deltaMs, BREAKER_LIMITS.maxDeltaMs) / 1000;
    const axis = Number.isFinite(direction) ? clamp(direction, -1, 1) : 0;
    state.events = [];
    state.balls = state.balls.slice(0, BREAKER_LIMITS.balls);
    state.drops = state.drops.slice(0, BREAKER_LIMITS.drops);
    for (const ball of state.balls) normalizeVelocity(ball, state.ballSpeed);
    const steps = Math.ceil(seconds / Math.min(1 / 240, 2.5 / state.ballSpeed));
    const dt = seconds / steps;
    for (let step = 0; step < steps && state.status === 'running'; step++) {
        state.elapsedMs += dt * 1000; expireBoosts(state);
        moveBreakerPaddle(state, state.paddle.x + state.paddle.width / 2 + axis * state.paddle.speed * dt);
        for (const ball of state.balls) {
            ball.x += ball.vx * dt; ball.y += ball.vy * dt;
            if (ball.x < ball.radius) { ball.x = ball.radius; ball.vx = Math.abs(ball.vx); }
            if (ball.x > state.width - ball.radius) { ball.x = state.width - ball.radius; ball.vx = -Math.abs(ball.vx); }
            if (ball.y < ball.radius) { ball.y = ball.radius; ball.vy = Math.abs(ball.vy); }
            const paddle = state.paddle;
            if (ball.vy > 0 && ball.y <= paddle.y + paddle.height / 2 && circleContact(ball, paddle)) {
                const offset = clamp((ball.x - paddle.x - paddle.width / 2) / (paddle.width / 2), -1, 1);
                const angle = offset * 1.12;
                const oldX = ball.vx;
                ball.vx = Math.sin(angle) * state.ballSpeed; ball.vy = -Math.cos(angle) * state.ballSpeed;
                if (Math.abs(ball.vx) < state.ballSpeed * 0.12) {
                    ball.vx = Math.sign(oldX || 1) * state.ballSpeed * 0.12;
                    ball.vy = -Math.sqrt(state.ballSpeed ** 2 - ball.vx ** 2);
                }
                ball.y = paddle.y - ball.radius - 0.05;
                emit(state, { type: 'paddle', x: ball.x, y: paddle.y });
            }
            for (const brick of state.bricks) {
                if (!brick.alive) continue;
                const contact = circleContact(ball, brick);
                if (!contact) continue;
                ball.x += contact.nx * (contact.penetration + 0.05);
                ball.y += contact.ny * (contact.penetration + 0.05);
                const toward = ball.vx * contact.nx + ball.vy * contact.ny;
                if (toward < 0) { ball.vx -= 2 * toward * contact.nx; ball.vy -= 2 * toward * contact.ny; }
                normalizeVelocity(ball, state.ballSpeed);
                hitBrick(state, brick);
                break;
            }
        }
        state.balls = state.balls.filter(ball => ball.y - ball.radius <= state.height);
        if (state.remaining <= 0) { nextWave(state); break; }
        if (!state.balls.length) { loseLife(state); break; }
        for (const drop of state.drops) {
            drop.y += drop.speed * dt;
            const radius = drop.size / 2;
            if (drop.y + radius >= state.paddle.y && drop.y - radius <= state.paddle.y + state.paddle.height
                && drop.x + radius >= state.paddle.x && drop.x - radius <= state.paddle.x + state.paddle.width) {
                applyBreakerPowerUp(state, drop.kind); drop.caught = true;
            }
        }
        state.drops = state.drops.filter(drop => !drop.caught && drop.y - drop.size / 2 <= state.height);
    }
    // Stable fixed-tick precision is shared with the server replay port.
    const snap = value => Math.floor(value * 1000000 + 0.5) / 1000000;
    state.elapsedMs = snap(state.elapsedMs); state.paddle.x = snap(state.paddle.x);
    for (const ball of state.balls) { ball.x = snap(ball.x); ball.y = snap(ball.y); ball.vx = snap(ball.vx); ball.vy = snap(ball.vy); }
    for (const drop of state.drops) { drop.x = snap(drop.x); drop.y = snap(drop.y); drop.speed = snap(drop.speed); }
    return state;
}
