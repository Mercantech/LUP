// Arrival and event time are independent. Processing and display take zero simulated seconds.
(() => {
    'use strict';
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const clock = [120, 195, 250, 300]; // seconds after 08:00 UTC
    const actions = ['Modtag m-104 × 2', 'Send m-103', 'Kør til 08:05', 'Prøv igen'];
    const format = seconds => '08:' + String(Math.floor(seconds / 60)).padStart(2, '0')
        + ':' + String(seconds % 60).padStart(2, '0');
    const position = time => (time - clock[0]) / (clock[3] - clock[0]) * 100 + '%';

    function createLab(host) {
        const readings = window.ColdExercise['readings.jsonl'].trim().split(/\r?\n/).map(line => JSON.parse(line));
        const schedule = [[0, 5], [1, 65], [3, 185], [3, 195], [2, 250], [4, 255], [5, 305]];
        const arrivals = schedule.map(([index, at]) => ({...readings[index], at}));
        const late = readings[2];
        const node = (id, letter, title) => `<div class="clock-node" data-node="${id}">
            <div><b>${letter}</b>${title}</div><span></span></div>`;
        const mark = (time, title) => `<div class="clock-mark" style="left:${position(time)}">
            <div>${title}</div><span></span></div>`;
        host.innerHTML = `
            <div class="clock-options">
                <div role="group" aria-label="Placering af behandling">
                    Placering
                    <button type="button" data-mode="etl">ETL</button>
                    <button type="button" data-mode="elt">ELT</button>
                </div>
                <div role="group" aria-label="Tidspunkt for kørsel">
                    Kørsel
                    <button type="button" data-mode="stream">Streaming</button>
                    <button type="button" data-mode="batch">Batch</button>
                </div>
                <div>Simulation <strong></strong></div>
            </div>
            <div class="clock-flow">
                ${node('extract', 'E', 'Hent')}
                ${node('transform', 'T', 'Behandl')}
                ${node('load', 'L', 'Indlæs')}
                ${node('report', '↗', 'Grafana')}
            </div>
            <div class="clock-board">
                <div class="clock-summary">
                    <div>Følg ${late.event_id} · ${late.temp_c.toLocaleString('da-DK')} °C</div>
                    <strong></strong>
                </div>
                <div class="clock-axis">
                    <div class="clock-progress"></div>
                    ${mark(120, 'Måletid')}
                    ${mark(185, 'm-104 og kopi')}
                    ${mark(250, 'Ankomst')}
                    ${mark(300, 'Batchgrænse')}
                    <div class="clock-token" data-syntax="text">${late.event_id}</div>
                </div>
            </div>
            <div class="clock-controls">
                <div role="status"></div>
                <button type="button" data-slide-step="0">Nulstil</button>
                <button type="button" class="primary" data-play></button>
            </div>`;

        const find = selector => host.querySelector(selector);
        const options = [...host.querySelectorAll('[data-mode]')];
        const [extract, transform, load, report] = host.querySelectorAll('.clock-node');
        const marks = [...host.querySelectorAll('.clock-mark span')];
        const progress = find('.clock-progress');
        const packet = find('.clock-token');
        const run = find('button.primary');
        let elt = false, batch = false, step = 0;

        function packetPosition(index, waits) {
            if (index < 2) return position(120);
            return position(waits && index === 3 ? 300 : 250);
        }

        function draw(animate, previous = {}) {
            for (const effect of host.getAnimations({subtree: true})) effect.cancel();
            const now = clock[step];
            const received = arrivals.filter(row => row.at <= now);
            const processed = batch && now < 300 ? [] : received;
            const unique = [...new Map(processed.map(row => [row.event_id, row])).values()]
                .sort((a, b) => a.measured_at.localeCompare(b.measured_at));
            const alarm = unique.find((row, i) => i && row.temp_c > 8 && unique[i - 1].temp_c > 8
                && row.sensor_id === unique[i - 1].sensor_id
                && Date.parse(row.measured_at) - Date.parse(unique[i - 1].measured_at) === 60000);
            const visible = unique.some(row => row.event_id === late.event_id);
            const waiting = processed.length === 0;
            const availability = format(batch ? 300 : 250);
            const summary = find('.clock-summary strong');
            const mode = [elt ? 'elt' : 'etl', batch ? 'batch' : 'stream'];
            options.forEach(button => button.setAttribute('aria-pressed', String(mode.includes(button.dataset.mode))));
            find('.clock-options strong').textContent = format(now) + ' UTC';
            load.style.order = elt ? 1 : 2;
            transform.style.order = elt ? 2 : 1;
            extract.querySelector('span').textContent = received.length + (waiting ? ' i kø' : ' leveringer');
            transform.querySelector('span').textContent = (elt ? 'SQL' : 'C#') + ' · ' + unique.length + ' unikke';
            load.querySelector('span').textContent = elt ? processed.length + ' rå rækker' : unique.length + ' rensede rækker';
            report.querySelector('span').textContent = unique.length + ' målinger';
            summary.textContent = visible ? 'Synlig fra ' + availability
                : step === 2 ? 'Venter på batchen' : 'Undervejs til køen';
            summary.classList.toggle('clock-visible', visible);

            marks[0].textContent = late.measured_at.slice(11, 19);
            marks[1].textContent = step >= 1 ? '08:03:05 og 08:03:15' : '–';
            marks[2].textContent = step >= 2 ? format(250) : '–';
            marks[3].textContent = format(300);
            progress.style.width = position(now);
            packet.style.left = packetPosition(step, batch);
            packet.classList.toggle('clock-visible', visible);
            run.textContent = actions[step];
            run.dataset.slideStep = (step + 1) % clock.length;
            find('[role="status"]').textContent = [
                'To leveringer er nået frem. Prøv begge valg på hver akse. Vi ser bort fra behandlingstid og skærmens opdateringsinterval.',
                'To leveringer af m-104 har samme id. Kan de tilsammen udløse en alarm?',
                'Målingen er i køen. Skift til streaming, eller kør frem til batchgrænsen.',
                'Den næste måling, m-106, kommer først kl. 08:05:05.'
            ][step];
            if (alarm) find('[role="status"]').textContent =
                'Alarm kl. ' + alarm.measured_at.slice(11, 16) + ' på måletid. ' + (step === 2
                    ? 'Nu står de to varme minutter ved siden af hinanden. Skift kørsel og sammenlign.'
                    : 'm-106 kommer først kl. 08:05:05. Skift kørsel og sammenlign, hvornår m-103 blev synlig.');

            if (!animate || reduced.matches) return;
            if (previous.elt !== undefined && previous.elt !== elt) {
                for (const item of [load, transform]) {
                    const direction = item.style.order === '1' ? 1 : -1;
                    item.animate([
                        {transform: 'translateX(' + direction * 384 + 'px)'},
                        {transform: 'translate(' + direction * 192 + 'px,' + direction * 46 + 'px)'},
                        {transform: 'none'}
                    ], {duration: 650, easing: 'ease-in-out'});
                }
                return;
            }
            const from = previous.step ?? Math.max(step - 1, 0);
            const transition = {duration: 800, easing: 'ease-in-out'};
            progress.animate([{width: position(clock[from])}, {width: position(now)}], transition);
            packet.animate([{left: packetPosition(from, previous.batch ?? batch)}, {left: packet.style.left}], transition);
            if (!waiting) {
                [extract, elt ? load : transform, elt ? transform : load, report].forEach((item, index) => {
                    item.animate([{transform: 'none'}, {transform: 'translateY(-8px)'}, {transform: 'none'}],
                        {duration: 330, delay: index * 190});
                });
            }
        }

        options.forEach(button => button.addEventListener('click', () => {
            const previous = {step, elt, batch};
            const mode = button.dataset.mode;
            if (mode === 'etl' || mode === 'elt') elt = mode === 'elt';
            else batch = mode === 'batch';
            draw(previous.elt !== elt || previous.batch !== batch, previous);
        }));
        find('[data-slide-step="0"]').addEventListener('click', () => { elt = batch = false; });
        return context => {
            step = context.step;
            draw(context.animate);
        };
    }

    let render;
    window.renderTiming = context => {
        render ??= createLab(context.slide.querySelector('#clock-lab'));
        render(context);
    };
})();
