// The parent alone can use LUP's authenticated client. The sandbox receives a self-contained
// document, with an opaque origin, no storage access and no network dependencies.
const types = {
    js: 'text/javascript', css: 'text/css', png: 'image/png', jpg: 'image/jpeg',
    jpeg: 'image/jpeg', webp: 'image/webp', svg: 'image/svg+xml', gif: 'image/gif',
    avif: 'image/avif', mp3: 'audio/mpeg', mp4: 'video/mp4', webm: 'video/webm'
};

export async function bundle(source, client, start) {
    const doc = new DOMParser().parseFromString(source, 'text/html');
    const policy = doc.createElement('meta');
    policy.httpEquiv = 'Content-Security-Policy';
    policy.content = "default-src 'none'; script-src data:; style-src data: 'unsafe-inline'; img-src data:; media-src data:; font-src data:; base-uri 'none'; form-action 'none'";
    doc.head.prepend(policy);
    doc.documentElement.dataset.start = start;

    const files = new Map();
    function asset(ref) {
        if (files.has(ref)) return files.get(ref);
        const shared = ref.startsWith('../shared/');
        const path = shared ? ref.slice('../shared/'.length) : ref.replace(/^\.\//, '');
        const extension = path.split('.').pop().toLowerCase();
        if (!Object.hasOwn(types, extension) || !/^(?:[\w-][\w.-]*\/)*[\w-][\w.-]*\.\w+$/.test(path))
            throw new Error('Ugyldig ressource');
        const result = client.invokeMethodAsync('ReadAsset', shared, path).then(bytes => {
            let encoded = '';
            for (let i = 0; i < bytes.length; i += 16384)
                encoded += String.fromCharCode(...bytes.subarray(i, i + 16384));
            return 'data:' + types[extension] + ';base64,' + btoa(encoded);
        });
        files.set(ref, result);
        return result;
    }
    await Promise.all([...doc.querySelectorAll('link[rel=stylesheet],script[src],img[src],source[src],audio[src],video[src]')].map(async el => {
        const name = el.localName === 'link' ? 'href' : 'src';
        el.setAttribute(name, await asset(el.getAttribute(name)));
    }));
    return '<!doctype html>' + doc.documentElement.outerHTML;
}

const players = new WeakMap();
export async function mount(root, client, documentHtml, ids) {
    const frame = root.querySelector('iframe');
    const hash = () => location.hash.slice(1);
    const start = ids.includes(hash()) ? hash() : ids[0];
    const html = await bundle(documentHtml, client, start);
    if (!root.isConnected) return;
    const controller = new AbortController();
    const listen = (element, type, fn) => element.addEventListener(type, fn, {signal: controller.signal});
    const action = name => root.querySelector('[data-action="' + name + '"]');
    const full = () => document.fullscreenElement === root;
    const label = root.querySelector('.progress-label');
    let timer, current, rejectReady;
    function wake() {
        delete root.dataset.quiet;
        clearTimeout(timer);
        if (full()) timer = setTimeout(() => root.dataset.quiet = '', 2000);
    }
    const send = (action, id) => frame.contentWindow.postMessage({ source: 'lup-slide-controls', action, id }, '*');
    async function fullscreen() {
        try {
            if (full()) await document.exitFullscreen();
            else await root.requestFullscreen();
        } catch { label.textContent = 'Fuldskærm er ikke tilgængelig'; }
    }
    function exit() {
        if (full()) document.exitFullscreen();
        else root.querySelector('.player-bar a').click();
    }
    function press(command) {
        wake();
        if (command === 'fullscreen') fullscreen();
        else if (command === 'exit') exit();
        else send(command, ids[0]);
    }

    const ready = new Promise((resolve, reject) => {
        rejectReady = reject;
        listen(window, 'message', event => {
            const m = event.data;
            if (event.source !== frame.contentWindow || m?.source !== 'lup-slides') return;
            if (m.type === 'wake') { wake(); return; }
            if (m.type === 'exit' || m.type === 'fullscreen') { press(m.type); return; }
            if (m.type !== 'state' || ids[m.index] !== m.id || m.count !== ids.length) return;
            current = m.id;
            const url = new URL(location.href);
            url.hash = m.index === 0 ? '' : current;
            if (location.href !== url.href) history.replaceState(history.state, '', url);
            label.textContent = (m.index + 1) + ' / ' + m.count;
            label.setAttribute('aria-label', m.title + ', trin ' + (m.step + 1) + ' af ' + (m.steps + 1));
            action('previous').disabled = m.index === 0 && m.step === 0;
            action('next').disabled = m.index === m.count - 1 && m.step === m.steps;
            root.querySelector('[data-wait]').hidden = true;
            resolve();
        });
    });
    const deadline = setTimeout(() => rejectReady(new Error('Afspilleren svarede ikke')), 15000);
    players.set(root, () => {
        clearTimeout(deadline);
        clearTimeout(timer);
        controller.abort();
        rejectReady(new Error('Afsluttet'));
    });
    const observer = new MutationObserver(() => {
        if (!root.isConnected) { observer.disconnect(); unmount(root); }
    });
    observer.observe(root.parentNode, { childList: true });
    listen(window, 'hashchange', () => {
        const id = hash() || ids[0];
        if (id !== current && ids.includes(id)) send('jump', id);
    });
    listen(document, 'fullscreenchange', () => {
        action('fullscreen').setAttribute('aria-pressed', String(full()));
        action('fullscreen').querySelector('span').textContent = full() ? 'Forlad fuldskærm' : 'Fuldskærm';
        wake();
    });
    if (!document.fullscreenEnabled) action('fullscreen').hidden = true;
    listen(root, 'pointermove', wake);
    for (const button of root.querySelectorAll('[data-action]')) {
        listen(button, 'click', () => {
            press(button.dataset.action);
            frame.focus({preventScroll: true});
        });
    }
    listen(window, 'keydown', e => {
        if (root.querySelector('dialog[open]')) return;
        if (e.altKey || e.ctrlKey || e.metaKey || e.defaultPrevented) return;
        if ((e.key === ' ' || e.key === 'Enter') && e.target.closest?.('button,a')) return;
        const keys = { PageDown:'next', ArrowRight:'next', ArrowDown:'next', Enter:'next', ' ':'next',
            PageUp:'previous', ArrowLeft:'previous', ArrowUp:'previous', Backspace:'previous',
            Home:'jump', End:'end', Escape:'exit', f:'fullscreen', F:'fullscreen' };
        if (!Object.hasOwn(keys, e.key)) return;
        e.preventDefault();
        if (!e.repeat) press(keys[e.key]);
    });
    frame.srcdoc = html;
    try {
        await ready;
        frame.focus({preventScroll:true});
    } finally { clearTimeout(deadline); }
}
export function unmount(root) {
    players.get(root)?.();
    players.delete(root);
}
