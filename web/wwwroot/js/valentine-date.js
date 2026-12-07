const instances = new WeakMap();
const sceneTargets = new Set(['[data-valentine-pick]', '[data-valentine-scene]', '[data-valentine-reaction]', '[data-valentine-outcome]']);

/** Native dialog focus and theme lifecycle only; the story lives in Blazor. */
export function mount(root) {
    root ??= document.querySelector('[data-valentine-game]');
    if (!root) return { open() { return false; }, focus() {}, dispose() {} };
    if (instances.has(root)) return instances.get(root);
    const dialog = root.querySelector('[data-valentine-dialog]');
    const launcher = root.querySelector('.valentine-launcher');
    const events = new AbortController();
    let disposed = false, opener = null;
    const themed = () => document.documentElement.dataset.theme === 'valentine';
    const active = () => !disposed && root.isConnected !== false && !document.hidden && themed();
    const focus = selector => {
        if (!active() || !dialog?.open || !sceneTargets.has(selector)) return;
        const target = root.querySelector(selector);
        target?.focus({ preventScroll: true });
        target?.scrollIntoView?.({ block: 'nearest' });
    };
    const close = () => { if (dialog?.open) dialog.close(); };
    root.addEventListener('click', event => {
        if (event.target.closest?.('[data-valentine-close]') || event.target.closest?.('a[href]')) close();
    }, { signal: events.signal });
    dialog?.addEventListener('close', () => {
        if (!active()) return;
        const focusable = element => !!element && element.isConnected !== false && !element.disabled
            && typeof element.focus === 'function' && !['BODY', 'HTML'].includes(element.tagName);
        const target = focusable(opener) ? opener : focusable(launcher) ? launcher : null;
        target?.focus({ preventScroll: true });
    }, { signal: events.signal });
    window.addEventListener('popstate', close, { signal: events.signal });
    window.addEventListener('pagehide', close, { signal: events.signal });
    const observer = new MutationObserver(() => { if (!themed()) close(); });
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    const reference = {
        open() {
            if (!active() || !dialog || typeof dialog.showModal !== 'function') return false;
            if (!dialog.open) {
                // The Blazor launcher may be briefly disabled during lazy import, leaving BODY active.
                opener = launcher || document.activeElement;
                dialog.showModal();
            }
            for (const selector of ['[data-valentine-outcome]', '[data-valentine-reaction]', '[data-valentine-scene]', '[data-valentine-pick]']) {
                if (root.querySelector(selector)) { focus(selector); break; }
            }
            return true;
        },
        focus,
        dispose() {
            if (disposed) return;
            disposed = true;
            events.abort(); observer.disconnect(); close(); opener = null;
            instances.delete(root);
        }
    };
    instances.set(root, reference);
    return reference;
}
