// Simulate the same seven deliveries against two empty stores.
(() => {
    'use strict';
    const keys = ['sensor_id', 'none', 'event_id'];
    const limits = [0, 3, 4, 7, 7];
    const actions = ['Kør til bruddet', 'Genlevér m-104', 'Kør resten', 'Vis løsning', 'Kør igen'];
    const guidance = [
        'Hvad sker der, hvis m-104 er gemt, men forbindelsen ryger før kvitteringen?',
        'Forbindelsen lukkede efter COMMIT og før ACK. RabbitMQ lægger m-104 tilbage i køen.',
        'Forbrugeren modtager m-104 igen og kvitterer efter COMMIT.',
        'Sammenlign de to regler. Hvilken nøgle bevarer hver måling præcis én gang?',
        'Brug event_id som unik nøgle. Ved genlevering rammer m-104 samme nøgle. De øvrige målinger får hver sin række.'
    ];

    function replay(deliveries, key) {
        const used = new Set();
        return deliveries.map(row => {
            if (key === 'none') return true;
            if (used.has(row[key])) return false;
            used.add(row[key]);
            return true;
        });
    }

    function createLab(host) {
        const files = window.ColdExercise;
        const original = JSON.parse(files['rules.json']).key;
        const readings = files['readings.jsonl'].trim().split(/\r?\n/).map(line => JSON.parse(line));
        const deliveries = [0, 1, 3, 3, 2, 4, 5].map(i => readings[i]);
        const before = replay(deliveries, original);
        const row = (label, key) => `<div class="retry-row">
            <div>${label} · <span data-syntax="text">${key}</span></div>
            ${deliveries.map(() => '<span class="retry-cell"></span>').join('')}
            <strong></strong>
        </div>`;
        host.innerHTML = `
            <div class="retry-config">
                <div class="retry-head">Git · <span data-syntax="text">rules.json</span><small>Simulation</small></div>
                <label for="retry-key">Redigér nøglen, eller vælg en værdi.</label>
                <div class="retry-diff">
                    <div><span>−</span><code data-syntax="json">"key": "${original}"</code></div>
                    <div><span>+</span><code data-syntax="json">"key": "<input id="retry-key" data-syntax="text" spellcheck="false" autocomplete="off" maxlength="24">"</code></div>
                </div>
                <div class="retry-options">
                    ${keys.map(key => `<button type="button" data-key="${key}" data-syntax="text">${key}</button>`).join('')}
                </div>
                <div class="retry-help" aria-live="polite"></div>
            </div>
            <div class="retry-model">
                <div class="retry-route">
                    <div>RabbitMQ</div><div>C#-service</div><div>PostgreSQL</div>
                    <div class="retry-packet" data-syntax="text"></div>
                    <div class="retry-packet retry-return" data-syntax="text" hidden>m-104</div>
                    <div class="retry-ack"></div>
                </div>
                <div class="retry-grid">
                    <div class="retry-row">
                        <div>Levering</div>${deliveries.map(d => `<span data-syntax="text">${d.event_id}</span>`).join('')}
                        <div>Rækker</div>
                    </div>
                    ${row('Før', original)}
                    ${row('Efter', '')}
                </div>
                <div class="retry-legend"><span>✓ &nbsp; Gemt</span><span>× &nbsp; Nøgle findes</span><span>· &nbsp; Venter</span></div>
            </div>
            <div class="retry-controls">
                <div role="status"></div>
                <button type="button" data-slide-step="0">Nulstil</button>
                <button type="button" class="primary" data-play></button>
            </div>`;

        const find = selector => host.querySelector(selector);
        const input = find('input');
        const options = [...host.querySelectorAll('[data-key]')];
        const rows = [...host.querySelectorAll('.retry-row')];
        const run = find('button.primary');
        const packet = find('.retry-packet');
        const returned = find('.retry-return');
        const ack = find('.retry-ack');
        const help = find('.retry-help');
        let edited = null;
        let step = 0;

        function drawRow(element, results, count) {
            element.querySelectorAll('.retry-cell').forEach((cell, i) => {
                const state = i >= count ? 'pending' : results[i] ? 'saved' : 'skipped';
                cell.dataset.state = state;
                cell.textContent = { pending: '·', saved: '✓', skipped: '×' }[state];
            });
            element.querySelector('strong').textContent = count ? results.slice(0, count).filter(Boolean).length : '–';
        }

        function draw(animate, editing = false) {
            for (const effect of host.getAnimations({subtree: true})) effect.cancel();
            const key = edited ?? (step === 4 ? 'event_id' : 'none');
            if (input.value !== key) input.value = key;
            const valid = keys.includes(key);
            const pending = editing || !valid;
            const count = pending ? 0 : limits[step];
            const after = valid ? replay(deliveries, key) : [];
            const last = count - 1;

            find('.retry-diff').classList.toggle('retry-unchanged', key === original);
            input.setAttribute('aria-invalid', String(!valid));
            options.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.key === key)));
            help.textContent = !valid ? 'Ukendt nøgle. Skriv sensor_id, none eller event_id. Tjek også mellemrum og store bogstaver.'
                : key === original ? 'Samme regel som før. Hver sensor har kun én nøgle på hele turen.'
                : 'Ved samme nøgle beholdes første række. Vælg none for at slå kontrollen fra.';
            help.classList.toggle('retry-error', !valid);
            rows[2].querySelector('div span').textContent = valid ? key : '?';
            drawRow(rows[1], before, count);
            drawRow(rows[2], after, count);
            rows[0].querySelectorAll('span').forEach((cell, i) => cell.classList.toggle('retry-current', i === last));
            packet.textContent = count ? deliveries[last].event_id : deliveries[0].event_id;
            packet.classList.toggle('retry-arrived', !!count);
            packet.classList.toggle('retry-conflict', !!count && !after[last]);
            returned.hidden = !count || step !== 1;
            ack.textContent = !count ? '' : step === 1 ? '×  Ingen ACK' : '←  ACK';
            ack.classList.toggle('retry-error', step === 1);
            run.disabled = !valid;
            run.dataset.slideStep = step === 4 || (editing && step >= 3) ? step : step + 1;
            run.textContent = editing && step ? 'Kør igen' : actions[step];
            find('[role="status"]').textContent = !valid ? 'Ret reglen, før du kører forsøget.'
                : editing && step ? 'Kør samme input igen med den ændrede regel.'
                : step === 2 ? guidance[2] + (after[last] ? ' Endnu en række blev gemt.' : ' Nøglen findes allerede.')
                : step === 4 && key !== 'event_id' ? 'Vælg event_id og kør igen. Så får hver måling sin egen række, selv om m-104 leveres to gange.'
                : guidance[step];

            if (!animate || !count) return;
            const start = step === 4 ? 0 : limits[step - 1];
            for (let i = start; i < count; i++) {
                rows[2].children[i + 1].animate([
                    {transform: 'translateY(-42px) scale(.8)', opacity: 0},
                    {transform: 'none', opacity: 1}
                ], {duration: 260, delay: 500 + 65 * (i - start), fill: 'backwards'});
            }
            packet.animate([
                {left: '12%'}, {left: '50%', offset: .4}, {left: '50%', offset: .6}, {left: '88%'}
            ], {duration: 720, easing: 'ease-in-out'});
            ack.animate([{transform: 'translateX(120px)', opacity: 0}, {transform: 'none', opacity: 1}],
                {duration: 320, delay: 720, fill: 'backwards'});
            if (!returned.hidden) returned.animate([{transform: 'translate(-50%, -40px)', opacity: 0},
                {transform: 'translate(-50%, 0)', opacity: 1}], {duration: 260, delay: 900, fill: 'backwards'});
        }

        function changeKey(value) {
            edited = value;
            draw(false, true);
        }
        input.addEventListener('input', () => changeKey(input.value));
        options.forEach(button => button.addEventListener('click', () => changeKey(button.dataset.key)));
        find('[data-slide-step="0"]').addEventListener('click', () => { edited = null; });
        return context => {
            step = context.step;
            draw(context.animate);
        };
    }

    let render;
    window.renderRetry = context => {
        render ??= createLab(context.slide.querySelector('#retry-lab'));
        render(context);
    };
})();
