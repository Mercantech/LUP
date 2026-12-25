(() => {
    'use strict';
    const stage = document.querySelector('#stage');
    const one = (selector, root = stage) => root.querySelector(selector);
    const all = (selector, root = stage) => [...root.querySelectorAll(selector)];
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const files = window.ColdExercise;
    const readings = files['readings.jsonl'].trim().split('\n').map(line => JSON.parse(line));
    const arrivals = [0, 1, 3, 3, 2, 4, 5].map(i => readings[i]);
    const [columns, values] = files['trips.csv'].trim().split('\n').map(line => line.split(','));
    const trip = Object.fromEntries(columns.map((name, i) => [name, values[i]]));
    const clock = stamp => stamp.slice(11, 16).replace(':', '.');
    const degrees = value => value.toLocaleString('da-DK', { minimumFractionDigits: 1, maximumFractionDigits: 4 }) + ' °C';
    const pretty = obj => JSON.stringify(obj, null, 2);

    function move(el, animate, x = 0, y = 0) {
        if (animate && !reduced.matches) el.animate([
            { transform: `translate(${x}px, ${y}px)` }, { transform: 'none' }
        ], { duration: 620, easing: 'cubic-bezier(.22,.68,.22,1)' });
    }
    function place(el, x, from, animate) {
        el.style.left = x + 'px';
        if (x !== from) move(el, animate, from - x);
    }

    // The shared player draws direct step selections without motion. Replay only explicit lab actions.
    stage.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (!button) return;
        const slide = button.closest('[data-slide]');
        if (event.detail) button.blur();
        if (!button.hasAttribute('data-play') || reduced.matches) return;
        queueMicrotask(() => {
            if (slide.hidden || slide.dataset.step !== button.dataset.slideStep) return;
            window.renderStep({ slide, step: Number(slide.dataset.step), animate: true });
            SlideSyntax.highlight(slide);
        });
    });
    // Allow scrolling in the source viewer without leaving the slide.
    one('.editor pre').addEventListener('keydown', e => e.stopPropagation());

    const questions = [
        [['Syv rækker', 'Seks rækker', 'Én række'], 1, 'De to leveringer af m-104 beskriver samme hændelse. Vi beholder alle seks forskellige id’er.'],
        [['Ja, to leveringer', 'Nej, kun ét minut', 'Ja, begge er over 8 °C'], 1, 'Det er samme hændelse og samme minut. Først når m-103 ankommer, kan vi bekræfte to varme minutter i træk.'],
        [['ETL og batch', 'ELT og streaming', 'ELT og batch'], 2, 'Indlæsning før SQL-behandling giver ELT. Det planlagte job samler fem minutters input ad gangen og arbejder i batch.'],
        [['Gem alle syv', 'Gem seks efter måletid', 'Kassér den forsinkede'], 1, 'Gem m-101 til m-106 præcis én gang pr. id. Sortér efter måletid. m-103 og m-104 giver to overskridelser og alarm kl. 08.03 UTC.']
    ];
    for (const poll of all('[data-poll]')) {
        const [labels] = questions[poll.dataset.poll];
        one('.votes', poll).innerHTML = labels.map((text, i) => `<button data-vote="${i}" data-slide-step="0" aria-pressed="false">${text}</button>`).join('')
            + '<button data-slide-step="1" class="primary">Vis svar</button><button data-vote="" data-slide-step="0">Nulstil</button>';
        poll.addEventListener('click', e => {
            if (e.target.dataset.vote === undefined) return;
            all('[aria-pressed]', poll).forEach(b => b.setAttribute('aria-pressed', b === e.target));
        });
    }
    function vote(poll, step) {
        const [, answer, text] = questions[poll.dataset.poll];
        const selected = one('[aria-pressed=true]', poll);
        const feedback = one('.feedback', poll);
        const title = !selected ? 'Facit' : Number(selected.dataset.vote) === answer ? 'Rigtigt' : 'Prøv igen';
        feedback.innerHTML = step ? `<strong>${title}. </strong>${text}`
            : selected ? 'Dit valg er gemt. Forklar det for en makker, før du viser svaret.' : 'Vælg et svar, eller lad klassen stemme. Næste tryk på klikkeren viser forklaringen.';
    }

    function strip(host, step, animate) {
        if (!host.children.length) host.innerHTML = arrivals.map(r => `<div><b>${r.event_id}</b><span>${degrees(r.temp_c)}</span><small>${clock(r.measured_at)}</small></div>`).join('');
        const positions = [[0,1,2,3,4,5,6], [0,1,2,6,3,4,5], [0,1,3,6,2,4,5]];
        function position(s, i) { return positions[Math.min(s, 2)][i] * 211; }
        [...host.children].forEach((el, i) => {
            el.className = arrivals[i].temp_c > 8 ? 'hot' : '';
            el.classList.toggle('discarded', i === 3 && step > 0);
            el.classList.toggle('alarm', step === 3 && [2,4].includes(i));
            place(el, position(step, i), position(Math.max(0, step-1), i), animate);
        });
    }

    const readout = one('[data-reading]');
    readout.textContent = pretty(readings[3]);
    one('.manifest').innerHTML = columns.map(k => `<div><span>${k}</span>${trip[k].endsWith('Z') ? clock(trip[k]) : trip[k]}</div>`).join('');
    const conveyor = one('.conveyor');
    conveyor.innerHTML = conveyor.dataset.stations.split('|').map(s => `<span>${s}</span>`).join('') + '<b class="parcel">m-104</b>';

    // Each stop is derived from the form, never from the previous animation.
    const trace = one('#trace-lab');
    const temp = one('#temp');
    const next = one('#continue');
    const stops = ['Indgang','Validering','Dubletkontrol','Turfil','Lager','Visning'];
    one('.stops').innerHTML = stops.map((s, i) => `<button data-slide-step="${i}" data-play>${s}</button>`).join('');
    let repeated = false;
    function inspect(step, animate) {
        const value = temp.value.trim();
        const valid = /^-?(?:0|[1-9]\d*)(?:[.,]\d+)?$/.test(value);
        const row = {...readings[3], temp_c: valid ? Number(value.replace(',', '.')) : value};
        if (!valid) Object.assign(row, { event_id: 'm-107', measured_at: '2027-03-17T08:06:00Z' });
        const matches = trip.sensor_id === row.sensor_id && trip.start_utc <= row.measured_at && row.measured_at < trip.end_utc;
        const stored = {...row, trip_id: matches ? trip.trip_id : null};
        const duplicate = new Set(repeated ? [row.event_id] : []).has(row.event_id);
        const stop = !valid ? 1 : duplicate ? 2 : !matches ? 3 : 5;
        const blocked = step >= stop && stop < 5;
        const index = Math.min(step, stop);
        const reason = !valid ? 'Expected numeric temp_c' : duplicate ? 'Duplicate event_id' : 'Trip not found';
        const descriptions = [
            'Pi’en sender JSON. Redigér temperaturen, eller indsæt en fejl. Vælg et trin direkte, eller følg målingen frem.',
            'Alle fire felter er til stede. Temperaturen er et tal. En tekstværdi ville blive afvist her.',
            'm-104 findes endnu ikke i registret. Prøv “Send igen” for at simulere en tidligere skrivning af præcis denne måling.',
            'TC-07 og måletiden 08.03 rammer intervallet fra 08.00 til før 09.00 i trips.csv. Tilføj turens id.',
            'Gem nøgle og måling samlet, før forbrugeren kvitterer. Her vises den berigede række.',
            `${degrees(row.temp_c)} er ${row.temp_c > 8 ? 'over' : 'ikke over'} grænsen. Én måling alene kan ikke udløse alarmen.`
        ];
        const outputs = [row, {...row, valid}, { event_id: row.event_id, exists: duplicate }, trip, stored,
            {trip_id: stored.trip_id, minute: '08:03 UTC', temp_c: row.temp_c, above_limit: row.temp_c > 8}];
        const skip = valid && duplicate;
        const destination = skip ? 'Dublet stoppet' : 'Fejlkø';
        temp.setAttribute('aria-invalid', String(!valid));
        one('#duplicate').disabled = !valid;
        one('#duplicate').setAttribute('aria-pressed', String(repeated));
        one('#duplicate').textContent = repeated ? 'Første levering' : 'Send igen';
        one('aside', trace).classList.toggle('fault', blocked);
        one('h3', trace).textContent = blocked ? destination : stops[index];
        one('aside p', trace).textContent = !blocked ? descriptions[index] : !valid
            ? 'Temperaturen er tekst. Gem rækken i fejlkøen med årsagen, og ret feltet til et tal for at fortsætte.'
            : skip ? 'm-104 er allerede gemt. Kvittér uden ny skrivning. Vælg “Første levering” for at følge den oprindelige række.' : 'Intet match i turfilen.';
        one('#payload-label').textContent = blocked ? (skip ? 'Dubletkontrol · eksisterende nøgle' : 'Fejlkø · afvist række')
            : ['readings.jsonl', 'Valideret række', 'Nøgleopslag', 'trips.csv · én række', 'PostgreSQL · målerække', 'Grafana · datapunkt'][index];
        one('#payload').textContent = pretty(blocked ? {...row, reason} : outputs[index]);
        const oldGauge = one('.gauge', trace);
        oldGauge?.remove();
        if (index === 5 && !blocked) {
            const bar = document.createElement('div');
            bar.className = 'gauge';
            bar.style.width = Math.max(0, Math.min(100, row.temp_c * 10)) + '%';
            bar.style.background = row.temp_c > 8 ? 'var(--warm)' : 'var(--teal)';
            one('article', trace).append(bar);
            if (animate) bar.animate([{scale:'0 1'},{scale:'1 1'}], {duration:540});
        }
        const station = !valid && blocked ? 2 : index;
        all('.stops button').forEach((b, i) => {
            b.disabled = i > stop;
            b.classList.toggle('blocked', i === station && blocked);
            b.setAttribute('aria-pressed', i === station);
            b.textContent = i === station && blocked ? destination : stops[i];
        });
        const packet = one('.parcel', trace);
        packet.textContent = row.event_id;
        packet.classList.toggle('fault', blocked);
        place(packet, station * 248.4 + 42, Math.max(0, index - 1) * 248.4 + 42, animate && index === step);
        next.textContent = blocked || step === 5 ? 'Til indgang' : 'Videre til ' + stops[step + 1].toLowerCase();
        next.dataset.slideStep = blocked || step === 5 ? 0 : step + 1;
    }
    temp.addEventListener('input', () => {
        repeated = false;
        one('.stops button').click();
    });
    one('#bad').onclick = () => {
        temp.value = 'hot';
        repeated = false;
        one('.stops button').click();
        all('.stops button')[1].click();
    };
    one('#duplicate').onclick = () => {
        repeated = !repeated;
        all('.stops button')[temp.getAttribute('aria-invalid') === 'true' ? 1 : 2].click();
    };
    one('#trace-reset').onclick = () => { temp.value = '8.6'; repeated = false; };

    function compare(step, animate) {
        const queue = one('[data-queue]');
        const log = one('[data-log]');
        const items = [0,1,3,2].map(i => `<span>${readings[i].event_id}</span>`);
        queue.innerHTML = items.slice(step ? 1 : 0).join('');
        log.innerHTML = items.join('') + '<i>A</i><i>B</i>';
        if (step === 1) all('span', queue).forEach(el => move(el, animate, 137));
        place(one('i', log), step === 2 ? 181 : 44, 44, animate);
        place(one('i:last-child', log), 44, 44, false);
    }

    function plot(step, animate) {
        const data = [...new Map(arrivals.map(row => [row.event_id, row])).values()]
            .sort((a,b) => a.measured_at.localeCompare(b.measured_at));
        const hot = data.filter(r => r.temp_c > 8);
        const alarm = hot.find((r,i) => i && hot[i-1].sensor_id === r.sensor_id &&
            Date.parse(r.measured_at) - Date.parse(hot[i-1].measured_at) === 60000);
        const x = i => 100 + i * 154;
        const y = t => 471 - (t - 3) * 62;
        const labels = data.map((r,i) => `<text x="${x(i)}" y="520">${clock(r.measured_at)}</text>`).join('');
        const grid = [4,6,8].map(t => `<text x="40" y="${y(t)+7}">${t}</text><path d="M75 ${y(t)}H920" stroke="${t===8?'#bc451b':'#c9dbe2'}" stroke-width="2" stroke-dasharray="${t===8?'10 6':'0'}"/>`).join('');
        const dots = data.map((r,i) => `<circle cx="${x(i)}" cy="${y(r.temp_c)}" r="13" fill="${r.temp_c>8?'#bc451b':'#007a70'}"/>
            <text x="${x(i)}" y="${y(r.temp_c)-28}">${degrees(r.temp_c)}</text>`).join('');
        const points = data.map((r,i) => x(i) + ',' + y(r.temp_c)).join(' ');
        const ax = x(data.indexOf(alarm));
        one('.plot').innerHTML = `<svg viewBox="0 0 960 570" role="img" aria-label="Temperatur i grader Celsius efter måletid i UTC" text-anchor="middle">
            <text x="40" y="40">°C</text>${labels}${grid}
            ${step ? `<g><polyline fill="none" stroke="#007a70" stroke-width="6" points="${points}"/>${dots}</g>` : ''}
            ${step === 2 ? `<g><path d="M${ax} ${y(alarm.temp_c)+20}V474" stroke="#bc451b" stroke-width="5"/><text x="${ax}" y="42">Alarm</text></g>` : ''}
        </svg>`;
        one('.summary').innerHTML = `<b>${data.length}</b> målinger<b>${hot.length}</b> over grænsen${step===2 ? `<b>${clock(alarm.measured_at)}</b> alarm · UTC` : ''}`;
        if (animate && step === 1) one('.plot g').animate([{clipPath:'inset(0 100% 0 0)'},{clipPath:'inset(0)'}], {duration:980});
        if (step === 2) move(one('.plot g:last-child'), animate, -154);
    }

    function showFile(name) {
        const content = one('.editor pre');
        content.dataset.syntax = name.endsWith('.json') ? 'json' : name.endsWith('.py') ? 'python' : 'text';
        content.textContent = files[name];
        content.scrollTop = 0;
        one('.editor strong').textContent = name;
        one('.editor [role=status]').textContent = 'Kopiér hele filen, også de linjer der ligger uden for visningen.';
        all('#files button').forEach(b => b.setAttribute('aria-pressed', b.textContent === name));
        SlideSyntax.highlight(content);
    }
    for (const name of Object.keys(files)) {
        const button = document.createElement('button');
        button.textContent = name;
        button.onclick = () => showFile(name);
        one('#files').append(button);
    }
    showFile('readings.jsonl');
    one('#copy').onclick = () => {
        const range = document.createRange();
        range.selectNodeContents(one('.editor pre'));
        const selection = getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        // Sandboxed players may only permit copying the selected text manually.
        let copied = false;
        try { copied = document.execCommand('copy'); } catch { /* Leave the selection intact. */ }
        one('.editor [role=status]').textContent = copied ? 'Filen er kopieret.' : 'Hele filen er markeret. Tryk Ctrl+C eller ⌘C.';
    };

    const references = {
        sources: [
            ['Apache Beam · Vandmærker og sene data','https://beam.apache.org/documentation/programming-guide/#watermarks-and-late-data'],
            ['Apache Beam · Deklarativ YAML','https://beam.apache.org/documentation/sdks/yaml/#:~:text=Beam%20YAML%20is%20a%20declarative'],
            ['Apache Kafka · Partitioner og rækkefølge','https://kafka.apache.org/41/getting-started/introduction/#:~:text=Events%20with%20the%20same%20event%20key'],
            ['RabbitMQ · Mistet forbindelse før ACK','https://www.rabbitmq.com/docs/confirms#:~:text=When%20Consumers%20Fail%20or%20Lose%20Connection'],
            ['RabbitMQ · MQTT-plugin og emner','https://www.rabbitmq.com/docs/mqtt#:~:text=Topic%20Exchange'],
            ['RabbitMQ · Dead-letter exchange','https://www.rabbitmq.com/docs/dlx#:~:text=negatively%20acknowledged'],
            ['OASIS MQTT 5.0 · § 4.3.2, QoS 1','https://docs.oasis-open.org/mqtt/mqtt/v5.0/os/mqtt-v5.0-os.html#:~:text=QoS%201%3A%20At%20least%20once%20delivery'],
            ['HTTP · GET, RFC 9110 ` 9.3.1','https://www.rfc-editor.org/rfc/rfc9110.html#section-9.3.1'],
            ['Microsoft · ETL og ELT','https://learn.microsoft.com/en-us/azure/architecture/data-guide/relational-data/etl#extract-load-transform-elt'],
            ['Apache Airflow · Afhængigheder mellem job','https://airflow.apache.org/docs/apache-airflow/stable/core-concepts/dags.html#task-dependencies']
        ],
        references: [
            ['Python · Aflæs JSON pr. linje','https://docs.python.org/3/library/json.html#json.loads'],
            ['Python · Læs turfilen med DictReader','https://docs.python.org/3/library/csv.html#csv.DictReader'],
            ['Git · Sammenlign ændringer i en fil','https://git-scm.com/docs/git-diff#_description'],
            ['PostgreSQL · ON CONFLICT','https://www.postgresql.org/docs/current/sql-insert.html#SQL-ON-CONFLICT'],
            ['TimescaleDB · Unikke indeks og partitionering','https://docs.timescale.com/use-timescale/latest/hypertables/hypertables-and-unique-indexes/#create-a-hypertable-and-add-unique-indexes'],
            ['Grafana · Begræns databasebrugerens adgang','https://grafana.com/docs/grafana/latest/datasources/postgres/configure/#:~:text=SELECT'],
            ['RabbitMQ · Certifikatkontrol','https://www.rabbitmq.com/docs/ssl#:~:text=Peer%20Verification'],
            ['RabbitMQ · Rettigheder','https://www.rabbitmq.com/docs/access-control#:~:text=permissions'],
            ['LUP · Målpinde for 20555','https://lup.dk/notes/498c70d4-46f7-47df-a7af-c1e8b1cfd1bb'],
            ['LUP · Målpinde for 20556','https://lup.dk/notes/857b17e8-5137-4ead-940b-4f2f58175e23']
        ]
    };
    for (const [id, links] of Object.entries(references)) {
        const host = one('#' + id + ' .refs');
        const url = document.createElement('input');
        url.readOnly = true;
        url.setAttribute('aria-label', 'Adresse til primærkilden');
        url.value = links[0][1];
        for (const [title, href] of links) {
            const link = document.createElement('a');
            link.textContent = title;
            link.href = href;
            link.target = '_blank';
            link.rel = 'noopener noreferrer';
            link.onclick = e => {
                if (window !== parent) e.preventDefault();
                url.value = href;
                url.select();
            };
            host.append(link);
        }
        host.append(url);
    }

    window.renderStep = context => {
        const {slide, step, animate} = context;
        all('[data-from]', slide).forEach(el => el.hidden = step < Number(el.dataset.from));
        all('[data-at]', slide).forEach(el => el.hidden = !el.dataset.at.split(' ').includes(String(step)));
        const poll = one('[data-poll]', slide);
        if (poll) vote(poll, step);
        for (const el of all('.route b', slide)) {
            if (Number(el.dataset.from) === step) move(el, animate, -155);
        }
        switch (slide.id) {
            case 'departure':
                if (step) move(one('.cargo'), animate, 310, 142);
                break;
            case 'prediction':
                strip(one('[data-order]'), step, animate);
                break;
            case 'journey':
                all('span', conveyor).forEach((el,i) => el.classList.toggle('lit', i === step));
                place(one('.parcel', conveyor), 36 + step*248, 36 + Math.max(0, step-1)*248, animate);
                break;
            case 'contract':
                all('.manifest div').forEach((el,i) => {
                    const lit = (i === 2 && step >= 1) || (i >= 3 && step === 2);
                    el.classList.toggle('matched', lit);
                    if (lit && (i === 2 ? step === 1 : step === 2)) move(el, animate, -220);
                });
                break;
            case 'trace': inspect(step, animate); break;
            case 'log': compare(step, animate); break;
            case 'jobs':
                all('.dag span').forEach((el,i) => {
                    el.classList.toggle('active', i <= step && (i !== 2 || step === 3));
                    el.classList.toggle('failed', step === 2 && i === 2);
                });
                one('.dag-event').hidden = step > 1;
                place(one('.dag-event'), step ? 710 : 311, 311, animate);
                if (step === 3) move(one('.dag span:last-of-type'), animate, -260);
                break;
            case 'placement':
                one('.placement').classList.toggle('elt', step > 0);
                one('.placement strong').textContent = step ? 'ELT' : 'ETL';
                if (step === 1) {
                    move(one('.placement span:nth-child(2)'), animate, -374);
                    move(one('.placement span:nth-child(3)'), animate, 374);
                }
                break;
            case 'timing': window.renderTiming(context); break;
            case 'event-time': strip(one('[data-sort]'), step, animate); break;
            case 'report': plot(step, animate); break;
            case 'late':
                place(one('.water span'), [390,780,1210][step], [390,390,780][step], animate);
                if (step === 1) move(one('.water em'), animate, 640);
                break;
            case 'rule':
                if (step === 1) move(one('.key-pair span:last-child'), animate, -140);
                break;
            case 'retry': window.renderRetry(context); break;
            case 'transaction':
                if (step === 2) move(one('.sql pre:last-child'), animate, 0, -85);
                break;
            case 'solution':
                all('.milestones span').forEach((el,i) => el.classList.toggle('active', i === step-1));
                break;
        }
    };
})();
