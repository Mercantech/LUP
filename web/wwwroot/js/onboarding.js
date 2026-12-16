import { open } from './modal-dialog.js';

export function showStep(dialog) {
    if (!dialog?.isConnected) return;
    open(dialog);
    dialog.scrollTop = 0;
    dialog.querySelector('.action')?.focus({ preventScroll: true });

    // The router and the dialog can render in the same frame. Measure the new page afterwards.
    const stop = dialog.dataset.stop;
    requestAnimationFrame(() => {
        if (!dialog.open || !dialog.isConnected || dialog.dataset.stop !== stop) return;
        const target = document.querySelector('[data-onboarding="' + CSS.escape(stop) + '"]');
        if (!target) return;
        window.scrollTo({ top: 0, behavior: 'instant' });
        const box = target.getBoundingClientRect();
        const overlap = box.bottom + 20 - dialog.getBoundingClientRect().top;
        if (overlap > 0) window.scrollBy({ top: Math.min(overlap, Math.max(0, box.top - 16)), behavior: 'instant' });
    });
}
