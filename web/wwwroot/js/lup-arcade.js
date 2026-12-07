import {
    createSnakeGame, createSeededRandom, SNAKE_RULES_VERSION, startGame, queueDirection, stepGame,
    pauseGame, resumeGame, restartGame
} from './arcade-snake-engine.js?v=highscore-colors-20261204';
import { mountLogoStack } from './lup-logo-stack.js?v=arcade-finish-20261207';
import { mountPixelBreaker } from './lup-pixel-breaker.js?v=arcade-finish-20261207';
import { mountArcadeResult } from './arcade-result.js?v=arcade-finish-20261207';
import { mountArcadeExperience } from './arcade-experience.js?v=arcade-finish-20261207';

const recordKey = 'lup-arcade-snake-best-v1';
const directions = {
    ArrowUp: 'up', w: 'up', ArrowDown: 'down', s: 'down',
    ArrowLeft: 'left', a: 'left', ArrowRight: 'right', d: 'right'
};

function readRecord() {
    try {
        const score = Number(localStorage.getItem(recordKey));
        return Number.isSafeInteger(score) && score >= 0 ? Math.min(score, 99999) : 0;
    } catch { return 0; }
}

export function mount(root = null, bridge = null) {
    root ??= document.querySelector('[data-arcade-root]');
    const dialog = root.querySelector('[data-arcade-dialog]');
    const chooser = root.querySelector('[data-arcade-chooser]');
    const play = root.querySelector('[data-arcade-play="snake"]');
    const views = {
        snake: play,
        stack: root.querySelector('[data-arcade-play="stack"]'),
        breaker: root.querySelector('[data-arcade-play="breaker"]')
    };
    const rankings = Object.fromEntries(['snake', 'stack', 'breaker']
        .map(id => [id, root.querySelector(`[data-${id}-highscores]`)]));
    const games = { stack: mountLogoStack(root, bridge), breaker: mountPixelBreaker(root, bridge) };
    const experience = mountArcadeExperience(root);
    let lastChosen = 'snake';
    const canvas = root.querySelector('[data-snake-board]');
    const score = root.querySelector('[data-snake-score]');
    const record = root.querySelector('[data-snake-record]');
    const length = root.querySelector('[data-snake-length]');
    const goal = root.querySelector('[data-snake-goal]');
    const matched = root.querySelector('[data-snake-matched]');
    const matchedColors = root.querySelector('[data-snake-colors]');
    const time = root.querySelector('[data-snake-time]');
    const save = root.querySelector('[data-snake-save]');
    const saveStatus = root.querySelector('[data-snake-save-status]');
    const phase = root.querySelector('[data-snake-phase]');
    const progress = root.querySelector('[data-snake-progress]');
    const status = root.querySelector('[data-snake-status]');
    const start = root.querySelector('[data-snake-start]');
    const pause = root.querySelector('[data-snake-pause]');
    const restart = root.querySelector('[data-snake-restart]');
    const context = canvas.getContext('2d');
    const events = new AbortController();
    let game = createSnakeGame({ formation: 'logo' });
    let best = readRecord();
    let disposed = false;
    let frame = 0;
    let previous = 0;
    let accumulated = 0;
    let swipe;
    let rankedRun = null;
    let turns = [];
    let lastDirection = game.direction;
    let attempt = 0;
    let starting = false;
    let saving = false;
    let saved = false;
    let finishShown = false;
    let saveAttempted = false;
    let finishFeedback = null;
    let roundBestAtStart = best;
    const resultView = mountArcadeResult(play, {
        game: 'snake', bridge, onRestart: restartSnake, onRetry: saveRun
    });

    function setText(element, value) {
        if (element.textContent !== value) element.textContent = value;
    }

    function updateControls() {
        setText(score, String(game.score));
        setText(record, String(best));
        setText(length, String(game.snake.length));
        setText(goal, String(game.targetLength));
        setText(matched, `${game.matchedCells} / ${game.targetLength}`);
        setText(matchedColors, `${game.matchedColors} / ${game.targetLength}`);
        const totalSeconds = Math.floor(game.elapsedMs / 1000);
        setText(time, `${Math.floor(totalSeconds / 60)}:${String(totalSeconds % 60).padStart(2, '0')}`);
        setText(phase, game.phase === 'complete' ? 'LUP fuldført' : game.phase === 'forming' ? '2 · Form logoet' : '1 · Voks');
        progress.max = game.targetLength;
        progress.value = game.phase === 'growing' ? game.snake.length : game.matchedColors;
        progress.setAttribute('aria-label', game.phase === 'growing' ? 'Slangens længde' : 'Felter med rigtig farve i logoskabelonen');
        start.hidden = game.status !== 'ready';
        start.disabled = !context || starting;
        setText(start, starting ? 'Starter…' : 'Start spil');
        save.hidden = true;
        save.disabled = saving || saved;
        setText(save, saved ? 'Gemt' : saving ? 'Gemmer…' : 'Gem på highscore');
        pause.hidden = !['running', 'paused'].includes(game.status);
        restart.hidden = game.status === 'ready';
        setText(restart, ['gameover', 'won'].includes(game.status) ? 'Spil igen' : 'Start forfra');
        setText(pause, game.status === 'paused' ? 'Fortsæt' : 'Pause');
        let message = `Start med 3 felter. Spis de gyldne pixels, indtil slangen er ${game.targetLength} felter lang.`;
        if (!context) message = 'Din browser kunne ikke åbne spilbanen.';
        else if (game.status === 'running') message = game.phase === 'forming'
            ? 'Længden passer! Maden er stoppet. Match både formen og farverne i LUP-skabelonen.'
            : `Spillet kører. Saml mad: ${game.targetLength - game.snake.length} felter til den rigtige længde.`;
        else if (game.status === 'paused') message = game.phase === 'forming'
            ? 'Pause. Planlæg din vej ind i logoets farvede felter, og tryk Fortsæt.'
            : 'Pause. Tryk Fortsæt, når du er klar.';
        else if (game.status === 'gameover') message = `Spillet er slut. Du fik ${game.score} point. Prøv igen.`;
        else if (game.status === 'won') message = 'Du formede hele LUP-logoet! Alle 72 felter og farver passer. Du vandt!';
        setText(status, message);
        root.querySelectorAll('[data-snake-direction]').forEach(button => {
            button.disabled = game.status !== 'running';
        });
    }

    function draw() {
        if (disposed || !context || play.hidden || !dialog.open) return;
        const bounds = canvas.getBoundingClientRect();
        if (!bounds.width || !bounds.height) return;
        const ratio = Math.min(window.devicePixelRatio || 1, 2);
        const size = Math.min(bounds.width, bounds.height);
        const pixels = Math.round(size * ratio);
        if (canvas.width !== pixels || canvas.height !== pixels) {
            canvas.width = pixels;
            canvas.height = pixels;
        }
        context.setTransform(ratio, 0, 0, ratio, 0, 0);
        context.imageSmoothingEnabled = false;
        context.fillStyle = '#080d1a';
        context.fillRect(0, 0, size, size);
        const cell = size / game.width;
        context.strokeStyle = '#18243c';
        context.lineWidth = 0.5;
        context.beginPath();
        for (let i = 1; i < game.width; i++) {
            context.moveTo(i * cell, 0);
            context.lineTo(i * cell, size);
            context.moveTo(0, i * cell);
            context.lineTo(size, i * cell);
        }
        context.stroke();
        const colors = { l: '#c39bff', u: '#63e3db', p: '#ffce75' };

        // The uncoloured stencil is a goal, never an obstacle or a prefilled snake.
        for (const target of game.logoTarget) {
            context.fillStyle = game.phase === 'forming' ? '#9da7bb3d' : '#9da7bb24';
            context.fillRect(target.x * cell, target.y * cell, cell, cell);
            context.strokeStyle = game.phase === 'growing' ? '#9da7bb55' : `${colors[target.ink]}99`;
            context.lineWidth = Math.max(0.5, cell / 30);
            context.strokeRect((target.x + 0.04) * cell, (target.y + 0.04) * cell, cell * 0.92, cell * 0.92);
        }

        if (game.food) {
            const x = (game.food.x + 0.5) * cell;
            const y = (game.food.y + 0.5) * cell;
            context.fillStyle = '#ffce75';
            context.fillRect(x - cell * 0.29, y - cell * 0.12, cell * 0.58, cell * 0.24);
            context.fillRect(x - cell * 0.12, y - cell * 0.29, cell * 0.24, cell * 0.58);
        }

        for (let i = game.snake.length - 1; i >= 0; i--) {
            const part = game.snake[i];
            context.fillStyle = colors[part.ink];
            context.fillRect(part.x * cell, part.y * cell, cell, cell);
            context.fillStyle = '#080d1a25';
            context.fillRect(part.x * cell, (part.y + 0.85) * cell, cell, cell * 0.15);
        }
        const head = game.snake[0];
        context.strokeStyle = game.status === 'gameover' ? '#ff8b9b' : '#f2efff';
        context.lineWidth = Math.max(1, cell / 18);
        context.strokeRect((head.x + 0.03) * cell, (head.y + 0.03) * cell, cell * 0.94, cell * 0.94);
        context.fillStyle = '#080d1a';
        const eye = cell * 0.17;
        const horizontal = game.direction === 'left' || game.direction === 'right';
        const lead = game.direction === 'right' || game.direction === 'down' ? 0.62 : 0.21;
        if (horizontal) {
            context.fillRect((head.x + lead) * cell, (head.y + 0.18) * cell, eye, eye);
            context.fillRect((head.x + lead) * cell, (head.y + 0.65) * cell, eye, eye);
        } else {
            context.fillRect((head.x + 0.18) * cell, (head.y + lead) * cell, eye, eye);
            context.fillRect((head.x + 0.65) * cell, (head.y + lead) * cell, eye, eye);
        }
    }

    function stopLoop() {
        cancelAnimationFrame(frame);
        frame = 0;
        previous = 0;
        accumulated = 0;
    }

    function pauseGameView() {
        pauseGame(game);
        stopLoop();
        updateControls();
        draw();
    }

    function tick(time) {
        frame = 0;
        if (disposed) return;
        if (!dialog.open || play.hidden || document.hidden || !root.isConnected
            || document.documentElement.dataset.theme !== 'arcade') {
            pauseGameView();
            return;
        }
        if (previous) accumulated += Math.min(time - previous, 250);
        previous = time;
        while (game.status === 'running' && accumulated >= game.intervalMs) {
            accumulated -= game.intervalMs;
            const direction = game.queuedDirections[0] ?? game.direction;
            if (rankedRun && direction !== lastDirection) turns.push({ step: game.steps, direction });
            lastDirection = direction;
            const scoreBefore = game.score;
            stepGame(game);
            if (game.score > scoreBefore) experience.play('point');
            if (game.steps > 30000) rankedRun = null;
        }
        if (game.score > best) {
            best = game.score;
            try { localStorage.setItem(recordKey, String(best)); } catch { /* The game also works without storage. */ }
        }
        updateControls();
        draw();
        finishGame();
        if (game.status === 'running') frame = requestAnimationFrame(tick);
    }

    function finishSummary() {
        return { score: game.score, durationMs: game.elapsedMs, won: game.status === 'won',
            localBest: game.score > roundBestAtStart };
    }

    function finishGame() {
        if (finishShown || !['gameover', 'won'].includes(game.status)) return;
        finishShown = true;
        resultView.show(finishSummary());
        if (rankedRun && !saveAttempted) {
            saveAttempted = true;
            void saveRun();
        } else {
            finishFeedback = { saved: false, localOnly: true };
            resultView.complete(finishFeedback);
        }
    }

    function restartSnake() {
        stopLoop();
        resultView.reset();
        restartGame(game);
        run();
    }

    function run() {
        if (!context || disposed) return;
        if (game.status === 'ready') {
            void beginGame();
            return;
        }
        if (game.status === 'paused') resumeGame(game);
        else startGame(game);
        stopLoop();
        updateControls();
        draw();
        canvas.focus({ preventScroll: true });
        if (game.status === 'running') frame = requestAnimationFrame(tick);
    }

    async function beginGame() {
        if (starting || disposed) return;
        const revision = ++attempt;
        starting = true;
        rankedRun = null;
        saved = false;
        saving = false;
        finishShown = false;
        saveAttempted = false;
        finishFeedback = null;
        roundBestAtStart = best;
        resultView.reset();
        turns = [];
        setText(saveStatus, '');
        updateControls();
        let candidate = null;
        if (bridge) {
            try { candidate = await bridge.invokeMethodAsync('BeginRankedRun'); } catch { /* Local play remains available. */ }
        }
        if (disposed || revision !== attempt) return;
        starting = false;
        if (!dialog.open || play.hidden || document.hidden || document.documentElement.dataset.theme !== 'arcade'
            || (document.hasFocus && !document.hasFocus())) {
            updateControls();
            return;
        }
        if (candidate?.rulesVersion === SNAKE_RULES_VERSION) rankedRun = candidate;
        game = createSnakeGame({ formation: 'logo', random: rankedRun ? createSeededRandom(rankedRun.seed) : Math.random });
        lastDirection = game.direction;
        startGame(game);
        experience.play('start');
        run();
    }

    function cancelPendingStart() {
        if (!starting) return;
        ++attempt;
        starting = false;
    }

    async function saveRun() {
        if (!rankedRun || saving || saved || !['gameover', 'won'].includes(game.status)) return;
        const revision = attempt;
        saving = true;
        resultView.saving();
        setText(saveStatus, 'Gemmer dit resultat…');
        updateControls();
        try {
            const result = await bridge.invokeMethodAsync('SaveRankedRun', rankedRun.id, {
                rulesVersion: SNAKE_RULES_VERSION, steps: game.steps, turns
            });
            if (disposed || revision !== attempt) return;
            finishFeedback = result && typeof result.saved === 'boolean' ? result
                : { saved: false, message: 'Resultatet kunne ikke gemmes. Prøv igen, når forbindelsen er klar.' };
            saved = finishFeedback.saved === true;
            resultView.complete(finishFeedback);
            setText(saveStatus, saved ? 'Dit resultat er gemt på highscorelisten.' : finishFeedback.message);
        } catch {
            if (!disposed && revision === attempt) {
                finishFeedback = { saved: false, message: 'Forbindelsen blev afbrudt. Prøv at gemme igen.' };
                resultView.complete(finishFeedback);
                setText(saveStatus, finishFeedback.message);
            }
        } finally {
            if (!disposed && revision === attempt) {
                saving = false;
                updateControls();
            }
        }
    }

    function togglePause() {
        if (game.status === 'running') pauseGameView();
        else if (game.status === 'paused') run();
    }

    function close() {
        cancelPendingStart();
        pauseArcade();
        hideGames();
        if (dialog.open) dialog.close();
    }

    function pauseArcade() {
        pauseGameView();
        for (const controller of Object.values(games)) controller.pause();
    }

    function hideGames() {
        resultView.hide();
        for (const controller of Object.values(games)) controller.hide();
    }

    function showChooser() {
        cancelPendingStart();
        pauseArcade();
        hideGames();
        for (const view of Object.values(views)) view.hidden = true;
        chooser.hidden = false;
        for (const ranking of Object.values(rankings)) ranking.hidden = false;
        const cabinet = root.querySelector(`[data-arcade-game="${lastChosen}"]`);
        cabinet.focus({ preventScroll: true });
        cabinet.scrollIntoView({ block: 'nearest' });
    }

    function showGame(id) {
        if (!Object.hasOwn(views, id)) return;
        cancelPendingStart();
        pauseArcade();
        hideGames();
        for (const [gameId, view] of Object.entries(views)) view.hidden = gameId !== id;
        chooser.hidden = true;
        for (const [gameId, ranking] of Object.entries(rankings)) ranking.hidden = gameId !== id;
        lastChosen = id;
        dialog.scrollTop = 0;
        experience.transition(views[id]);
        if (id !== 'snake') {
            games[id].show();
            return;
        }
        updateControls();
        draw();
        if (['gameover', 'won'].includes(game.status)) {
            finishGame();
            resultView.show(finishSummary());
            if (finishFeedback) resultView.complete(finishFeedback);
            else if (saving) resultView.saving();
            return;
        }
        const focus = game.status === 'ready' ? start : game.status === 'paused' ? pause : canvas;
        focus.focus({ preventScroll: true });
    }

    function openHub() {
        if (disposed || document.documentElement.dataset.theme !== 'arcade') return;
        if (!dialog.open) dialog.showModal();
        showChooser();
    }

    root.addEventListener('click', event => {
        const link = event.target.closest('a[href]');
        if (link && root.contains(link)) {
            close();
            return;
        }
        const button = event.target.closest('button');
        if (!button || !root.contains(button) || button.disabled) return;
        if (button.hasAttribute('data-arcade-open')) {
            if (document.documentElement.dataset.theme !== 'arcade') return;
            openHub();
            experience.play('menu');
            if (bridge) void bridge.invokeMethodAsync('RefreshLeaderboard').catch(() => {});
        } else if (button.hasAttribute('data-arcade-close')) close();
        else if (button.hasAttribute('data-arcade-back')) { showChooser(); experience.play('menu'); }
        else if (button.dataset.arcadeGame) { showGame(button.dataset.arcadeGame); experience.play('menu'); }
        else if (button.hasAttribute('data-snake-start')) run();
        else if (button.hasAttribute('data-snake-pause')) togglePause();
        else if (button.hasAttribute('data-snake-restart')) {
            restartSnake();
        } else if (button.hasAttribute('data-snake-save')) void saveRun();
        else if (button.dataset.snakeDirection) queueDirection(game, button.dataset.snakeDirection);
    }, { signal: events.signal });

    root.addEventListener('arcade:cue', event => {
        if (['menu', 'start', 'point', 'record', 'end'].includes(event.detail?.kind))
            experience.play(event.detail.kind);
    }, { signal: events.signal });
    root.addEventListener('arcade:highscores', event => {
        const id = event.detail?.game;
        const ranking = rankings[id];
        if (!ranking || ranking.hidden || !dialog.open) return;
        ranking.open = true;
        ranking.querySelector('summary')?.focus({ preventScroll: true });
        ranking.scrollIntoView({ block: 'start' });
        if (bridge) void bridge.invokeMethodAsync(id === 'snake' ? 'RefreshLeaderboard' : 'RefreshArcadeLeaderboard',
            ...id === 'snake' ? [] : [id]).catch(() => {});
    }, { signal: events.signal });

    dialog.addEventListener('keydown', event => {
        if (play.hidden || event.target.closest('input,textarea,select,[contenteditable="true"]')) return;
        const direction = directions[event.key] || directions[event.key.toLowerCase()];
        if (direction && game.status === 'running') {
            event.preventDefault();
            queueDirection(game, direction);
        } else if (!event.repeat && (event.key.toLowerCase() === 'p' || (event.code === 'Space' && event.target === canvas))) {
            event.preventDefault();
            togglePause();
        }
    }, { signal: events.signal });
    dialog.addEventListener('close', () => { cancelPendingStart(); pauseArcade(); }, { signal: events.signal });
    dialog.addEventListener('cancel', () => { cancelPendingStart(); pauseArcade(); }, { signal: events.signal });
    document.addEventListener('visibilitychange', () => {
        if (document.hidden) { cancelPendingStart(); pauseArcade(); }
    }, { signal: events.signal });
    window.addEventListener('blur', () => { cancelPendingStart(); pauseArcade(); }, { signal: events.signal });
    window.addEventListener('popstate', close, { signal: events.signal });

    canvas.addEventListener('pointerdown', event => {
        if (!event.isPrimary || game.status !== 'running') return;
        swipe = { x: event.clientX, y: event.clientY, id: event.pointerId };
        canvas.setPointerCapture(event.pointerId);
    }, { signal: events.signal });
    canvas.addEventListener('pointerup', event => {
        if (!swipe || event.pointerId !== swipe.id) return;
        const dx = event.clientX - swipe.x;
        const dy = event.clientY - swipe.y;
        swipe = undefined;
        if (Math.max(Math.abs(dx), Math.abs(dy)) < 12) return;
        queueDirection(game, Math.abs(dx) > Math.abs(dy)
            ? dx > 0 ? 'right' : 'left'
            : dy > 0 ? 'down' : 'up');
    }, { signal: events.signal });
    canvas.addEventListener('pointercancel', () => { swipe = undefined; }, { signal: events.signal });

    const themeObserver = new MutationObserver(() => {
        if (document.documentElement.dataset.theme !== 'arcade') close();
    });
    themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    const resizeObserver = new ResizeObserver(draw);
    resizeObserver.observe(canvas);
    updateControls();
    // InvokeAsync<IJSObjectReference> wraps this returned controller in Blazor.
    return {
        openFromLink() { openHub(); },
        accountChanged() {
            if (disposed) return;
            ++attempt;
            starting = false;
            rankedRun = null;
            turns = [];
            saving = false;
            saved = false;
            finishShown = false;
            saveAttempted = false;
            finishFeedback = null;
            resultView.reset();
            setText(saveStatus, '');
            for (const controller of Object.values(games)) controller.accountChanged?.();
            pauseArcade();
        },
        dispose() {
            if (disposed) return;
            ++attempt;
            close();
            disposed = true;
            resultView.dispose();
            experience.dispose();
            for (const controller of Object.values(games)) controller.dispose();
            events.abort();
            resizeObserver.disconnect();
            themeObserver.disconnect();
        }
    };
}
