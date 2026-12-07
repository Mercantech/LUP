import {
    createLogoStack, startStack, pauseStack, resumeStack, restartStack,
    moveStack, rotateStack, softDropStack, hardDropStack, stepStack,
    getStackGhostY, STACK_SHAPES, createStackRandom, STACK_RULES_VERSION, STACK_STEP_MS
} from './logo-stack-engine.js?v=arcade-shared-20261204';
import { mountArcadeResult } from './arcade-result.js?v=arcade-finish-20261207';

const recordKey = 'lup-arcade-logo-stack-best-v1';
const colors = { l: '#c39bff', u: '#63e3db', p: '#ffce75' };

function readRecord() {
    try {
        const score = Number(localStorage.getItem(recordKey));
        return Number.isSafeInteger(score) && score >= 0 ? score : 0;
    } catch { return 0; }
}

export function mountLogoStack(root, bridge = null) {
    const section = root.matches('[data-arcade-play="stack"]') ? root : root.querySelector('[data-arcade-play="stack"]');
    const dialog = section.closest('dialog');
    const canvas = section.querySelector('[data-stack-board]');
    const preview = section.querySelector('[data-stack-next-board]');
    const context = canvas.getContext('2d');
    const previewContext = preview?.getContext('2d');
    const start = section.querySelector('[data-stack-start]');
    const pauseButton = section.querySelector('[data-stack-pause]');
    const restart = section.querySelector('[data-stack-restart]');
    const save = section.querySelector('[data-stack-save]');
    const saveStatus = section.querySelector('[data-stack-save-status]');
    const metrics = Object.fromEntries(['score', 'record', 'lines', 'level', 'next', 'status']
        .map(name => [name, section.querySelector(`[data-stack-${name}]`)]));
    let game = createLogoStack();
    const events = new AbortController();
    let best = readRecord();
    let visible = false;
    let disposed = false;
    let frame = 0;
    let previous = 0;
    let accumulated = 0;
    let rankedRun = null;
    let inputs = [];
    let attempt = 0;
    let starting = false;
    let saving = false;
    let saved = false;
    let completed = false;
    let lastFeedback = null;
    let lastFailure = null;
    let roundBest = best;
    let lastCueScore = 0;
    const resultScreen = mountArcadeResult(section, {
        game: 'stack', bridge,
        onRestart: () => restartRound(true),
        onRetry: saveRun
    });

    function setText(element, value) {
        if (element && element.textContent !== value) element.textContent = value;
    }

    function updateControls() {
        setText(metrics.score, String(game.score));
        setText(metrics.record, String(best));
        setText(metrics.lines, String(game.lines));
        setText(metrics.level, String(game.level));
        setText(metrics.next, game.nextKind.toUpperCase());
        start.hidden = game.status !== 'ready';
        start.disabled = !context || starting;
        setText(start, starting ? 'Starter…' : 'Start');
        pauseButton.hidden = !['running', 'paused'].includes(game.status);
        setText(pauseButton, game.status === 'paused' ? 'Fortsæt' : 'Pause');
        restart.hidden = game.status === 'ready';
        setText(restart, game.status === 'gameover' ? 'Ny runde' : 'Start forfra');
        if (save) {
            save.hidden = true;
            save.disabled = saving || saved;
            setText(save, saved ? 'Gemt' : saving ? 'Gemmer…' : 'Gem på highscore');
        }
        section.querySelectorAll('[data-stack-action]').forEach(button => {
            button.disabled = game.status !== 'running';
        });
        let message = 'Byg med L, U og P. Fyld hele rækker, så de forsvinder.';
        if (!context) message = 'Din browser kunne ikke åbne spilbanen.';
        else if (starting) message = 'Gør din runde klar…';
        else if (game.status === 'paused') message = 'Pause. Tryk Fortsæt, når du er klar.';
        else if (game.status === 'gameover') message = `Brikkerne nåede toppen. Du fik ${game.score} point.`;
        else if (game.status === 'running') {
            message = 'En rydning med alle tre farver giver 250 bonuspoint.';
            if (game.lastClear) {
                message = game.lastClear === 1 ? 'Du ryddede en række.' : `Du ryddede ${game.lastClear} rækker.`;
                if (game.lastLogoBonus) message += ' Logo-bonus +250!';
            }
        }
        setText(metrics.status, message);
        finishGame();
    }

    function renderResult() {
        resultScreen.show({ score: game.score, durationMs: game.elapsedMs, level: game.level, localBest: game.score > roundBest });
        if (saving) resultScreen.saving();
        else if (lastFeedback) resultScreen.complete(lastFeedback);
        else if (lastFailure) resultScreen.failed(lastFailure);
    }

    function finishGame() {
        if (game.status !== 'gameover' || completed || disposed) return;
        completed = true;
        renderResult();
        if (rankedRun && bridge?.invokeMethodAsync) void saveRun();
        else {
            lastFeedback = { saved: false, localOnly: true, message: 'Denne runde er gemt lokalt.' };
            resultScreen.complete(lastFeedback);
        }
    }

    function restartRound(immediate = false) {
        ++attempt;
        starting = false; rankedRun = null; saving = false; saved = false;
        completed = false; lastFeedback = null; lastFailure = null; inputs = []; lastCueScore = 0;
        setText(saveStatus, '');
        resultScreen.reset();
        stopLoop(); restartStack(game); updateControls(); draw();
        if (immediate) run();
        else start.focus({ preventScroll: true });
    }

    function isActive() {
        return visible && !disposed && section.isConnected && !section.hidden && dialog.open
            && !document.hidden && document.documentElement.dataset.theme === 'arcade';
    }

    function sizeCanvas(element, drawing) {
        const bounds = element.getBoundingClientRect();
        if (!bounds.width || !bounds.height) return null;
        const ratio = Math.min(window.devicePixelRatio || 1, 2);
        const width = Math.round(bounds.width * ratio);
        const height = Math.round(bounds.height * ratio);
        if (element.width !== width || element.height !== height) {
            element.width = width;
            element.height = height;
        }
        drawing.setTransform(ratio, 0, 0, ratio, 0, 0);
        drawing.imageSmoothingEnabled = false;
        drawing.fillStyle = '#080d1a';
        drawing.fillRect(0, 0, bounds.width, bounds.height);
        return bounds;
    }

    function drawCell(drawing, x, y, cell, kind) {
        drawing.fillStyle = colors[kind];
        drawing.fillRect(x + 1, y + 1, Math.max(1, cell - 2), Math.max(1, cell - 2));
        drawing.fillStyle = '#ffffff35';
        drawing.fillRect(x + 1, y + 1, Math.max(1, cell - 2), Math.max(1, cell * 0.1));
        drawing.fillStyle = '#080d1a45';
        drawing.fillRect(x + 1, y + cell * 0.8, Math.max(1, cell - 2), Math.max(1, cell * 0.15));
    }

    function drawPreview() {
        if (!preview || !previewContext) return;
        const bounds = sizeCanvas(preview, previewContext);
        if (!bounds) return;
        const cells = STACK_SHAPES[game.nextKind];
        const width = Math.max(...cells.map(cell => cell.x)) + 1;
        const height = Math.max(...cells.map(cell => cell.y)) + 1;
        const size = Math.min((bounds.width - 12) / width, (bounds.height - 12) / height, 24);
        const left = (bounds.width - width * size) / 2;
        const top = (bounds.height - height * size) / 2;
        for (const cell of cells) drawCell(previewContext, left + cell.x * size, top + cell.y * size, size, game.nextKind);
    }

    function draw() {
        if (!isActive() || !context) return;
        const bounds = sizeCanvas(canvas, context);
        if (!bounds) return;
        const cell = Math.min(bounds.width / game.width, bounds.height / game.height);
        const left = (bounds.width - game.width * cell) / 2;
        const top = (bounds.height - game.height * cell) / 2;
        context.strokeStyle = '#18243c';
        context.lineWidth = 0.5;
        context.beginPath();
        for (let x = 0; x <= game.width; x++) {
            context.moveTo(left + x * cell, top);
            context.lineTo(left + x * cell, top + game.height * cell);
        }
        for (let y = 0; y <= game.height; y++) {
            context.moveTo(left, top + y * cell);
            context.lineTo(left + game.width * cell, top + y * cell);
        }
        context.stroke();
        for (let y = 0; y < game.height; y++) {
            for (let x = 0; x < game.width; x++) {
                const kind = game.board[y][x];
                if (kind) drawCell(context, left + x * cell, top + y * cell, cell, kind);
            }
        }
        if (game.status !== 'gameover') {
            const ghostY = getStackGhostY(game);
            context.strokeStyle = colors[game.active.kind];
            context.globalAlpha = 0.45;
            context.lineWidth = Math.max(1, cell / 14);
            for (const part of game.active.cells) {
                const y = ghostY + part.y;
                if (y >= 0) context.strokeRect(left + (game.active.x + part.x) * cell + 2, top + y * cell + 2, cell - 4, cell - 4);
            }
            context.globalAlpha = 1;
        }
        for (const part of game.active.cells) {
            const y = game.active.y + part.y;
            if (y >= 0) drawCell(context, left + (game.active.x + part.x) * cell, top + y * cell, cell, game.active.kind);
        }
        drawPreview();
    }

    function cue(kind) {
        if (typeof CustomEvent === 'function') section.dispatchEvent(new CustomEvent('arcade:cue', { bubbles: true, detail: { kind } }));
    }

    function rememberScore() {
        if (game.score > lastCueScore) cue('point');
        lastCueScore = game.score;
        if (game.score <= best) return;
        best = game.score;
        try { localStorage.setItem(recordKey, String(best)); } catch { /* Local play remains available. */ }
    }

    function stopLoop() {
        cancelAnimationFrame(frame);
        frame = 0;
        previous = 0;
        accumulated = 0;
    }

    function pause() {
        cancelPendingStart();
        pauseStack(game);
        stopLoop();
        updateControls();
        draw();
    }

    function tick(time) {
        frame = 0;
        if (!isActive()) {
            pause();
            return;
        }
        if (previous) accumulated += Math.min(time - previous, 250);
        previous = time;
        while (game.status === 'running' && accumulated >= STACK_STEP_MS) {
            accumulated -= STACK_STEP_MS;
            stepStack(game);
            if (game.steps > 180000) rankedRun = null;
        }
        rememberScore();
        updateControls();
        draw();
        if (game.status === 'running') frame = requestAnimationFrame(tick);
    }

    function run() {
        if (!isActive() || !context) return;
        if (game.status === 'ready') {
            void beginGame();
            return;
        }
        if (game.status === 'paused') resumeStack(game);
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
        inputs = [];
        saved = false;
        saving = false;
        setText(saveStatus, '');
        completed = false; lastFeedback = null; lastFailure = null; lastCueScore = 0;
        resultScreen.reset();
        updateControls();
        let candidate = null;
        if (bridge) {
            try { candidate = await bridge.invokeMethodAsync('BeginArcadeRun', 'stack'); } catch { /* Local play remains available. */ }
        }
        if (disposed || revision !== attempt) return;
        starting = false;
        if (!isActive() || (document.hasFocus && !document.hasFocus())) {
            updateControls();
            return;
        }
        if (candidate?.rulesVersion === STACK_RULES_VERSION && candidate.id
            && Number.isInteger(candidate.seed) && candidate.seed >= 0 && candidate.seed <= 0xffffffff) rankedRun = candidate;
        roundBest = best;
        game = createLogoStack({ random: rankedRun ? createStackRandom(rankedRun.seed) : Math.random });
        startStack(game);
        cue('start');
        run();
    }

    function cancelPendingStart() {
        if (!starting) return;
        ++attempt;
        starting = false;
    }

    async function saveRun() {
        if (!isActive() || !rankedRun || saving || saved || game.status !== 'gameover') return;
        const revision = attempt;
        const runId = rankedRun.id;
        saving = true; lastFeedback = null; lastFailure = null;
        setText(saveStatus, 'Gemmer dit resultat…');
        resultScreen.saving(); updateControls();
        try {
            const feedback = await bridge.invokeMethodAsync('SaveArcadeRun', 'stack', runId, {
                rulesVersion: STACK_RULES_VERSION, steps: game.steps, inputs: inputs.map(input => ({ ...input }))
            });
            if (disposed || revision !== attempt || rankedRun?.id !== runId) return;
            saved = feedback?.saved === true;
            if (feedback && typeof feedback.saved === 'boolean') {
                lastFeedback = feedback;
                setText(saveStatus, feedback.message || (saved ? 'Dit resultat er gemt på highscorelisten.' : 'Resultatet kunne ikke gemmes. Prøv igen.'));
                resultScreen.complete(feedback);
            } else {
                lastFailure = 'Resultatet kunne ikke gemmes. Dit lokale spil er bevaret. Prøv igen.';
                setText(saveStatus, lastFailure); resultScreen.failed(lastFailure);
            }
        } catch {
            if (!disposed && revision === attempt && rankedRun?.id === runId) {
                lastFailure = 'Forbindelsen blev afbrudt. Prøv at gemme igen.';
                setText(saveStatus, lastFailure); resultScreen.failed(lastFailure);
            }
        } finally {
            if (!disposed && revision === attempt) { saving = false; updateControls(); }
        }
    }

    function togglePause() {
        if (game.status === 'running') pause();
        else if (game.status === 'paused') run();
    }

    function perform(action) {
        if (!isActive() || game.status !== 'running') return;
        if (!['left', 'right', 'rotate', 'down', 'drop'].includes(action)) return;
        if (rankedRun) {
            if (inputs.length >= 50000) { rankedRun = null; inputs = []; }
            else inputs.push({ step: game.steps, action });
        }
        switch (action) {
            case 'left': moveStack(game, -1); break;
            case 'right': moveStack(game, 1); break;
            case 'rotate': rotateStack(game); break;
            case 'down': softDropStack(game); break;
            case 'drop': hardDropStack(game); break;
            default: return;
        }
        if (game.status !== 'running') stopLoop();
        rememberScore();
        updateControls();
        draw();
        if (game.status === 'running') canvas.focus({ preventScroll: true });
    }

    section.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (!button || !section.contains(button) || button.disabled || !isActive()) return;
        if (button.hasAttribute('data-stack-start')) run();
        else if (button.hasAttribute('data-stack-pause')) togglePause();
        else if (button.hasAttribute('data-stack-save')) void saveRun();
        else if (button.hasAttribute('data-stack-restart')) {
            restartRound();
        } else if (button.dataset.stackAction) perform(button.dataset.stackAction);
    }, { signal: events.signal });

    section.addEventListener('keydown', event => {
        if (!isActive() || event.altKey || event.ctrlKey || event.metaKey
            || event.target.closest('input,textarea,select,[contenteditable="true"]')) return;
        if (event.key.toLowerCase() === 'p' && !event.repeat && ['running', 'paused'].includes(game.status)) {
            event.preventDefault();
            togglePause();
            return;
        }
        if (game.status !== 'running') return;
        const actions = { ArrowLeft: 'left', ArrowRight: 'right', ArrowDown: 'down', ArrowUp: 'rotate', x: 'rotate', X: 'rotate' };
        let action = actions[event.key];
        if (event.code === 'Space' && event.target === canvas) action = 'drop';
        if (!action || (event.repeat && (action === 'rotate' || action === 'drop'))) return;
        event.preventDefault();
        perform(action);
    }, { signal: events.signal });

    dialog.addEventListener('close', pause, { signal: events.signal });
    dialog.addEventListener('cancel', pause, { signal: events.signal });
    document.addEventListener('visibilitychange', () => { if (document.hidden) pause(); }, { signal: events.signal });
    window.addEventListener('blur', pause, { signal: events.signal });
    const themeObserver = new MutationObserver(() => {
        if (document.documentElement.dataset.theme !== 'arcade') pause();
    });
    themeObserver.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    const resizeObserver = new ResizeObserver(draw);
    resizeObserver.observe(canvas);
    if (preview) resizeObserver.observe(preview);
    updateControls();

    return {
        show() {
            if (disposed) return;
            visible = true;
            updateControls();
            draw();
            if (game.status === 'gameover') { renderResult(); return; }
            const focus = game.status === 'ready' ? start : game.status === 'paused' ? pauseButton : restart;
            focus.focus({ preventScroll: true });
        },
        hide() {
            visible = false;
            resultScreen.hide();
            pause();
        },
        pause,
        accountChanged() {
            ++attempt;
            starting = false;
            rankedRun = null;
            saving = false;
            saved = false;
            inputs = [];
            lastFeedback = { saved: false, localOnly: true, message: 'Kontoen er skiftet. Start et nyt spil for at gemme en highscore.' };
            lastFailure = null;
            resultScreen.reset();
            setText(saveStatus, lastFeedback.message);
            pause();
            if (completed && isActive()) renderResult();
        },
        dispose() {
            if (disposed) return;
            visible = false;
            pause();
            disposed = true;
            resultScreen.dispose();
            events.abort();
            themeObserver.disconnect();
            resizeObserver.disconnect();
        }
    };
}
