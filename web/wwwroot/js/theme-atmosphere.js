import { mountSeasonalParticles } from './seasonal-particles.js?v=viewport-themes-20261217';
import { mountSeasonalHare } from './seasonal-hare.js?v=hare-roaming-20261208';

const seasonalThemes = new Set(['birthday', 'valentine', 'easter']);
const viewportThemes = new Set(['christmas', 'newyear', 'hacker', 'arcade', 'easter']);

export function isAtmospherePath(path) {
    return !/(^|\/)(?:auth|login|oauth|callback|editor|edit|preview|present|presentation)(?:\/|$)/i.test(path)
        && !/^\/(?:arena|games\/(?:arena|avatar-demo)|spil\/hjem)(?:\/|$)/i.test(path);
}

/** Local decoration only. No account data, requests or shared competition points. */
export function mount(root, options = {}) {
    if (!root) return { refresh() {}, dispose() {} };
    const doc = root.ownerDocument || document;
    const win = doc.defaultView || window;
    const particleFactory = options.particles || mountSeasonalParticles;
    const hareFactory = options.hare || mountSeasonalHare;
    const particleHost = root.querySelector('[data-seasonal-particles]');
    const hareHost = root.querySelector('[data-seasonal-hare]');
    const garlands = root.querySelector('[data-seasonal-garlands]');
    const viewportArt = doc.querySelector('.lup > .app > .lup-viewport-art');
    const enqueue = options.queueMicrotask || win.queueMicrotask?.bind(win) || queueMicrotask;
    const listeners = [];
    let disposed = false, queued = false, printing = false, currentTheme = null;
    let particles = null, hare = null, enabled = false;
    const on = (target, kind, callback) => {
        target?.addEventListener(kind, callback);
        listeners.push(() => target?.removeEventListener(kind, callback));
    };

    function permitted(theme) {
        return (seasonalThemes.has(theme) || Boolean(viewportArt) && viewportThemes.has(theme))
            && !doc.hidden && !printing && !doc.fullscreenElement
            && isAtmospherePath(win.location.pathname)
            && !doc.querySelector('dialog[open], [role="dialog"][aria-modal="true"], .lup-header details[open]')
            && !doc.querySelector('.notion-ide-shell, [data-editor-fullscreen="true"], [data-atmosphere-exclude], [contenteditable="true"], .monaco-editor, .cm-editor');
    }

    function stopControllers() {
        particles?.dispose(); hare?.dispose();
        particles = hare = null;
    }

    function sync() {
        queued = false;
        if (disposed) return;
        const theme = doc.documentElement.dataset.theme;
        if (theme !== currentTheme) {
            stopControllers();
            currentTheme = theme;
            enabled = false;
            if (theme === 'easter') hare = hareFactory(hareHost);
            else if (theme === 'birthday' || theme === 'valentine') particles = particleFactory(particleHost, theme);
            if (garlands) garlands.dataset.activeTheme = seasonalThemes.has(theme) ? theme : '';
        }
        const next = permitted(theme);
        root.hidden = !next;
        if (garlands) garlands.hidden = !next || !seasonalThemes.has(theme);
        if (viewportArt) viewportArt.hidden = !next || !viewportThemes.has(theme);
        if (next !== enabled) {
            enabled = next;
            particles?.setEnabled(next); hare?.setEnabled(next);
        }
    }

    function refresh() {
        if (disposed || queued) return;
        queued = true;
        enqueue(sync);
    }

    const Observer = options.MutationObserver || win.MutationObserver;
    const observer = Observer ? new Observer(records => {
        // Particle births, bursts and hops never restart their own controllers.
        if (records.some(record => !root.contains(record.target))) refresh();
    }) : null;
    observer?.observe(doc.documentElement, {
        attributes:true, attributeFilter:['data-theme', 'open', 'aria-modal', 'contenteditable', 'data-editor-fullscreen', 'data-atmosphere-exclude', 'class'],
        childList:true, subtree:true
    });
    on(doc, 'visibilitychange', refresh);
    on(doc, 'fullscreenchange', refresh);
    on(win, 'popstate', refresh);
    on(win, 'pageshow', refresh);
    on(win, 'beforeprint', () => { printing = true; refresh(); });
    on(win, 'afterprint', () => { printing = false; refresh(); });
    refresh();
    return {
        refresh,
        dispose() {
            if (disposed) return;
            disposed = true;
            observer?.disconnect();
            listeners.splice(0).forEach(remove => remove());
            stopControllers();
            root.hidden = true;
            if (garlands) garlands.hidden = true;
            if (viewportArt) viewportArt.hidden = true;
        }
    };
}
