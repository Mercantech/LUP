export function centerPlan(viewport, roomId) {
    const drawing = viewport?.querySelector("svg");
    if (!drawing) return;

    const room = Array.from(drawing.querySelectorAll("[data-room]"))
        .find(element => element.dataset.room === roomId);
    const target = room?.querySelector("path") ?? drawing;
    const viewportRect = viewport.getBoundingClientRect();
    const rect = target.getBoundingClientRect();

    viewport.scrollTo({
        left: viewport.scrollLeft + rect.left - viewportRect.left + (rect.width - viewport.clientWidth) / 2,
        top: viewport.scrollTop + rect.top - viewportRect.top + (rect.height - viewport.clientHeight) / 2,
        behavior: "instant"
    });
}
