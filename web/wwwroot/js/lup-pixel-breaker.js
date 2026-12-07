import {
    BREAKER_COLORS, PIXEL_BREAKER_RULES_VERSION, PIXEL_BREAKER_STEP_MS, PIXEL_BREAKER_REPLAY_LIMITS, createPixelBreaker, moveBreakerPaddle, launchPixelBreaker,
    pausePixelBreaker, resumePixelBreaker, restartPixelBreaker, stepPixelBreaker
} from './pixel-breaker-engine.js?v=arcade-duo-20261204';
import { mountArcadeResult } from './arcade-result.js?v=arcade-finish-20261207';

const recordKey = 'lup-arcade-pixel-breaker-best-v1';
const instances = new WeakMap();
const emptyHandle = () => ({ show() {}, hide() {}, pause() {}, accountChanged() {}, dispose() {} });

function readRecord() {
    try {
        const score = Number(localStorage.getItem(recordKey));
        return Number.isSafeInteger(score) && score >= 0 ? score : 0;
    } catch { return 0; }
}

/** One local game instance; this module never opens the hub or starts a game by itself. */
export function mountPixelBreaker(root, bridge = null) {
    if (!root) return emptyHandle();
    const section = root.matches?.('[data-arcade-play="breaker"]') ? root : root.querySelector('[data-arcade-play="breaker"]');
    if (!section) return emptyHandle();
    if (instances.has(section)) return instances.get(section);
    const canvas = section.querySelector('[data-breaker-board]');
    const dialog = section.closest?.('dialog') || root.querySelector('[data-arcade-dialog]');
    let context = null;
    try { context = canvas?.getContext?.('2d') || null; } catch { /* The rest of the hub remains usable without a canvas context. */ }
    const events = new AbortController();
    const keys = new Set();
    const fingers = new Map();
    const motion = window.matchMedia?.('(prefers-reduced-motion: reduce)');
    const stats = {};
    for (const name of ['score', 'record', 'lives', 'level', 'status', 'boost', 'start', 'pause', 'restart', 'save', 'save-status'])
        stats[name] = section.querySelector('[data-breaker-' + name + ']');
    const game = createPixelBreaker();
    let best = readRecord();
    let shown = false, disposed = false, frame = 0, previous = null;
    let particles = [];
    let generation = 0, starting = false, saving = false, saved = false, rankedRun = null;
    let replaySteps = 0, replayInputs = [], currentAxis = 0, lastPaddle = 3000, accumulated = 0;
    let completed = false, lastFeedback = null, lastFailure = null, roundBest = best, lastCueScore = 0, finishedResult = null;
    const resultScreen = mountArcadeResult(section, {
        game: 'breaker', bridge, onRestart: () => restartRound(true), onRetry: saveResult
    });
    let resizer, observer;
    const originalTouchAction = canvas?.style?.touchAction || '';
    if (canvas?.style) canvas.style.touchAction = 'none';

    const visible = () => !disposed && shown && root.isConnected !== false && section.isConnected !== false
        && !section.hidden && dialog?.open && !document.hidden && document.documentElement.dataset.theme === 'arcade';
    const text = (node, value) => { if (node && node.textContent !== value) node.textContent = value; };
    const axis = () => {
        const left = keys.has('ArrowLeft') || keys.has('a') || [...fingers.values()].includes('left');
        const right = keys.has('ArrowRight') || keys.has('d') || [...fingers.values()].includes('right');
        return Number(right) - Number(left);
    };

    function updateControls() {
        text(stats.score, String(game.score)); text(stats.record, String(best));
        text(stats.lives, String(game.lives)); text(stats.level, String(game.level));
        const activeBoosts = [];
        if (game.boosts.wideUntil > game.elapsedMs) activeBoosts.push('Bred bat · ' + Math.ceil((game.boosts.wideUntil - game.elapsedMs) / 1000) + ' s');
        if (game.boosts.blastUntil > game.elapsedMs) activeBoosts.push('Eksplosiv bold · ' + Math.ceil((game.boosts.blastUntil - game.elapsedMs) / 1000) + ' s');
        if (game.balls.length > 1) activeBoosts.push(game.balls.length + ' bolde · ' + Math.max(0, Math.ceil((game.boosts.multiUntil - game.elapsedMs) / 1000)) + ' s');
        text(stats.boost, activeBoosts.join(' · ') || 'Ingen boost');
        if (stats.start) {
            stats.start.hidden = game.status === 'running' || game.status === 'paused' || game.status === 'gameover';
            stats.start.disabled = !context || starting;
            text(stats.start, starting ? 'Starter…' : game.status === 'serving' ? 'Send bold' : 'Start spil');
        }
        if (stats.pause) {
            stats.pause.hidden = !['running', 'paused'].includes(game.status);
            text(stats.pause, game.status === 'paused' ? 'Fortsæt' : 'Pause');
        }
        if (stats.restart) { stats.restart.hidden = game.status === 'ready'; text(stats.restart, game.status === 'gameover' ? 'Spil igen' : 'Start forfra'); }
        if (stats.save) {
            stats.save.hidden = true;
            stats.save.disabled = saving || saved;
            text(stats.save, saved ? 'Gemt' : saving ? 'Gemmer…' : 'Gem på highscore');
        }
        let message = 'Hele LUP-logoet er klar. Flyt battet, og tryk Start spil eller mellemrum.';
        if (!context) message = 'Din browser kunne ikke åbne spilbanen.';
        else if (game.status === 'running') message = 'Ram logoets pixels. Fang bonusserne, og hold bolden i spil.';
        else if (game.status === 'paused') message = 'Pause. Tryk Fortsæt eller mellemrum, når du er klar.';
        else if (game.status === 'serving') message = game.serveReason === 'wave'
            ? 'Bølge ' + game.level + '! Nyt logo og mere fart. Tryk Send bold eller mellemrum.'
            : game.lives + ' liv tilbage. Flyt battet, og tryk Send bold eller mellemrum.';
        else if (game.status === 'gameover') message = 'Spillet er slut. Du fik ' + game.score + ' point. Tryk Spil igen for en ny omgang.';
        text(stats.status, message);
        section.querySelectorAll('[data-breaker-action]').forEach(button => {
            button.disabled = !context || starting || game.status === 'gameover'
                || (button.getAttribute('data-breaker-action') === 'launch' && game.status === 'running');
        });
        finishGame();
    }

    function renderResult() {
        resultScreen.show(finishedResult ?? { score: game.score, durationMs: replaySteps * PIXEL_BREAKER_STEP_MS, level: game.level, localBest: game.score > roundBest });
        if (saving) resultScreen.saving();
        else if (lastFeedback) resultScreen.complete(lastFeedback);
        else if (lastFailure) resultScreen.failed(lastFailure);
    }
    function finishGame() {
        if (game.status !== 'gameover' || completed || disposed) return;
        completed = true;
        finishedResult = { score: game.score, durationMs: replaySteps * PIXEL_BREAKER_STEP_MS, level: game.level, localBest: game.score > roundBest };
        renderResult();
        if (rankedRun && bridge?.invokeMethodAsync) void saveResult();
        else {
            lastFeedback = { saved: false, localOnly: true, message: 'Denne runde er gemt lokalt.' };
            resultScreen.complete(lastFeedback);
        }
    }
    function restartRound(immediate = false) {
        generation++; starting = false; saving = false; saved = false; rankedRun = null;
        completed = false; lastFeedback = null; lastFailure = null; lastCueScore = 0; finishedResult = null;
        replaySteps = 0; replayInputs = []; currentAxis = 0; lastPaddle = 3000;
        resultScreen.reset();
        stopLoop(); keys.clear(); fingers.clear(); particles = []; restartPixelBreaker(game, 0);
        text(stats['save-status'], ''); updateControls(); draw();
        if (immediate) startOrResume();
        else stats.start?.focus({ preventScroll: true });
    }

    function cue(kind) {
        if (typeof CustomEvent === 'function') section.dispatchEvent(new CustomEvent('arcade:cue', { bubbles: true, detail: { kind } }));
    }
    function rememberScore() {
        if (game.score > lastCueScore) cue('point');
        lastCueScore = game.score;
        if (game.score <= best) return;
        best = game.score;
        try { localStorage.setItem(recordKey, String(best)); } catch { /* Local play also works without storage. */ }
    }

    function draw() {
        if (!context || !canvas || !visible()) return;
        const bounds = canvas.getBoundingClientRect();
        const size = Math.min(bounds.width, bounds.height);
        if (!size) return;
        const ratio = Math.min(window.devicePixelRatio || 1, 2);
        const pixels = Math.max(1, Math.round(size * ratio));
        if (canvas.width !== pixels || canvas.height !== pixels) { canvas.width = pixels; canvas.height = pixels; }
        context.setTransform(pixels / 600, 0, 0, pixels / 600, 0, 0);
        context.imageSmoothingEnabled = false;
        context.fillStyle = '#080d1a'; context.fillRect(0, 0, 600, 600);
        context.strokeStyle = '#18243c'; context.lineWidth = 1;
        context.strokeRect(0.5, 0.5, 599, 599);
        for (const brick of game.bricks) {
            if (!brick.alive) continue;
            context.fillStyle = BREAKER_COLORS[brick.ink]; context.fillRect(brick.x, brick.y, brick.width, brick.height);
            context.fillStyle = '#ffffff30'; context.fillRect(brick.x, brick.y, brick.width, 3);
            context.fillStyle = '#080d1a35'; context.fillRect(brick.x, brick.y + brick.height - 4, brick.width, 4);
        }
        for (const drop of game.drops) {
            const color = drop.kind === 'wide' ? '#63e3db' : drop.kind === 'multi' ? '#c39bff' : '#ffce75';
            context.fillStyle = '#111d32'; context.fillRect(drop.x - 12, drop.y - 12, 24, 24);
            context.strokeStyle = color; context.strokeRect(drop.x - 12, drop.y - 12, 24, 24);
            context.fillStyle = color; context.font = '700 15px sans-serif'; context.textAlign = 'center';
            context.fillText(drop.kind === 'wide' ? '↔' : drop.kind === 'multi' ? '×3' : '✦', drop.x, drop.y + 5);
        }
        const paddle = game.paddle;
        context.fillStyle = '#63e3db'; context.fillRect(paddle.x, paddle.y, paddle.width, paddle.height);
        context.fillStyle = '#f2efff'; context.fillRect(paddle.x + 4, paddle.y, paddle.width - 8, 3);
        context.fillStyle = '#c39bff'; context.fillRect(paddle.x + paddle.width / 2 - 2, paddle.y + 4, 4, 7);
        for (const ball of game.balls) {
            if (!motion?.matches && game.status === 'running') {
                for (let index = 3; index > 0; index--) {
                    context.globalAlpha = 0.08 * (4 - index); context.fillStyle = '#f2efff';
                    context.beginPath(); context.arc(ball.x - ball.vx * index * 0.009, ball.y - ball.vy * index * 0.009, Math.max(2, ball.radius - index), 0, Math.PI * 2); context.fill();
                }
                context.globalAlpha = 1;
            }
            context.fillStyle = game.boosts.blastUntil > game.elapsedMs ? '#ffce75' : '#f2efff';
            context.beginPath(); context.arc(ball.x, ball.y, ball.radius, 0, Math.PI * 2); context.fill();
        }
        for (const particle of particles) {
            context.globalAlpha = Math.max(0, particle.life / 0.5); context.fillStyle = particle.color;
            context.fillRect(particle.x, particle.y, 3, 3);
        }
        context.globalAlpha = 1;
        if (game.status !== 'running') {
            const title = game.status === 'paused' ? 'Pause' : game.status === 'gameover' ? 'Spillet er slut'
                : game.status === 'serving' ? 'Send bold · Bølge ' + game.level : 'Pixel Breaker';
            context.fillStyle = '#080d1ae8'; context.fillRect(105, 452, 390, 52);
            context.fillStyle = '#f2efff'; context.font = '600 23px sans-serif'; context.textAlign = 'center';
            context.fillText(title, 300, 485);
        }
    }

    function stopLoop() { cancelAnimationFrame(frame); frame = 0; previous = null; accumulated = 0; }
    function pause() {
        if (disposed) return;
        cancelPending(); pausePixelBreaker(game); keys.clear(); fingers.clear(); syncAxis(); particles = [];
        stopLoop(); updateControls(); draw();
    }
    function addParticles() {
        if (motion?.matches) return;
        for (const event of game.events) {
            if (event.type !== 'brick') continue;
            for (let i = 0; i < 6 && particles.length < 160; i++) {
                const angle = i * Math.PI / 3;
                particles.push({ x: event.x, y: event.y, vx: Math.cos(angle) * 55, vy: Math.sin(angle) * 55,
                    life: 0.5, color: BREAKER_COLORS[event.ink] });
            }
        }
    }
    function recordInput(action, value) {
        if (!rankedRun) return;
        if (replayInputs.length >= PIXEL_BREAKER_REPLAY_LIMITS.inputs || replaySteps > PIXEL_BREAKER_REPLAY_LIMITS.steps) {
            rankedRun = null; replayInputs = [];
            text(stats['save-status'], 'Du kan fortsætte lokalt. Denne lange omgang kan ikke gemmes på highscore.');
            return;
        }
        replayInputs.push({ step: replaySteps, action, value });
    }
    function syncAxis() {
        const value = axis();
        if (value !== currentAxis) { currentAxis = value; recordInput('axis', value); }
    }
    function setPaddle(center) {
        if (game.status === 'paused' || game.status === 'gameover' || !Number.isFinite(center)) return;
        const value = Math.max(0, Math.min(6000, Math.round(center * 10)));
        const before = game.paddle.x;
        moveBreakerPaddle(game, value / 10);
        if (game.paddle.x !== before) recordInput('paddle', value);
        lastPaddle = value;
    }
    function cancelPending() {
        if (!starting) return;
        generation++; rankedRun = null; starting = false;
        // A user-requested Save may finish while hidden or paused. Only account/restart/dispose invalidate it.
    }
    function ensureLoop() {
        if (game.status === 'running' && visible() && !frame) { previous = null; accumulated = 0; frame = requestAnimationFrame(tick); }
    }
    function launch() {
        if (game.status === 'ready' || game.status === 'serving') {
            recordInput('launch', null); launchPixelBreaker(game); cue('start');
        }
        updateControls(); draw(); ensureLoop(); canvas.focus({ preventScroll: true });
    }
    function prepareRound(run) {
        const center = Math.round((game.paddle.x + game.paddle.width / 2) * 10) / 10;
        const valid = run && typeof run.id === 'string' && run.id.length > 0
            && run.rulesVersion === PIXEL_BREAKER_RULES_VERSION && Number.isInteger(run.seed) && run.seed >= 0 && run.seed <= 0xffffffff;
        rankedRun = valid ? run : null;
        completed = false; lastFeedback = null; lastFailure = null; roundBest = best; lastCueScore = 0; finishedResult = null;
        resultScreen.reset();
        restartPixelBreaker(game, valid ? run.seed : 0);
        replaySteps = 0; replayInputs = []; currentAxis = 0; lastPaddle = 3000; saved = false;
        particles = []; stopLoop(); text(stats['save-status'], '');
        setPaddle(center); syncAxis(); launch();
    }
    async function beginRound() {
        const attempt = ++generation;
        starting = true; saved = false; rankedRun = null; updateControls();
        let run = null;
        try { run = await bridge.invokeMethodAsync('BeginArcadeRun', 'breaker'); } catch { /* Offline play remains available. */ }
        if (disposed || attempt !== generation) return;
        starting = false;
        if (!visible()) { updateControls(); return; }
        prepareRound(run);
    }
    async function saveResult() {
        if (!visible() || !rankedRun || game.status !== 'gameover' || saving || saved || !bridge?.invokeMethodAsync) return;
        const attempt = generation, id = rankedRun.id;
        const replay = { rulesVersion: PIXEL_BREAKER_RULES_VERSION, steps: replaySteps,
            inputs: replayInputs.map(input => ({ ...input })) };
        saving = true; lastFeedback = null; lastFailure = null;
        resultScreen.saving(); updateControls(); text(stats['save-status'], 'Gemmer dit resultat…');
        let feedback = null;
        try { feedback = await bridge.invokeMethodAsync('SaveArcadeRun', 'breaker', id, replay); } catch { /* The same run can safely be retried. */ }
        if (disposed || attempt !== generation || rankedRun?.id !== id) return;
        saving = false;
        saved = feedback?.saved === true;
        if (feedback && typeof feedback.saved === 'boolean') {
            lastFeedback = feedback;
            text(stats['save-status'], feedback.message || (saved ? 'Dit resultat er gemt på fælles highscore.' : 'Resultatet kunne ikke gemmes. Prøv igen.'));
            resultScreen.complete(feedback);
        } else {
            lastFailure = 'Resultatet kunne ikke gemmes. Dit lokale spil er bevaret. Prøv igen.';
            text(stats['save-status'], lastFailure); resultScreen.failed(lastFailure);
        }
        updateControls();
    }
    function tick(time) {
        frame = 0;
        if (!visible()) { pause(); return; }
        if (game.status !== 'running') { previous = null; return; }
        const delta = previous === null ? 0 : Math.max(0, Math.min(time - previous, 250)); previous = time;
        accumulated += delta;
        while (game.status === 'running' && accumulated >= PIXEL_BREAKER_STEP_MS) {
            accumulated -= PIXEL_BREAKER_STEP_MS;
            stepPixelBreaker(game, PIXEL_BREAKER_STEP_MS, currentAxis); replaySteps++; addParticles();
            if (rankedRun && replaySteps > PIXEL_BREAKER_REPLAY_LIMITS.steps) {
                rankedRun = null; replayInputs = [];
                text(stats['save-status'], 'Du kan fortsætte lokalt. Denne lange omgang kan ikke gemmes på highscore.');
            }
            if (game.status !== 'running') { keys.clear(); fingers.clear(); syncAxis(); particles = []; previous = null; accumulated = 0; }
        }
        for (const particle of particles) {
            particle.x += particle.vx * delta / 1000; particle.y += particle.vy * delta / 1000;
            particle.vy += 90 * delta / 1000; particle.life -= delta / 1000;
        }
        particles = particles.filter(particle => particle.life > 0);
        rememberScore(); updateControls(); draw();
        if (game.status === 'running' && visible()) frame = requestAnimationFrame(tick);
    }
    function startOrResume() {
        if (!context || !visible() || starting || game.status === 'gameover') return;
        if (game.status === 'ready') {
            if (bridge?.invokeMethodAsync) { void beginRound(); return; }
            prepareRound(null); return;
        }
        if (game.status === 'paused') resumePixelBreaker(game);
        else if (game.status === 'serving') { launch(); return; }
        updateControls(); draw(); ensureLoop(); canvas.focus({ preventScroll: true });
    }
    function nudge(direction) {
        setPaddle(game.paddle.x + game.paddle.width / 2 + direction * 26); draw();
    }
    function pointerPaddle(event) {
        if (!visible()) return;
        const bounds = canvas.getBoundingClientRect();
        if (bounds.width > 0) setPaddle((event.clientX - bounds.left) / bounds.width * 600);
        draw();
    }
    function actionButton(target) {
        const button = target.closest?.('[data-breaker-action]');
        return button && section.contains(button) ? button : null;
    }
    const listen = (target, name, handler, options = {}) => target?.addEventListener?.(name, handler, { ...options, signal: events.signal });
    listen(section, 'click', event => {
        if (!visible()) return;
        const target = event.target;
        if (target.closest?.('[data-breaker-save]')) void saveResult();
        else if (target.closest?.('[data-breaker-start]')) startOrResume();
        else if (target.closest?.('[data-breaker-pause]')) {
            if (game.status === 'paused') startOrResume(); else pause();
        } else if (target.closest?.('[data-breaker-restart]')) {
            restartRound();
        } else {
            const button = actionButton(target);
            const action = button?.getAttribute('data-breaker-action');
            if (action === 'launch') startOrResume();
            else if (action === 'left' || action === 'right') nudge(action === 'left' ? -1 : 1);
        }
    });
    listen(section, 'keydown', event => {
        if (!visible() || game.status === 'gameover' || event.altKey || event.ctrlKey || event.metaKey
            || event.target.closest?.('input,textarea,select,[contenteditable="true"]')) return;
        const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
        if (['ArrowLeft', 'ArrowRight', 'a', 'd'].includes(key)) {
            event.preventDefault(); keys.add(key); syncAxis();
            if (game.status === 'ready' || game.status === 'serving') nudge(key === 'ArrowLeft' || key === 'a' ? -1 : 1);
        } else if ((key === ' ' || event.code === 'Space') && !event.target.closest?.('button')) {
            event.preventDefault(); if (!event.repeat) startOrResume();
        }
    });
    listen(window, 'keyup', event => { keys.delete(event.key.length === 1 ? event.key.toLowerCase() : event.key); syncAxis(); });
    listen(canvas, 'pointermove', event => {
        if (!visible()) return;
        event.preventDefault(); pointerPaddle(event);
    }, { passive: false });
    listen(canvas, 'pointerdown', event => {
        if (!visible() || event.button > 0) return;
        event.preventDefault(); canvas.focus({ preventScroll: true }); pointerPaddle(event);
        try { canvas.setPointerCapture?.(event.pointerId); } catch { /* A disconnected canvas cannot capture a pointer. */ }
    });
    listen(section, 'pointerdown', event => {
        if (!visible() || event.button > 0) return;
        const button = actionButton(event.target);
        const action = button?.getAttribute('data-breaker-action');
        if (action !== 'left' && action !== 'right') return;
        event.preventDefault(); fingers.set(event.pointerId, action); syncAxis();
        try { button.setPointerCapture?.(event.pointerId); } catch { /* Capture is optional for keyboard-only browsers. */ }
    });
    const release = event => { fingers.delete(event.pointerId); syncAxis(); };
    listen(section, 'pointerup', release); listen(section, 'pointercancel', release); listen(section, 'lostpointercapture', release);
    listen(window, 'blur', pause);
    listen(document, 'visibilitychange', () => { if (document.hidden) pause(); });
    listen(window, 'resize', draw);
    listen(motion, 'change', () => { if (motion.matches) particles = []; draw(); });
    if (typeof ResizeObserver !== 'undefined') { resizer = new ResizeObserver(draw); if (canvas) resizer.observe(canvas); }
    if (typeof MutationObserver !== 'undefined') {
        observer = new MutationObserver(() => { if (!visible()) pause(); });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
        observer.observe(section, { attributes: true, attributeFilter: ['hidden'] });
    }
    const handle = {
        show() {
            if (disposed) return;
            if (game.status === 'running') pause();
            shown = true; best = Math.max(best, readRecord()); updateControls(); draw();
            if (game.status === 'gameover') { renderResult(); return; }
            const focus = game.status === 'paused' ? stats.pause : game.status === 'gameover' ? stats.restart : stats.start;
            if (visible()) focus?.focus({ preventScroll: true });
        },
        hide() { if (disposed) return; shown = false; resultScreen.hide(); pause(); },
        pause,
        accountChanged() {
            if (disposed) return;
            generation++; starting = false; saving = false; saved = false; rankedRun = null; replayInputs = []; replaySteps = 0;
            lastFeedback = { saved: false, localOnly: true, message: 'Kontoen er skiftet. Start et nyt spil for at gemme en highscore.' };
            lastFailure = null; resultScreen.reset();
            pause(); text(stats['save-status'], lastFeedback.message);
            if (completed && visible()) renderResult();
        },
        dispose() {
            if (disposed) return;
            generation++; rankedRun = null; pause(); disposed = true; shown = false; resultScreen.dispose(); events.abort(); resizer?.disconnect(); observer?.disconnect();
            if (canvas?.style) canvas.style.touchAction = originalTouchAction;
            instances.delete(section);
        }
    };
    instances.set(section, handle);
    updateControls();
    return handle;
}
