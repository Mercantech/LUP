import { pilotEyes } from "./lupp-eyes.js?v=af4e994b";

// The playhead holds on each destination. All layers share these four camera moves.
const stops = [0, .246, .508, .768, 1];
const windows = [
    [.151, .204, .305, .366],
    [.410, .464, .561, .620],
    [.671, .726, .825, .879]
];
const clamp = t => Math.max(0, Math.min(1, t));
const range = (x, a, b) => clamp((x - a) / (b - a));
const ease = t => t * t * (3 - 2 * t);
const ramp = (x, a, b) => ease(range(x, a, b));
const lerp = (a, b, t) => a + (b - a) * t;
const set = (node, x, y, scale = 1, deg = 0) => {
    node.style.transform = `translate3d(${x}px,${y}px,0) translate(-50%,-50%) rotate(${deg}deg) scale(${scale})`;
};
const cardAmount = (u, [a,b,c,d]) => ramp(u,a,b) * (1 - ramp(u,c,d));
const playhead = u => ramp(u, .018, .19) + ramp(u, .322, .453)
    + ramp(u, .58, .714) + ramp(u, .84, .962);

// Normalised focal points, banking angle and distance from camera.
// The return flight sweeps back out to the opening composition.
const wide = [
    [.732,.49,1,1], [.49,.53,.74,-14], [.562,.197,.235,10],
    [.46,.69,.34,-12], [.125,.265,.255,17],
    [.47,.33,.32,19], [.865,.71,.29,5],
    [.49,.54,.73,-18], [.732,.49,1,1]
];
const tall = [
    [.5,.688,1,0], [.51,.467,.75,-15], [.178,.31,.29,9],
    [.51,.28,.52,-14], [.83,.215,.30,14],
    [.49,.28,.54,-4], [.18,.235,.30,9],
    [.5,.44,.72,-17], [.5,.665,1,0]
];
function focalAt(t, path) {
    const i = Math.min(7, Math.floor(t * 2));
    const k = t * 2 - i;
    // Cubic interpolation through the intermediate fly-bys.
    return path[i].map((a,j) => {
        const b = path[i+1][j];
        const from = (b - path[Math.max(0,i-1)][j]) / 2;
        const to = (path[Math.min(8,i+2)][j] - a) / 2;
        return lerp(a,b,ease(k)) + k * (1-k) * ((1-k) * from - k * to);
    });
}

function chime(context, index) {
    if (!context || context.state === "closed") return;
    const start = context.currentTime;
    const notes = [392, 440, 523.25, 587.33, 659.25];
    [1, 1.5, 2].forEach((ratio, i) => {
        const at = start + i * .095;
        const oscillator = context.createOscillator();
        const volume = context.createGain();
        oscillator.frequency.value = notes[index] * ratio;
        volume.gain.setValueAtTime(0, at);
        volume.gain.linearRampToValueAtTime(.052 / (i + 1), at + .022);
        volume.gain.exponentialRampToValueAtTime(.0001, at + .95);
        oscillator.connect(volume).connect(context.destination);
        oscillator.start(at);
        oscillator.stop(at + 1);
    });
}

export function attach(root) {
    const one = selector => root.querySelector(selector);
    const all = selector => [...root.querySelectorAll(selector)];
    const runway = one(".runway"), stage = one(".stage");
    const pilot = one(".pilot"), wind = one(".wind"), route = one(".flightpath");
    const gaze = pilotEyes(pilot);
    const trail = route.querySelector("path");
    const intro = one(".copy"), lines = all(".copy h1 > span, .copy p, .copy .pill");
    const landing = one(".landing"), finalLine = one(".landing h2 span");
    const legs = all(".leg").map(el => ({
        el, ticket: el.querySelector(".ticket"), island: el.querySelector(".island"),
        text: [...el.querySelectorAll(".ticket > *")]
    }));
    const sections = [one(".opening"), ...legs.map(leg => leg.el), landing];
    const controls = all("[data-step]"), points = all(".track button, nav a");
    const track = one(".track"), sound = one(".audio");
    const horizon = one(".horizon"), sunset = one(".sundown"), night = one(".night"), stars = one(".stars");
    const balloon = one(".balloon"), near = all(".near"), clouds = all(".cloud");
    const motion = matchMedia("(prefers-reduced-motion: no-preference) and (min-height: 640px) and (min-width: 350px)");
    const portrait = matchMedia("(max-aspect-ratio: 1/1), (max-width: 760px)");
    const hover = matchMedia("(hover: hover)");
    const events = new AbortController();
    const options = {signal: events.signal};
    let frame = 0, current = -1, heard = -1, audio = null;
    let dx = 0, dy = 0, mx = 0, my = 0;
    let width, height, span, small, pilotWidth, sizes, initial = true;

    function rail(u) {
        const slot = stops.findIndex(s => s >= u);
        const part = Math.max(0, slot - 1);
        const position = part + range(u, stops[part], stops[part + 1]);
        track.style.setProperty("--progress", position / 4);
        const active = Math.round(position);
        if (active !== current) {
            current = active;
            points.forEach(el => {
                if (el.dataset.go === sections[active].id) el.setAttribute("aria-current", "step");
                else el.removeAttribute("aria-current");
            });
            controls.forEach(btn => btn.setAttribute("aria-disabled", String(!sections[active + Number(btn.dataset.step)])));
        }
        if (heard !== active && Math.abs(position - active) < .21) {
            heard = active;
            chime(audio, active);
        }
    }

    function scenery(t) {
        const dusk = ramp(t, 1, 1.94) * (1-ramp(t, 3.27, 4));
        const dark = ramp(t, 2, 2.92) * (1-ramp(t, 3.05, 3.89));
        root.classList.toggle("dark", dark > .65);
        sunset.style.opacity = .81 * dusk;
        night.style.opacity = dark;
        stars.style.opacity = dark;
        stars.style.transform = `translateY(${-t * 4}%)`;
        const dive = Math.sin(t * Math.PI);
        horizon.style.transform = `scale(${1.08 + .1*dive*dive}) translate(${-mx*.6 + 3*Math.sin(t*1.57)}%,${-my*.5 + 2*dive}%)`;
        balloon.style.transform = `translate(-50%,-50%) translate3d(${-width*t*.3 - mx*12}px,${height*t*-.145 - my*9}px,0) rotate(${-7+8*t}deg)`;
        clouds.forEach((cloud,i) => {
            const x = Math.sin(t * Math.PI / 2) * [14, -12, 9][i] - (i+1)*mx;
            const y = dive * [14, 23, -26][i] + Math.sin(t*4.71)*13 - (i+1)*my;
            cloud.style.transform = `translate(-50%,-50%) translate3d(${x}vw,${y}svh,0) scale(${1 + .21*dive})`;
            cloud.style.opacity = (i === 0 ? .8 : 1) * (1 - dark*.81);
        });
        near.forEach((el,i) => {
            const rush = Math.pow(Math.sin(Math.PI * t), 2);
            const side = i ? -1 : 1;
            const lift = rush * (42 + side * 18 * Math.sin(t * Math.PI));
            el.style.transform = `translate(-50%,-50%) translate3d(${mx*21 + width*.094*rush*side}px,${my*14 - height*lift*.01}px,0) scale(${1 + rush*.42})`;
            el.style.opacity = (1 - .63*dark) * (1 - .11*rush);
        });
    }

    function update() {
        frame = 0;
        if (!motion.matches) return;
        const u = clamp(-runway.getBoundingClientRect().top / span);
        gaze.paint();
        const t = playhead(u);
        mx = lerp(mx, dx, .115);
        my = lerp(my, dy, .115);
        scenery(t);
        rail(u);
        const [x,y,z,angle] = focalAt(t, small ? tall : wide);
        const px = width * x + mx*17, py = height * y + my*11;
        set(pilot, px, py, z, angle + mx*2.7 + my*1.7);
        wind.style.opacity = clamp(2*z-1);
        // Keep the dashed loop attached to the wings as the plane crosses the frame.
        const tailX = px + pilotWidth*z*.23, tailY = py + pilotWidth*z*.05;
        const r = Math.min(width * .38, height * .49) * (.54 + z*.46);
        const sweep = ramp(z,.72,1);
        const v = lerp(-1,1,sweep)*r;
        const bend = lerp(.63, -.13, sweep)*r;
        const loopX = tailX + bend;
        const loopY = tailY + .47*v;
        trail.setAttribute("d", `M${tailX} ${tailY} Q${tailX + 1.4*bend} ${tailY+.13*v} ${loopX} ${loopY}
            c${-.27*r} ${.34*v} ${-.33*r} ${-.19*v} ${-.08*r} ${-.09*v}
            S${loopX+.23*r} ${loopY+.26*v} ${loopX+.85*r} ${loopY+.03*v}`);
        trail.style.strokeDashoffset = -t*480;
        route.style.stroke = t > 2.6 && t < 3.5 ? "#fffcf3" : "";
        const exit = ramp(u, .012, .13);
        intro.inert = exit > .58;
        intro.style.visibility = exit === 1 ? "hidden" : "";
        lines.forEach((line,i) => {
            const k = clamp((exit - i*.085)/.745);
            line.style.opacity = 1-k;
            line.style.transform = `translateY(${-k * 45}px)`;
            line.style.filter = k > .015 && k < .99 ? `blur(${k*9}px)` : "";
        });

        legs.forEach(({ticket, island, text},i) => {
            const e = cardAmount(u, windows[i]);
            const hold = range(u, windows[i][0], windows[i][3]);
            const side = i === 1 ? 1 : -1;
            const delta = t - i - 1;
            const distance = Math.abs(delta);
            const show = distance < .99;
            island.style.visibility = show ? "" : "hidden";
            if (show) {
                const drift = (hold - .5) * e;
                const scale = 1 - .86 * distance + .066*drift;
                const fx = .5 - side*(.07 + .157*e) - delta * .46;
                const fy = .5 + (-.06 * e + .1) * -side * delta;
                // Narrow the view beside the ticket, or above it on a phone.
                const {top, room, size} = sizes[i];
                const zoom = small ? Math.min(1, room / size) : 1;
                const cx = small ? .5 - delta*.39 : fx;
                const cy = small ? lerp(height*.52, top + room/2, e) + height*delta*.28 : height*fy;
                set(island, width*cx + mx*9, cy + my*6, scale*lerp(1,zoom,e), delta * 22 + drift*3);
                island.style.opacity = 1-ramp(distance,.48,.96);
            }
            ticket.inert = e < .8;
            ticket.style.visibility = e > .001 ? "" : "hidden";
            if (e > 0) {
                ticket.style.opacity = ramp(e, .08, .68);
                const off = (1-e)*135;
                ticket.style.transform = small ? `translateY(${off}%)` : `translateX(${off*side}%) rotate(${side*off*.075}deg)`;
                text.forEach((item,j) => {
                    const k = clamp((e - j*.085)/.74);
                    item.style.transform = `translateY(${(1-k)*23}px)`;
                    item.style.opacity = k;
                });
            }
        });
        const end = ramp(u,.91,.975);
        landing.style.visibility = end ? "" : "hidden";
        landing.inert = end < .75;
        landing.style.opacity = end;
        finalLine.style.transform = `translateY(${(1-end)*107}%)`;
        if (Math.abs(mx-dx) + Math.abs(my-dy) > .003) schedule();
    }

    function schedule() {
        if (motion.matches && !frame) frame = requestAnimationFrame(update);
    }

    function configure() {
        const wasFlying = root.classList.contains("flying");
        const switching = !initial && motion.matches !== wasFlying;
        initial = false;
        // When changing motion preference, stay at the reader's current stop.
        const resume = switching && !wasFlying
            ? sections.findLastIndex(el => el.getBoundingClientRect().top <= innerHeight * .42)
            : current;
        root.classList.toggle("flying", motion.matches);
        if (!motion.matches) {
            gaze.reset();
            if (!wasFlying) return;
            root.classList.remove("dark");
            all("[style]").forEach(node => node.removeAttribute("style"));
            all("[inert]").forEach(node => node.inert = false);
            points.forEach(node => node.removeAttribute("aria-current"));
            current = -1;
            if (audio) sound.click();
            go(resume,true);
            return;
        }
        width = stage.clientWidth;
        height = stage.clientHeight;
        span = Math.max(1,runway.offsetHeight-height);
        small = portrait.matches;
        pilotWidth = pilot.offsetWidth;
        route.setAttribute("viewBox", `0 0 ${width} ${height}`);
        const top = one("header").offsetHeight + 8;
        sizes = legs.map(({ticket,island}) => {
            return {top, room: Math.max(1,ticket.offsetTop-top-8), size: island.offsetWidth};
        });
        cancelAnimationFrame(frame);
        if (switching) go(resume,true);
        update();
    }

    function go(index, instant = false) {
        const target = sections[index];
        if (!target) return;
        if (!motion.matches) {
            target.scrollIntoView({behavior: "instant"});
            return;
        }
        const top = scrollY + runway.getBoundingClientRect().top + stops[index]*span;
        window.scrollTo({top, behavior: instant ? "instant" : "smooth"});
    }
    function fromHash() {
        const index = sections.findIndex(el => "#" + el.id === location.hash);
        if (index >= 0) go(index, true);
    }
    root.addEventListener("click", event => {
        const link = event.target.closest("[data-go],[data-step]");
        if (!link || event.metaKey || event.ctrlKey || event.altKey || event.shiftKey) return;
        event.preventDefault();
        const index = link.hasAttribute("data-step") ? current + Number(link.dataset.step)
            : sections.findIndex(el => el.id === link.dataset.go);
        go(index);
    }, options);
    root.addEventListener("keydown", event => {
        if (!motion.matches || event.ctrlKey || event.altKey || event.metaKey) return;
        if (!["ArrowLeft","ArrowRight"].includes(event.key)) return;
        event.preventDefault();
        go(current + (event.key === "ArrowRight" ? 1 : -1));
    }, options);
    stage.addEventListener("pointermove", e => {
        if (!hover.matches || !motion.matches || e.pointerType !== "mouse") return;
        gaze.follow(e);
        dx = e.clientX / width * 2 - 1;
        dy = e.clientY / height * 2 - 1;
        schedule();
    }, options);
    stage.addEventListener("pointerleave", () => { gaze.reset(); dx = dy = 0; schedule(); }, options);
    window.addEventListener("blur", gaze.reset, options);
    if (window.AudioContext) {
        sound.hidden = false;
        sound.addEventListener("click", () => {
            if (audio) { audio.close(); audio = null; }
            else {
                audio = new AudioContext();
                chime(audio, Math.max(0,current));
            }
            sound.setAttribute("aria-pressed", String(!!audio));
            sound.title = audio ? "Slå lyd fra" : "Slå lyd til";
        }, options);
    }
    motion.addEventListener("change", configure, options);
    window.addEventListener("scroll", schedule, {...options, passive:true});
    window.addEventListener("resize", configure, options);
    // Cancel any native smooth jump to the unpinned article, then seek on the
    // next paint, when the browser is using the height of the pinned stage.
    let seek = 0;
    function seekHash() {
        cancelAnimationFrame(seek);
        if (!sections.some(el => "#" + el.id === location.hash)) return;
        fromHash();
        seek = requestAnimationFrame(fromHash);
    }
    window.addEventListener("hashchange", seekHash, options);
    const observer = new ResizeObserver(configure);
    legs.forEach(({ticket}) => observer.observe(ticket));
    configure();
    seekHash();
    return {
        dispose() {
            events.abort();
            observer.disconnect();
            cancelAnimationFrame(frame);
            cancelAnimationFrame(seek);
            audio?.close();
        }
    };
}
