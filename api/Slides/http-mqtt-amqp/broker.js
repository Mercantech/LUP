// The clicker runs one possible experiment. Local buttons can branch at any step.
(() => {
    'use strict';
    const labs = new WeakMap();
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const byName = (view, name) => view.querySelector('[data-part="' + name + '"]');
    const action = (view, name) => view.querySelector('button[data-action="' + name + '"]');
    const reset = '<button type="button" data-action="reset">Nulstil</button>';
    const feedback = '<div class="br-answer" aria-live="polite"></div>';

    function pulse(element, delay = 0) {
        element.animate([{ scale: 1 }, { scale: 1.08 }, { scale: 1 }], { duration: 360, delay });
    }

    function travel(element, duration, delay = 0) {
        element.animate([
            { offsetDistance: '0%', opacity: 0 },
            { opacity: 1, offset: .08 },
            { opacity: 1, offset: .92 },
            { offsetDistance: '100%', opacity: 0 }
        ], { duration, delay, easing: 'ease-in-out' });
    }

    // Both subscriptions start with live update 17. There is no stored message yet.
    // The sign always starts a fresh session with default Retain Handling on subscribe.
    const mqtt = {
        initial: { seq: 17, sign: 17, saved: null, online: true, retain: true },
        markup: `
            <div class="br-map">
                <div class="br-topic">
                    <span>Topic</span>
                    <code data-syntax="shell" data-syntax-theme="dark">garage/spaces/42/status</code>
                    <span>Seneste måling</span>
                    <code data-part="reading" data-syntax="json" data-syntax-theme="dark"></code>
                </div>
                <svg class="br-routes" width="1472" height="424" viewBox="0 0 1472 424" fill="none" aria-hidden="true">
                    <path d="M288 257H536m-14-12 14 12-14 12"/>
                    <path d="M807 257H908Q932 257 932 233V202Q932 172 962 172H1058m-14-12 14 12-14 12"/>
                    <path class="br-wire" d="M908 257Q932 257 932 281V312Q932 342 962 342H1058"/>
                    <path class="br-head" d="M1044 330l14 12-14 12"/>
                </svg>
                <div class="br-origin">Sensor · 42</div>
                <div class="br-space" aria-hidden="true">
                    <span>42</span>
                    <div class="br-car" data-part="car"><i></i></div>
                </div>
                <div class="br-publish">PUBLISH</div>
                <div class="br-server">
                    <span>Broker</span>
                    <i></i><i></i>
                    <div data-part="store"></div>
                </div>
                <div class="br-subscriber br-backend">
                    <span>Backend</span>
                    <strong data-part="backend"></strong>
                </div>
                <div class="br-subscriber br-sign">
                    <span data-part="connection"></span>
                    <strong data-part="display"></strong>
                </div>
                <div class="br-packet" data-part="incoming"></div>
                <div class="br-packet" data-part="top"></div>
                <div class="br-packet" data-part="bottom"></div>
            </div>
            <div class="br-controls">
                <button type="button" data-action="retain" aria-label="Gem næste måling med RETAIN">RETAIN <i></i></button>
                <button type="button" data-action="connection"></button>
                <button type="button" data-action="publish"></button>
                ${reset}
            </div>
            ${feedback}`,
        next(state, step) {
            if (step === 1 && state.online) return 'connection';
            if (step === 2 && state.seq === 17) return 'publish';
            if (step === 3 && !state.online) return 'connection';
        },
        update(s, event) {
            if (event === 'retain') s.retain = !s.retain;
            if (event === 'connection') {
                s.online = !s.online;
                if (s.online && s.saved !== null) s.sign = s.saved;
            }
            if (event === 'publish') {
                s.seq++;
                if (s.retain) s.saved = s.seq;
                if (s.online) s.sign = s.seq;
            }
        },
        explain(s) {
            if (s.event === 'retain')
                return s.retain
                    ? 'Ved næste skift gemmer brokeren målingen. En ny abonnent kan så få den med det samme.'
                    : 'Næste måling går kun til aktive abonnenter. En tidligere gemt måling bliver liggende.';
            if (s.event === 'connection' && s.online) {
                if (s.saved === null)
                    return 'Skiltet abonnerer igen i en ny session. Brokeren har ingen gemt besked og sender først noget ved næste måling.';
                if (s.saved !== s.seq)
                    return `Skiltet får nr. ${s.saved} ved sit nye abonnement. Nr. ${s.seq} blev sendt uden RETAIN, så den gamle værdi ligger stadig hos brokeren.`;
                return `Skiltet abonnerer igen i en ny session. RETAIN gav det straks nr. ${s.saved}. Uden en gemt værdi måtte skiltet vente på næste måling.`;
            }
            if (s.event === 'publish') {
                if (s.online) return `Begge abonnerer nu. Brokeren sender nr. ${s.seq} til dem begge, uanset om den gemmer målingen.`;
                return `Kun backend fik nr. ${s.seq}. Skiltet viser stadig nr. ${s.sign}. Hvad modtager det, når det opretter et nyt abonnement?`;
            }
            if (!s.online) return 'Skiltet er koblet af og viser sin sidste måling. Dets session er slut. Hvem får besked, når bilen flytter sig?';
            return 'Skilt og backend abonnerer på samme topic. Afbryd skiltet, lad bilen køre og tilslut skiltet igen. Gentag uden RETAIN.';
        },
        paint(view, s, animate) {
            const part = name => byName(view, name);
            const board = view.querySelector('.br-map');
            const occupied = s.seq % 2 === 1;
            board.classList.toggle('br-offline', !s.online);
            board.classList.toggle('br-vacant', !occupied);
            part('reading').textContent = JSON.stringify({ occupied, seq: s.seq });
            window.SlideSyntax.highlight(part('reading'));
            part('store').textContent = s.saved === null ? 'Intet gemt' : 'Gemt · ' + s.saved;
            part('connection').textContent = s.online ? 'Skilt · online' : 'Skilt · afbrudt';
            for (const [field, seq] of [['display', s.sign], ['backend', s.seq]]) {
                part(field).textContent = (seq % 2 ? 'Optaget' : 'Ledig') + ' · ' + seq;
                part(field).classList.toggle('br-free', seq % 2 === 0);
            }
            action(view, 'retain').setAttribute('aria-pressed', String(s.retain));
            action(view, 'connection').textContent = s.online ? 'Afbryd skilt' : 'Tilslut skilt';
            action(view, 'publish').textContent = occupied ? 'Kør bilen ud' : 'Kør bilen ind';
            if (!animate) return;
            if (s.event === 'publish') {
                const drive = [{ transform: 'translateX(0)' }, { transform: 'translateX(-302px)' }];
                part('car').animate(occupied ? drive.reverse() : drive, { duration: 370, easing: 'ease-in-out' });
                travel(part('incoming'), 380, 150);
                travel(part('top'), 440, 520);
                pulse(part('backend'), 880);
                if (s.online) {
                    travel(part('bottom'), 440, 520);
                    pulse(part('display'), 880);
                }
            } else if (s.event === 'connection') {
                if (s.online && s.saved !== null) travel(part('bottom'), 470);
                pulse(part('connection'), s.online && s.saved !== null ? 400 : 0);
            }
        }
    };

    // Credit is granted manually on one link. Completing a delivery never replenishes it.
    const jobs = ['A', 'B', 'C'];
    const amqp = {
        initial: { credit: 0, delivered: 0, accepted: 0 },
        markup: `
            <div class="br-map">
                <div class="br-job-head">Kø hos brokeren</div>
                <div class="br-job-head br-right">Betalingstjeneste</div>
                <div class="br-count">Link credit <strong data-part="credit"></strong></div>
                <div class="br-tracks">
                    <div class="br-flow">FLOW</div>
                    <div class="br-transfer">TRANSFER</div>
                    <div class="br-disposition">DISPOSITION</div>
                </div>
                <div class="br-packet" data-part="response"></div>
                ${jobs.map((name, i) => `
                    <div class="br-lane" style="top:${110 + 99 * i}px">
                        <div class="br-ticket" data-part="${name}">
                            <strong>${name}</strong><span></span>
                        </div>
                    </div>`).join('')}
            </div>
            <div class="br-controls">
                <button type="button" data-action="grant">Giv plads til én</button>
                <button type="button" data-action="deliver">Overfør én</button>
                <button type="button" data-action="accept">Acceptér én</button>
                ${reset}
            </div>
            ${feedback}`,
        next(s, step) {
            if (step === 1 && !s.credit && !s.delivered) return 'grant';
            if (step === 2 && s.credit) return 'deliver';
            if (step === 3 && s.delivered > s.accepted) return 'accept';
        },
        update(s, event) {
            if (event === 'grant') s.credit++;
            if (event === 'deliver') {
                s.credit--;
                s.delivered++;
            }
            if (event === 'accept') s.accepted++;
        },
        explain(s) {
            if (s.event === 'grant')
                return `Tjenesten sender FLOW med en ledig kapacitet på ${s.credit}. Det giver brokeren lov til at starte ${s.credit === 1 ? 'én ny levering' : s.credit + ' nye leveringer'}. Prøv at overføre én.`;
            if (s.event === 'deliver')
                return `${jobs[s.delivered - 1]} er overført og har brugt én kredit. ` + (s.credit
                    ? 'Der er stadig plads til flere leveringer. Skal tjenesten acceptere den første, før den kan få den næste?'
                    : 'Tjenesten mangler at acceptere opgaven. Giver det automatisk ny kredit?');
            if (s.event === 'accept') {
                if (s.accepted === jobs.length) return 'Alle tre opgaver er accepteret. Prøv at nulstille, giv plads til alle tre og overfør dem, før du accepterer den første.';
                return `Tjenesten svarer Accepted for ${jobs[s.accepted - 1]}. ` + (!s.credit && s.delivered < jobs.length
                    ? 'Svaret giver ingen ny kredit. Først når tjenesten selv giver mere plads med FLOW, kan køen sende igen.'
                    : 'Det ændrer status for den levering. Den resterende kredit er uændret, fordi tjenesten styrer den manuelt.');
            }
            return 'Tre betalinger venter på samme link. Her styrer tjenesten selv sin kredit. Giv plads til én, overfør opgaven og acceptér den.';
        },
        paint(view, s, animate) {
            const count = byName(view, 'credit');
            count.textContent = s.credit;
            const moves = { grant: s.delivered + s.credit < jobs.length, deliver: s.credit > 0, accept: s.delivered > s.accepted };
            for (const [event, available] of Object.entries(moves)) action(view, event).disabled = !available;
            const stage = { grant: 'flow', deliver: 'transfer', accept: 'disposition' };
            view.querySelector('.br-tracks').dataset.current = stage[s.event] || '';
            jobs.forEach((job, i) => {
                const ticket = byName(view, job);
                const atService = i < s.delivered;
                const accepted = i < s.accepted;
                ticket.classList.toggle('br-at-service', atService);
                ticket.classList.toggle('br-done', accepted);
                ticket.querySelector('span').textContent = accepted ? 'Accepteret' : atService ? 'Modtaget' : 'Venter';
                if (!animate) return;
                if (s.event === 'deliver' && i === s.delivered - 1) {
                    ticket.animate([{ transform: 'translateX(0)' }, { transform: 'translateX(var(--br-distance))' }],
                        { duration: 660, easing: 'cubic-bezier(.5,0,.2,1)' });
                }
                if (s.event === 'accept' && i === s.accepted - 1) pulse(ticket);
            });
            if (!animate) return;
            if (s.event === 'grant' || s.event === 'accept') {
                const response = byName(view, 'response');
                response.style.top = s.event === 'grant' ? '175.5px' : '373.5px';
                travel(response, 560);
            }
            if (s.event !== 'accept') pulse(count);
        }
    };

    function createLab(view, model) {
        const history = [];
        let current;
        view.innerHTML = model.markup;

        function apply(state, event) {
            if (!event) return state;
            const result = { ...state, event };
            model.update(result, event);
            return result;
        }

        function draw(animate) {
            view.getAnimations({ subtree: true }).forEach(animation => animation.cancel());
            const state = history[current];
            model.paint(view, state, animate);
            view.querySelector('.br-answer').textContent = model.explain(state);
        }

        view.addEventListener('click', event => {
            const button = event.target.closest('button[data-action]');
            if (!button || button.disabled) return;
            const kind = button.dataset.action;
            history.length = current + 1;
            history[current] = kind === 'reset' ? model.initial : apply(history[current], kind);
            draw(kind !== 'reset' && !reduced.matches);
        });

        return (step, animate) => {
            current = step;
            history[0] ??= model.initial;
            while (history.length <= step) {
                const previous = history.at(-1);
                history.push(apply(previous, model.next(previous, history.length)));
            }
            draw(animate && history[step] !== history[step - 1]);
        };
    }

    window.brokerLab = ({ slide, step, animate }) => {
        if (!labs.has(slide)) labs.set(slide, createLab(slide.querySelector('.lab-view'), slide.id === 'mqtt-lab' ? mqtt : amqp));
        labs.get(slide)(step, animate);
    };
})();
