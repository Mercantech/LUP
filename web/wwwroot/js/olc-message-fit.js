// Measure the rendered text, including inline emoji and the actual theme font.
// The parent reserves room for the expiry time outside this measured area.
export function observe(space) {
    const text = space.querySelector('.message-text');
    let frame;
    function fit() {
        frame = 0;
        const { width, height } = space.getBoundingClientRect();
        if (!width || !height) return;
        // Older Chromium can round clientWidth down and scrollWidth up for
        // the same fractional grid cell, rejecting every size down to zero.
        const availableWidth = Math.ceil(width);
        // Keep ordinary words intact. Long unbroken strings still need to wrap.
        text.style.overflowWrap = /\S{19}/u.test(text.textContent) ? 'anywhere' : 'normal';
        let low = 0, high = height;
        while (high - low > 0.1) {
            const size = (low + high) / 2;
            text.style.fontSize = size + 'px';
            if (text.getBoundingClientRect().height <= height && text.scrollWidth <= availableWidth)
                low = size;
            else high = size;
        }
        text.style.fontSize = low * Number(space.dataset.scale) / 100 + 'px';
    }
    function schedule() {
        if (!frame) frame = requestAnimationFrame(fit);
    }
    const resize = new ResizeObserver(schedule);
    resize.observe(space);
    const changes = new MutationObserver(schedule);
    changes.observe(space, { childList: true, subtree: true, characterData: true,
        attributes: true, attributeFilter: ['data-scale'] });
    document.fonts.addEventListener('loadingdone', schedule);
    fit();
    return {
        dispose() {
            cancelAnimationFrame(frame);
            resize.disconnect();
            changes.disconnect();
            document.fonts.removeEventListener('loadingdone', schedule);
        }
    };
}
