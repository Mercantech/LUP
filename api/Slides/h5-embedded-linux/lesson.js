(() => {
    'use strict';
    const { readings, move, scene } = window.ColdChain;
    const find = (root, selector) => root.querySelector(selector);
    const all = (root, selector) => [...root.querySelectorAll(selector)];
    const stage = document.getElementById('stage');
    const format = value => value.toLocaleString('da-DK', { minimumFractionDigits: 1 });

    // Keep focus while typing, but return the clicker to the stage after a pointer action.
    stage.addEventListener('keydown', event => {
        if (event.key === 'Escape' && event.target.matches('input,button,select,pre,a')) {
            event.target.blur();
            event.stopPropagation();
        }
        if (event.target.closest('pre[tabindex]')) event.stopPropagation();
    });
    stage.addEventListener('click', event => {
        if (event.detail > 0) event.target.closest('button')?.blur();
    });

    function drawRail(rail, step, animate) {
        const labels = rail.dataset.route.split('|');
        const notes = rail.dataset.notes.split('|');
        if (!rail.childElementCount) {
            rail.innerHTML = labels.map((x, i) => '<div><b>' + x + '</b><small>' + notes[i] + '</small></div>').join('') +
                '<span class="token">' + rail.dataset.parcel + '</span>';
        }
        const offset = n => (n + .5) * 100 / labels.length + '%';
        const token = rail.lastElementChild;
        token.style.left = offset(step);
        all(rail, 'div').forEach((el, i) => el.classList.toggle('here', i === step));
        if (animate && step) move(token, { left: offset(step - 1) }, { left: offset(step) }, 800);
    }
    function acknowledgements(root, step, animate) {
        const tracks = [
            [0, 1, 'm-103'], [1, 0, 'Confirm'], [1, 2, 'm-103'], [2, 3, 'INSERT'], [3, 2, 'COMMIT'], [2, 1, 'ACK']
        ];
        const count = [0, 1, 2, 4, 6][step];
        root.replaceChildren();
        tracks.slice(0, count).forEach(([from, to, label], i) => {
            const line = document.createElement('div');
            line.style.left = (Math.min(from, to) * 25 + 12.5) + '%';
            const back = from > to;
            line.className = back ? 'return' : '';
            line.innerHTML = '<span>' + label + '</span>';
            root.append(line);
            const recent = i >= [0, 0, 1, 2, 4][step];
            if (animate && recent) move(line.firstChild, { left: back ? '100%' : '0%' },
                { left: '50%' }, 550, step >= 3 && i % 2 ? 480 : 0);
        });
    }
    function chart(root, step, animate) {
        const x = i => 115 + i * 241;
        const y = t => 255 - (t - 3) * 37;
        const limit = y(8);
        const points = readings.slice(0, [0, 4, 6][step]);
        root.innerHTML = '<svg viewBox="0 0 1432 316">' +
            [4, 6, 8].map(t => '<path d="M75 ' + y(t) + 'H1390" stroke="#54818c" stroke-dasharray="6 6"/><text x="30" y="' + (y(t) + 8) + '">' + t + '</text>').join('') +
            '<text x="23" y="34">°C</text><path d="M75 ' + limit + 'H1390" stroke="#ffac69" stroke-width="3"/>' +
            '<text x="110" y="57" class="high">Alarm over 8 °C</text>' +
            readings.map((r, i) => '<text x="' + x(i) + '" y="294" text-anchor="middle">' + r.time + '</text>').join('') +
            (step ? '<polyline fill="none" stroke="#63e6d3" stroke-width="6" points="' +
                points.map((r, i) => x(i) + ',' + y(r.temp)).join(' ') + '"/>' : '') +
            points.map((r, i) => '<g transform="translate(' + x(i) + ' ' + y(r.temp) + ')"><circle r="11" fill="' +
                (r.temp > 8 ? '#ffac69' : '#63e6d3') + '"/><text text-anchor="middle" y="-19">' + format(r.temp) + '</text></g>').join('') + '</svg>';
        if (!animate || !step) return;
        const line = find(root, 'polyline');
        const length = line.getTotalLength();
        const prior = step === 1 ? 0 : [1, 2, 3].reduce((sum, i) =>
            sum + Math.hypot(x(i) - x(i - 1), y(readings[i].temp) - y(readings[i - 1].temp)), 0);
        line.style.strokeDasharray = length;
        move(line, { strokeDashoffset: length - prior }, { strokeDashoffset: 0 }, 890);
        all(root, 'g').slice(step === 1 ? 0 : 4).forEach((g, i) =>
            move(g.querySelector('circle'), { r: '1px' }, { r: '11px' }, 340, i * 150));
    }

    function files() {
        const host = find(stage, '.file-list');
        const code = find(stage, '.editor pre');
        const names = Object.keys(window.ColdKit);
        for (const name of names) {
            const button = document.createElement('button');
            button.textContent = name;
            host.append(button);
            button.addEventListener('click', () => {
                for (const b of host.children) b.setAttribute('aria-pressed', b === button);
                find(stage, '.editor h3').textContent = name;
                code.dataset.syntax = ({ py: 'python', cs: 'csharp', sql: 'sql', ino: 'arduino' })[name.split('.').at(-1)] || 'text';
                code.textContent = window.ColdKit[name];
                SlideSyntax.highlight(code);
                code.scrollTop = code.scrollLeft = 0;
            });
        }
        host.firstElementChild.click();
        find(stage, '[data-select]').addEventListener('click', () => {
            const range = document.createRange();
            range.selectNodeContents(code);
            const selection = window.getSelection();
            selection.removeAllRanges();
            selection.addRange(range);
        });
    }

    function sources() {
        const links = all(stage, '.links a');
        const images = all(stage, '.qr img');
        const input = find(stage, '.source-url');
        function choose(link) {
            links.forEach((a, i) => {
                a.classList.toggle('chosen', a === link);
                images[i].hidden = a !== link;
            });
            find(stage, '.qr b').textContent = link.firstElementChild.textContent;
            input.value = link.href;
        }
        links.forEach(link => link.addEventListener('click', event => {
            // The sandbox blocks pop-ups. Keep the actual link available to copy.
            event.preventDefault();
            choose(link);
            input.focus();
            input.select();
        }));
        input.addEventListener('click', () => input.select());
        choose(links[0]);
    }

    for (const box of all(stage, '.quiz')) {
        const slide = box.closest('section');
        const retry = find(slide, '[data-retry]');
        retry.dataset.slideStep = '0';
        const choices = all(box, 'button');
        const select = chosen => choices.forEach(b => b.setAttribute('aria-pressed', b === chosen));
        choices.forEach(b => b.addEventListener('click', () => {
            select(b);
            if (slide.dataset.step === '1') find(slide, '[data-slide-step="1"]').click();
        }));
        retry.addEventListener('click', () => select(null));
    }
    // The local sketch only needs C-style literals, calls and comments.
    SlideSyntax.register('arduino', SlideSyntax.csharp);
    find(stage, '#protokol pre').dataset.syntax = 'arduino';
    files();
    sources();
    find(stage, '.data-strip').innerHTML = readings.map(r =>
        '<div>' + r.id + ' · ' + r.time + '<b>' + format(r.temp) + ' °C</b></div>').join('');

    window.renderStep = ({ slide, step, animate }) => {
        for (const el of all(slide, '[data-at]')) el.hidden = +el.dataset.at !== step;
        for (const el of all(slide, '[data-from]')) el.classList.toggle('pending', +el.dataset.from > step);
        if (slide.classList.contains('exercise')) return scene(slide, step, animate);
        const rail = find(slide, '.rail');
        if (rail) drawRail(rail, step, animate);
        const quiz = find(slide, '.quiz');
        if (quiz) {
            const chosen = find(quiz, '[aria-pressed=true]');
            const correct = quiz.children[quiz.dataset.key];
            correct.classList.toggle('correct', step === 1);
            find(slide, '.verdict').textContent = !step ? '' : (chosen ? chosen === correct ? 'Rigtigt. ' : 'Prøv at følge målingen igen. ' : '') +
                'Svar ' + correct.firstChild.textContent + '.';
        }
        switch (slide.id) {
            case 'embedded-linux':
                if (animate && step) move(find(slide, '#truck'), { translate: '205px 0' }, { translate: '951px 0' }, 1350);
                break;
            case 'port':
                if (animate && step === 1) move(find(slide, '.port-diagram i'), { scale: '0 1' }, { scale: '1 1' });
                break;
            case 'protokol':
                if (animate && step) move(find(slide, '.wireline i'), { left: step === 1 ? '0%' : '78%' }, { left: step === 1 ? '78%' : '97%' });
                break;
            case 'timeout':
                if (animate && step === 1) move(find(slide, '.buffer span:last-child'), { translate: '220px 0' }, { translate: '0 0' });
                break;
            case 'haendelse':
                if (animate && step) move(find(slide, '[data-from="' + step + '"]'), { left: '-620px' }, { left: '0' });
                break;
            case 'kvitteringer':
                acknowledgements(find(slide, '.flow-lines'), step, animate);
                break;
            case 'dubletter': {
                const parcel = find(slide, '.token');
                const saved = find(slide, '.saved');
                saved.textContent = step ? '1' : '0';
                if (animate && step) {
                    const end = step === 1 ? '62%' : '25%';
                    move(parcel, { left: '0%' }, { left: end }, 820);
                    if (step === 1) move(saved, { scale: 1.4 }, { scale: 1 }, 320, 620);
                }
                break;
            }
            case 'graf': chart(find(slide, '.graph'), step, animate); break;
            case 'gendan':
                if (animate && step === 2) all(slide, '.recovery div:last-child span').forEach((chip, i) =>
                    move(chip, { translate: '0 0' }, { translate: '0 -110px' }, 550, i * 100));
                break;
        }
    };
})();
