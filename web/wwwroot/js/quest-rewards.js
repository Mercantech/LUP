// The wallet has already been credited. Motion is strictly a visual confirmation.
export async function fly(button, gold, xp) {
    const balance = document.querySelector("[data-quest-balance]");
    if (!button?.isConnected || !balance || !Element.prototype.animate ||
        document.hidden || matchMedia("(prefers-reduced-motion: reduce)").matches) return;

    const start = center(button);
    const flights = [];
    for (const [currency, value] of [["gold", gold], ["xp", xp]]) {
        const target = balance.querySelector('[data-reward="' + currency + '"]');
        const icon = target?.querySelector("svg");
        if (!icon || value <= 0) continue;
        const end = center(icon);
        if (end.y < 0 || end.y > innerHeight || end.x < 0 || end.x > innerWidth) continue;
        flights.push(stream(icon, target, currency, start, end, value));
    }
    await Promise.allSettled(flights);
}

function center(element) {
    const box = element.getBoundingClientRect();
    return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

async function stream(icon, target, currency, start, end, value) {
    const isGold = currency === "gold";
    const bend = (isGold ? -1 : 1) * Math.min(innerWidth * .16, 104);
    const duration = Math.min(780, 475 + Math.hypot(end.x - start.x, end.y - start.y) * .32);
    const animations = [];
    for (let i = 0; i < 4; i++) {
        const particle = document.createElement("span");
        particle.dataset.rewardFlight = currency;
        particle.setAttribute("aria-hidden", "true");
        particle.style.cssText = "position:fixed;left:0;top:0;pointer-events:none;z-index:2147483646;display:flex;align-items:center;gap:3px;white-space:nowrap;filter:drop-shadow(0 3px 4px #08163745)";
        const copy = icon.cloneNode(true);
        const size = i === 0 ? 32 : 22 - i * 2;
        copy.style.width = copy.style.height = size + "px";
        particle.append(copy);
        if (i === 0) {
            const amount = document.createElement("b");
            amount.textContent = "+" + value.toLocaleString("da-DK");
            amount.style.cssText = "background:#16233c;padding:2px 6px;border-radius:6px;color:" +
                (isGold ? "#ffdf80" : "#b2e8ff") + ";font:700 14px/1.35 'DM Sans',sans-serif";
            particle.append(amount);
        }
        const frames = Array.from({ length: 25 }, (_, n) => {
            const t = n / 24;
            const arc = 4 * t * (1 - t);
            const x = start.x + (end.x - start.x) * t + (bend + i * 7) * arc;
            const y = start.y + (end.y - start.y) * t - arc * Math.min(start.y * .28, 90);
            const scale = 0.6 + arc * .52;
            return {
                transform: "translate3d(" + (x - size / 2) + "px," + (y - size / 2) + "px,0) scale(" + scale + ")",
                opacity: Math.min(1, t * 10, (1 - t) * 9)
            };
        });
        document.body.append(particle);
        const animation = particle.animate(frames, {
            duration, delay: i * 45 + (isGold ? 0 : 90), easing: "cubic-bezier(.27,.65,.54,1)", fill: "both"
        });
        animations.push(animation.finished.finally(() => particle.remove()));
    }
    await Promise.allSettled(animations);
    if (target.isConnected) target.animate([
        { transform: "scale(1)" }, { transform: "scale(1.2)", offset: .35 }, { transform: "scale(1)" }
    ], { duration: 320, easing: "ease-out" });
}
