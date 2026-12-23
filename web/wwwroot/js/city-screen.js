// The normal game already fills the tab. Only offer browser fullscreen where supported.
export function enableFullscreen(screen, button) {
    if (!screen || !button || !document.fullscreenEnabled || !screen.requestFullscreen) return;
    button.hidden = false;
    screen.addEventListener('fullscreenchange', () => {
        button.ariaLabel = button.title = document.fullscreenElement === screen
            ? 'Afslut fuldskærm' : 'Fuldskærm';
    });
    button.addEventListener('click', async () => {
        try {
            if (document.fullscreenElement === screen) await document.exitFullscreen();
            else await screen.requestFullscreen();
        } catch {
            // Embedded browsers can still deny access after reporting support.
            button.hidden = !document.fullscreenElement;
        }
    });
}
