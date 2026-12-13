(() => {
    'use strict';

    const template = `
        <div class="pr-window">
            <div class="pr-bar" data-syntax-theme="dark">
                <b data-pr-field="title"></b>
                <code data-syntax="text">main ← feature/loan-limit</code>
                <span data-pr-field="version"></span>
                <button type="button" data-pr="reset">Nulstil</button>
            </div>
            <div class="pr-diff">
                <div class="pr-file"><code data-syntax="text">LoanPolicy.cs</code><span>C#</span></div>
                <div class="pr-line"><code data-syntax="csharp">public static bool CanBorrow(int activeLoans)</code></div>
                <div class="pr-line pr-removed"><b aria-label="Fjernet">−</b><code data-syntax="csharp">    =&gt; activeLoans &lt; 2;</code></div>
                <div class="pr-line pr-added"><b aria-label="Tilføjet">+</b><code data-syntax="csharp" data-pr-field="code"></code></div>
            </div>
            <div class="pr-probe">
                <strong>Issue #12 · Højst tre lån</strong>
                <span>Hvor mange lån har eleven nu?</span>
                <div class="pr-inputs">
                    <button type="button" data-pr="two">2 aktive lån</button>
                    <button type="button" data-pr="three">3 aktive lån</button>
                </div>
                <b data-pr-field="outcome"></b>
            </div>
            <div class="pr-status">
                <div>Review <strong data-pr-field="review"></strong></div>
                <div>CI · <code data-syntax="shell">dotnet test</code> <strong data-pr-field="ci"></strong></div>
                <div>Fletning <strong data-pr-field="gate"></strong></div>
            </div>
        </div>
        <div class="pr-actions">
            <button type="button" data-pr="request">Bed om rettelse</button>
            <button type="button" data-pr="push">Push rettelse</button>
            <button type="button" data-pr="test">Kør test</button>
            <button type="button" data-pr="approve">Godkend</button>
            <button type="button" data-pr="merge">Flet</button>
        </div>
        <div class="pr-feedback" role="status"></div>`;

    // Review and CI are independent gates in this practice repository.
    const ready = state => state.approved && state.ci === 'pass';
    const canBorrow = (state, activeLoans) => state.fixed ? activeLoans < 3 : activeLoans <= 3;

    function apply(state, action) {
        switch (action) {
            case 'two':
            case 'three':
                state.input = action === 'two' ? 2 : 3;
                if (state.input === 2) return 'Det tredje lån går igennem. Det opfylder den ene del af kravet. Hvad sker der med det fjerde?';
                return state.fixed
                    ? 'Med tre aktive lån er eleven ved grænsen. Den nye betingelse afviser det fjerde lån.'
                    : 'Fejl! Tre aktive lån opfylder stadig betingelsen. Eleven får et fjerde lån. Hvilket tegn skal væk?';
            case 'request':
                state.requested = true;
                state.approved = false;
                return 'Du beder forfatteren afvise lån nummer fire og teste grænsen. Hvem skal nu ændre koden?';
            case 'push': {
                const approved = state.approved;
                state.fixed = true;
                state.input = null;
                state.ci = 'pending';
                state.approved = false;
                return approved
                    ? 'Forfatteren har pushet en rettelse. I dette projekt bortfalder den gamle godkendelse ved en kodeændring. Tjek den nye version.'
                    : 'Forfatteren har fjernet lighedstegnet på samme branch. PR-nummeret er uændret. Prøv begge grænser igen, og kør testene.';
            }
            case 'test': {
                const passed = [true, true, true, false].every((expected, count) => canBorrow(state, count) === expected);
                state.ci = passed ? 'pass' : 'fail';
                if (!passed) return 'CI tester 0, 1, 2 og 3 aktive lån. Kun den sidste test fejler. Eleven fik lov til at låne en fjerde ting.';
                return state.approved
                    ? 'Alle fire test består, og en anden udvikler har godkendt ændringen. Nu kan I flette.'
                    : 'Alle fire test består. I vores projekt skal en anden udvikler også gennemgå og godkende den nye kode.';
            }
            case 'approve':
                state.approved = true;
                state.requested = false;
                if (state.ci === 'fail') return 'Din godkendelse ændrer ikke den røde test. Bed forfatteren rette fejlen, og afprøv den nye kode.';
                return ready(state)
                    ? 'Din godkendelse og alle fire test gælder den nyeste version. Er rettelsen allerede på main?'
                    : 'Du har godkendt som kollega. CI mangler stadig at teste koden. Kan en godkendelse alene få ændringen ind på main?';
            case 'merge':
                if (state.ci === 'fail') return 'Fletning afvist. Her kræver main grøn CI. Selv en godkendelse kan ikke få den fejlende test til at bestå.';
                if (state.ci !== 'pass') return 'Fletning afvist. I vores projekt skal alle fire test bestå, og en kollega skal godkende den aktuelle kode.';
                if (!state.approved) return 'Fletning afvist. Alle fire test består, men main kræver også en godkendelse fra en anden udvikler.';
                state.merged = true;
                return 'Nu er rettelsen på main. Med to lån kan eleven låne én ting mere. Med tre lån bliver eleven afvist.';
        }
    }

    const presets = [
        [],
        ['three'],
        ['three', 'test', 'request'],
        ['push'],
        ['push', 'three', 'test', 'approve'],
        ['push', 'three', 'test', 'approve', 'merge']
    ];
    function start(step) {
        const state = {
            input: null, approved: false, requested: false, ci: 'pending', fixed: false, merged: false,
            message: 'Her kræver main både grøn CI og en kollegas godkendelse. Afprøv, om eleven kan få et nyt lån med to eller tre aktive lån.'
        };
        for (const action of presets[step]) state.message = apply(state, action);
        return state;
    }

    function paint(host, state, animate) {
        const button = action => host.querySelector(`[data-pr="${action}"]`);
        const field = name => host.querySelector(`[data-pr-field="${name}"]`);
        function set(name, value, tone = '') {
            const node = field(name);
            if (node.textContent !== value) node.textContent = value;
            node.dataset.tone = tone;
        }
        set('title', state.merged ? 'PR #18 · Flettet' : 'PR #18 · Åben');
        set('version', state.fixed ? 'Version 2' : 'Version 1');
        set('code', state.fixed ? '    => activeLoans < 3;' : '    => activeLoans <= 3;');
        set('review', state.approved ? 'Godkendt' : state.requested ? 'Rettelse ønsket' : 'Afventer',
            state.approved ? 'good' : state.requested ? 'bad' : '');
        set('ci', {pending: 'Afventer', pass: '4 af 4 består', fail: '1 af 4 fejler'}[state.ci],
            state.ci === 'pass' ? 'good' : state.ci === 'fail' ? 'bad' : '');
        set('gate', state.merged ? 'Flettet' : ready(state) ? 'Klar' : 'Blokeret', ready(state) ? 'good' : '');
        if (state.input === null) set('outcome', 'Prøv at låne én ting mere.');
        else {
            const allowed = canBorrow(state, state.input);
            const result = allowed ? `Tilladt · ${state.input + 1} lån i alt` : `Afvist · stadig ${state.input} lån`;
            set('outcome', result, allowed === (state.input < 3) ? 'good' : 'bad');
        }
        button('two').setAttribute('aria-pressed', String(state.input === 2));
        button('three').setAttribute('aria-pressed', String(state.input === 3));
        button('request').disabled = state.fixed || state.requested;
        button('push').disabled = state.fixed;
        button('approve').disabled = state.approved;
        button('test').disabled = state.merged;
        button('merge').disabled = state.merged;
        button('merge').classList.toggle('pr-ready', ready(state));
        const feedback = host.querySelector('.pr-feedback');
        feedback.textContent = state.message;
        window.SlideSyntax.highlight(host);
        if (animate) feedback.animate([{ opacity: .4, transform: 'translateY(8px)' }, { opacity: 1, transform: 'none' }], { duration: 230 });
    }

    // Keep an independent experiment for every presenter step. Reset always returns to version one.
    const states = new Map();
    window.renderWorkshop = ({ slide, step, animate }) => {
        const host = slide.querySelector('.workbench');
        if (!states.has(step)) states.set(step, start(step));
        if (!host.querySelector('.pr-window')) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const action = event.target.closest('[data-pr]')?.dataset.pr;
                if (!action) return;
                const current = Number(slide.dataset.step);
                if (action === 'reset') states.set(current, start(0));
                const state = states.get(current);
                if (action !== 'reset') state.message = apply(state, action);
                paint(host, state, !matchMedia('(prefers-reduced-motion: reduce)').matches);
            });
        }
        paint(host, states.get(step), animate);
    };
})();
