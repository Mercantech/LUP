import { bundle } from './slides-player.js?v=2';

// Only the wrapper and this self-contained function run outside the opaque slide frame.
// No module scope, application state or client reference travels with the download.
function playOffline() {
    const frame = document.querySelector('iframe');
    const select = document.querySelector('select');
    const previous = document.getElementById('back');
    const next = document.getElementById('forward');
    const full = document.getElementById('full');
    const status = document.querySelector('output');
    const ids = Array.from(select.options, option => option.value);
    const send = (action, id = ids[0]) =>
        frame.contentWindow.postMessage({ source: 'lup-slide-controls', action, id }, '*');
    const hash = () => location.hash.slice(1) || ids[0];
    let first = true, timer;

    function wake() {
        document.body.removeAttribute('data-quiet');
        clearTimeout(timer);
        if (document.fullscreenElement)
            timer = setTimeout(() => document.body.setAttribute('data-quiet', ''), 2200);
    }
    async function press(action) {
        wake();
        if (action === 'exit' || action === 'fullscreen') {
            try {
                if (document.fullscreenElement) await document.exitFullscreen();
                else if (action === 'fullscreen') await document.documentElement.requestFullscreen();
            } catch { status.textContent = 'Fuldskærm er ikke tilgængelig'; }
        } else send(action);
        frame.focus({ preventScroll: true });
    }
    addEventListener('message', event => {
        const m = event.data;
        if (event.source !== frame.contentWindow || m?.source !== 'lup-slides') return;
        if (m.type === 'wake') return wake();
        if (m.type === 'fullscreen' || m.type === 'exit') return press(m.type);
        if (m.type !== 'state' || m.count !== ids.length || !Number.isInteger(m.index)
            || m.index < 0 || m.index >= ids.length || m.id !== ids[m.index]
            || !Number.isInteger(m.steps) || !Number.isInteger(m.step) || m.step < 0 || m.step > m.steps) return;

        if (first) {
            first = false;
            select.disabled = false;
            frame.focus({ preventScroll: true });
            if (hash() !== m.id && ids.includes(hash())) return send('jump', hash());
        }
        select.selectedIndex = m.index;
        previous.disabled = !m.index && !m.step;
        next.disabled = m.index === m.count - 1 && m.step === m.steps;
        status.textContent = (m.index + 1) + ' / ' + m.count + (m.steps ? ' · Trin ' + (m.step + 1) + ' af ' + (m.steps + 1) : '');
        const url = new URL(location.href);
        url.hash = m.index ? m.id : '';
        if (url.href !== location.href) history.replaceState(null, '', url);
    });
    addEventListener('hashchange', () => {
        if (ids.includes(hash()) && hash() !== select.value) send('jump', hash());
    });
    addEventListener('pointermove', wake);
    document.addEventListener('fullscreenchange', () => {
        const active = !!document.fullscreenElement;
        full.setAttribute('aria-pressed', String(active));
        full.textContent = active ? 'Luk fuldskærm' : 'Fuldskærm';
        wake();
    });
    full.hidden = !document.fullscreenEnabled;
    for (const button of document.querySelectorAll('button'))
        button.addEventListener('click', () => press(button.dataset.action));
    select.addEventListener('change', () => {
        send('jump', select.value);
        frame.focus({ preventScroll: true });
    });
    const keys = { PageDown:'next', ArrowRight:'next', ArrowDown:'next', Enter:'next', ' ':'next',
        PageUp:'previous', ArrowLeft:'previous', ArrowUp:'previous', Backspace:'previous',
        Home:'jump', End:'end', Escape:'exit', f:'fullscreen', F:'fullscreen' };
    addEventListener('keydown', e => {
        if (e.altKey || e.ctrlKey || e.metaKey || e.defaultPrevented || e.target === select) return;
        if ((e.key === ' ' || e.key === 'Enter') && e.target.closest?.('button')) return;
        if (!Object.hasOwn(keys, e.key)) return;
        e.preventDefault();
        if (!e.repeat) press(keys[e.key]);
    });

    // Attach the deck only after the parent can receive its initial state.
    frame.srcdoc = frame.dataset.document;
    frame.removeAttribute('data-document');
}

export async function buildOffline(sourceHtml, client, ids) {
    const source = document.createElement('template');
    source.innerHTML = sourceHtml;
    const slides = source.content.querySelectorAll('#stage > [data-slide]');
    if (!ids.length || ids.length !== slides.length || ids.some((id, i) => slides[i].id !== id))
        throw new Error('Præsentation og oversigt stemmer ikke overens.');

    const html = await bundle(sourceHtml, client, ids[0]);
    const doc = document.implementation.createHTMLDocument();
    doc.documentElement.lang = 'da';
    // srcdoc inherits this policy as well as the stricter policy installed by bundle().
    doc.head.innerHTML = `<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src data:; style-src 'unsafe-inline' data:; img-src data:; media-src data:; font-src data:; base-uri 'none'; form-action 'none'">
<meta name="viewport" content="width=device-width, initial-scale=1">
<style>
*{box-sizing:border-box}
body{margin:0;height:100vh;height:100dvh;display:flex;flex-direction:column;background:#0c1525;color:white;font:500 15px/1.3 system-ui,sans-serif}
iframe{flex:1;min-height:0;width:100%;border:0}
nav{display:flex;align-items:center;justify-content:center;gap:8px;padding:4px 8px max(4px,env(safe-area-inset-bottom));background:#0c1525}
button,select{min-height:44px;background:inherit;color:inherit;font:inherit;border:0;border-radius:6px;cursor:pointer;padding:0 12px}
button{flex:none;min-width:44px;white-space:nowrap}button:disabled{opacity:.5;cursor:default}
select{min-width:0;flex:0 1 36rem;background:#1f304a;text-overflow:ellipsis}
output{white-space:nowrap;font-variant-numeric:tabular-nums}
button:enabled:hover,select:hover{background:#304669}button:focus-visible,select:focus-visible{outline:2px solid #ffc766}
:fullscreen nav{position:absolute;inset:auto 0 0}
:fullscreen [data-quiet] nav:not(:focus-within){visibility:hidden}
@media(max-width:850px){output{display:none}}
@media(max-width:580px){nav{gap:2px;padding-inline:4px;font-size:14px}button,select{padding-inline:6px}button span{display:none}}
</style>`;
    doc.body.innerHTML = `<iframe sandbox="allow-scripts" referrerpolicy="no-referrer"></iframe>
<nav aria-label="Præsentation">
    <button id="back" data-action="previous" aria-label="Forrige trin" disabled>← <span>Tilbage</span></button>
    <select id="jump" aria-label="Gå til slide" disabled></select>
    <button id="forward" data-action="next" aria-label="Næste trin" disabled><span>Næste</span> →</button>
    <output aria-live="polite">Indlæser…</output>
    <button id="full" data-action="fullscreen" aria-pressed="false">Fuldskærm</button>
</nav>`;

    // Use DOM text and attributes for all deck data, including the complete sandbox document.
    doc.title = source.content.querySelector('title')?.textContent.trim() || 'LUP Slides';
    const frame = doc.querySelector('iframe');
    frame.title = doc.title;
    frame.dataset.document = html;
    const select = doc.querySelector('select');
    slides.forEach((slide, i) => {
        const option = doc.createElement('option');
        option.value = ids[i];
        option.textContent = (i + 1) + ' · ' + (slide.dataset.title || ids[i]);
        select.append(option);
    });
    const script = doc.createElement('script');
    script.src = 'data:text/javascript;charset=utf-8,' + encodeURIComponent('(' + playOffline.toString() + ')();');
    doc.body.append(script);
    return new Blob(['<!doctype html>', doc.documentElement.outerHTML], { type: 'text/html;charset=utf-8' });
}
