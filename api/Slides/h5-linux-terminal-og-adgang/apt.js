(() => {
    'use strict';
    // Both builds stay available. Only the local index and installation can change.
    const latest = '1.1';
    const initial = () => ({ index: '1.0', installed: null, command: 'install', guess: '', result: null, completed: 0 });
    const steps = ['install', 'update', 'upgrade', 'remove'];
    const names = { index: 'Kun indekset', installed: 'Kun installationen', both: 'Begge', neither: 'Ingen af dem' };
    const states = new Map();

    function run(state) {
        const { command, index, installed, guess } = state;
        let explanation;
        switch (command) {
            case 'update':
                state.index = latest;
                explanation = index === latest ? 'Indekset kender allerede den nyeste udgave.' :
                    'APT henter pakkelister. Den installerede udgave bliver stående, også hvis den er ældre.';
                break;
            case 'install':
                state.installed = index;
                explanation = installed === index ? 'Den kendte kandidat er allerede installeret.' :
                    'APT bruger kandidaten fra det lokale indeks. Begge udgaver findes stadig i arkivet.';
                break;
            case 'upgrade':
                if (installed) state.installed = index;
                explanation = !installed ? 'Pakken er ikke installeret. En opgradering henter den ikke af sig selv.' :
                    installed === index ? 'Du kører allerede indeksversionen. Tjek pakkelisten, hvis arkivet har en nyere udgave.' :
                    'Pakken følger nu kandidaten i indekset. På et rigtigt system kan flere pakker blive opgraderet.';
                break;
            case 'remove':
                state.installed = null;
                explanation = installed ? 'Pakken er fjernet. Indekset kender den stadig. Konfigurationsfiler kan blive liggende.' :
                    'Pakken var allerede fjernet. Indekset ændrer sig ikke.';
                break;
        }
        const change = state.index !== index ? 'index' : state.installed !== installed ? 'installed' : 'neither';
        const prior = change === 'index' ? index : installed;
        if (change !== 'neither' && command === steps[state.completed]) state.completed++;
        state.result = { change, prior, explanation, guess };
        state.guess = '';
    }

    function preset(step) {
        const state = initial();
        for (const command of steps.slice(0, step)) {
            state.command = command;
            run(state);
        }
        return state;
    }

    function draw(host, state, animate) {
        const { index, installed, command, guess, result } = state;
        const field = name => host.querySelector('[data-apt="' + name + '"]');
        const version = value => value || 'Ingen';
        for (const [key, value] of Object.entries({ archive: latest, index, installed })) {
            const cell = field(key);
            cell.textContent = version(value);
            cell.parentElement.classList.toggle('changed', result?.change === key);
        }
        for (const button of host.querySelectorAll('[data-cmd]')) {
            button.setAttribute('aria-pressed', String(button.dataset.cmd === command));
        }
        for (const button of host.querySelectorAll('[data-guess]')) {
            button.setAttribute('aria-pressed', String(button.dataset.guess === (result?.guess || guess)));
        }
        field('run').disabled = !guess;
        field('progress').textContent = state.completed + ' / 4';
        const verdict = field('verdict');
        verdict.classList.toggle('miss', !!result?.guess && result.guess !== result.change);
        if (!result) {
            verdict.textContent = 'Hvad ændrer kommandoen på edge-07?';
            field('note').textContent = 'Vælg en kommando, giv dit bud, og tryk Kør. Prøv også at opgradere med et gammelt indeks.';
            return;
        }
        const { change, prior, explanation } = result;
        const correct = !result.guess ? 'Gennemgang' : result.guess === change ? 'Rigtigt' : 'Dit bud ramte ved siden af';
        const diff = change === 'neither' ? '' : '  ·  ' + version(prior) + ' → ' + field(change).textContent;
        verdict.textContent = correct + '  /  ' + names[change] + diff;
        field('note').textContent = explanation;
        if (!animate || change === 'neither') return;
        const target = field(change);
        if (command === 'remove') {
            const old = field('removed');
            old.textContent = prior;
            old.animate([{ transform: 'translateY(0)', opacity: 1 }, { transform: 'translateY(80px)', opacity: 0 }], 550);
        } else {
            const from = field(change === 'index' ? 'archive' : 'index');
            target.animate([{ transform: 'translateX(' + (from.offsetLeft - target.offsetLeft) + 'px)' },
                { transform: 'translateX(0)' }], { duration: 720, easing: 'cubic-bezier(.22,.7,.25,1)' });
        }
    }

    window.aptEvidence = () => states.get(0)?.completed === steps.length;
    window.aptLab = ({ slide, step, animate }) => {
        const host = slide.querySelector('.lab');
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.dataset.ready) {
            host.dataset.ready = 'true';
            host.addEventListener('click', event => {
                const button = event.target.closest('button');
                if (!button || button.disabled) return;
                host.getAnimations({ subtree: true }).forEach(animation => animation.finish());
                const current = Number(slide.dataset.step);
                const state = states.get(current);
                const { cmd, guess, apt } = button.dataset;
                if (apt === 'reset') states.set(current, initial());
                if (cmd || guess) {
                    state.result = null;
                    if (cmd) state.command = cmd;
                    state.guess = guess || '';
                }
                if (apt === 'run') run(state);
                draw(host, states.get(current), apt === 'run' && !matchMedia('(prefers-reduced-motion: reduce)').matches);
            });
        }
        draw(host, states.get(step), animate);
    };
})();
