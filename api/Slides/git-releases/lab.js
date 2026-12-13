(() => {
    'use strict';
    const versions = { patch: '1.4.3', minor: '1.5.0', major: '2.0.0' };
    const changes = [
        ['fix', 'Ret lånegrænsen', 'Tre aktive lån skal give et nej som aftalt.'],
        ['route', 'Tilføj et opslag', 'Klienten kan nu spørge om lånegrænsen.'],
        ['rename', 'Erstat svarfeltet', 'Fjern <code data-syntax="json">"canBorrow"</code>, og brug <code data-syntax="json">"allowed"</code>.']
    ];
    const template = `
        <div class="sem-changes" role="group" aria-label="Vælg ændringer">
            <div class="sem-title">
                <h3>1. Vælg én eller flere ændringer</h3>
                <button type="button" data-semver="reset">Nulstil</button>
            </div>
            ${changes.map(([key, title, caption]) => `
                <button type="button" data-change="${key}">
                    <b aria-hidden="true"></b>
                    <span><strong>${title}</strong>${caption}</span>
                </button>`).join('')}
        </div>
        <div class="sem-preview" data-syntax-theme="dark">
            <h3>LoanDesk · Simulerede svar</h3>
            ${[['two', '/loans/2'], ['three', '/loans/3'], ['limits', '/limits']].map(([key, path]) => `
                <p><code data-syntax="http">GET ${path}</code><code data-semver="${key}"></code></p>`).join('')}
            <div>Klient fra 1.4.2 <strong data-semver="client"></strong></div>
        </div>
        <div class="sem-choice" role="group" aria-label="Afprøv versionsnummer">
            <h3>2. Giv et bud</h3>
            ${Object.keys(versions).map(name => `<button type="button" data-bump="${name}">${name}</button>`).join('')}
            <div>1.4.2 <span aria-hidden="true">→</span> <strong data-semver="result"></strong></div>
        </div>
        <p data-semver="feedback" aria-live="polite"></p>`;

    const states = new Map();
    function preset(step) {
        const [keys, bump] = [
            [[], null],
            [['fix'], 'patch'],
            [['route'], 'minor'],
            [['rename'], 'major'],
            [['fix', 'route', 'rename'], 'minor'],
            [['fix', 'route', 'rename'], 'major']
        ][step];
        return { selected: new Set(keys), bump };
    }

    function explain(selected, bump) {
        if (!selected.size) return ['ready', 'Den gamle klient læser feltet canBorrow. Vælg en ændring, og se, om den stadig kan læse svaret. Hvad sker der ved tre aktive lån?'];
        if (!bump) return ['pending', 'Sammenlign svarene med den gamle aftale. Hvad er det mindste versionsspring, der dækker alle dine ændringer?'];
        if (selected.has('rename')) {
            if (bump !== 'major') return ['wrong', 'Prøv igen. Den gamle klient leder stadig efter canBorrow. Dit bud lover, at den kan fortsætte uændret. Hvilket tal advarer om bruddet?'];
            return ['correct', selected.size > 1
                ? 'Korrekt. Ét brud på aftalen er nok til at kræve 2.0.0, uanset hvad du ellers tager med. Den gamle klient skal stadig tilpasses.'
                : 'Korrekt. Feltet canBorrow er væk. Klienten skal nu læse allowed. Major stiger til 2, og de to andre tal nulstilles.'];
        }
        if (selected.has('route')) {
            if (bump === 'patch') return ['wrong', 'Prøv igen. Vi tilbyder en ny funktion, som gamle klienter kan ignorere. Hvilket tal viser, at API’et kan mere?'];
            if (bump === 'major') return ['wrong', 'Prøv et mindre spring. De gamle kald har stadig samme aftale. Klienten kan vente med at bruge den nye rute.'];
            return ['correct', selected.has('fix')
                ? 'Korrekt. Den nye rute kræver 1.5.0. Fejlrettelsen er med i samme udgivelse, så du skal ikke også lægge én til patch.'
                : 'Korrekt. Den nye rute er valgfri. Den gamle klient kan stadig læse sine svar. Minor stiger til 5, og patch nulstilles.'];
        }
        return bump === 'patch'
            ? ['correct', 'Korrekt. Ved tre lån svarer API’et nu nej, præcis som aftalt. Det er en fejlrettelse. Kun patch stiger, fra 2 til 3.']
            : ['wrong', 'Prøv et mindre spring. Svaret ændrer sig, fordi den gamle version brød sin egen regel. Hvilket tal bruges til en ren fejlrettelse?'];
    }

    function draw(host, { selected, bump }, animate) {
        const field = name => host.querySelector('[data-semver="' + name + '"]');
        const rename = selected.has('rename');
        const key = rename ? 'allowed' : 'canBorrow';
        const response = (name, value) => {
            const node = field(name);
            node.dataset.syntax = value ? 'json' : 'http';
            node.textContent = value ? JSON.stringify(value) : 'HTTP/1.1 404 Not Found';
            window.SlideSyntax.highlight(node);
        };
        response('two', { [key]: true });
        response('three', { [key]: !selected.has('fix') });
        response('limits', selected.has('route') ? { maxLoans: 3 } : null);
        const client = field('client');
        client.textContent = rename ? 'Felt mangler' : 'Kan læse svaret';
        client.classList.toggle('sem-broken', rename);
        for (const button of host.querySelectorAll('[data-change]')) {
            button.setAttribute('aria-pressed', String(selected.has(button.dataset.change)));
        }
        for (const button of host.querySelectorAll('[data-bump]')) {
            button.disabled = !selected.size;
            button.setAttribute('aria-pressed', String(bump === button.dataset.bump));
        }
        const result = field('result');
        result.textContent = bump ? versions[bump] : selected.size ? 'Vælg version' : '1.4.2';
        result.classList.toggle('sem-pending', Boolean(selected.size && !bump));
        const [verdict, message] = explain(selected, bump);
        const feedback = field('feedback');
        feedback.dataset.verdict = verdict;
        feedback.textContent = message;
        if (animate) {
            feedback.animate([{ opacity: 0.4, transform: 'translateY(8px)' }, { opacity: 1, transform: 'none' }], { duration: 230 });
        }
    }

    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    window.renderWorkshop = ({ slide, step, animate }) => {
        const host = slide.querySelector('[data-workshop="version"]');
        if (!host) return;
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const button = event.target.closest('button');
                if (!button || button.disabled) return;
                const current = Number(slide.dataset.step);
                const state = states.get(current);
                const { change, bump, semver } = button.dataset;
                if (semver === 'reset') states.set(current, preset(0));
                if (change) {
                    if (state.selected.has(change)) state.selected.delete(change);
                    else state.selected.add(change);
                    state.bump = null;
                }
                if (bump) state.bump = bump;
                draw(host, states.get(current), !reduced.matches);
            });
        }
        draw(host, states.get(step), animate);
    };
})();
