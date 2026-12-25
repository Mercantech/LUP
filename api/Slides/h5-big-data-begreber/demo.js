(() => {
    'use strict';
    const get = (selector, root = document) => root.querySelector(selector);
    const all = (selector, root = document) => [...root.querySelectorAll(selector)];
    const stage = get('#stage');
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const format = number => number.toLocaleString('da-DK', { maximumFractionDigits: 1 });
    const files = [get('#readings'), get('#trips')];
    const rows = window.coldReadings = files[0].defaultValue.trim().split('\n').map(line => JSON.parse(line));
    const arrivals = [0, 1, 3, 3, 2, 4, 5].map(i => rows[i]);
    const time = row => row.measured_at.slice(11, 16).replace(':', '.');

    function move(node, x, y = 0, delay = 0) {
        node.animate([{ transform: 'translate(' + x + 'px, ' + y + 'px)' }, { transform: 'none' }],
            { duration: 540, delay, easing: 'ease-in-out', fill: 'backwards' });
    }
    function moveFrom(node, origin) {
        const a = origin.getBoundingClientRect();
        const b = node.getBoundingClientRect();
        const scale = stage.getBoundingClientRect().width / 1600;
        move(node, (a.x - b.x) / scale, (a.y - b.y) / scale);
    }

    // Render the final state first. Only the transition belongs to the animation.
    const calendar = get('.calendar');
    calendar.innerHTML = ('<div>' + '<i></i>'.repeat(6) + '</div>').repeat(24) + '<span></span>';
    get('.buffer').innerHTML = '<i></i>'.repeat(60);
    function drawModel({ slide, step, animate }) {
        switch (slide.id) {
        case 'kaede': {
            const parcel = get('.parcel', slide);
            parcel.style.left = 'calc(' + (10 + 20 * step) + '% - 122px)';
            all('.stop', slide).forEach((el, i) => el.classList.toggle('current', i === step));
            if (animate && step) move(parcel, -291.2);
            break;
        }
        case 'doegn':
            get('#counter').textContent = ['6', '8.640', '864.000 B'][step];
            get('span', calendar).textContent = ['6 målinger i første minut', '24 timer × 6 sensorer', 'Hvert felt fylder 6.000 B'][step];
            all('div', calendar).forEach((column, i) => {
                column.classList.toggle('active', step > 0 || !i);
                if (animate && step === 1 && i) move(column, -i * 28, 0, i * 18);
            });
            if (animate && step) move(get('#counter'), 125);
            break;
        case 'koe': {
            const seconds = [0, 1, 60][step];
            get('#waiting').textContent = seconds + ' s  ·  ' + format(seconds * 200) + ' i kø';
            all('.buffer i').forEach((cell, i) => {
                cell.classList.toggle('full', i < seconds);
                if (animate && i < seconds && (!i || step === 2)) move(cell, -80 - (i % 15) * 55, 0, i * 11);
            });
            break;
        }
        case 'spids': {
            const seconds = [0, 5, 50][step];
            const waiting = 60000 - seconds * 1200;
            const bars = all('.bars i');
            bars[0].nextElementSibling.textContent = '0 i kø efter ' + seconds + ' s';
            bars[1].nextElementSibling.textContent = format(waiting) + ' i kø efter ' + seconds + ' s';
            bars[1].style.width = waiting / 600 + '%';
            if (animate && step) bars[1].animate([{width: step === 1 ? '100%' : '90%'}, {width: bars[1].style.width}], 750);
            break;
        }
        case 'kontrakt':
            if (step === 1 && animate) all('.mapping b').forEach(el => move(el, -670, 36));
            break;
        case 'tur':
            if (animate && step) {
                const [a,b] = all(step === 1 ? '.records b' : '.records span');
                moveFrom(b, a);
            }
            break;
        case 'regel': {
            const host = get('.timeline');
            host.innerHTML = [step === 2 ? rows[2] : rows[3], rows[3]].map((row, i) =>
                '<div class="' + (step === 2 ? 'verified' : step && i ? 'ghost' : '') + '">' +
                row.event_id + '<b>' + format(row.temp_c) + ' °C</b>' + time(row) + ' UTC</div>').join('');
            if (animate && step === 1) moveFrom(host.lastChild, host.firstChild);
            if (animate && step === 2) move(host.firstChild, -280);
            break;
        }
        case 'rapport':
            drawReport(step, animate);
            break;
        case 'vaerdi':
        case 'facit-tal':
            if (animate && step) all('[data-from="' + step + '"]', slide).forEach(el => move(el, -96));
            break;
        }
    }

    function drawReport(step, animate) {
        const unique = [...new Map(arrivals.map(row => [row.event_id, row])).values()];
        const series = step === 0 ? arrivals : step === 1 ? unique : unique.slice().sort((a, b) => a.measured_at.localeCompare(b.measured_at));
        const count = series.filter(row => row.temp_c > 8).length;
        get('#fraction').textContent = count + ' / ' + series.length + ' = ' + format(100 * count / series.length) + ' %';
        get('#fraction-note').textContent = ['Leveringer i ankomstrækkefølge. Samme id findes to gange.', 'Unikke målinger i ankomstrækkefølge.', 'Unikke målinger sorteret på måletid.'][step];
        const x = i => 90 + i * 114;
        const y = t => 338 - (t - 4) * 50;
        const marks = series.map((row, i) => `<g transform="translate(${x(i)},0)">
            <g class="point" fill="${row.temp_c > 8 ? '#bb4c16' : '#00796e'}">
                <path d="M0,338 V${y(row.temp_c)}" stroke="currentColor" stroke-width="2"/>
                <circle cy="${y(row.temp_c)}" r="11"/><text y="${y(row.temp_c) - 21}">${format(row.temp_c)}</text>
                <text y="378">${row.event_id}</text><text y="414">${time(row)}</text>
            </g></g>`).join('');
        get('#plot').innerHTML = `<svg viewBox="0 0 840 440" role="img" aria-label="Temperatur ved hver måling">
            <g font-size="25" fill="#092b44"><text x="20" y="34">Temperatur i °C · måletid i UTC</text>
            <path d="M45,138 H825" stroke="#bb4c16" stroke-dasharray="8 6" stroke-width="3"/><text x="8" y="146">8</text>
            <path d="M45,338 H825" stroke="#7699ac" stroke-width="2"/><text x="8" y="345">4</text>
            <g text-anchor="middle" font-weight="600">${marks}</g></g></svg>`;
        if (animate && step) {
            const prev = step === 1 ? arrivals : unique;
            all('.point').forEach((node, i) => move(node, x(prev.indexOf(series[i])) - x(i)));
        }
    }

    function drawVote(slide, step) {
        const correct = get('.verdict', slide).dataset.correct;
        const selected = get('[data-option][aria-pressed=true]', slide);
        const feedback = get('.feedback', slide);
        const wrong = selected && selected.dataset.option !== correct;
        feedback.textContent = !selected ? 'Klassens svar' : wrong ? 'Prøv at følge konsekvensen af dit valg.' : 'Rigtigt valgt.';
        feedback.classList.toggle('wrong', !!wrong);
        all('[data-option]', slide).forEach(button => {
            delete button.dataset.result;
            if (step && button.dataset.option === correct) button.dataset.result = 'correct';
            else if (step && button === selected) button.dataset.result = 'incorrect';
        });
    }

    // This small reader targets the supplied contiguous little-endian float64 dataset only.
    const {base64, offset} = window.truckSample;
    const hdf = new DataView(Uint8Array.from(atob(base64), c => c.charCodeAt(0)).buffer);
    const values = rows.map((_, i) => hdf.getFloat64(offset + 8 * i, true));
    get('.array').innerHTML = values.map((value, i) =>
        '<div class="' + (i === 3 ? 'target' : '') + '"><small>[' + i + ']</small>' + value + '</div>').join('');
    const views = all('[data-format-view]');
    const [names, fields] = get('pre', views[0]).textContent.split('\n').map(row => row.split(','));
    const record = JSON.parse(get('pre', views[1]).textContent);
    const metadata = JSON.parse(get('pre', views[3]).textContent);
    const inspection = [
        [Number(fields[names.indexOf('temp_c')]), 'Kolonne fire hedder temp_c. CSV giver os tekst. Vi bruger det aftalte skema til at konvertere 8.6 til et tal.'],
        [record.temp_c, 'Parseren finder nøglen temp_c. 8.6 er et JSON-tal. Vi er uafhængige af felternes rækkefølge.'],
        [values[3], 'Indeks 3 er det fjerde tal. Vi læser 8 byte fra den indlejrede HDF5-fil med en kendt placering og datatype.'],
        [metadata.truck_id, 'JPEG-kommentaren indeholder bil-id og tid. Om døren står åben, er en fortolkning af billedet.']
    ];
    function drawParser({slide, step, animate}) {
        const index = Math.floor(step / 2);
        const found = step % 2 === 1;
        views.forEach((v, i) => v.hidden = i !== index);
        all('[data-format]',slide).forEach((tab, i) => tab.setAttribute('aria-pressed', String(i === index)));
        get('.source', slide).classList.toggle('found', found);
        const [value, why] = inspection[index];
        const output = get('.reader strong');
        output.textContent = !found ? '?' : index === 3 ? value : format(value) + ' °C';
        get('.reader p').textContent = found ? why : index === 3 ? 'Kan du læse dørens tilstand i metadata?' : 'Peg på den værdi, parseren skal hente for m-104 kl. 08.03 UTC.';
        const action = get('.reader button');
        action.textContent = found ? 'Prøv igen' : 'Aflæs';
        action.dataset.slideStep = found ? step - 1 : step + 1;
        if (found && animate) moveFrom(output, all('mark, .target', views[index]).at(-1));
    }

    const categories = [
        [1,'Kolonnerne følger et aftalt skema.'],
        [2,'Navngivne nøgler, men felterne kan variere.'],
        [1,'Fast datatype og indeks i dette datasæt.'],
        [3,'Dørens tilstand skal tolkes ud fra pixels.'],
        [1,'Her kender vi felter og typer på forhånd.']
    ];
    const selectors = all('#sorter select');
    function sort(step) {
        let score = 0;
        selectors.forEach((select, i) => {
            const [answer, reason] = categories[i];
            const valid = select.selectedIndex === answer;
            const tip = select.nextElementSibling;
            if (valid) score++;
            tip.classList.toggle('retry', !valid);
            tip.textContent = !step ? '' : (valid ? 'Rigtigt. ' : select.options[answer].text + '. ') + reason;
        });
        get('#sorter .summary').textContent = !step ? 'Et format kan rumme flere slags indhold. Sortér den navngivne del.' :
            score + ' af 5 rigtige. ' + (get('#sorter input').value.trim() ?
                'Sammenlign din begrundelse med de to sidste forklaringer. Ret et valg, og tjek igen.' :
                'Begrund med egne ord, hvorfor kameraets id og billedets motiv kræver forskellig behandling.');
    }
    const result = get('#file-result');
    const initialPrompt = result.textContent;
    function showFileResult(text, error = false) {
        result.classList.toggle('invalid', error);
        result.textContent = text;
    }

    // Only the two small teaching formats are accepted. CSV here contains no quoted fields.
    function readFiles() {
        const readings = files[0].value.trim().split(/\r?\n/).map((text, i) => {
            let row;
            try { row = JSON.parse(text); }
            catch { throw Error('JSONL, linje ' + (i + 1) + ' · Kontrollér kommaer og anførselstegn. Én måling pr. linje.'); }
            if (!row?.event_id || !row.sensor_id || !Number.isFinite(row.temp_c) || !validTime(row.measured_at))
                throw Error('JSONL, linje ' + (i + 1) + ' · Angiv begge id’er, måletid i UTC med Z og temperatur som tal.');
            return row;
        });
        const lines = files[1].value.trim().split(/\r?\n/);
        if (lines[0] !== files[1].defaultValue.split('\n')[0] || lines.length !== 2 || lines[1].includes('"'))
            throw Error('CSV · Brug startfilens kolonneoverskrifter og én tur uden anførselstegn.');
        const fields = lines[1].split(',');
        const [trip, truck, sensor, start, end] = fields;
        if (fields.length !== 5 || !fields.every(Boolean) || !validTime(start) || !validTime(end) || start >= end)
            throw Error('CSV, linje 2 · Brug fem felter og gyldige UTC-tider med Z. Start skal ligge før slut.');
        const matches = readings.filter(r => r.sensor_id === sensor && r.measured_at >= start && r.measured_at < end);
        const row = matches.find(r => r.event_id === 'm-104');
        if (!row) throw Error('Ingen m-104 på denne tur. Tjek sensor-id, måletid og turens start og slut i filerne.');
        showFileResult(matches.length + ' rækker på ' + trip + ' · ' + truck + ' · m-104 fra ' + sensor + ' kl. ' +
            time(row) + ' UTC · ' + format(row.temp_c) + ' °C');
    }

    function validTime(value) {
        return typeof value === 'string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/.test(value) &&
            Number.isFinite(Date.parse(value)) && new Date(value).toISOString() === value.replace('Z', '.000Z');
    }
    get('[data-run]').onclick = () => {
        try { readFiles(); } catch (error) { showFileResult(error.message, true); }
    };
    get('[data-reset-files]').onclick = () => {
        files.forEach(el => el.value = el.defaultValue);
        showFileResult(initialPrompt);
    };
    files.forEach(el => el.oninput = () => showFileResult('Filen er ændret. Læs begge filer igen.'));
    all('[data-select-file]').forEach(button => button.onclick = () => get('#' + button.dataset.selectFile).select());
    const input = get('#file');
    all('[data-load]').forEach(button => button.onclick = () => {
        input.dataset.target = button.dataset.load;
        input.accept = input.dataset.target === 'readings' ? '.jsonl' : '.csv';
        input.value = '';
        input.click();
    });
    input.onchange = async () => {
        const file = input.files[0];
        if (!file) return;
        if (file.size > 16384) return showFileResult('Vælg en lille øvelsesfil på højst 16 KiB.', true);
        try {
            const field = get('#' + input.dataset.target);
            field.value = await file.text();
            field.oninput();
        } catch { showFileResult('Filen kunne ikke læses. Prøv at indsætte teksten i feltet.', true); }
    };

    for (const link of all('.refs a')) link.onclick = event => {
        if (window === parent) return;
        event.preventDefault();
        const field = get('#url');
        field.value = link.href;
        field.select();
    };
    for (const button of all('[data-option]')) button.onclick = () => {
        const slide = button.closest('[data-slide]');
        all('[data-option]', slide).forEach(el => el.setAttribute('aria-pressed', String(button === el)));
        if (+slide.dataset.step) get('button[data-slide-step="0"]', slide).click();
    };
    get('[data-reset-sort]').onclick = () => {
        selectors.forEach(select => select.selectedIndex = 0);
        get('#sorter input').value = '';
    };
    for (const field of [...selectors, get('#sorter input')]) field.oninput = () => {
        if (stage.dataset.step === '1') get('#sorter [data-slide-step="0"]:not([data-reset-sort])').click();
    };
    stage.addEventListener('keydown', event => {
        if (event.key === 'Escape' && event.target.matches('input, textarea, select, button, a')) {
            event.stopPropagation();
            event.target.blur();
        }
    });
    stage.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (button && event.detail > 0) button.blur();
    });
    // Direct forward buttons should stop on the same frame as the shared clicker.
    stage.addEventListener('click', event => {
        if (!event.target.closest('#flow .primary, #scale .arithmetic button, #scale .guess .primary')) return;
        const running = stage.getAnimations({subtree:true}).filter(a => a.playState === 'running');
        if (!running.length) return;
        for (const effect of running) effect.finish();
        event.stopPropagation();
        event.target.blur();
    }, true);
    // The shared direct step control renders instantly. Animate the selected field after it has landed.
    document.addEventListener('click', event => {
        if (event.target.closest('#parser .reader button') && !reduced.matches && +stage.dataset.step % 2)
            drawParser({slide:get('#parser'), step:+stage.dataset.step, animate:true});
    });
    window.renderStep = context => {
        const {slide, step} = context;
        all('[data-at]', slide).forEach(el => el.hidden = +el.dataset.at !== step);
        all('[data-from]', slide).forEach(el => el.hidden = +el.dataset.from > step);
        if (get('.verdict', slide)) drawVote(slide, step);
        switch (slide.id) {
        case 'scale': return window.drawScale(context);
        case 'flow': return window.drawFlow(context);
        case 'parser': return drawParser(context);
        case 'sorter': return sort(step);
        default: drawModel(context);
        }
    };
})();
