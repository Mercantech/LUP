export function isOrdinaryPath(path) {
    return !/(^|\/)(editor|edit|login|auth|oauth|callback|present|presentation|preview)(\/|$)/i.test(path)
        && !/\/notebooks?\/[^/]+\/edit(?:\/|$)/i.test(path);
}

export function mount(root, bridge, preview = false, environment = globalThis) {
    const doc = root.ownerDocument || environment.document;
    const win = doc.defaultView || environment.window || environment;
    const board = root.querySelector('[data-easter-board]');
    const open = root.querySelector('[data-easter-open]');
    const close = root.querySelector('[data-easter-close]');
    let disposed = false, active = null, scheduled = false, placed = null;
    let pending = false;
    const listeners = [];
    const on = (target, kind, callback) => {
        target?.addEventListener(kind, callback);
        listeners.push(() => target?.removeEventListener(kind, callback));
    };
    const invoke = async (method, ...args) => {
        if (disposed) return;
        try { return await bridge.invokeMethodAsync(method, ...args); } catch { /* Navigation/disposal can close the bridge. */ }
    };
    function foreignModal() {
        return [...doc.querySelectorAll('dialog[open], [role="dialog"][aria-modal="true"]')]
            .some(dialog => !root.contains(dialog));
    }
    function eligible() {
        return !preview && doc.documentElement.dataset.theme === 'easter'
            && isOrdinaryPath(win.location.pathname) && !doc.fullscreenElement && !foreignModal()
            && !doc.querySelector('[data-easter-exclude], [data-editor-fullscreen="true"], .monaco-editor, .cm-editor, [contenteditable="true"]');
    }
    function positionEgg(force = false) {
        const egg = root.querySelector('[data-easter-egg]');
        if (!egg || !active) return;
        const key = egg.dataset.encounter;
        if (!force && placed === key) return;
        const width = win.innerWidth || 320, height = win.innerHeight || 700;
        const size = width <= 380 ? 48 : 58;
        // Prefer spare space at either edge; avoid covering existing controls and text inputs.
        const positions = [0.38, 0.62, 0.48, 0.74].flatMap(y => [
            { x: 12, y: Math.min(height - 180, Math.max(100, height * y)) },
            { x: width - size - 12, y: Math.min(height - 180, Math.max(100, height * y)) }
        ]);
        const hash = [...String(key)].reduce((sum, char) => sum + char.charCodeAt(0), 0);
        const ordered = positions.slice(hash % positions.length).concat(positions.slice(0, hash % positions.length));
        const blocked = point => {
            const element = doc.elementFromPoint?.(point.x + size / 2, point.y + 35);
            return element && !root.contains(element) && element.closest?.('button,a,input,textarea,select,[contenteditable="true"],video,canvas');
        };
        const point = ordered.find(point => !blocked(point)) || ordered[0];
        egg.style.left = `${Math.max(4, Math.min(width - size - 4, point.x))}px`;
        egg.style.top = `${Math.max(82, point.y)}px`;
        placed = key;
    }
    function sync() {
        scheduled = false;
        if (disposed) return;
        const enabled = eligible();
        root.hidden = !enabled;
        if (!enabled && board?.open) board.close();
        if (enabled !== active) {
            active = enabled;
            void invoke('SetHuntEnvironment', enabled);
        }
        if (enabled) positionEgg();
    }
    function schedule() {
        if (scheduled || disposed) return;
        scheduled = true;
        (environment.queueMicrotask || queueMicrotask)(sync);
    }
    async function refresh() {
        if (disposed || !active || pending || doc.hidden || win.navigator?.onLine === false) return;
        pending = true;
        try { await invoke('RefreshEncounter'); } finally { pending = false; }
    }
    function openBoard() {
        if (active && board && !board.open) board.showModal();
    }
    on(open, 'click', openBoard);
    on(close, 'click', () => board?.close());
    on(win, 'resize', () => positionEgg(true));
    on(win, 'online', () => void refresh());
    on(doc, 'visibilitychange', () => void refresh());
    on(doc, 'fullscreenchange', schedule);
    const Observer = environment.MutationObserver || win.MutationObserver;
    const observer = Observer ? new Observer(schedule) : null;
    observer?.observe(doc.documentElement, { attributes: true, attributeFilter: ['data-theme', 'open', 'aria-modal', 'contenteditable', 'data-easter-exclude', 'data-editor-fullscreen'], childList: true, subtree: true });
    const timer = win.setInterval(refresh, 30000);
    schedule();
    return {
        setPreview(value) { preview = !!value; schedule(); },
        navigationChanged() { placed = null; sync(); if (active) void refresh(); },
        openBoard,
        dispose() {
            if (disposed) return;
            disposed = true;
            observer?.disconnect();
            win.clearInterval(timer);
            listeners.splice(0).forEach(remove => remove());
            if (board?.open) board.close();
            root.hidden = true;
        }
    };
}
