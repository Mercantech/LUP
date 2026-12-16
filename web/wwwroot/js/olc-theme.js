// Normal choices use the shared LUP preference. The monthly override is only for OLC.
export function mount(month, callbacks) {
    const theme = window.lupTheme;
    const seasonal = { 1: "newyear", 2: "valentine", 4: "easter", 12: "christmas" };
    const monthKey = "lup-olc-month";
    const manualKey = "lup-olc-manual-revision";
    const controller = new AbortController();
    const { signal } = controller;
    const menu = () => document.querySelector(".olc-foot .theme-picker[open]");
    let choice, plan, timer, remote = 'local', revision = 0;
    function savedChoice() {
        try {
            if (remote !== 'local' && localStorage.getItem(manualKey) !== String(revision)) return remote;
            if (localStorage.getItem(monthKey) || !localStorage.getItem("lup-theme")) return "month";
        } catch { return remote === 'local' ? "month" : remote; }
        return theme.get();
    }
    function sync() {
        const active = choice === "month" ? seasonal[month] ?? theme.get() : choice;
        theme.apply(active);
        return callbacks.invokeMethodAsync("ThemeChanged", choice, active);
    }
    function closePicker(focus) {
        const picker = menu();
        if (!picker) return;
        picker.open = false;
        if (focus) picker.querySelector("summary").focus();
    }
    // A wall display should always return to the overview after someone walks away.
    function idle() {
        clearTimeout(timer);
        if (plan?.open || menu()) timer = setTimeout(() => {
            closePicker(false);
            plan?.close();
        }, 60000);
    }

    choice = savedChoice();
    theme.mount();
    sync();
    window.addEventListener("storage", event => {
        if (event.key === "lup-theme" || event.key === monthKey || event.key === manualKey || event.key === null) {
            choice = savedChoice();
            sync();
        }
    }, { signal });
    // The global system-theme listener can otherwise replace a seasonal override.
    matchMedia("(prefers-color-scheme: dark)").addEventListener("change", sync, { signal });
    document.addEventListener("click", event => {
        if (!menu()?.contains(event.target)) closePicker(false);
        idle();
    }, { signal });
    document.addEventListener("keydown", event => {
        if (event.key === "Escape") closePicker(true);
        idle();
    }, { signal });
    document.addEventListener("scroll", idle, { signal, capture: true, passive: true });

    return {
        displaySize() {
            // A staged release has its own document before it replaces the visible view.
            if (signal.aborted || document.hidden || window.frameElement?.inert) return null;
            return [window.innerWidth, window.innerHeight];
        },
        monthChanged(value) { month = value; return sync(); },
        remote(value, version) {
            remote = value;
            revision = version;
            choice = savedChoice();
            return sync();
        },
        select(value) {
            choice = value;
            try {
                localStorage.setItem(manualKey, String(revision));
                if (choice === "month") localStorage.setItem(monthKey, "1");
                else localStorage.removeItem(monthKey);
            } catch { /* The choice still works for this session. */ }
            closePicker(true);
            if (choice === "month") return sync();
            theme.set(choice);
            return callbacks.invokeMethodAsync("ThemeChanged", choice, choice);
        },
        showPlan(dialog) {
            plan = dialog;
            plan.addEventListener("close", () => {
                plan = null;
                clearTimeout(timer);
                callbacks.invokeMethodAsync("PlanClosed");
            }, { once: true, signal });
            plan.showModal();
            idle();
        },
        dispose() {
            controller.abort();
            clearTimeout(timer);
            plan?.close();
            theme.apply(theme.get());
        }
    };
}
