(() => {
    'use strict';
    const options = [
        ['feature', 'Push på feature'],
        ['main', 'Nyt push på main'],
        ['repeat', 'Gensend main'],
        ['deleted', 'Slet gren'],
        ['invalid', 'Forkert signatur'],
        ['reset', 'Nulstil']
    ];
    const template = `
        <div class="delivery-options" role="group" aria-label="Vælg en webhook til simuleringen">
            ${options.map(([key, title]) => `<button type="button" data-receive="${key}">${title}</button>`).join('')}
        </div>
        <div class="delivery-request" data-syntax-theme="dark">
            <h3>GitHub <span>Uddrag af en webhook</span></h3>
            <pre data-syntax="http"></pre>
            <button type="button" data-receive="send">Modtag og kvittér <span aria-hidden="true">→</span></button>
        </div>
        <div class="delivery-receipt" aria-live="polite">
            <h3>Vores egen modtager</h3>
            <small>Vi simulerer signaturkontrollen.</small>
            <strong data-receipt="status"></strong>
            <p data-receipt="reason"></p>
            <div class="delivery-tally">
                <div><b data-receipt="received"></b>Modtaget</div>
                <div><b data-receipt="queued"></b>Builds i kø</div>
            </div>
        </div>`;

    // Abbreviated, fictional values. This exercise runs offline and never handles secrets.
    const fragment = (number, seed) => ((seed + number * 0x683129b) >>> 0).toString(16).padStart(8, '0') + '…';
    function select(state, key) {
        state.selection = key;
        state.answer = null;
        if (key === 'repeat') {
            state.request = state.lastMain;
            return;
        }
        const index = ++state.serial;
        state.request = {
            id: fragment(index, 0x378dfb8d),
            signature: fragment(index, 0x9c5e40fd),
            valid: key !== 'invalid',
            payload: {
                ref: 'refs/heads/' + (key === 'feature' ? 'feature/loan-limit' : 'main'),
                deleted: key === 'deleted',
                after: key === 'deleted' ? '00000000…' : fragment(index, 0x72db96ae)
            }
        };
    }

    // The local receiver only accepts push events for the LoanDesk repository.
    function receive(state) {
        const {id, valid, payload} = state.request;
        state.received++;
        if (!valid) {
            return ['403 Forbidden', 'Signaturen passer ikke til beskedens indhold. Modtageren afviser den, selv om grenen hedder main.'];
        }
        if (payload.deleted) {
            return ['204 No Content', 'GitHub sender også en push-hændelse, når en gren slettes. Feltet deleted er sandt, så der er ingen ny kode at bygge.'];
        }
        if (payload.ref !== 'refs/heads/main') {
            return ['204 No Content', 'Beskeden er gyldig. Vi kvitterer, men kun ændringer på main skal starte et build. Prøv et nyt push på main.'];
        }
        if (state.queue.has(id)) {
            return ['204 No Content', 'Samme leverings-id er allerede i køen. Vi kvitterer igen uden at tilføje et ekstra build. Det kaldes idempotens.'];
        }
        state.queue.set(id, payload.after);
        state.lastMain = state.request;
        return ['202 Accepted', 'Feltet after peger på det commit, vi skal bygge. Jobbet er i kø. Hvad sker der, hvis vi får samme besked igen?'];
    }

    function preset(step) {
        const state = { serial: 0, queue: new Map(), received: 0 };
        select(state, 'feature');
        for (const key of ['feature', 'main', 'repeat', 'invalid'].slice(0, step)) {
            if (key !== 'feature') select(state, key);
            state.answer = receive(state);
        }
        return state;
    }

    function draw(host, state, animate) {
        const {selection, request, answer, lastMain} = state;
        const source = host.querySelector('pre');
        const receipt = host.querySelector('.delivery-receipt');
        const field = name => receipt.querySelector('[data-receipt="' + name + '"]');
        for (const button of host.querySelectorAll('.delivery-options button')) {
            const key = button.dataset.receive;
            if (key !== 'reset') button.setAttribute('aria-pressed', String(key === selection));
            button.disabled = key === 'repeat' && !lastMain;
        }
        const message = [
            'POST /hooks/github HTTP/1.1',
            'X-GitHub-Event: push',
            'X-GitHub-Delivery: ' + request.id,
            'X-Hub-Signature-256: sha256=' + request.signature,
            '',
            JSON.stringify(request.payload, null, 2)
        ].join('\n');
        if (source.textContent !== message) {
            source.textContent = message;
            window.SlideSyntax.highlight(source);
        }
        receipt.dataset.status = answer ? answer[0].slice(0, 3) : '';
        field('status').textContent = answer ? answer[0] : 'Afventer besked';
        field('reason').textContent = answer ? answer[1] :
            'Læs beskeden til venstre. Skal den starte et build? Giv dit bud, og tryk på Modtag og kvittér for at teste det.';
        field('received').textContent = state.received;
        field('queued').textContent = state.queue.size;
        if (animate) {
            const target = answer ? field('status') : source;
            target.animate([{opacity: .3, transform: 'translateX(-12px)'}, {opacity: 1, transform: 'none'}], {duration: 230});
        }
    }

    const states = new Map();
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    window.receiverLab = ({slide, step, animate}) => {
        const host = slide.querySelector('.workbench');
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const button = event.target.closest('button[data-receive]');
                if (!button || button.disabled) return;
                const current = Number(slide.dataset.step);
                const state = states.get(current);
                const key = button.dataset.receive;
                if (key === 'reset') states.set(current, preset(0));
                else if (key === 'send') state.answer = receive(state);
                else select(state, key);
                draw(host, states.get(current), !reduced.matches);
            });
        }
        draw(host, states.get(step), animate);
    };
})();
