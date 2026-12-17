import { pilotEyes } from "./lupp-eyes.js?v=af4e994b";

// Distances are in stops, not pixels. The camera holds for half a stop,
// then banks through the clouds to the next island on the same timeline.
// The existing camera ramp supplies the easing and a short hold over every island.
const flightMsPerStop = 1450;
const scrollIdleMs = 160;
const clamp = t => Math.max(0, Math.min(1, t));
const mix = (a,b,t) => a + (b-a)*t;
const ramp = (t,a,b) => {
    const k = clamp((t-a)/(b-a));
    return k*k*(3-2*k);
};
const position = (el,x,y,size,angle = 0) => {
    el.style.transform = `translate3d(${x}px,${y}px,0) translate(-50%,-50%) scale(${size}) rotate(${angle}deg)`;
};

export function attach(root) {
    const one = selector => root.querySelector(selector);
    const all = selector => Array.from(root.querySelectorAll(selector));
    const stage = one(".stage"), runway = one(".runway"), pilot = one(".pilot");
    const gaze = pilotEyes(pilot);
    const trail = one(".trail path"), controls = one(".controls"), route = one("dialog");
    const sky = one(".horizon"), sunset = one(".sunset"), night = one(".night");
    const stars = one(".stars"), sun = one(".sun"), peak = one(".peak"), beacon = one(".beacon");
    const clouds = all(".cloud"), front = all(".foreground img");
    const waypoints = all(".waypoints a, dialog a"), arrows = all("[data-step]");
    const line = one(".line"), map = one(".map-open");
    const scenes = all(".scene").map((el,i) => {
        const flip = i > 0 && i % 2 === 0;
        el.classList.toggle("flip",flip);
        return {el, copy:el.querySelector(".copy"), island:el.querySelector(".island"), flip};
    });
    const last = scenes.length-1;
    const game = scenes.findIndex(s => s.el.id === "game-design");
    const runwayIsland = scenes[game].island;
    const motion = matchMedia("(prefers-reduced-motion:no-preference) and (min-width:350px) and (min-height:630px)");
    const portrait = matchMedia("(max-width:900px),(max-aspect-ratio:1/1)");
    const events = new AbortController();
    const options = {signal:events.signal};
    let frame = 0, seek = 0, active = -1, initialized = false;
    let width, height, distance, planeWidth, small;
    let flight = null, snapTimer = 0, gestureStart = null, touching = false, paintedOffset = 0;
    let mx = 0, my = 0, dx = 0, dy = 0;
    let approach = 0, lastPaint = 0;

    function select(index) {
        if (active === index) return;
        active = index;
        for (const a of waypoints) {
            if (a.dataset.go === scenes[index].el.id) a.setAttribute("aria-current","step");
            else a.removeAttribute("aria-current");
        }
        for (const button of arrows)
            button.setAttribute("aria-disabled", String(!scenes[index+Number(button.dataset.step)]));
    }

    function skyAt(t, rush) {
        const dusk = ramp(t,1.3,4) * (1-ramp(t,8,10));
        const dark = ramp(t,5,6) * (1-ramp(t,8,9));
        root.classList.toggle("dark",dark > .55);
        sunset.style.opacity = dusk;
        night.style.opacity = dark;
        stars.style.opacity = dark;
        stars.style.transform = `translateY(${-t*3}%)`;
        const roll = Math.sin(t*Math.PI*.5);
        sky.style.transform = `scale(1.09) translate(${3*roll-mx}%,${rush*3-my}%)`;
        sun.style.transform = `translate(${-t*6}vw,${dusk*45 + 4*roll}svh)`;
        sun.style.opacity = .85*(1-dark);
        for (const [i,el] of [peak,beacon].entries()) {
            const x = small ? [.075,.915] : [.495,.908];
            const y = small ? [.65,.57] : [.207,.69];
            position(el,width*(x[i] + Math.sin(t*2)*.055)-mx*12,
                height*(y[i]+.11*Math.sin(t*1.6)+.09*rush)-my*8,1-.42*ramp(t,0,1));
            el.style.opacity = (.93-.75*ramp(t,0,1))*(1-dark);
        }
        clouds.forEach((cloud,i) => {
            const x = [40,98,-2][i] + Math.cos(t*1.9+i)*10 - mx*1.1;
            const y = [27,67,76][i] + Math.sin(t*2.7+i)*16 - my;
            position(cloud,width*x/100,height*y/100,1+.28*rush);
            cloud.style.opacity = (i ? .9 : .65)*(1-.9*dark);
        });
        front.forEach((img,i) => {
            const dir = i ? -1 : 1;
            img.style.transform = `translate(${dir*rush*21+mx*3}%,${-rush*(52+dir*roll*17)+my*2}%) scale(${1+.38*rush})`;
            img.style.opacity = 1-.7*dark;
        });
    }

    // The descent has its own clock, so even a short flick, map jump or deep
    // link plays the full landing. Departure follows the user's scroll again.
    function fly(t,index,rush,away,elapsed) {
        const a = scenes[index].plane, b = scenes[index+1].plane;
        const k = t-index;
        const sway = index%2 ? 1 : -1;
        let x = mix(a.x,b.x,k) + mx*16 + width*rush*(small ? .09 : .055)*sway;
        let y = mix(a.y,b.y,k) + my*11 + height*rush*(small ? .055 : .13);
        let size = mix(a.size,b.size,k) + rush*.22;
        let angle = sway*(rush*24 + 3) + mx*3;
        if (away <= .28 || approach) {
            approach = away >= .55 ? 0 : clamp(approach + elapsed/1180);
            const lift = ramp(away,.17,.55);
            const descent = ramp(approach,0,.68);
            const contact = descent*(1-lift);
            const {x:cx,y:cy,span} = scenes[game].center;
            // Flare just before touchdown, roll to a stop on the grass, then
            // let the paper spring back once. Dimensions are fractions of the island.
            const roll = 1-ramp(approach,.12,.94);
            const flare = ramp(approach,.38,.65);
            const bounce = Math.sin(Math.PI*clamp((approach-.68)/.22));
            const climb = Math.sin(Math.PI*lift)*descent;
            x = mix(x,cx-mx*9-span*.18,ramp(approach,.04,.94)*(1-lift)) - span*(small ? .22 : .32)*climb;
            y = mix(y,cy-my*6-span*(.06+.035*bounce),contact) - span*(small ? .14 : .19)*climb;
            size = mix(size,span*.55/planeWidth,contact);
            angle = mix(angle,-12+24*flare+6*flare*roll-4*bounce,
                ramp(approach,0,.36)*(1-lift)) + climb*14;
            trail.style.opacity = 1-ramp(contact,.24,.89);
            pilot.style.setProperty("--air",1-contact);
            runwayIsland.style.setProperty("--contact",ramp(contact,.4,1)*(1-.35*bounce));
            runwayIsland.style.setProperty("--roll",roll*92+"%");
            runwayIsland.style.setProperty("--shadow",1.3-.3*contact+.14*bounce);
            runwayIsland.classList.toggle("touchdown",approach >= .68 && lift < .05);
            runwayIsland.classList.toggle("parked",approach === 1 && lift === 0);
            if (approach > 0 && approach < 1) schedule();
        }
        position(pilot,x,y,size,angle);
        // Draw the looping wake from the moving tail, even when scrolling in reverse.
        const left = x + planeWidth*size*.29, top = y - planeWidth*size*.086;
        const r = Math.min(height*.115,width*.16)*(1+.22*rush);
        const bank = small ? 0 : -41*(1+Math.cos(t*Math.PI))*.5*ramp(t,0,1);
        trail.setAttribute("transform",`rotate(${bank} ${left} ${top})`);
        trail.setAttribute("d",`M${left} ${top} c${r} ${-.24*r} ${1.08*r} ${1.1*r} ${1.51*r} ${.68*r}
            c${.42*r} ${-.4*r} ${-.32*r} ${-.81*r} ${-.34*r} ${-.27*r}
            s${1.03*r} ${.32*r} ${1.27*r} ${-.27*r}`);
        trail.style.strokeDashoffset = -t*300;
    }

    function paint(now = performance.now()) {
        frame = 0;
        const elapsed = Math.min(64,Math.max(0,now-lastPaint));
        lastPaint = now;
        if (!motion.matches) {
            select(Math.max(0,scenes.findLastIndex(s => s.el.getBoundingClientRect().top < innerHeight*.42)));
            return;
        }
        if (flight) {
            // Advance in this same frame loop. A hidden tab must not skip the route on return.
            // Give the pilot time to touch down even on a trip that passes through.
            const remaining = game - paintedOffset/distance*last;
            const approaching = remaining*(flight.to-flight.from) > 0;
            const speed = !flight.snap && Math.abs(remaining) < .28 && approaching ? .34 : 1;
            flight.elapsed += Math.min(64,Math.max(0,now-flight.time))*speed;
            flight.time = now;
            const fraction = clamp(flight.elapsed/flight.duration);
            const progress = flight.snap ? 1-(1-fraction)**2 : fraction;
            flight.y = mix(flight.from,flight.to,progress);
            window.scrollTo({top:flight.y,behavior:"instant"});
            if (fraction === 1) flight = null;
        }
        paintedOffset = -runway.getBoundingClientRect().top;
        gaze.paint();
        const u = clamp(paintedOffset/distance)*last;
        const index = Math.min(last-1,Math.floor(u));
        const t = index+ramp(u-index,.22,.78);
        const rush = Math.sin((t-index)*Math.PI);
        mx = mix(mx,dx,.12); my = mix(my,dy,.12);
        select(Math.round(u));
        line.style.setProperty("--at",clamp((u-1)/(last-2))*100+"%");
        skyAt(t,rush);
        fly(t,index,rush,Math.abs(u-game),elapsed);

        scenes.forEach(({copy,island,flip,center},i) => {
            const d = t-i;
            const side = flip ? 1 : -1;
            const visible = 1-ramp(Math.abs(u-i),.26,.49);
            copy.inert = visible < .72;
            copy.style.visibility = visible ? "" : "hidden";
            if (visible) {
                copy.style.opacity = visible;
                copy.style.transform = small
                    ? `translateY(${(1-visible)*64}px)`
                    : `translateX(${side*(1-visible)*34}%)`;
            }
            if (!island) return;
            const away = Math.abs(d);
            island.style.visibility = away < 1 ? "" : "hidden";
            if (away >= 1) return;
            // Each island enters from the distance, then slips beneath the camera.
            const x = center.x + d*width*(small ? .56 : .20) - mx*9;
            const y = center.y + d*height*(small ? .14 : .39) - my*6;
            position(island,x,y,center.size*(1-.79*away),side*d*14);
            island.style.opacity = 1-ramp(away,.49,.98);
        });
        if (flight || Math.abs(mx-dx)+Math.abs(my-dy)>.002) schedule();
    }

    function schedule() {
        if (!frame) frame = requestAnimationFrame(paint);
    }

    function cancelTravel() {
        clearTimeout(snapTimer);
        flight = null;
        gestureStart = null;
    }

    function go(index,mode = "fly") {
        if (!scenes[index]) return;
        cancelTravel();
        if (!motion.matches) {
            scenes[index].el.scrollIntoView({behavior:"instant"});
            return;
        }
        const from = scrollY;
        const to = from+runway.getBoundingClientRect().top+index/last*distance;
        if (mode === "direct" || Math.abs(to-from) <= 1) {
            window.scrollTo({top:to,behavior:"instant"});
            return;
        }
        const legs = Math.abs(to-from)*last/distance;
        const snap = mode === "snap";
        const duration = snap ? 200+legs*710 : legs*flightMsPerStop;
        flight = {from,to,y:from,snap,duration,elapsed:0,time:performance.now()};
        schedule();
    }

    function land() {
        const start = gestureStart;
        gestureStart = null;
        if (!motion.matches || flight || touching || route.open) return;
        const offset = -runway.getBoundingClientRect().top;
        // Beyond the runway the footer must remain reachable.
        if (offset <= 0 || offset >= distance) return;
        const step = distance/last;
        let target = Math.round(offset/step);
        if (Math.abs(offset-target*step) <= 1) return;
        // A short, deliberate wheel turn or swipe from rest should leave the island
        // even on a tall screen. Otherwise use the nearest stop after momentum ends.
        if (start !== null && Math.abs(start-target*step) <= 3 && Math.abs(offset-start) >= 36)
            target += Math.sign(offset-start);
        go(target,"snap");
    }

    function queueLanding() {
        clearTimeout(snapTimer);
        if (!flight && !touching && motion.matches && !route.open)
            snapTimer = setTimeout(land,scrollIdleMs);
    }

    function takeControl() {
        if (!motion.matches || route.open) return;
        flight = null;
        // With passive wheel events the browser can already have applied the first delta.
        gestureStart ??= paintedOffset;
        queueLanding();
    }

    function scrolled() {
        // Only native scrolling can start a snap.
        if (flight && Math.abs(scrollY-flight.y) > 1) cancelTravel();
        if (!flight) queueLanding();
        schedule();
    }

    function measure() {
        const flying = root.classList.contains("flying");
        const restore = initialized && (flying !== motion.matches || (flying && (stage.clientWidth !== width || stage.clientHeight !== height)));
        initialized = true;
        root.classList.toggle("flying",motion.matches);
        if (!motion.matches) {
            gaze.reset();
            approach = 0;
            runwayIsland.classList.remove("touchdown","parked");
            if (flying) {
                root.classList.remove("dark");
                all("[style]").forEach(el => el.removeAttribute("style"));
                scenes.forEach(s => s.copy.inert = false);
            }
        } else {
            width = stage.clientWidth;
            height = stage.clientHeight;
            planeWidth = pilot.offsetWidth;
            distance = Math.max(1,runway.offsetHeight-height);
            small = portrait.matches;
            const top = one("header").offsetHeight + 10;
            const bottom = controls.offsetTop - 8;
            scenes.forEach((s,i) => {
                if (!i) {
                    const start = s.copy.offsetTop+s.copy.offsetHeight+12;
                    s.plane = small
                        ? {x:width*.5,y:(start+bottom)*.5,size:clamp((bottom-start)*1.45/planeWidth)}
                        : {x:width*.753,y:height*.47,size:1};
                    return;
                }
                const room = s.copy.offsetTop-top-10;
                // Reserve the airspace above the model for LUPP, including the bank
                // of the plane. Hosts can use the full height of their island.
                const span = small ? Math.max(1,Math.min(s.island.offsetWidth,room*.77)) : s.island.offsetWidth;
                const x = width*(small ? .5 : s.flip ? .26 : .74);
                const y = small ? top+room*.5+span*.12 : height*.532;
                s.center = {x,y,span,size:span/s.island.offsetWidth};
                const delta = s.flip ? 1 : -1;
                s.plane = {
                    x:i === game ? x+span*.28 : x+delta*Math.min(width*(small ? .295 : .137),span*.54),
                    y:y-span*.645,
                    size:Math.min(span*.36,width*(small ? .29 : .135))/planeWidth
                };
            });
        }
        cancelAnimationFrame(frame);
        if (restore) go(active,"direct");
        paint();
    }

    const find = id => scenes.findIndex(s => s.el.id === id);
    function seekHash() {
        const index = find(location.hash.slice(1));
        if (index < 0) return;
        cancelAnimationFrame(seek);
        go(index,"direct");
        seek = requestAnimationFrame(() => go(index,"direct"));
    }

    map.hidden = false;
    map.addEventListener("click",() => {
        cancelTravel();
        route.showModal();
    },options);
    route.addEventListener("close",queueLanding,options);
    one(".close").addEventListener("click",() => route.close(),options);
    root.addEventListener("click",event => {
        if (event.target === route) {
            const box = route.getBoundingClientRect();
            if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom)
                route.close();
        }
        const link = event.target.closest("[data-go],[data-step]");
        if (!link || event.metaKey || event.ctrlKey || event.altKey || event.shiftKey) return;
        event.preventDefault();
        const index = link.dataset.go ? find(link.dataset.go) : active+Number(link.dataset.step);
        if (!scenes[index]) return;
        const shortcut = route.open;
        if (shortcut) route.close();
        go(index,shortcut ? "direct" : "fly");
    },options);
    window.addEventListener("keydown",event => {
        if (!motion.matches || route.open || event.metaKey || event.ctrlKey || event.altKey || event.defaultPrevented) return;
        if (["ArrowDown","ArrowUp","PageDown","PageUp","Home","End"," ","Escape"].includes(event.key)) {
            takeControl();
            return;
        }
        if (!["ArrowLeft","ArrowRight"].includes(event.key)) return;
        event.preventDefault();
        go(active+(event.key === "ArrowRight" ? 1 : -1));
    },options);
    stage.addEventListener("pointermove",e => {
        if (e.pointerType !== "mouse" || !motion.matches) return;
        gaze.follow(e);
        dx = e.clientX/width*2-1;
        dy = e.clientY/height*2-1;
        schedule();
    },options);
    stage.addEventListener("pointerleave",() => { gaze.reset(); dx = dy = 0; schedule(); },options);
    window.addEventListener("blur",gaze.reset,options);
    motion.addEventListener("change",measure,options);
    window.addEventListener("resize",measure,options);
    const passive = {...options,passive:true};
    window.addEventListener("scroll",scrolled,passive);
    window.addEventListener("wheel",e => {
        if (e.deltaY && !e.ctrlKey) takeControl();
    },passive);
    function touch(e) {
        touching = e.touches.length > 0;
        if (touching) takeControl();
        else queueLanding();
    }
    window.addEventListener("touchstart",touch,passive);
    window.addEventListener("touchend",touch,passive);
    window.addEventListener("touchcancel",touch,passive);
    window.addEventListener("hashchange",seekHash,options);
    const observer = new ResizeObserver(measure);
    scenes.forEach(s => observer.observe(s.copy));
    measure();
    seekHash();
    return {
        dispose() {
            events.abort();
            cancelTravel();
            observer.disconnect();
            cancelAnimationFrame(frame);
            cancelAnimationFrame(seek);
        }
    };
}
