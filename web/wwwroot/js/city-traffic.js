// A delivery illustrates a completed batch. Only the shared simulation adjusts stock and coins.
const pace = [415, 500, 530, 470, 455, 380, 360, 510, 460, 420, 345, 570];

export function connect(layer) {
    // The player can enter build mode while the module is still loading.
    if (!layer?.isConnected) return { dispose() {} };
    const motion = matchMedia('(prefers-reduced-motion: reduce)');
    const pending = new Set();
    const trips = new Map();

    const viewport = layer.closest('.viewport');
    const paths = new WeakMap();

    // Include a tile on each side so a cart appears before the player pans onto its road.
    // Test the whole route, since two buildings can sit in different districts.
    function visibleRoads() {
        const board = viewport.getBoundingClientRect();
        const plot = layer.getBoundingClientRect();
        const columns = Number(layer.parentElement.style.getPropertyValue('--columns'));
        const left = (board.left - plot.left) * columns / plot.width - 1;
        const right = (board.right - plot.left) * columns / plot.width + 1;
        const top = (board.top - plot.top) * 8 / plot.height - 1;
        const bottom = (board.bottom - plot.top) * 8 / plot.height + 1;
        return courier => {
            let path = paths.get(courier);
            if (!path) {
                path = courier.dataset.road.split(' ').map(pair => pair.split(',').map(Number));
                if (Number(courier.dataset.id) % 3 === 2) path.reverse();
                paths.set(courier, path);
            }
            return path.some(([x,y]) => x >= left && x < right && y >= top && y < bottom) ? path : null;
        };
    }

    function flush(visible) {
        if (!pending.size) return;
        visible ??= visibleRoads();
        for (const courier of pending) {
            if (!courier.isConnected || motion.matches || document.hidden) {
                pending.delete(courier);
                continue;
            }
            const path = visible(courier);
            if (!path) {
                pending.delete(courier);
                continue;
            }
            // Products and payment use the same stretch of road in opposite directions.
            const road = courier.dataset.road;
            if (trips.has(road)) continue;
            pending.delete(courier);
            const travel = deliver(courier, path, () => {
                trips.delete(road);
                flush();
            });
            trips.set(road, travel);
        }
    }

    function reset() {
        pending.clear();
        for (const trip of trips.values()) trip.cancel();
        trips.clear();
        refresh();
    }

    function refresh() {
        if (motion.matches || document.hidden || !layer.isConnected) return;
        const visible = visibleRoads();
        for (const [road, trip] of trips) {
            if (visible(trip.courier)) continue;
            trip.cancel();
            trips.delete(road);
        }
        for (const node of layer.children) {
            if (node.dataset.ready && !trips.has(node.dataset.road)) pending.add(node);
        }
        flush(visible);
    }

    // Blazor keeps the counters on stable elements. Never replay a day's worth of offline
    // work or start a second copy of an actor when several batches finish during a trip.
    const updates = new MutationObserver(records => {
        for (const record of records) {
            if (record.type === 'childList') {
                for (const [road, trip] of trips) {
                    if (layer.contains(trip.courier)) continue;
                    trip.cancel();
                    trips.delete(road);
                }
            } else if (Number(record.target.dataset.produced) > Number(record.oldValue)) {
                pending.add(record.target);
            }
        }
        flush();
    });
    updates.observe(layer, {childList:true, subtree:true, attributeFilter:['data-produced'], attributeOldValue:true});
    motion.addEventListener('change', reset);
    document.addEventListener('visibilitychange', reset);

    // Visits have a public staffing snapshot, never the owner's live production figures.
    const visit = !layer.querySelector('[data-produced]');
    const timer = visit && setInterval(refresh, 12500);
    viewport.addEventListener('scrollend', refresh);
    const resize = new ResizeObserver(refresh);
    resize.observe(layer);
    reset();

    return {
        dispose() {
            updates.disconnect();
            resize.disconnect();
            viewport.removeEventListener('scrollend', refresh);
            if (timer) clearInterval(timer);
            motion.removeEventListener('change', reset);
            document.removeEventListener('visibilitychange', reset);
            for (const trip of trips.values()) trip.cancel();
        }
    };
}

// Grid coordinates stay relative to the playable area, even during zoom and rotation.
function position(x, y, facing) {
    return 'translate(calc(' + (x * 100) + 'cqw / var(--columns)), ' + (y * 12.5) + 'cqh) scaleX(' + facing + ')';
}

function deliver(courier, path, finished) {
    const id = Number(courier.dataset.id);
    // Two buildings can share one road tile. Keep the whole hand-off on that tile.
    if (path.length === 1) {
        const [x,y] = path[0];
        path = [[x - .15, y], [x + .15, y]];
    }

    const layer = courier.parentElement;
    const site = layer.parentElement.querySelector('[data-site="' + id + '"] .resident');
    const plot = layer.getBoundingClientRect();
    const origin = site.getBoundingClientRect();
    const columns = Number(layer.parentElement.style.getPropertyValue('--columns'));
    const doorX = (origin.x + origin.width / 2 - plot.x) * columns / plot.width;
    const doorY = (origin.bottom - plot.y) * 8 / plot.height;
    const steps = path.length - 1;
    // Leave room either side of a shared workshop for two simultaneous arrivals.
    const stop = steps > 1 ? .7 : 0;
    const leg = (steps - stop) * pace[id];
    const approach = Math.hypot(path[0][0] + .5 - doorX, path[0][1] + .5 - doorY);
    // Only approach the front pavement on foot. Side and rear entrances are behind the facade.
    const front = Math.abs(path[0][1] + .5 - doorY) < .95 && approach < 2.1;
    const load = front ? Math.max(400, approach * pace[id] + 170) : 320;
    const arrival = load + leg, turn = arrival + 460, home = turn + leg;
    const duration = home + load + 1350;

    const driver = [], cart = [];
    let heading = 1;
    // Keep the wheels and feet on the road. Ease the drawbar around each bend
    // over the last and first quarter of the two adjoining tiles.
    for (let i = 0; i < steps; i++) {
        const [x,y] = path[i];
        const dx = path[i+1][0] - x, dy = path[i+1][1] - y;
        const nextFacing = Math.sign(dx) || heading;
        const spread = dx ? .30 * nextFacing : .2 * nextFacing;
        const first = i === 0 ? 0 : .25;
        const last = i === steps - 1 ? 1 - stop : .75;
        for (const t of [first,last]) {
            const cx = x + .5 + t * dx, cy = y + .5 + t * dy;
            const elapsed = (i + t) * pace[id];
            driver.push({elapsed, x:cx - spread, y:cy - dy * .29, facing:nextFacing});
            cart.push({elapsed, x:cx + spread, y:cy + dy * .29, facing:nextFacing});
        }
        heading = nextFacing;
    }

    function journey(points, walking) {
        const frames = [];
        let facing;
        function add(ms, point, direction) {
            const offset = ms / duration;
            // Flip the sprite in place, never interpolate through a zero-width pose.
            if (frames.length && direction !== facing) {
                frames.push({offset, transform:position(point.x, point.y, facing)});
            }
            facing = direction;
            frames.push({offset, transform:position(point.x, point.y, direction)});
        }
        const start = points[0];
        const door = walking && front ? {x:doorX,y:doorY} : start;
        const out = Math.sign(start.x - door.x) || start.facing;
        add(0, door, out);
        for (const point of points) add(load + point.elapsed, point, point.facing);
        for (const point of points.slice().reverse()) {
            add(turn + leg - point.elapsed, point, walking ? -point.facing : point.facing);
        }
        add(home, start, walking ? -out : out);
        add(home + load, door, walking ? -out : out);
        add(duration, door, walking ? -out : out);
        return frames;
    }

    const tracks = [];
    function animate(node, frames) {
        const effect = node.animate(frames, {duration,fill:'both'});
        tracks.push(effect);
        return effect;
    }
    courier.classList.add('en-route');
    const visible = [
        {offset:0, opacity:0}, {offset:120 / duration, opacity:1},
        {offset:(home + load - 100) / duration, opacity:1},
        {offset:(home + load + 40) / duration, opacity:0}, {offset:1,opacity:0}
    ];
    animate(site, visible.map(({offset,opacity}) => ({offset, opacity:1 - opacity})));
    animate(courier.querySelector('.driver'), journey(driver, true));
    const wagon = courier.querySelector('.wagon');
    animate(wagon, journey(cart, false));
    animate(wagon, [
        {offset:0, opacity:0}, {offset:load * .64 / duration, opacity:0}, {offset:load * .92 / duration, opacity:1},
        {offset:home / duration, opacity:1}, {offset:(home + 135) / duration, opacity:0}, {offset:1,opacity:0}
    ]);
    const across = path.at(-1)[0] !== path.at(-2)[0];
    const drop = across ? 'translate(80%, -130%)' : 'translateY(-105%)';
    animate(courier.querySelector('.goods'), [
        {offset:0, opacity:0},
        {offset:load * .8 / duration, transform:'translateY(-42%) scale(.6)',opacity:0},
        {offset:(load + 95) / duration, transform:'none',opacity:1},
        {offset:arrival / duration, transform:'none',opacity:1},
        {offset:(arrival + 170) / duration, transform:'translateY(-72%) scale(1.15)',opacity:1},
        {offset:turn / duration, transform:drop + ' scale(.6)',opacity:0},
        {offset:1,opacity:0}
    ]);
    animate(courier.querySelector('.spark'), [
        {offset:arrival / duration, opacity:0,transform:'scale(0)'},
        {offset:(arrival + 280) / duration, opacity:1,transform:'scale(1.6)'},
        {offset:(turn + 70) / duration, opacity:0,transform:'translateY(-100%)'}
    ]);
    function cancel() {
        courier.classList.remove('en-route');
        for (const animation of tracks) animation.cancel();
    }
    animate(courier,visible).onfinish = () => { cancel(); finished(); };
    return {courier, cancel};
}
