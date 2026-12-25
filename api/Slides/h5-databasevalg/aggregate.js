(() => {
    'use strict';

    const modes = { raw: 'Råværdier', avg: 'Gennemsnit', max: 'Maksimum' };
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const format = (number, digits = 1) => number.toFixed(digits).replace('.', ',');
    const time = row => row.measured_at.slice(11, 16).replace(':', '.');
    const hot = row => row.temp_c > 8;
    const alarm = rows => rows.findIndex((row, i) => {
        const previous = rows[i - 1];
        return previous && previous.sensor_id === row.sensor_id && previous.event_id !== row.event_id
            && Date.parse(row.measured_at) - Date.parse(previous.measured_at) === 60000
            && hot(previous) && hot(row);
    });
    let lab, rows, step, mode = 'avg', guesses = {};

    function summary(data) {
        const values = data.map(row => row.temp_c);
        if (mode === 'max') return Math.max(...values);
        return values.reduce((total, value) => total + value, 0) / values.length;
    }

    function valueLabel(data) {
        return mode === 'avg' ? '≈ ' + format(summary(data), 2) + ' °C' : format(summary(data)) + ' °C';
    }

    // Both histories use the same six values. Move a high value one minute later.
    function alternative() {
        const other = rows.map(row => ({ ...row }));
        [other[3].temp_c, other[4].temp_c] = [other[4].temp_c, other[3].temp_c];
        return other;
    }

    function plot(data, compact, folded, markAlarm) {
        const width = compact ? 700 : 940;
        const height = compact ? 294 : 376;
        const x = i => 111 + i * (width - 187) / (data.length - 1);
        const y = value => height - 58 - (value - 3) * (height - 110) / 5.6;
        const end = alarm(data);
        const cx = x((data.length - 1) / 2);
        const cy = y(summary(data));
        const points = data.map((row, i) => {
            const py = y(row.temp_c);
            return `<g transform="translate(${x(i)} ${py})">
                <g class="ag-point" data-dx="${cx - x(i)}" data-dy="${cy - py}" fill="var(--${hot(row) ? 'warm' : 'teal'})">
                    <circle r="12" stroke="white" stroke-width="4"/>
                    <text y="-22">${format(row.temp_c)}</text>
                </g>
            </g>`;
        });
        const label = folded ? modes[mode] + ' ' + valueLabel(data)
            : data.map(row => time(row) + ' ' + format(row.temp_c) + ' °C').join(', ');
        return `<svg viewBox="0 0 ${width} ${height}" role="img" aria-label="${label}" class="${folded ? 'ag-folded' : 'ag-open'}">
            ${[4, 6, 8].map(t => `<g class="${t === 8 ? 'ag-limit' : 'ag-tick'}">
                <path d="M82 ${y(t)} H${width - 24}"/><text x="43" y="${y(t) + 8}">${t} °C</text>
            </g>`).join('')}
            ${folded ? `<path class="ag-span" d="M${x(0)} ${height - 62}v10H${x(5)}v-10"/>
                <text x="${cx}" y="${height - 14}">08.00 til før 08.06 UTC</text>
                <g class="ag-value" fill="var(--blue)">
                    <circle cx="${cx}" cy="${cy}" r="14"/>
                    <text x="${cx}" y="${cy - 22}">${valueLabel(data)}</text>
                </g>` :
                `<polyline class="ag-curve" points="${data.map((row, i) => x(i) + ',' + y(row.temp_c)).join(' ')}"/>
                ${data.map((row, i) => `<text class="ag-time" x="${x(i)}" y="${height - 15}">${time(row)}</text>`).join('')}
                ${markAlarm && end > 0 ? `<path class="ag-pair" d="M${x(end - 1)} ${y(data[end - 1].temp_c)} L${x(end)} ${y(data[end].temp_c)}"/>` : ''}`}
            ${points.join('')}
        </svg>`;
    }

    function compare(data, title) {
        const end = alarm(data);
        const outcome = end > 0 ? 'Alarm ' + time(data[end]) : 'Ingen alarm';
        return `<div class="ag-history">
            <div class="ag-caption"><b>${title}</b><span>${valueLabel(data)}</span><strong>${outcome}</strong></div>
            ${plot(data, true, false, true)}
        </div>`;
    }

    function graph() {
        if (step === 2 && mode !== 'raw') return compare(rows, 'A · Målt') + compare(alternative(), 'B · Simuleret');
        const folded = step === 1 && mode !== 'raw';
        const end = alarm(rows);
        const title = step === 2 ? 'Alarm ' + time(rows[end]) : folded ? '1 værdi' : rows.length + ' målinger';
        const explanation = step === 2 ? 'To unikke målinger i træk ligger over 8,0 °C. Alarmen går ved den anden.'
            : folded ? 'Du har kun gemt ét tal for hele perioden. Brug alene det tal til at svare.'
                : 'To unikke målinger over 8,0 °C i to nabominutter på samme sensor udløser en alarm.';
        return `<div class="ag-chart">${plot(rows, false, folded, step === 2)}</div>
            <div class="ag-note"><span>${folded ? modes[mode] : 'TC-07 · Råværdier'}</span>
            <b>${title}</b><p>${explanation}</p></div>`;
    }

    function feedback() {
        const guess = guesses[mode];
        const right = mode === 'raw' ? String(alarm(rows) - 1) : 'unknown';
        const verdict = !guess ? '' : guess === right ? 'Korrekt. ' : 'Prøv igen. ';
        if (mode !== 'raw') {
            return verdict + 'Det kan ikke afgøres. Byt værdierne kl. 08.03 og 08.04. Samme ' +
                modes[mode].toLowerCase() + ' dækker nu også et forløb uden alarm.';
        }
        if (guess && guess !== right && Number.isInteger(Number(guess))) {
            const low = rows.slice(Number(guess), Number(guess) + 2).find(row => !hot(row));
            return `Kl. ${time(low)} er der kun ${format(low.temp_c)} °C. Begge målinger skal være over 8,0 °C. Se det markerede par.`;
        }
        const end = alarm(rows);
        return verdict + `Råværdierne viser både tid og temperatur. Kl. ${time(rows[end - 1])} og ${time(rows[end])} ligger temperaturen over grænsen.`;
    }

    function draw() {
        lab.querySelectorAll('[data-mode]').forEach(button => button.setAttribute('aria-pressed', button.dataset.mode === mode));
        lab.querySelector('.ag-graph').innerHTML = graph();
        lab.querySelectorAll('[data-guess]').forEach(button => button.setAttribute('aria-pressed', button.dataset.guess === guesses[mode]));
        lab.querySelector('.ag-guesses').hidden = step !== 1;
        lab.querySelector('.ag-question').textContent = step === 0
            ? 'Vælg, hvad der skal gemmes. Kan du stadig finde de to minutter bagefter?'
            : step === 1 ? 'Hvilke to minutter fra kl. 08.00 udløser alarmen ifølge de gemte data?' : feedback();
        const next = lab.querySelector('.ag-next');
        next.dataset.slideStep = step === 1 ? '2' : '1';
        next.textContent = ['Gem valget', guesses[mode] ? 'Tjek svar' : 'Se facit', 'Prøv igen'][step];
    }

    // The SVG holds the final state. A clicker can finish all motion immediately.
    function move(folding) {
        if (reduced.matches) return;
        const motion = { duration: 780, easing: 'cubic-bezier(.36,.03,.24,1)' };
        lab.querySelectorAll('.ag-point').forEach(point => {
            const { dx, dy } = point.dataset;
            const offset = `translate(${dx}px,${dy}px)`;
            const frames = [
                { transform: 'translate(0,0)', opacity: 1 },
                { transform: offset, opacity: 0 }
            ];
            point.animate(folding ? frames : frames.reverse(), motion);
        });
        lab.querySelectorAll('.ag-curve,.ag-pair,.ag-value').forEach(node => {
            node.animate([{ opacity: 0 }, { opacity: 0, offset: .52 }, { opacity: 1 }], motion);
        });
    }

    function animateStep() {
        if (reduced.matches || step === 0) return;
        if (mode !== 'raw') move(step === 1);
        else {
            const line = lab.querySelector(step === 1 ? '.ag-curve' : '.ag-pair');
            const length = line.getTotalLength();
            line.animate([{ strokeDasharray: length, strokeDashoffset: length },
                { strokeDasharray: length, strokeDashoffset: 0 }], { duration: 680, easing: 'ease-out' });
        }
    }

    function init(host) {
        lab = host;
        rows = window.coldReadings;
        lab.innerHTML = `<div class="ag-toolbar">
            <span>TC-07 · 17. marts 2027 · UTC</span>
            ${Object.entries(modes).map(([key, title]) => `<button data-mode="${key}">${title}</button>`).join('')}
            <button data-reset data-slide-step="0">Nulstil</button>
        </div>
        <div class="ag-graph"></div>
        <div class="ag-controls">
            <div><p class="ag-question" aria-live="polite"></p>
            <div class="ag-guesses">
                ${rows.slice(0, -1).map((row, i) => `<button data-guess="${i}">${time(row).slice(-2)} + ${time(rows[i + 1]).slice(-2)}</button>`).join('')}
                <button data-guess="none">Ingen alarm</button><button data-guess="unknown">Kan ikke afgøres</button>
            </div></div>
            <button class="ag-next primary" data-slide-step="1"></button>
        </div>`;
        lab.addEventListener('click', event => {
            const button = event.target.closest('button');
            if (!button) return;
            if (event.detail) button.blur();
            if (button.hasAttribute('data-reset')) {
                guesses = {};
                mode = 'avg';
            } else if (button.classList.contains('ag-next')) {
                const running = lab.querySelector('.ag-graph').getAnimations({ subtree: true })
                    .filter(animation => animation.playState === 'running');
                if (running.length) {
                    running.forEach(animation => animation.finish());
                    event.stopPropagation();
                    return;
                }
                // The player handles direct step buttons synchronously on #stage.
                document.addEventListener('click', animateStep, { once: true });
            } else if (button.dataset.mode && mode !== button.dataset.mode) {
                const previous = mode;
                mode = button.dataset.mode;
                draw();
                if (step === 1 && (previous === 'raw' || mode === 'raw')) move(mode !== 'raw');
            } else if (button.dataset.guess) {
                guesses[mode] = button.dataset.guess;
                draw();
            }
        });
    }

    window.drawAggregate = context => {
        if (!lab) init(context.slide.querySelector('#aggregate-lab'));
        step = context.step;
        draw();
        if (context.animate) animateStep();
    };
})();
