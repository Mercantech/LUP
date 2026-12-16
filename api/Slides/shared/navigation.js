// Alle trin kan tegnes direkte. Et ekstra tryk under bevægelse afslutter kun overgangen.
(() => {
    'use strict';
    const stage = document.getElementById('stage');
    const slides = Array.from(stage.querySelectorAll('[data-slide]'));
    const root = document.documentElement;
    const embedded = window !== parent;
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const send = (payload) => {
        if (embedded) parent.postMessage({ source: 'lup-slides', ...payload }, '*');
    };
    const total = i => Number(slides[i].dataset.steps || 0);
    let index = 0, step = 0;

    function resize() {
        root.style.setProperty('--stage-scale', String(Math.min(innerWidth / 1600, innerHeight / 900)));
    }
    function finish() {
        // Evige baggrundseffekter må ikke blokere klikkeren.
        const running = stage.getAnimations({ subtree: true }).filter(a =>
            a.playState === 'running' && a.playbackRate !== 0 &&
            Number.isFinite(a.effect?.getComputedTiming().endTime));
        for (const a of running) a.finish();
        return running.length > 0;
    }
    function draw(animate) {
        const slide = slides[index];
        slides.forEach(el => { el.hidden = el !== slide; });
        stage.dataset.slideId = slide.id;
        stage.dataset.step = String(step);
        slide.dataset.step = String(step);
        window.renderStep?.({ slide, index, step, animate: animate && !reduced.matches });
        window.SlideSyntax?.highlight(slide);
        if (!animate || reduced.matches) finish();
        const state = {
            type: 'state', id: slide.id, title: slide.dataset.title,
            index, step, count: slides.length, steps: total(index)
        };
        if (embedded) send(state);
        else if (location.hash !== '#' + slide.id) history.replaceState(null, '', '#' + slide.id);
    }
    const slideIndex = id => slides.findIndex(s => s.id === id);
    function navigate(action, id) {
        if (action === 'next') {
            if (finish()) return;
            if (step < total(index)) step++;
            else if (index + 1 < slides.length) { index++; step = 0; }
            else return;
        } else if (action === 'previous') {
            finish();
            if (step > 0) step--;
            else if (index > 0) step = total(--index);
            else return;
        } else if (action === 'jump') {
            const target = slideIndex(id);
            if (target < 0) return;
            finish();
            index = target;
            step = 0;
        } else if (action === 'end') {
            finish();
            index = slides.length - 1;
            step = total(index);
        } else return;
        draw(action === 'next');
    }
    // Let a deck offer chapter buttons in the player, standalone and offline.
    stage.addEventListener('click', event => {
        const button = event.target.closest('button[data-slide-jump], button[data-slide-step]');
        if (!button || !slides[index].contains(button)) return;
        if (button.hasAttribute('data-slide-jump')) return navigate('jump', button.dataset.slideJump);
        const target = Number(button.dataset.slideStep);
        if (!Number.isInteger(target) || target < 0 || target > total(index)) return;
        finish();
        step = target;
        draw(false);
    });
    const keys = { ArrowRight: 'next', ArrowDown: 'next', PageDown: 'next', ' ': 'next', Enter: 'next',
        ArrowLeft: 'previous', ArrowUp: 'previous', PageUp: 'previous', Backspace: 'previous',
        Home: 'jump', End: 'end', Escape: 'exit', f: 'fullscreen', F: 'fullscreen' };
    addEventListener('keydown', e => {
        if (e.altKey || e.ctrlKey || e.metaKey || e.target.closest?.('input,textarea,button,select,a,[contenteditable]')) return;
        if (!Object.hasOwn(keys, e.key)) return;
        e.preventDefault();
        if (e.repeat) return;
        const action = keys[e.key];
        if (action === 'exit' || action === 'fullscreen') send({ type: action });
        else navigate(action, slides[0].id);
    });
    if (embedded) {
        let lastMove = 0;
        addEventListener('pointermove', () => {
            if (performance.now() - lastMove > 180) { lastMove = performance.now(); send({ type: 'wake' }); }
        });
        addEventListener('pointerdown', () => send({ type: 'wake' }));
        addEventListener('message', e => {
            if (e.source === parent && e.data?.source === 'lup-slide-controls') navigate(e.data.action, e.data.id);
        });
    } else {
        addEventListener('hashchange', () => navigate('jump', location.hash.slice(1)));
    }
    addEventListener('resize', resize);
    root.dataset.player = '';
    index = Math.max(0, slideIndex(embedded ? root.dataset.start : location.hash.slice(1)));
    resize();
    draw(false);
})();
