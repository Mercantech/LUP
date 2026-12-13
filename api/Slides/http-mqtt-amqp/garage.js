// The interactive finale keeps a separate experiment at each presenter step.
(() => {
    'use strict';

    const template = `
        <div class="garage-map">
            <div class="g-bay">
                <span class="g-space">Plads 42</span>
                <svg width="312" height="548" viewBox="0 0 312 548" aria-hidden="true">
                    <path d="M56 341V78H254V341 M0 341H56 M254 341H312" fill="none" stroke="#90a9ac" stroke-width="5"/>
                    <path d="M92 89H218" stroke="#ffda54" stroke-width="11" stroke-dasharray="17 6"/>
                    <path d="M0 421H312" stroke="#91a8a9" stroke-width="5" stroke-dasharray="38 24"/>
                    <path d="M120 226H191L155 190Z" fill="#6ee2c0"/>
                    <path d="M155 225V283" fill="none" stroke="#6ee2c0" stroke-width="18"/>
                    <g class="g-car">
                        <rect x="99" y="115" width="120" height="213" rx="32" fill="#081b23" opacity=".65"/>
                        <path d="M98 150V185M98 254V287M213 150V185M213 254V287" stroke="#081b23" stroke-width="12" stroke-linecap="round"/>
                        <rect x="98" y="107" width="115" height="213" rx="26" fill="#ffda54"/>
                        <rect x="105" y="114" width="101" height="198" rx="21" fill="none" stroke="#d39a23" stroke-width="3"/>
                        <path d="M113 144Q155 133 198 144L204 258Q155 270 107 258Z" fill="#102c37"/>
                        <path d="M119 146Q155 137 191 146L187 163H124Z M114 254L126 226H184L197 254Q160 262 114 254Z" fill="#496d77"/>
                        <rect x="118" y="165" width="75" height="64" rx="9" fill="#ffda54"/>
                        <path d="M109 205H120M194 205H204M96 235L87 241M215 235L224 241" stroke="#ffda54" stroke-width="7" stroke-linecap="round"/>
                        <path d="M115 119L135 116M176 116L196 119" stroke="#db5134" stroke-width="8" stroke-linecap="round"/>
                        <path d="M110 294L130 302M181 302L201 294" stroke="#fffde8" stroke-width="10" stroke-linecap="round"/>
                        <path d="M139 308H172" stroke="#102c37" stroke-width="6" stroke-linecap="round"/>
                    </g>
                    <circle cx="277" cy="122" r="13" fill="#6ee2c0" stroke="#102c37" stroke-width="5"/>
                    <path d="M258 110Q250 122 258 134M246 102Q232 122 246 142" stroke="#6ee2c0" stroke-width="4" fill="none" stroke-linecap="round"/>
                </svg>
                <strong class="g-sensor"></strong>
                <button type="button" class="g-drive" data-g="drive"></button>
            </div>
            <svg class="g-wires" width="1472" height="548" viewBox="0 0 1472 548" aria-hidden="true">
                <g stroke="currentColor" fill="none" stroke-width="4" stroke-linejoin="round">
                    <path data-route="publish" d="M289 122H447"/>
                    <path d="M434 112L446 122L434 132"/>
                    <g class="g-sign-wire">
                        <path data-route="display" d="M690 105H802"/>
                        <path d="M790 95L802 105L790 115"/>
                    </g>
                    <path data-route="update" d="M690 160H746V255H802"/>
                    <path d="M790 245L802 255L790 265"/>
                    <path data-route="query" d="M1218 245H1076"/>
                    <path d="M1088 235L1076 245L1088 255"/>
                    <path data-route="reply" d="M1072 305H1214"/>
                    <path d="M1202 295L1214 305L1202 315"/>
                    <path class="g-job" data-route="enqueue" d="M808 303H748V352H570V387"/>
                    <path class="g-job" d="M560 375L570 387L580 375"/>
                    <g class="g-pay-wire">
                        <path data-route="deliver" d="M690 456H802"/>
                        <path d="M790 446L802 456L790 466"/>
                    </g>
                </g>
                <g fill="#ffda54" stroke="#102c37" stroke-width="3">
                    <circle data-mail="publish" r="12"/><circle data-mail="display" r="12"/>
                    <circle data-mail="update" r="12"/><circle data-mail="query" r="12"/>
                    <circle data-mail="reply" r="12"/><circle data-mail="enqueue" r="12"/>
                    <circle data-mail="deliver" r="12"/>
                </g>
            </svg>
            <span class="g-tag g-mqtt">MQTT 5</span>
            <span class="g-tag g-http">HTTPS</span>
            <span class="g-tag g-amqp">AMQP 1.0</span>
            <div class="g-point g-broker">
                <span>Broker</span>
                <strong></strong>
                <small>Gemt status</small>
            </div>
            <code class="g-reading" data-syntax="json" data-syntax-theme="dark"></code>
            <div class="g-point g-sign">
                <span>Skilt</span>
                <strong></strong>
                <small></small>
            </div>
            <div class="g-point g-api">
                <span>Parkeringens API</span>
                <strong></strong>
            </div>
            <div class="g-point g-app">
                <span>App</span>
                <strong></strong>
                <code class="g-endpoint" data-syntax="http" data-syntax-theme="dark">GET /spaces/42</code>
                <button type="button" data-g="fetch">Hent status</button>
            </div>
            <div class="g-point g-queue">
                <span>Betalingskø</span>
                <strong></strong>
                <small></small>
            </div>
            <div class="g-point g-worker">
                <span>Modtager</span>
                <strong></strong>
                <small></small>
            </div>
            <button type="button" data-g="sign"></button>
            <button type="button" data-g="worker"></button>
            <button type="button" data-g="crash" aria-pressed="false">Fejl før kvittering</button>
        </div>
        <div class="g-bottom">
            <div class="g-story" role="status" aria-atomic="true"></div>
            <button type="button" data-g="reset">Nulstil</button>
        </div>`;

    // A single bay produces strictly ordered task IDs. A recorded payment may
    // survive a worker crash before the broker gets an Accepted outcome.
    function initial() {
        return {
            occupied: true, sequence: 17, sign: 17, app: 17, connected: true,
            running: true, failNext: false, exits: 0, accepted: 0, recorded: 0, deliveries: 0,
            note: 'Bilen står på plads 42. Afbryd skiltet og stop modtageren. Hvem får besked, når bilen kører ud?'
        };
    }

    function processQueue(s, paths) {
        const pending = s.exits - s.accepted;
        if (!pending) return 'Køen er tom.';
        if (!s.running) return 'Modtageren er stoppet. Betalingen venter i køen.';
        paths.push('deliver');
        const id = s.accepted + 1;
        const duplicate = s.recorded >= id;
        const batch = s.failNext ? 1 : pending;
        s.deliveries += batch;
        // The unique task ID prevents a second posting on redelivery.
        s.recorded = Math.max(s.recorded, s.accepted + batch);
        if (s.failNext) {
            s.failNext = false;
            s.running = false;
            return `P42-${id} er bogført. Modtageren gik ned før kvitteringen. Start den igen. Bliver beløbet trukket to gange?`;
        }
        s.accepted += batch;
        if (duplicate) return `P42-${id} kom igen. Modtageren genkendte id’et og kvitterede uden at bogføre samme betaling to gange.`;
        return batch === 1 ? `P42-${id} er bogført. Modtageren har kvitteret.` : `Alle ${batch} opgaver er nu bogført og kvitteret.`;
    }

    function act(s, action, paths) {
        switch (action) {
            case 'drive':
                s.sequence++;
                s.occupied = !s.occupied;
                paths.push('publish', 'update');
                if (s.connected) {
                    s.sign = s.sequence;
                    paths.push('display');
                }
                if (s.occupied) {
                    s.note = 'Sensoren meldte optaget. API’et fik den nye status via MQTT. Prøv at hente status i appen.';
                } else {
                    s.exits++;
                    paths.push('enqueue');
                    const summary = processQueue(s, paths);
                    s.note = s.recorded > s.accepted ? summary : 'Bilen er kørt. ' + summary;
                }
                break;
            case 'sign':
                s.connected = !s.connected;
                if (s.connected) {
                    paths.push('display');
                    s.sign = s.sequence;
                    s.note = `Nyt abonnement. Skiltet fik den seneste gemte måling (#${s.sign}) fra brokeren. Det fik ingen historik.`;
                } else {
                    s.note = 'Skiltet viser sin sidste måling. Kør bilen, og sammenlign skiltet med den status, brokeren nu gemmer.';
                }
                break;
            case 'fetch':
                paths.push('query', 'reply');
                s.app = s.sequence;
                s.note = `Appen hentede måling #${s.app} fra API’et over HTTPS. Hvis bilen flytter sig nu, skal appen spørge igen.`;
                break;
            case 'worker':
                s.running = !s.running;
                s.note = s.running ? processQueue(s, paths) : 'Modtageren holder pause. Hver udkørsel lægger nu en opgave i køen. Sensoren kan stadig sende status.';
                break;
            case 'crash':
                s.failNext = !s.failNext;
                s.note = s.failNext
                    ? 'Ved næste levering går modtageren ned efter bogføringen, før den kan kvittere. Bliver betalingen så gentaget?'
                    : 'Fejlen er slået fra. Modtageren kan nu kvittere efter bogføringen.';
                break;
        }
    }

    // Presenter steps replay the same actions available to students.
    function preset(step) {
        const s = initial();
        const actions = [[], ['sign', 'worker'], ['drive'], ['sign', 'fetch', 'crash', 'worker'], ['worker']];
        const paths = [];
        for (let i = 1; i <= step; i++) {
            for (const action of actions[i]) act(s, action, i === step ? paths : []);
        }
        if (step === 1) s.note = 'Skiltet er afbrudt, og modtageren er stoppet. Hvad vil appen, skiltet og køen vise, når bilen kører?';
        if (step === 2) s.note = 'Skiltet mistede beskeden. Appen har endnu ikke spurgt igen. Hvad sker der ved et nyt abonnement og et nyt opslag?';
        if (step === 3) s.note = 'Skiltet og appen er ajour. Betalingen er gemt, men modtageren gik ned før kvitteringen. Hvad sker der ved genstart?';
        if (step === 4) s.note = 'Skiltet fik den gemte status, og appen spurgte selv. Modtageren fik P42-1 to gange, men bogførte kun én betaling.';
        return { s, paths };
    }

    function mount(view) {
        view.innerHTML = template;
        const find = selector => view.querySelector(selector);
        const map = find('.garage-map');
        const car = find('.g-car');
        const reduced = matchMedia('(prefers-reduced-motion: reduce)');
        const experiments = new Map();
        let state, currentStep;
        const status = n => (n % 2 ? 'Optaget' : 'Ledig') + ' · ' + n;

        function route(name, delay) {
            const wire = find(`[data-route="${name}"]`);
            const packet = find(`[data-mail="${name}"]`);
            const distance = wire.getTotalLength();
            const frames = Array.from({ length: 21 }, (_, i) => {
                const { x, y } = wire.getPointAtLength(distance * i / 20);
                return { transform: `translate(${x}px,${y}px)`, opacity: i === 0 || i === 20 ? 0 : 1 };
            });
            packet.animate(frames, { duration: 360, delay });
        }

        function paint(s, paths, animate) {
            const moved = state && state.occupied !== s.occupied;
            state = s;
            for (const animation of map.getAnimations({ subtree: true })) animation.cancel();
            map.classList.toggle('g-empty', !s.occupied);
            map.classList.toggle('g-disconnected', !s.connected);
            map.classList.toggle('g-paused', !s.running);
            map.classList.toggle('g-outdated', s.app !== s.sequence);
            find('.g-sensor').textContent = status(s.sequence);
            find('.g-broker strong').textContent = status(s.sequence);
            const reading = find('.g-reading');
            reading.textContent = JSON.stringify({ occupied: s.occupied, seq: s.sequence });
            window.SlideSyntax.highlight(reading);
            find('.g-api strong').textContent = status(s.sequence);
            find('.g-sign strong').textContent = status(s.sign);
            find('.g-sign small').textContent = s.connected ? 'Abonnerer' : 'Afbrudt';
            find('.g-app strong').textContent = status(s.app);
            const pending = s.exits - s.accepted;
            find('.g-queue strong').textContent = pending + ' i kø';
            find('.g-queue small').textContent = pending ? 'Næste · P42-' + (s.accepted + 1) : 'Ingen opgaver';
            find('.g-worker span').textContent = s.running ? 'Modtager kører' : 'Modtager stoppet';
            find('.g-worker strong').textContent = s.recorded + ' bogført';
            find('.g-worker small').textContent = s.deliveries === 1 ? '1 levering' : s.deliveries + ' leveringer';
            find('[data-g="drive"]').textContent = s.occupied ? 'Kør bilen ud' : 'Kør bilen ind';
            find('[data-g="sign"]').textContent = s.connected ? 'Afbryd skilt' : 'Tilslut skilt';
            find('[data-g="worker"]').textContent = s.running ? 'Stop modtager' : 'Start modtager';
            find('[data-g="crash"]').setAttribute('aria-pressed', String(s.failNext));
            find('.g-story').textContent = s.note;
            if (!animate || reduced.matches) return;
            if (moved) {
                const drive = [{ transform: 'translateY(0)' }, { transform: 'translateY(462px)' }];
                car.animate(s.occupied ? drive.reverse() : drive, { duration: 630, easing: 'ease-in-out' });
            }
            const delay = { publish: 110, update: 470, display: moved ? 470 : 0, enqueue: 830,
                deliver: moved ? 1190 : 0, query: 0, reply: 360 };
            for (const path of paths) route(path, delay[path]);
        }

        view.addEventListener('click', event => {
            const action = event.target.closest('[data-g]')?.dataset.g;
            if (!action) return;
            const paths = [];
            const s = action === 'reset' ? initial() : { ...state };
            act(s, action, paths);
            experiments.set(currentStep, s);
            paint(s, paths, action !== 'reset');
        });

        return (step, animate) => {
            currentStep = step;
            const saved = experiments.get(step);
            if (saved) paint(saved, [], false);
            else {
                const { s, paths } = preset(step);
                paint(s, paths, animate);
            }
        };
    }

    let render;
    window.garageLab = ({ slide, step, animate }) => {
        render ??= mount(slide.querySelector('.lab-view'));
        render(step, animate);
    };
})();
