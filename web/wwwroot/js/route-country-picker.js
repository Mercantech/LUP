export function attach(input, picker) {
    const listeners = new AbortController();
    const scope = input.closest(".daily-route");
    const atlas = scope?.querySelector(".route-atlas");
    const label = input.labels?.[0];
    const viewport = window.visualViewport;
    const revealLabel = () => {
        if (!atlas || !label || document.activeElement !== input || !matchMedia("(max-width: 52rem)").matches) return;
        const overlap = atlas.getBoundingClientRect().bottom + 8 - label.getBoundingClientRect().top;
        if (overlap > 0) window.scrollBy(0, -overlap);
    };
    const mapSize = atlas && new ResizeObserver(() => {
        scope.style.setProperty("--route-sticky-height", atlas.offsetHeight + "px");
    });
    if (mapSize) mapSize.observe(atlas);
    const updateViewport = () => {
        scope.style.setProperty("--route-visible-height", viewport.height + "px");
        scope.style.setProperty("--route-visual-top", Math.max(0, viewport.offsetTop) + "px");
        scope.classList.toggle("route-low-space", viewport.height <= 640);
    };
    if (viewport && scope) {
        viewport.addEventListener("resize", () => {
            updateViewport();
            requestAnimationFrame(revealLabel);
        }, { signal: listeners.signal });
        viewport.addEventListener("scroll", updateViewport, { signal: listeners.signal });
        updateViewport();
    }
    input.addEventListener("keydown", event => {
        if (event.key === "ArrowUp" || event.key === "ArrowDown" ||
            (event.key === "Enter" && input.getAttribute("aria-expanded") === "true")) {
            event.preventDefault();
        }
    }, { signal: listeners.signal });
    input.addEventListener("focus", () => {
        requestAnimationFrame(revealLabel);
        if (input.dataset.hasSelection) requestAnimationFrame(() => {
            if (document.activeElement === input) input.select();
        });
    }, { signal: listeners.signal });
    document.addEventListener("click", event => {
        if (input.getAttribute("aria-expanded") === "true" && !input.closest(".country-picker")?.contains(event.target)) {
            picker.invokeMethodAsync("CloseCountryList");
        }
    }, { signal: listeners.signal });
    return {
        dispose() {
            listeners.abort();
            mapSize?.disconnect();
            scope?.style.removeProperty("--route-visible-height");
            scope?.style.removeProperty("--route-visual-top");
            scope?.style.removeProperty("--route-sticky-height");
            scope?.classList.remove("route-low-space");
        }
    };
}

export function showActive(list, activeId) {
    if (!activeId) {
        list.scrollTop = 0;
        return;
    }
    const option = list.querySelector("#" + CSS.escape(activeId));
    if (!option) return;
    const parent = list.getBoundingClientRect();
    const rect = option.getBoundingClientRect();
    if (rect.top < parent.top) list.scrollTop -= parent.top - rect.top;
    if (rect.bottom > parent.bottom) list.scrollTop += rect.bottom - parent.bottom;
}
