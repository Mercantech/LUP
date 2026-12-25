// The clicker visits independent examples. Revisit a step to resume its experiment.
const labs = (() => {
    const { ordered, assess, time, cost } = coldChain;
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const states = new WeakMap();
    const reset = '<button data-action="reset">Nulstil</button>';
    const option = (action, current, key, label) =>
        `<button data-action="${action}" data-value="${key}" aria-pressed="${current === key}">${label}</button>`;
    const select = (name, value, items) => `<select data-choice="${name}">${items.map(([id, label]) =>
        `<option value="${id}" ${value === id ? 'selected' : ''}>${label}</option>`).join('')}</select>`;
    const message = (text, error = false) => `<div class="feedback ${error ? 'error' : ''}" aria-live="polite">${text}</div>`;
    const motion = (node, frames, duration) => node.animate(frames, { duration, easing: 'ease-in-out' });
    function trace(host, animate) {
        if (!animate) return;
        for (const path of host.querySelectorAll('.flowing')) {
            const length = path.getTotalLength();
            motion(path, [{ strokeDasharray: length, strokeDashoffset: length }, { strokeDasharray: length, strokeDashoffset: 0 }], 850);
        }
    }

    const names = ['Opsamling', 'Rådata', 'Transformation', 'Rapport'];
    const tasks = ['Modtag JSON, CSV og foto', 'Bevar alle originaler', 'Fjern dubletter og match turen', 'Vis tallet og fotolinket'];
    const products = [
        ['Pi + RabbitMQ', 'Filsystem på disk', 'C# + PostgreSQL', 'Grafana'],
        ['Cloud Run · API', 'Cloud Storage', 'BigQuery · SQL', 'Grafana Cloud']
    ];
    const map = {
        preset(step) {
            return { sites: step === 3 ? [1, 1, 1, 1] : [0, 0, step === 2 ? 1 : -1, 1], run: step > 0 };
        },
        change(state, key, value) {
            if (key === 'run') state.run = true;
            if (key === 'place') {
                const [index, site] = value.split('-').map(Number);
                state.sites[index] = state.sites[index] === site ? -1 : site;
                state.run = false;
            }
        },
        draw(host, { sites, run }, animate) {
            const gap = sites.indexOf(-1);
            const error = run && gap >= 0;
            const count = error ? gap : 4;
            const crossings = sites.slice(1).filter((site, i) => site !== sites[i]).length;
            const labels = ['JSON · CSV · foto', 'Tre kilder', 'Tre originaler', 'T-42 + fotolink', 'Rapport · T-42'];
            const info = !run ? 'Prøv også at blande lokalt udstyr og cloud. Hvilke data skal over nettet?' :
                error ? `Stop ved ${names[gap].toLowerCase()}. ${tasks[gap]}. Vælg et felt i kolonne ${gap + 1}, og kør igen.` :
                `T-42 giver ${ordered.length} målinger og et link til fotoet. Skift mellem lokal drift og cloud i kortet: ${crossings}. ${crossings ? 'Planlæg overførsel og genforsøg ved hvert skift.' : 'Overvej stadig forbindelsen fra bilen til opsamlingen.'}`;
            const points = [[90, 66]];
            for (let i = 0; i < (run ? count : 0); i++) points.push([308 + 328 * i, sites[i] ? 104 : 29]);
            host.innerHTML = `<div class="placement">
                <div></div>${names.map((name, i) => `<b class="${error && gap === i ? 'missing' : ''}">${i + 1} · ${name}</b>`).join('')}
                ${products.map((group, site) => `<strong>${site ? 'I skyen' : 'Lokalt'}</strong>` +
                    group.map((item, i) => option('place', i + '-' + sites[i], i + '-' + site, item)).join('')).join('')}
                </div>
                <div class="route"><svg viewBox="0 0 1456 134" aria-hidden="true">
                <path d="M0 29H1456M0 104H1456"/>
                <polyline points="${points.map(p => p.join(',')).join(' ')}"/>
                ${points.slice(1).map(([x,y]) => `<circle cx="${x}" cy="${y}" r="10"/>`).join('')}
                </svg>${points.map(([x, y], i) => `<div class="cargo" style="left:${x}px;top:${y}px">${labels[i]}</div>`).join('')}
                ${error ? `<b class="stop" style="left:${308 + 328 * gap}px">Mangler</b>` : ''}</div>
                <div class="row"><button class="primary" data-action="run">Følg data</button>${reset}<span>Fotoet kobles til T-42 via metadata. Kun referencen går videre til rapporten.</span></div>
                ${message(info, error)}`;
            if (!animate || points.length < 2) return;
            host.querySelectorAll('.cargo').forEach((el, i) => {
                if (!i) return;
                const [x,y] = points[i-1];
                el.animate([{left: x + 'px', top: y + 'px', opacity:0}, {opacity:1, offset:.35}, {opacity:1}],
                    { duration:420, delay:(i-1)*380, fill:'backwards', easing:'ease-out' });
            });
        }
    };

    const model = {
        preset(step) {
            return { style: step === 2 ? 'inmon' : 'kimball', key: 'trip_id', added: step > 0, compare: step === 3 };
        },
        change(state, key, value) {
            if (key === 'style' || key === 'key') state[key] = value;
            if (key === 'add') state.added = true;
            state.compare = false;
        },
        draw(host, { style, key, added, compare }, animate) {
            const kimball = style === 'kimball';
            const error = added && key !== 'trip_id';
            const ready = added && !error;
            const info = error ? `expenses.csv har ingen ${key}. ${key === 'sensor_id' ? 'TC-07 kan desuden bruges på flere ture.' : 'Udgifter har ingen måletid.'} Brug turens fælles nøgle.` :
                !added ? 'Udpeg den del, som økonomi kan genbruge. Hvilken nøgle findes i de to udgiftsposter?' :
                compare ? 'Begge veje giver 120 kr. for T-42. Kimball samordner gennem fælles dimensioner. Inmon integrerer først i kernen. En afledt datamart kan også være en stjerne.' :
                kimball ? 'Genbrug turdimensionens nøgler og betydning. Indlæs udgifter i en ny faktatabel. En ændring af DimTrip kan ramme begge processer.' :
                'Integrér udgifter i den normaliserede kerne, før økonomis datamart bygges. Den afhænger af kernens identiteter, historik og indlæsning.';
            host.innerHTML = `<div class="row">
                ${option('style', style, 'kimball', 'Kimball')}${option('style', style, 'inmon', 'Inmon')}
                <label>Kobl på ${select('key', key, ['trip_id', 'sensor_id', 'measured_at'].map(v => [v,v]))}</label>
                <button class="primary" data-action="add">Tilføj økonomi</button>${reset}</div>
                <div class="model-graph ${kimball ? '' : 'core'}">
                  <svg viewBox="0 0 1456 330" aria-hidden="true">
                    <path d="M275 73H417M825 73H984"/>
                    ${ready ? '<path class="flowing" d="M275 247H417M825 247H984"/>' : ''}
                    ${kimball && ready ? '<path class="flowing" d="M620 134V186"/>' : ''}
                  </svg>
                  <div class="node"><b>Drift</b>6 målinger</div>
                  <div class="node reuse"><small>Genbrug</small><b>${kimball ? 'DimTrip' : 'Integreret kerne'}</b>
                    ${kimball ? 'T-42 · TR-07' : 'Trip · Truck · Reading'}${!kimball && ready ? '<em>+ Expense · T-42</em>' : ''}</div>
                  <div class="node"><b>${kimball ? 'FactReading' : 'Datamart · Drift'}</b>Temperatur pr. måling</div>
                  <div class="node ${error ? 'fault' : ''}"><b>Økonomi</b>2 udgifter · 80 + 40</div>
                  <div class="node transform">${!added ? 'Hvad bliver nyt?' : error ? 'Ukendt nøgle' :
                      kimball ? 'Slå T-42 op i DimTrip' : 'Integrér og afled'}</div>
                  <div class="node ${ready ? 'fresh' : 'pending'}">${ready ? `<small>Ny</small><b>${kimball ? 'FactExpense' : 'Datamart · Økonomi'}</b>T-42 · ${cost} kr. i alt` : 'Afventer økonomi'}</div>
                  ${ready ? '<span class="moving-key">T-42</span>' : ''}
                </div>${message(info,error)}`;
            trace(host, animate);
            if (animate && ready) motion(host.querySelector('.moving-key'), [{left:'220px'}, {left:'910px'}], 930);
        }
    };

    const contract = {
        preset(step) {
            return { owner: step >= 2 ? 'domain' : 'central', rule: ['split','split','split','events','alarms'][step], limit: '8', calculated:step > 0 };
        },
        change(state, key, value) {
            if (key !== 'calculate') state[key] = value;
            state.calculated = true;
        },
        draw(host, { owner, rule, limit, calculated }, animate) {
            const { hot, alarms } = assess(Number(limit));
            const domain = owner === 'domain';
            const split = rule === 'split';
            const threshold = Number(limit).toFixed(1).replace('.', ',');
            const report = (team, events) => {
                const results = events ? hot : alarms;
                const unit = events ? 'Unikke målinger over grænsen' : 'Alarmer ved andet varme minut';
                return `<div class="report">
                    <div class="report-name">${team}<span>Ejer · ${domain ? team : 'Datateam'}</span></div>
                    <div class="value"><strong>${calculated ? results.length : '?'}</strong><div>${unit}<small>${!calculated ? 'Giv et bud' : results.length ? results.map(time).join(' · ') + ' UTC' : 'Ingen match'}</small></div></div>
                    <div class="meter">${ordered.map(row => `<i class="${calculated && results.includes(row) ? 'hit' : ''}">${time(row)}</i>`).join('')}</div>
                </div>`;
            };
            const info = split ? 'Uenige enheder. Drift tæller event_id. Kvalitet kræver to varme nabominutter for samme sensor. En fælles ejer løser ikke forskellen alene.' :
                rule === 'events' ? `Kontrakt v1 · Tæl unikke event_id over ${threshold} °C på T-42 efter måletid. Begge rapporter tæller nu målinger. Det er ikke en alarmregel.` :
                `Kontrakt v2 · Én alarm pr. varm serie på T-42 over ${threshold} °C. ${alarms.length ? 'Andet sammenhængende minut udløser alarmen for TC-07.' : 'Der er ikke to unikke varme nabominutter for TC-07.'}`;
            const before = [...host.querySelectorAll('.report')].map(el => el.querySelector('.value').textContent);
            host.innerHTML = `<div class="row">
                ${option('owner', owner, 'central', 'Centralt team')}${option('owner', owner, 'domain', 'Domæner')}
                <label>Kontrakt ${select('rule',rule,[['split','Hvert sit mål'],['events','v1 · Målinger'],['alarms','v2 · Alarmer']])}</label>
                <label>Grænse ${select('limit',limit,[['8','8,0 °C'],['8.2','8,2 °C'],['8.6','8,6 °C']])}</label>
                <button class="primary" data-action="calculate">Beregn</button>${reset}</div>
                <div class="reports">${report('Drift', rule !== 'alarms')}${report('Kvalitet', rule === 'events')}</div>
                <div class="store-bar">PostgreSQL + TimescaleDB &nbsp; / &nbsp; T-42 &nbsp; / &nbsp; 6 unikke målinger &nbsp; / &nbsp; TC-07</div>
                ${message(calculated ? info : 'Begge rapporter hedder Afvigelser. Tryk på Beregn. Skift så til Domæner, og se, om ejerskiftet alene påvirker resultatet.', calculated && split)}`;
            if (!animate) return;
            host.querySelectorAll('.report').forEach((el, i) => {
                if (before[i] !== el.querySelector('.value').textContent) {
                    motion(el.querySelector('.value strong'), [{transform:'translateY(-28px)'},{transform:'none'}], 400);
                    el.querySelectorAll('.hit').forEach(node => motion(node,
                        [{ transform:'scaleY(.15)' }, { transform:'scaleY(1)' }], 520));
                } else {
                    motion(el.querySelector('.report-name span'), [{transform:'translateX(' + (i ? -130 : 130) + 'px)'},{transform:'none'}], 410);
                }
            });
        }
    };

    return function render(host, step, animate) {
        const lab = { map, model, contract }[host.dataset.lab];
        if (!states.has(host)) {
            const steps = new Map();
            states.set(host, steps);
            function edit(event) {
                const control = event.target.closest('[data-action], [data-choice]');
                if (!control || (event.type === 'click') !== !!control.dataset.action) return;
                const current = Number(host.closest('section').dataset.step);
                const action = control.dataset.action || control.dataset.choice;
                if (action === 'reset') steps.set(current, lab.preset(0));
                else lab.change(steps.get(current), action, control.dataset.value ?? control.value);
                const position = [...host.querySelectorAll('button,select')].indexOf(control);
                lab.draw(host, steps.get(current), !reduced.matches && action !== 'reset');
                if (event.type === 'change' || event.detail === 0)
                    host.querySelectorAll('button,select')[position]?.focus({ preventScroll: true });
            }
            host.addEventListener('click', edit);
            host.addEventListener('change', edit);
        }
        const steps = states.get(host);
        if (!steps.has(step)) steps.set(step, lab.preset(step));
        lab.draw(host, steps.get(step), animate);
    };
})();
