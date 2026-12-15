// Use LUP's theme engine without changing the saved preference on a shared browser.
export function mount(month) {
    const theme = window.lupTheme;
    const seasonal = { 1: "newyear", 2: "valentine", 4: "easter", 12: "christmas" };
    const sync = () => {
        let saved = null;
        try { saved = localStorage.getItem("lup-theme"); } catch { /* Optional storage. */ }
        theme.apply(saved ? theme.get() : seasonal[month] ?? theme.get());
    };
    const changed = event => {
        if (event.key === "lup-theme" || event.key === null) sync();
    };
    theme.mount();
    sync();
    window.addEventListener("storage", changed);
    return {
        monthChanged(value) { month = value; sync(); },
        dispose() {
            window.removeEventListener("storage", changed);
            theme.apply(theme.get());
        }
    };
}
