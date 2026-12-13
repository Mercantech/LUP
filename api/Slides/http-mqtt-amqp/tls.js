// A full TLS 1.3 exchange with ephemeral key shares and server authentication.
// RFC 8446 section 2, figure 1. Each row represents a flight or part of one.
(() => {
    'use strict';

    const perspectives = { client: 'App', server: 'Server', observer: 'Tilskuer' };
    const scenarios = { normal: 'Normal drift', mismatch: 'Forkert navn', busy: 'HTTP 503' };
    const directions = [1, -1, -1, 1, 1, -1];
    const pending = ['Klienten starter', 'Serverens valg', 'Serverens identitet', 'Appens kontrol', 'Forespørgsel', 'Svar'];
    const views = new WeakMap();

    function describe(step, perspective, scenario) {
        const observer = perspective === 'observer';
        const server = perspective === 'server';
        const mismatch = scenario === 'mismatch';
        const busy = scenario === 'busy';
        const host = mismatch ? 'gate.parking.test' : 'api.parking.test';

        // Describe what the selected participant knows, not the contents of a packet capture.
        if (step === 0) return {
            title: 'En åben hilsen',
            body: observer
                ? 'Jeg kan læse servernavnet i denne hilsen og se appens offentlige nøgleværdi. Appens private nøgle bliver på enheden.'
                : server
                    ? 'Appen foreslår TLS 1.3 og sender en offentlig nøgleværdi. Jeg vælger en fælles metode til nøgleudveksling.'
                    : 'Jeg vil spørge om plads 42. Først foreslår jeg TLS 1.3 og sender en offentlig nøgleværdi. Jeg holder min private nøgle for mig selv.',
            detail: 'api.parking.test',
            note: 'Kan en tilskuer se, hvilken plads appen spørger om?'
        };
        if (step === 1) return {
            title: observer ? 'To offentlige værdier' : 'Samme hemmelighed',
            body: observer
                ? 'Jeg ser begge offentlige nøgleværdier. De er ikke nok til, at jeg kan beregne den fælles hemmelighed.'
                : 'Jeg kombinerer min egen private nøgle med modpartens offentlige værdi. Vi beregner samme hemmelighed hver for sig.',
            detail: 'X25519  ·  ECDHE',
            note: 'Begge bruger HKDF til at udlede nøgler, så resten af håndtrykket er krypteret.'
        };
        if (observer) {
            if (mismatch && step >= 4) return {
                title: 'Forbindelsen stopper',
                body: 'Jeg ser, at trafikken stopper. De krypterede beskeder fortæller mig ikke, om fejlen skyldes et forkert navn.',
                detail: 'Ingen nye data',
                note: 'Skift til appen. Hvilken forklaring kan den give?'
            };
            return {
                title: 'Indholdet er skjult',
                body: 'Jeg ser stadig retning, størrelse og tidspunkt. Uden nøglerne kan jeg ikke læse beskederne efter ServerHello.',
                detail: directions[step] > 0 ? 'App  →  Server' : 'Server  →  App',
                note: step < 4
                    ? 'Hvilke oplysninger er synlige, hvis du skifter til serverens synsvinkel?'
                    : 'Kan man se, om plads 42 er ledig? Skift til appens synsvinkel.'
            };
        }
        if (step === 2) return {
            title: server ? 'Mit bevis' : 'Hvem svarer?',
            body: server
                ? 'Jeg sender certifikatkæden. Med min signatur på håndtrykket viser jeg, at jeg råder over den private nøgle til certifikatet.'
                : 'Jeg kontrollerer certifikatets gyldighed og kæden til en rod, jeg stoler på. Jeg sammenligner også navnet med api.parking.test.',
            detail: host,
            note: 'Hører navnet i certifikatet til den server, som appen vil kontakte?'
        };
        if (mismatch && step === 3) return {
            title: server ? 'Appen afbrød' : 'Forkert servernavn',
            body: server
                ? 'Jeg modtager en krypteret TLS-fejl fra appen. Den afbryder forbindelsen, før den sender sit HTTP-kald.'
                : 'Jeg forventede api.parking.test. Certifikatet gælder kun for gate.parking.test. Jeg sender en TLS-fejl og afbryder forbindelsen.',
            detail: 'TLS afbrudt',
            note: 'Hvorfor ville det være farligt at stole på et certifikat for en anden server?'
        };
        if (mismatch && step === 4) return {
            title: 'Intet opslag',
            body: server
                ? 'Jeg fik en TLS-fejl, men modtog aldrig en forespørgsel om en plads. Jeg ved ikke, hvad appen ville spørge om.'
                : 'Jeg kender serverens adresse, men dens identitet er ikke bekræftet. Derfor sender jeg ikke forespørgslen om plads 42.',
            detail: 'Intet HTTP-kald',
            note: 'Kan der komme et HTTP-svar, hvis serveren aldrig får kaldet?'
        };
        if (mismatch) return {
            title: 'Ingen statuskode',
            body: server
                ? 'Forbindelsen blev afbrudt under håndtrykket. Appen fik derfor ingen data om pladsen fra mig.'
                : 'Jeg afviste certifikatet for gate.parking.test. Uden en sikker forbindelse kan jeg hverken få en HTTP-statuskode eller en ny måling.',
            detail: 'Intet HTTP-svar',
            note: 'Vælg HTTP 503. Hvad kan appen nu konkludere om forbindelsen?'
        };
        if (step === 3) return {
            title: 'Håndtrykket er slut',
            body: server
                ? 'Jeg kontrollerer appens Finished. Nu ved jeg, at den har de rigtige nøgler. Jeg har endnu ikke identificeret bilisten.'
                : 'Jeg har kontrolleret navnet, signaturen og serverens Finished. Med min egen Finished bekræfter jeg, at vi er enige om håndtrykket.',
            detail: 'TLS 1.3  ·  AES-128-GCM',
            note: 'Vi bruger nye, symmetriske nøgler til HTTP-trafikken. Hver retning har sin egen.'
        };
        if (step === 4) return {
            title: server ? 'Jeg kan læse stien' : 'Nu spørger jeg',
            body: server
                ? 'Jeg kontrollerer, at data er uændrede, og dekrypterer kaldet. Nu kan jeg se, at appen spørger om plads 42.'
                : 'Jeg sender mit HTTP-kald gennem TLS. Stien er krypteret undervejs. Serveren kan dekryptere den med sin nøgle.',
            detail: 'GET /spaces/42 HTTP/1.1',
            syntax: 'http',
            note: 'Skift til tilskueren. Hvilke dele af kaldet kan man læse uden nøglerne?'
        };
        return busy ? {
            title: 'Serveren er overbelastet',
            body: server
                ? 'Jeg har modtaget kaldet. Jeg er midlertidigt overbelastet og sender derfor et krypteret fejlsvar.'
                : 'Jeg kan dekryptere svaret fra serveren. Serveren er overbelastet. Pladsens status er stadig ukendt.',
            detail: '503 Service Unavailable',
            syntax: 'http',
            note: 'TLS lykkedes. HTTP gav en fejl. Sammenlign med et forkert servernavn.'
        } : {
            title: 'Plads 42 er ledig',
            body: server
                ? 'Jeg sender måling 18 til appen. På nettet er indholdet krypteret, men jeg kan selv læse det.'
                : 'Jeg dekrypterer svaret. Måling 18 viser, at pladsen er ledig. Både appen og serveren kan læse den.',
            detail: '{"id":42,"occupied":false,"seq":18}',
            syntax: 'json',
            note: 'TLS beskytter svaret undervejs. Hvornår blev pladsen sidst målt?'
        };
    }

    function draw(view, step, animate) {
        const { root, perspective, scenario } = view;
        const mismatch = scenario === 'mismatch';
        const messages = ['ClientHello', 'ServerHello', 'Certifikat · signatur · Finished',
            mismatch ? 'TLS-fejl' : 'Finished', 'GET /spaces/42',
            scenario === 'busy' ? '503 Service Unavailable' : '200 OK'];

        root.querySelectorAll('button[data-option]').forEach(button => {
            button.setAttribute('aria-pressed', String(view[button.dataset.option] === button.value));
        });

        const rows = root.querySelectorAll('.tls-message');
        rows.forEach((row, i) => {
            const waiting = i > step;
            const cancelled = mismatch && !waiting && i > 3;
            const unreadable = perspective === 'observer' && i >= 2;
            const active = i === step;
            const error = !unreadable && ((mismatch && i === 3) || (scenario === 'busy' && i === 5));
            row.dataset.state = cancelled ? 'cancelled' : waiting ? 'waiting' : error ? 'error' : 'sent';
            row.setAttribute('aria-current', active ? 'step' : 'false');
            const missing = unreadable ? 'Ingen trafik' : i === 4 ? 'Intet HTTP-kald' : 'Intet HTTP-svar';
            const caption = cancelled ? missing : waiting ? pending[i] : unreadable ? 'Krypteret' : messages[i];
            const label = row.querySelector('.tls-label');
            const code = !cancelled && !waiting && !unreadable && i >= 4;
            if (code) {
                const snippet = document.createElement('code');
                snippet.dataset.syntax = 'http';
                snippet.textContent = caption;
                label.replaceChildren(snippet);
            } else label.textContent = caption;
            const direction = directions[i] > 0 ? 'App til server' : 'Server til app';
            row.setAttribute('aria-label', cancelled ? caption : direction + ', ' + caption);
            if (active && !cancelled && animate) {
                const packet = row.querySelector('.tls-packet');
                const from = directions[i] > 0 ? '0%' : '100%';
                const to = directions[i] > 0 ? '100%' : '0%';
                packet.animate([{ left: from, opacity: 1 }, { left: to, opacity: 1 }],
                    { duration: 540, easing: 'ease-in-out' });
            }
        });

        const data = describe(step, perspective, scenario);
        root.querySelector('.tls-count').textContent = '0' + (step + 1) + ' / 06';
        root.querySelector('.tls-role').textContent = perspectives[perspective];
        root.querySelector('.tls-title').textContent = data.title;
        root.querySelector('.tls-body').textContent = data.body;
        root.querySelector('.tls-note').textContent = data.note;
        const detail = document.createElement(data.syntax ? 'code' : 'span');
        if (data.syntax) detail.dataset.syntax = data.syntax;
        detail.textContent = data.detail;
        root.querySelector('.tls-detail').replaceChildren(detail);
        window.SlideSyntax?.highlight(root);
    }

    function setup(root) {
        const view = { root, scenario: 'normal', perspective: 'client', step: 0 };
        function options(key, labels) {
            return Object.entries(labels).map(([value, name]) =>
                `<button type="button" data-option="${key}" value="${value}">${name}</button>`).join('');
        }
        root.innerHTML = `
            <div class="tls-options">
                <div role="group" aria-label="Forløb">${options('scenario', scenarios)}</div>
                <div role="group" aria-label="Synsvinkel">${options('perspective', perspectives)}</div>
                <button type="button" class="tls-reset">Nulstil valg</button>
            </div>
            <div class="tls-layout">
                <div class="tls-board" data-syntax-theme="dark">
                    <div class="tls-head"><span>App</span><span>TLS 1.3</span><span>Server</span></div>
                    <div class="tls-lanes" role="list" aria-label="Beskeder i rækkefølge">
                        ${directions.map(dir => `<div role="listitem" class="tls-message" data-direction="${dir}">
                            <span class="tls-label"></span><span class="tls-packet"></span>
                        </div>`).join('')}
                    </div>
                    <div class="tls-legend"><span>Klartekst</span><span>Krypteret</span><span>Krypteret fejl</span></div>
                </div>
                <div class="tls-readout" aria-live="polite">
                    <div class="tls-meta"><span class="tls-role"></span><span class="tls-count"></span></div>
                    <div class="tls-title" role="heading" aria-level="3"></div>
                    <div class="tls-body"></div>
                    <div class="tls-detail" data-syntax-theme="light"></div>
                    <div class="tls-note"></div>
                </div>
            </div>`;
        root.addEventListener('click', event => {
            const button = event.target.closest('button');
            if (!button) return;
            if (button.dataset.option) view[button.dataset.option] = button.value;
            else {
                view.scenario = 'normal';
                view.perspective = 'client';
            }
            draw(view, view.step, false);
        });
        views.set(root, view);
        return view;
    }

    window.tlsLab = ({ slide, step, animate }) => {
        const root = slide.querySelector('.lab-view');
        const view = views.get(root) ?? setup(root);
        view.step = step;
        draw(view, step, animate);
    };
})();
