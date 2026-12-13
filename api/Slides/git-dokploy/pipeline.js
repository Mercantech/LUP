(() => {
    'use strict';
    const scenarios = ['normal', 'broken', 'bug'];
    const actions = [
        ['feature', 'Push feature'],
        ['main', 'Flet i main'],
        ['build', 'Byg image'],
        ['start', 'Start container'],
        ['check', 'Tjek svar'],
        ['rollback', 'Gendan v1']
    ];
    const stops = [
        ['git', 'GitHub', 'branch'],
        ['hook', 'Dokploy', 'trigger'],
        ['image', 'Docker', 'artifact'],
        ['live', 'Trafik til', 'route']
    ];
    const probes = [
        ['health', '/health'],
        ['version', '/version'],
        ['loan', '/loans/2'],
        ['limit', '/loans/3']
    ];
    const template = `
        <div class="pipe-options">
            <b>LoanDesk · Simulation</b>
            <div role="group" aria-label="Vælg et nyt forsøg">
                <button type="button" data-pipe="normal">Normal drift</button>
                <button type="button" data-pipe="broken">Buildfejl</button>
                <button type="button" data-pipe="bug">Fejl i API</button>
            </div>
            <button type="button" data-pipe="reset">Nulstil</button>
        </div>
        <div class="pipe-screen" data-syntax-theme="dark">
            <div class="pipe-path">
                ${stops.map(([key, title, detail], i) => `
                    <div class="pipe-stop">
                        <span class="pipe-marker" aria-hidden="true">0${i + 1}</span>
                        <span class="pipe-label">${title}</span>
                        <strong data-pipe-field="${key}"></strong>
                        <small data-pipe-field="${detail}"></small>
                    </div>`).join('')}
            </div>
            <div class="pipe-probes">
                ${probes.map(([key, path]) => `
                    <div class="pipe-probe">
                        <code data-syntax="http">GET ${path}</code>
                        <code data-syntax="${key === 'health' ? 'text' : 'json'}" data-pipe-field="${key}"></code>
                        <span>Ikke målt</span>
                    </div>`).join('')}
            </div>
        </div>
        <div class="pipe-tools">
            ${actions.map(([key, label]) => `<button type="button" data-pipe="${key}">${label}</button>`).join('')}
        </div>
        <p class="pipe-feedback" aria-live="polite"></p>`;

    function initial(mode) {
        return {
            mode, phase: 'local', checked: false,
            message: 'En elev har to lån. I v2 skal eleven kunne låne et stativ som tredje ting. Tjek svarene fra v1, eller send din gren til GitHub.'
        };
    }

    // The faulty endpoint passes an inflated count to an otherwise correct policy.
    function execute(state, key) {
        switch (key) {
            case 'feature':
                state.phase = 'feature';
                return 'GitHub har sendt en push-hændelse. Dokploy følger kun main i denne opsætning. Din gren starter derfor ingen udrulning.';
            case 'main':
                state.phase = 'queued';
                return 'CI var grøn, og din makker godkendte din PR. Da du flettede i main, sendte GitHub en webhook til Dokploy. Hvilken version er i drift?';
            case 'build':
                if (state.mode === 'broken') {
                    state.phase = 'failed';
                    return 'Docker kunne ikke kopiere projektfilen. Derfor blev containeren aldrig udskiftet. Tjek svarene, og prøv igen med Normal drift.';
                }
                state.phase = 'built';
                return 'Dokploy har hentet koden, og Docker har bygget et image med v2. Vi har beholdt det gamle image. Hvilken version betjener eleven lige nu?';
            case 'start':
                state.phase = 'running';
                state.checked = false;
                return 'Compose har erstattet containeren. Der kan have været en kort pause. Tjek nu, om eleven kan få det tredje lån og bliver afvist ved det fjerde.';
            case 'check':
                state.checked = true;
                if (state.phase === 'restored') {
                    return 'v1 svarer igen, og den gamle grænse på to lån gælder. Ændringen ligger stadig på main. Hvad sker der ved næste udrulning fra den gren?';
                }
                if (state.phase === 'failed') {
                    return 'Docker kunne ikke bygge dit image, men v1 svarer stadig. Find den første fejl i loggen. Tjek filens sti, og se hvilke filer Docker får med.';
                }
                if (state.phase !== 'running') {
                    return 'Eleven rammer v1. Ved to aktive lån afviser den et tredje. Prøv at sende ændringen helt frem til den nye container, og tjek igen.';
                }
                return state.mode === 'bug'
                    ? 'v2 svarer, men API’et tæller stativet med for tidligt og sender 3 til reglen i stedet for 2. Enhedstesten dækkede kun reglen. Prøv Gendan v1.'
                    : 'v2 tillader det tredje lån og afviser det fjerde. Hvilken af de fire målinger viser, at eleven faktisk kan låne stativet?';
            case 'rollback':
                state.phase = 'restored';
                state.checked = false;
                return 'Du har selv valgt at starte det gemte v1-image igen. Det ændrer hverken Git eller gemte data. Hvilke svar skal du se nu?';
        }
    }

    // Each presenter step starts at a distinct point on the same faulty release.
    function preset(step) {
        const state = initial(step ? 'bug' : 'normal');
        for (const [action] of actions.slice(0, step)) state.message = execute(state, action);
        if (step === actions.length) state.message = execute(state, 'check');
        return state;
    }

    function draw(host, state, animate) {
        const {phase, mode, checked} = state;
        const triggered = !['local', 'feature'].includes(phase);
        const failed = phase === 'failed';
        const built = ['built', 'running', 'restored'].includes(phase);
        const live = phase === 'running';
        const version = live ? 'v2' : 'v1';
        const button = name => host.querySelector('[data-pipe="' + name + '"]');
        const field = name => host.querySelector('[data-pipe-field="' + name + '"]');
        const set = (key, value) => {
            const node = field(key);
            if (node.textContent !== value) node.textContent = value;
        };
        function stop(key, label, detail, note, color) {
            set(key, label);
            set(detail, note);
            field(key).parentElement.dataset.tone = color;
        }
        stop('git', triggered ? 'PR flettet' : phase === 'feature' ? 'Push modtaget' : 'Lokal ændring',
            'branch', triggered ? 'main' : 'feature/loan-limit', phase === 'local' ? 'wait' : 'done');
        stop('hook', triggered ? 'Webhook' : phase === 'feature' ? 'Anden gren' : 'Venter på push',
            'trigger', triggered ? 'main matcher' : 'Følger main', triggered ? 'done' : phase === 'feature' ? 'skip' : 'wait');
        stop('image', failed ? 'Buildfejl' : built ? 'Image klar' : triggered ? 'I kø' : 'Afventer',
            'artifact', failed ? 'COPY failed' : built ? 'loandesk:v2' : 'Intet nyt image', failed ? 'bad' : built ? 'done' : 'wait');
        stop('live', version, 'route', phase === 'restored' ? 'Gendannet' : 'Aktiv container', 'live');
        field('live').parentElement.dataset.active = String(live);

        const canBorrow = count => {
            const activeLoans = live && mode === 'bug' ? count + 1 : count;
            return activeLoans < (live ? 3 : 2);
        };
        const results = {
            health: '200 ok',
            version: JSON.stringify({ version }),
            loan: JSON.stringify({ canBorrow: canBorrow(2) }),
            limit: JSON.stringify({ canBorrow: canBorrow(3) })
        };
        for (const [key] of probes) {
            const node = field(key);
            node.hidden = !checked;
            node.nextElementSibling.hidden = checked;
            set(key, checked ? results[key] : '');
            node.parentElement.dataset.failed = String(checked && live && key === 'loan' && !canBorrow(2));
        }
        for (const name of scenarios) button(name).setAttribute('aria-pressed', String(mode === name));
        button('feature').disabled = phase !== 'local';
        button('main').disabled = phase !== 'feature';
        button('build').disabled = phase !== 'queued';
        button('start').disabled = phase !== 'built';
        button('rollback').disabled = !live;
        const feedback = host.querySelector('.pipe-feedback');
        feedback.textContent = state.message;
        window.SlideSyntax.highlight(host);
        if (animate) {
            feedback.animate([{ opacity: .3, transform: 'translateY(8px)' }, { opacity: 1, transform: 'none' }], { duration: 230 });
            const focus = { feature: 'git', queued: 'hook', built: 'image', failed: 'image', running: 'live', restored: 'live' }[phase];
            const active = checked ? host.querySelector('.pipe-probes') : focus && field(focus).parentElement;
            active?.animate([{ opacity: .25 }, { opacity: 1 }], { duration: 350 });
        }
    }

    const states = new Map();
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    window.pipelineLab = ({ slide, step, animate }) => {
        const host = slide.querySelector('.workbench');
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const button = event.target.closest('button[data-pipe]');
                if (!button || button.disabled) return;
                const current = Number(slide.dataset.step);
                const action = button.dataset.pipe;
                if (action === 'reset' || scenarios.includes(action)) {
                    states.set(current, initial(action === 'reset' ? 'normal' : action));
                } else {
                    const state = states.get(current);
                    state.message = execute(state, action);
                }
                draw(host, states.get(current), !reduced.matches);
            });
        }
        draw(host, states.get(step), animate);
    };
})();
