export function watch(manageLink, receiver) {
    const events = new AbortController();
    const options = { signal: events.signal };
    let visitingAuth = false;
    const refresh = () => receiver.invokeMethodAsync("OnReturnToProfile").catch(() => {});
    const onReturn = () => {
        if (visitingAuth && document.visibilityState === "visible" && document.hasFocus()) {
            visitingAuth = false;
            refresh();
        }
    };
    manageLink.addEventListener("click", () => { visitingAuth = true; }, options);
    window.addEventListener("focus", onReturn, options);
    document.addEventListener("visibilitychange", onReturn, options);
    window.addEventListener("pageshow", event => { if (event.persisted) refresh(); }, options);
    return { dispose: () => events.abort() };
}
