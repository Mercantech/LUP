const clamp = x => Math.max(0, Math.min(1, x));
const range = (x, a, b) => clamp((x - a) / (b - a));
const easeOut = t => 1 - (1 - t) ** 3;
const smooth = t => t * t * (3 - 2 * t);

// Each interval holds one poster still long enough to read and follow its link.
const stops = [.28, .57, 1];
const position = p => smooth(range(p, .32, .5)) + smooth(range(p, .64, .85));

export function attach(root) {
    const stage = root.querySelector(".stage");
    const intro = root.querySelector(".intro");
    const stories = root.querySelector(".stories");
    const cards = [...root.querySelectorAll("article")];
    const count = root.querySelector(".count span");
    const arrows = root.querySelectorAll("[data-step]");
    const media = matchMedia("(prefers-reduced-motion: no-preference) and (min-height: 640px) and (min-width: 350px)");
    const events = new AbortController();
    const options = { signal: events.signal };
    let frame = 0;
    let active = -1;

    function update() {
        frame = 0;
        if (!media.matches) return;
        const rect = root.getBoundingClientRect();
        const progress = clamp(-rect.top / Math.max(1, rect.height - stage.offsetHeight));
        const sheet = smooth(range(progress, .035, .25));
        const index = position(progress);
        const nearest = Math.round(index);

        stage.style.setProperty("--rise", easeOut(range(progress, 0, .31)));
        stage.style.setProperty("--ink-left", .76 * (1 - easeOut(range(progress, 0, .12))));
        stage.style.setProperty("--sheet", sheet);
        const reading = sheet > .52;
        if (intro.inert !== reading || stories.inert === reading) {
            intro.inert = reading;
            stories.inert = !reading;
        }

        cards.forEach((card, i) => {
            const offset = i - index;
            const distance = clamp(Math.abs(offset));
            const settle = i === cards.length - 1 ? smooth(range(progress, .85, 1)) : 0;
            card.style.setProperty("--offset", offset);
            card.style.setProperty("--scale", 1 - distance * .12 + .04 * settle);
            card.style.setProperty("--angle", (i % 2 ? 2 : -2) * (1 - settle) + offset * 4 + "deg");
            card.style.setProperty("--visibility", 1 - distance * .68);
        });
        if (active === nearest) return;
        active = nearest;
        cards.forEach((card, i) => {
            card.inert = i !== active;
            card.toggleAttribute("data-current", i === active);
        });
        count.textContent = String(active + 1).padStart(2, "0");
        arrows.forEach(button => {
            const next = active + Number(button.dataset.step);
            button.setAttribute("aria-disabled", String(!cards[next]));
        });
    }

    // One scroll pass per painted frame, with native wheel, touch and keyboard scrolling.
    function schedule() {
        if (media.matches && !frame) frame = requestAnimationFrame(update);
    }

    function configure() {
        root.classList.toggle("pinned", media.matches);
        if (media.matches) return update();
        active = -1;
        intro.inert = stories.inert = false;
        cards.forEach(card => { card.inert = false; });
    }

    function go(index, behavior = "smooth") {
        if (index >= cards.length || index < -1) return;
        const rect = root.getBoundingClientRect();
        const fraction = index < 0 ? 0 : stops[index];
        const dy = media.matches ? fraction * (rect.height - stage.offsetHeight)
            : index < 0 ? 0 : stories.offsetTop;
        window.scrollTo({ top: window.scrollY + rect.top + dy, behavior: media.matches ? behavior : "instant" });
    }

    root.addEventListener("click", event => {
        const link = event.target.closest("[data-step], [data-jump]");
        if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        if (link.getAttribute("aria-disabled") === "true") return;
        go(link.hasAttribute("data-step") ? active + Number(link.dataset.step) : Number(link.dataset.jump));
    }, options);
    root.addEventListener("keydown", event => {
        if (!media.matches || stories.inert || event.ctrlKey || event.metaKey || event.altKey) return;
        if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
        event.preventDefault();
        go(active + (event.key === "ArrowRight" ? 1 : -1));
    }, options);
    media.addEventListener("change", configure, options);
    window.addEventListener("scroll", schedule, { ...options, passive: true });
    window.addEventListener("resize", schedule, options);
    configure();
    if (location.hash === "#historier") go(0, "instant");

    return {
        dispose() {
            events.abort();
            cancelAnimationFrame(frame);
        }
    };
}
