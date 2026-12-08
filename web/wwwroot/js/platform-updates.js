export { open, close } from './modal-dialog.js';

export function watchMore(footer, bridge) {
    if (!footer?.isConnected || !('IntersectionObserver' in window)) return null;

    let requested = null;
    const observer = new IntersectionObserver(entries => {
        if (!footer.isConnected || !entries.some(entry => entry.isIntersecting)) return;
        const { generation, visible } = footer.dataset;
        if (requested === visible) return;
        requested = visible;
        bridge.invokeMethodAsync('ShowMoreOnScroll', Number(generation), Number(visible))
            .catch(() => observer.disconnect());
    }, { rootMargin: '0px 0px 120px' });
    observer.observe(footer);
    return { disconnect: () => observer.disconnect() };
}
