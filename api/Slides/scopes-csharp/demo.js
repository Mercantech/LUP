(() => {
    'use strict';
    const queue = document.getElementById('koe');
    const duration = queue.querySelector('select');
    const format = ms => ms.toLocaleString('da-DK') + ' ms';

    // Three concurrent requests share two connections. A and B borrow them first.
    // Both scenarios use the same time scale so students can compare wait times.
    function timetable(step) {
        const sql = 20;
        const shipping = Number(duration.value);
        const total = sql + shipping;
        const lease = step === 2 ? sql : total;
        const width = ms => (100 * ms / (2 * total)) + '%';
        for (const [i, row] of queue.querySelectorAll('.run').entries()) {
            const wait = i === 2 ? lease : 0;
            const reveal = step > 0;
            const parts = [
                [0, wait], [wait, sql], [wait + sql, shipping], [wait, lease]
            ];
            row.querySelectorAll('.axis span').forEach((part, j) => {
                const [start, length] = parts[j];
                part.style.left = width(start);
                part.style.width = width(length);
                part.hidden = !reveal && (i === 2 || j === 3);
            });
            row.querySelector('strong').textContent = i === 2 && !reveal ? '?' : format(wait + total);
        }
        queue.querySelector('.answer').textContent = step
            ? 'C venter ' + format(lease) + ' og er færdig efter ' + format(lease + total) + '.'
            : 'A og B er færdige efter ' + format(total) + '. Hvornår er C færdig?';
    }
    duration.addEventListener('change', () => timetable(Number(queue.dataset.step)));

    const exercise = document.getElementById('vaerksted');
    const answers = [
        'Det næste HTTP-kald får et nyt scope. Hvor kan serveren hente Almas tidligere valg?',
        'Bo kan få Almas kurv, og begge mister indholdet ved genstart. Hvilke oplysninger skal gemmes pr. kunde?',
        'C er løsningen. Databasen bevarer kurven mellem kald. Serveren skal kontrollere, at brugeren ejer den.'
    ];
    function respond(choice) {
        for (const btn of exercise.querySelectorAll('button'))
            btn.setAttribute('aria-pressed', btn.dataset.choice === choice);
        exercise.querySelector('.feedback').textContent = answers[choice] || 'Hvilket forslag holder kundernes data adskilt og husker deres valg?';
    }
    exercise.querySelector('.answers').addEventListener('click', event => {
        const button = event.target.closest('button');
        if (button) respond(button.dataset.choice);
    });

    // Keep presenter keys working after a choice without overriding native input controls.
    for (const slide of [queue, exercise]) {
        slide.addEventListener('keydown', event => {
            if (!['PageDown','PageUp','Escape'].includes(event.key) || !event.target.matches('button,select')) return;
            if (event.altKey || event.ctrlKey || event.metaKey) return;
            event.preventDefault();
            event.stopPropagation();
            event.target.blur();
            if (!event.repeat && event.key !== 'Escape')
                slide.dispatchEvent(new KeyboardEvent('keydown', { key: event.key, bubbles: true }));
        });
    }

    window.renderStep = ({ slide, step, animate }) => {
        for (const el of slide.querySelectorAll('[data-at]')) el.hidden = step !== Number(el.dataset.at);
        for (const el of slide.querySelectorAll('[data-from]')) el.hidden = step < Number(el.dataset.from);
        for (const el of slide.querySelectorAll('[data-until]')) el.hidden = step >= Number(el.dataset.until);
        for (const el of slide.querySelectorAll('[data-lit]'))
            el.classList.toggle('lit', el.dataset.lit.split(' ').includes(String(step)));

        if (slide.id === 'tre-spoergsmaal') {
            slide.querySelectorAll('.triple > div').forEach((node, i) => node.classList.toggle('lit', i === step - 1));
        }
        if (slide.id === 'pool') {
            const slot = slide.querySelector('[data-slot="1"]');
            const customer = [null, 'A', null, 'B'][step];
            slot.classList.toggle('busy', !!customer);
            slot.querySelector('strong').textContent = customer ? 'Lånt til ' + customer : 'Ledig';
        }
        if (slide === queue) timetable(step);
        if (slide === exercise) respond(step ? '2' : null);

        if (!animate) return;
        const focus = slide.querySelector('.explain > :not([hidden]), .triple > .lit, .identity .lit, .answer, .feedback');
        focus?.animate([{ transform:'translateY(12px)', opacity:.25 }, { transform:'translateY(0)', opacity:1 }],
            { duration:350, easing:'ease-out' });
        if (slide.id === 'pool' && step) {
            slide.querySelector('.wire').animate([{transform:'scaleX(.08)'},{transform:'scaleX(1)'}],
                { duration:430, easing:'ease-out' });
        }
    };
})();
