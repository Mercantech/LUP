// The same placement rules run in .NET for mouse, touch, keyboard and number fields.
export function attach(grid, callbacks) {
    const controller = new AbortController();
    const { signal } = controller;
    let active;

    function send(event, phase) {
        const drag = active;
        if (!drag || (event && event.pointerId !== drag.id)) return;
        const dx = event ? Math.round((event.clientX - drag.x) / drag.stepX) : 0;
        const dy = event ? Math.round((event.clientY - drag.y) / drag.stepY) : 0;
        if (phase === 'move') {
            if (dx === drag.dx && dy === drag.dy) return;
            drag.dx = dx;
            drag.dy = dy;
        } else {
            active = null;
            if (drag.handle.hasPointerCapture(drag.id)) drag.handle.releasePointerCapture(drag.id);
        }
        callbacks.invokeMethodAsync('Drag', drag.panel, dx, dy, drag.resize, phase);
    }

    grid.addEventListener('pointerdown', event => {
        const handle = event.target.closest('button[data-index]');
        if (active || !handle || handle.disabled || event.button !== 0 || !event.isPrimary) return;
        const bounds = grid.getBoundingClientRect();
        const style = getComputedStyle(grid);
        event.preventDefault();
        handle.focus({ preventScroll: true });
        handle.setPointerCapture(event.pointerId);
        active = {
            handle, id: event.pointerId, panel: Number(handle.dataset.index),
            x: event.clientX, y: event.clientY, dx: 0, dy: 0,
            resize: handle.classList.contains('resize'),
            stepX: (bounds.width + parseFloat(style.columnGap)) / 12,
            stepY: (bounds.height + parseFloat(style.rowGap)) / 12
        };
    }, { signal });
    grid.addEventListener('pointermove', e => send(e, 'move'), { signal });
    grid.addEventListener('pointerup', e => send(e, 'end'), { signal });
    grid.addEventListener('lostpointercapture', e => send(e, 'cancel'), { signal });
    grid.addEventListener('pointercancel', e => send(e, 'cancel'), { signal });
    grid.addEventListener('keydown', e => {
        if (e.key.startsWith('Arrow')) e.preventDefault();
        if (e.key === 'Escape') send(null, 'cancel');
    }, { signal });
    window.addEventListener('blur', () => send(null, 'cancel'), { signal });
    return { dispose() { controller.abort(); active = null; } };
}
