import {
    CAKE_WORLD_WIDTH, CAKE_LAYER_HEIGHT, createCakeGame, startCakeGame, pauseCakeGame,
    resumeCakeGame, restartCakeGame, stepCakeGame, dropCakeLayer
} from './birthday-cake-engine.js?v=seasonal-birthday-20261207';

const recordKey = 'lup-birthday-cake-best-v1';
const instances = new WeakMap();
const flavors = [
    { body: '#eec48f', cream: '#fff3d5', icing: '#f8a5c1', edge: '#db759e' },
    { body: '#dbb4ef', cream: '#fff8ff', icing: '#ba8bdb', edge: '#9567bd' },
    { body: '#f6df83', cream: '#fff9dc', icing: '#ffeb9e', edge: '#ddbc5a' },
    { body: '#f4c4a0', cream: '#fff4e8', icing: '#f39486', edge: '#d5717e' }
];
function readBest() {
    try { const score = Number(localStorage.getItem(recordKey)); return Number.isSafeInteger(score) && score >= 0 ? score : 0; }
    catch { return 0; }
}

export function mount(root = null) {
    root ??= document.querySelector('[data-birthday-cake-root]');
    if (!root) return { dispose() {}, pause() {}, open() {} };
    if (instances.has(root)) return instances.get(root);
    const node = name => root.querySelector('[data-cake-' + name + ']');
    const dialog = node('dialog'), canvas = node('board'), openButton = node('open'), closeButton = node('close');
    const startButton = node('start'), dropButton = node('drop'), pauseButton = node('pause'), fullscreenButton = node('fullscreen');
    let context = null;
    try { context = canvas?.getContext('2d') || null; } catch { /* The rest of the site remains usable. */ }
    const events = new AbortController(), game = createCakeGame();
    let best = readBest(), shown = false, disposed = false, frame = 0, previous = null, ownsFullscreen = false;
    let observer, resizer, liftingModal = false;
    const active = () => !disposed && shown && dialog?.open && root.isConnected !== false
        && !document.hidden && document.documentElement.dataset.theme === 'birthday';
    const text = (element, value) => { if (element && element.textContent !== value) element.textContent = value; };
    const listen = (target, type, callback, options = {}) => target?.addEventListener?.(type, callback, { ...options, signal: events.signal });

    function update() {
        if (disposed) return;
        text(node('score'), String(game.score)); text(node('layers'), String(game.stacked)); text(node('best'), String(best));
        dropButton.disabled = !context || game.status !== 'running';
        pauseButton.disabled = !context || !['running', 'paused'].includes(game.status);
        startButton.disabled = !context;
        text(pauseButton, game.status === 'paused' ? 'Fortsæt' : 'Pause');
        node('overlay').hidden = game.status === 'running';
        text(startButton, game.status === 'paused' ? 'Fortsæt' : game.status === 'gameover' ? 'Bag en ny kage' : 'Start spillet');
        let title = 'Hvor høj kan din kage blive?', message = 'Læg lagene oven på hinanden. Ram helt præcist for bonus, og pas på kanterne!';
        let status = 'Klar til at stable en fødselsdagskage.';
        if (!context) { title = 'Spillet kunne ikke åbnes'; message = 'Din browser kunne ikke tegne kagen. Prøv at genindlæse siden.'; status = 'Canvas er ikke tilgængelig.'; }
        else if (game.status === 'paused') { title = 'En lille kagepause'; message = 'Kagen venter på dig. Tryk Fortsæt, når du er klar.'; status = 'Spillet holder pause.'; }
        else if (game.status === 'gameover') {
            title = 'Det lag ramte ved siden af!';
            message = 'Du byggede ' + game.stacked + ' lag og fik ' + game.score + ' point. Skal den næste kage være endnu højere?';
            status = 'Runden er slut. Din lokale rekord er ' + best + ' point.';
        } else if (game.status === 'running') {
            status = game.lastDrop?.kind === 'perfect' ? 'Perfekt lag! +' + game.lastDrop.points + ' point'
                : game.lastDrop?.kind === 'stacked' ? 'Godt ramt! Et lag mere på kagen.' : 'Find det rigtige øjeblik. Klik eller tryk mellemrum.';
        }
        text(node('title'), title); text(node('message'), message); text(node('status'), status);
        if (fullscreenButton) {
            fullscreenButton.disabled = typeof root.requestFullscreen !== 'function';
            fullscreenButton.hidden = !!document.fullscreenElement;
        }
    }

    function rounded(x, y, width, height, radius, fill) {
        context.fillStyle = fill;
        if (typeof context.roundRect === 'function') { context.beginPath(); context.roundRect(x, y, width, height, radius); context.fill(); }
        else context.fillRect(x, y, width, height);
    }
    function drawLayer(layer, y) {
        const palette = flavors[layer.flavor % flavors.length], width = layer.width, x = layer.x;
        rounded(x, y + 3, width, CAKE_LAYER_HEIGHT - 2, Math.min(5, width / 4), palette.body);
        context.fillStyle = palette.cream; context.fillRect(x, y + 14, width, 5);
        rounded(x, y, width, 9, Math.min(5, width / 4), palette.icing);
        context.fillStyle = palette.icing;
        for (let at = 5; at < width - 2; at += 12) { context.beginPath(); context.arc(x + at, y + 7, Math.min(3, width / 5), 0, Math.PI * 2); context.fill(); }
        context.fillStyle = palette.edge; context.fillRect(x + 2, y + CAKE_LAYER_HEIGHT - 1, Math.max(0, width - 4), 2);
        const sprinkles = ['#fffdf4', '#b76aa0', '#f0ce54'];
        for (let i = 0; i < Math.min(18, Math.floor(width / 13)); i++) {
            context.strokeStyle = sprinkles[(i + layer.index) % sprinkles.length]; context.lineWidth = 2;
            const at = x + 7 + i * 13, offset = (i + layer.index) % 2;
            context.beginPath(); context.moveTo(at, y + 3 + offset); context.lineTo(at + 3, y + 5 - offset); context.stroke();
        }
    }
    function draw() {
        if (!active() || !context || !canvas) return;
        const bounds = canvas.getBoundingClientRect();
        if (!bounds.width || !bounds.height) return;
        const ratio = Math.min(window.devicePixelRatio || 1, 2);
        const width = Math.max(1, Math.round(bounds.width * ratio)), height = Math.max(1, Math.round(bounds.height * ratio));
        if (canvas.width !== width || canvas.height !== height) { canvas.width = width; canvas.height = height; }
        const scale = width / CAKE_WORLD_WIDTH, worldHeight = height / scale;
        context.setTransform(scale, 0, 0, scale, 0, 0);
        context.fillStyle = '#fff'; context.fillRect(0, 0, CAKE_WORLD_WIDTH, worldHeight);
        const bottom = worldHeight - 40, topY = bottom - game.stacked * CAKE_LAYER_HEIGHT;
        const camera = Math.max(0, 135 - topY);
        rounded(32, bottom + camera + CAKE_LAYER_HEIGHT, 296, 8, 4, '#e8dce7');
        rounded(52, bottom + camera + CAKE_LAYER_HEIGHT - 3, 256, 6, 3, '#f6edf3');
        for (const layer of game.layers) {
            const y = bottom - layer.index * CAKE_LAYER_HEIGHT + camera;
            if (y > -CAKE_LAYER_HEIGHT && y < worldHeight + CAKE_LAYER_HEIGHT) drawLayer(layer, y);
        }
        const top = game.layers[game.layers.length - 1], topPosition = bottom - top.index * CAKE_LAYER_HEIGHT + camera;
        if (game.active) {
            const y = topPosition - CAKE_LAYER_HEIGHT - 48;
            context.strokeStyle = '#e9d8e5'; context.lineWidth = 1; context.setLineDash([3, 5]);
            context.beginPath(); context.moveTo(top.x, y + CAKE_LAYER_HEIGHT + 5); context.lineTo(top.x, topPosition);
            context.moveTo(top.x + top.width, y + CAKE_LAYER_HEIGHT + 5); context.lineTo(top.x + top.width, topPosition); context.stroke(); context.setLineDash([]);
            drawLayer(game.active, y);
        } else {
            const center = top.x + top.width / 2;
            rounded(center - 3, topPosition - 20, 6, 20, 2, '#9d71bd');
            context.fillStyle = '#f2c65a'; context.beginPath(); context.arc(center, topPosition - 25, 4, 0, Math.PI * 2); context.fill();
        }
        for (const piece of game.slices) {
            const y = bottom - piece.index * CAKE_LAYER_HEIGHT + camera + piece.offsetY;
            context.save(); context.translate(piece.x + piece.width / 2, y + 14); context.rotate(piece.direction * piece.age / 550);
            drawLayer({ ...piece, x: -piece.width / 2 }, -14); context.restore();
        }
    }

    function stopLoop() { cancelAnimationFrame(frame); frame = 0; previous = null; }
    function loop(time) {
        frame = 0;
        if (!active()) { pause(); return; }
        const delta = previous === null ? 0 : Math.max(0, Math.min(time - previous, 100)); previous = time;
        if (delta) stepCakeGame(game, delta);
        draw();
        if (game.status === 'running' || game.status === 'gameover' && game.slices.length > 0) frame = requestAnimationFrame(loop);
        else previous = null;
    }
    function ensureLoop() { if (active() && !frame && (game.status === 'running' || game.slices.length)) { previous = null; frame = requestAnimationFrame(loop); } }
    function pause() { if (disposed) return; pauseCakeGame(game); if (game.status === 'gameover') game.slices = []; stopLoop(); update(); draw(); }
    function start() {
        if (!active() || !context) return;
        if (game.status === 'gameover') restartCakeGame(game);
        if (game.status === 'ready') startCakeGame(game); else resumeCakeGame(game);
        stopLoop(); update(); draw(); canvas.focus({ preventScroll: true }); ensureLoop();
    }
    function togglePause() { if (game.status === 'running') pause(); else if (game.status === 'paused') start(); }
    function drop() {
        if (!active() || !context || game.status !== 'running') return;
        dropCakeLayer(game);
        if (game.score > best) { best = game.score; try { localStorage.setItem(recordKey, String(best)); } catch { /* Local play is always available. */ } }
        update(); draw(); ensureLoop();
        if (game.status === 'gameover') startButton.focus({ preventScroll: true });
        else canvas.focus({ preventScroll: true });
    }
    async function requestFullscreen() {
        if (!active() || document.fullscreenElement || typeof root.requestFullscreen !== 'function') return;
        try {
            await root.requestFullscreen();
            if (document.fullscreenElement !== root) return;
            if (shown && !disposed && dialog.open) {
                ownsFullscreen = true;
                // Fullscreen puts the wrapper above an already-open modal in the top layer.
                // Re-show the dialog afterwards; keep its game state and previous focus.
                const focus = document.activeElement;
                liftingModal = true;
                try { dialog.close(); dialog.showModal(); }
                finally { liftingModal = false; }
                if (focus && dialog.contains?.(focus)) focus.focus?.({ preventScroll: true });
            } else if (typeof document.exitFullscreen === 'function') await document.exitFullscreen();
        } catch {
            if (ownsFullscreen && !dialog.open) close();
            // A rejected request leaves the white viewport-filling modal as the fallback.
        }
        update(); draw();
    }
    function releaseFullscreen() {
        const exit = ownsFullscreen && document.fullscreenElement === root;
        ownsFullscreen = false;
        if (exit && typeof document.exitFullscreen === 'function') {
            try { Promise.resolve(document.exitFullscreen()).catch(() => {}); } catch { /* The browser may already have exited. */ }
        }
    }
    function close() {
        shown = false;
        pauseCakeGame(game); if (game.status === 'gameover') game.slices = []; stopLoop();
        if (dialog?.open) dialog.close();
        releaseFullscreen();
        if (!disposed && openButton?.isConnected !== false) openButton?.focus({ preventScroll: true });
    }
    function open() {
        if (disposed || document.documentElement.dataset.theme !== 'birthday') return;
        if (!dialog.open) dialog.showModal();
        shown = true; best = Math.max(best, readBest()); update(); draw(); startButton.focus({ preventScroll: true });
        void requestFullscreen();
    }

    listen(openButton, 'click', open); listen(closeButton, 'click', close);
    listen(startButton, 'click', start); listen(dropButton, 'click', drop); listen(pauseButton, 'click', togglePause);
    listen(fullscreenButton, 'click', () => { void requestFullscreen(); });
    listen(canvas, 'pointerdown', event => { if (event.isPrimary !== false && !(event.button > 0)) { event.preventDefault(); drop(); } });
    listen(dialog, 'keydown', event => {
        if (!active() || event.altKey || event.ctrlKey || event.metaKey || event.target.closest?.('input,textarea,select,[contenteditable="true"]')) return;
        if (event.key === 'Escape') { event.preventDefault(); close(); }
        else if (!event.repeat && event.key.toLowerCase() === 'p') { event.preventDefault(); togglePause(); }
        else if (!event.repeat && (event.key === ' ' || event.code === 'Space') && !event.target.closest?.('button')) {
            event.preventDefault(); if (game.status === 'paused' || game.status === 'ready' || game.status === 'gameover') start(); else drop();
        }
    });
    listen(dialog, 'cancel', event => { event.preventDefault(); close(); });
    listen(dialog, 'close', () => {
        if (liftingModal || dialog.open) return; // Also ignore a queued close event after re-showing the modal.
        shown = false; pauseCakeGame(game); stopLoop(); releaseFullscreen();
    });
    listen(window, 'blur', pause);
    listen(document, 'visibilitychange', () => { if (document.hidden) pause(); else { update(); draw(); } });
    listen(window, 'resize', draw); listen(window, 'popstate', close);
    listen(document, 'fullscreenchange', () => {
        if (ownsFullscreen && document.fullscreenElement !== root) { ownsFullscreen = false; close(); }
        else { update(); draw(); }
    });
    if (typeof ResizeObserver !== 'undefined') { resizer = new ResizeObserver(draw); resizer.observe(canvas); }
    if (typeof MutationObserver !== 'undefined') {
        observer = new MutationObserver(() => { if (document.documentElement.dataset.theme !== 'birthday') close(); });
        observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    }
    update();
    const handle = {
        open, pause,
        dispose() {
            if (disposed) return;
            close(); disposed = true; events.abort(); observer?.disconnect(); resizer?.disconnect(); instances.delete(root);
        }
    };
    instances.set(root, handle);
    return handle;
}
