(() => {
    'use strict';
    const { files, arrivals, unique, ordered, time, assess } = coldChain;
    const stage = document.querySelector('#stage');
    const one = (selector, root = document) => root.querySelector(selector);
    const degrees = value => value.toFixed(1).replace('.', ',');
    const animateFrom = (el, from, active, duration = 600) => {
        if (active) el.animate([from, {}], {duration, easing:'ease-out'});
    };
    const number = value => String(value).padStart(2, '0');
    const slides = [...stage.querySelectorAll('section')];
    slides.forEach((slide, i) => {
        const counter = document.createElement('span');
        counter.className = 'count';
        counter.textContent = number(i + 1) + ' / ' + slides.length;
        slide.append(counter);
        if (slide.querySelector('.lab')) {
            const note = document.createElement('small');
            note.className = 'lab-note';
            note.textContent = 'Næste trin viser et nyt eksempel. Dine valg gemmes på dette trin.';
            slide.append(note);
        }
    });

    function drawQuiz(slide, step) {
        const quiz = one('.quiz', slide);
        const chosen = quiz.dataset.answer;
        const correct = quiz.dataset.correct;
        quiz.querySelectorAll('[data-guess]').forEach(button => {
            button.setAttribute('aria-pressed', String(button.dataset.guess === chosen));
            button.classList.toggle('correct', step && button.dataset.guess === correct);
            button.classList.toggle('wrong', step && button.dataset.guess === chosen && chosen !== correct);
        });
        quiz.querySelectorAll('[data-feedback]').forEach(p => {
            p.hidden = !step || ![chosen,correct].includes(p.dataset.feedback);
            p.classList.toggle('right', p.dataset.feedback === correct);
        });
        one('[data-slide-step="1"]', quiz).disabled = !!step;
    }

    function revealFiles(step) {
        const block = one('#file-data');
        block.dataset.syntax = step ? 'text' : 'json';
        block.textContent = Object.values(files)[step];
        document.querySelectorAll('.tabs button').forEach((el,i) => el.setAttribute('aria-pressed', String(step === i)));
    }

    function drawArrivals(step, animate) {
        const rows = [arrivals, unique, ordered][step];
        one('#order-label').textContent = ['Ankomst · 7 leveringer','Efter id-kontrol · 6 hændelser','Måletid · 6 hændelser'][step];
        const left = (length, i) => (1456 - length * 204) / 2 + i * 204;
        const tile = (row, i, copy = false) => {
            const el = document.createElement('div');
            el.className = 'tile' + (row.temp_c > 8 ? ' hot' : '') + (copy ? ' duplicate' : '');
            el.innerHTML = `<b>${row.event_id}</b><span>${time(row)}</span><strong>${degrees(row.temp_c)}°</strong>`;
            el.style.left = left(rows.length, i) + 'px';
            return el;
        };
        const target = one('.tiles');
        target.replaceChildren();
        const previous = step === 1 ? arrivals : unique;
        rows.forEach((row,i) => {
            const el = tile(row,i,rows.indexOf(row) !== i);
            target.append(el);
            const dx = left(previous.length, previous.indexOf(row)) - left(rows.length,i);
            const dy = step === 2 ? Math.sign(dx) * 70 : 0;
            if (animate && step && dx)
                el.animate([{ transform:`translateX(${dx}px)` },{ transform:`translate(${dx/2}px,${dy}px)` },
                    { transform:'none' }], {duration:850, easing:'ease-in-out'});
        });
        if (animate && step === 1) {
            const copy = tile(arrivals[3], 3, true);
            copy.style.left = left(7,3) + 'px';
            copy.style.opacity = '0';
            target.append(copy);
            animateFrom(copy,{opacity:1,transform:'translateY(0)'},true,560);
            copy.style.transform = 'translateY(-85px)';
        }
    }

    function drawChart(step, animate) {
        const { hot, alarms } = assess();
        const alarm = time(alarms[0]);
        const x = i => 115 + i * 245;
        const y = t => 285 - (t - 4) * 49;
        const points = ordered.map((r,i) => [x(i),y(r.temp_c)]);
        one('.chart').innerHTML = `<svg viewBox="0 0 1456 350" role="img" aria-label="Temperatur for TC-07 fra 08.00 til 08.05">
            <path d="M56 ${y(8)}H1400" class="limit"/>
            <text x="12" y="${y(8)+8}">8°</text>
            <polyline points="${points.map(p => p.join(',')).join(' ')}"/>
            ${ordered.map((row,i) => `<g class="${step && hot.includes(row) ? 'warm' : ''}">
                <circle cx="${x(i)}" cy="${y(row.temp_c)}" r="13"/>
                <text x="${x(i)}" y="${y(row.temp_c)-26}" text-anchor="middle">${degrees(row.temp_c)} °C</text>
                <text x="${x(i)}" y="338" text-anchor="middle">${time(row)}</text></g>`).join('')}
            ${step === 2 ? `<path class="alarm-line" d="M${x(3)} ${y(8.6)+15}V302"/><text x="875" y="215">Alarm</text>` : ''}
            </svg>`;
        if (step === 1) document.querySelectorAll('.warm circle').forEach(el => animateFrom(el,{r:'32px'},animate));
        if (step === 2) animateFrom(one('.alarm-line'),{strokeDasharray:260,strokeDashoffset:260},animate);
        const guess = one('#prediction').value.trim().replace('.',':');
        const prefix = !guess ? '' : guess === alarm ? 'Korrekt. ' : 'Tjek det andet varme minut. ';
        one('#alarm .cue').textContent = ['Skriv et klokkeslæt, eller giv dit bud højt. Hvilke to målinger bruger du?',
            '08.02 er første overskridelse. Hvilken måling opfylder begge krav?',
            prefix + `${ordered.length} unikke målinger, ${hot.length} overskridelser og alarm kl. ${alarm.replace(':','.')} UTC. m-104 afslutter parret med m-103.`][step];
    }

    function drawPacket(slide, step, animate) {
        const pipeline = slide.id === 'pipeline';
        const centers = pipeline ? [120,606,850,1336] : [130,240,728,1216];
        const node = one('.packet',slide);
        node.style.left = centers[step] + 'px';
        if (animate && step) {
            const positions = [centers[step-1]];
            if (pipeline && step === 2) positions.push(850,606);
            positions.push(centers[step]);
            node.animate(positions.map(left => ({ left:left + 'px' })), { duration: positions.length * 330, easing:'ease-in-out' });
        }
        if (pipeline) {
            one('.log').textContent = ['TC-07   /   08.03 UTC   /   8,6 °C','m-104   →   RabbitMQ   →   C#',
                'm-104   →   C#   →   m-104 igen   →   1 unik måling','TC-07   /   m-104   /   08.03 UTC   /   8,6 °C'][step];
        } else {
            one('.storage-detail').textContent = ['T-42   /   JSONL + CSV + foto','T-42   /   Råfiler og metadata','T-42   /   6 validerede rækker + en fotoreference','T-42   /   1 alarm · 120 kr.'][step];
            slide.querySelectorAll('.storage-path div').forEach((el,i) => el.classList.toggle('highlight', i < step));
        }
    }

    window.renderStep = ({ slide, step, animate }) => {
        slide.querySelectorAll('[data-at]').forEach(el => { el.hidden = step !== +el.dataset.at; });
        slide.querySelectorAll('[data-from]').forEach(el => {
            el.style.visibility = step < +el.dataset.from ? 'hidden' : 'visible';
            if (+el.dataset.from === step && step) animateFrom(el, {transform:'translateX(-34px)'},animate);
        });
        if (one('.quiz',slide)) drawQuiz(slide,step);
        if (one('.lab',slide)) labs(one('.lab',slide),step,animate);
        if (one('.packet',slide)) drawPacket(slide,step,animate);
        switch (slide.id) {
            case 'files': revealFiles(step); break;
            case 'arrivals': drawArrivals(step,animate); break;
            case 'alarm': drawChart(step,animate); break;
            case 'star':
                if (step === 1) animateFrom(one('.attribute'),{transform:'translateX(-337px)'},animate,870);
                if (step === 2) animateFrom(one('.extra-link'),{strokeDasharray:68,strokeDashoffset:68},animate);
                break;
            case 'mesh':
                if (step === 1) {
                    animateFrom(one('.owner-reading'),{transform:'translateX(488px)'},animate,900);
                    animateFrom(one('.owner-alarm'),{transform:'translateX(-488px)'},animate,900);
                }
                break;
            case 'multiplication':
                one('.products').innerHTML = !step ? '' : step === 1 ?
                    ordered.map(row => `<span>${row.event_id}<b>80 + 40</b></span>`).join('') :
                    '<strong>T-42 &nbsp; / &nbsp; 6 målinger &nbsp; / &nbsp; 120 kr.</strong>';
                one('.products').querySelectorAll('span').forEach((el,i) =>
                    animateFrom(el,{transform:'translateX(' + (2.5-i)*155 + 'px)'},animate,760));
                if (step === 2) animateFrom(one('.products strong'),{transform:'scaleX(1.45)'},animate);
                break;
        }
    };
    stage.addEventListener('click', event => {
        const control = event.target.closest('button,a');
        if (!control) return;
        const slide = control.closest('section');
        if (control.matches('a')) {
            // The same sandbox runs in LUP and in exports. It cannot open a new tab.
            event.preventDefault();
            const field = one('.source-url',slide);
            field.value = control.href;
            field.select();
        }
        if (control.hasAttribute('data-select-file')) {
            const selection = getSelection();
            selection.removeAllRanges();
            selection.selectAllChildren(one('#file-data'));
        }
        if (control.hasAttribute('data-reset')) {
            if (one('.quiz',slide) && control.dataset.keep === undefined) delete one('.quiz',slide).dataset.answer;
            if (slide.id === 'alarm') one('#prediction').value = '';
        }
        if (control.hasAttribute('data-guess')) {
            one('.quiz',slide).dataset.answer = control.dataset.guess;
            if (+slide.dataset.step) {
                const reset = one('[data-slide-step="0"]', slide);
                reset.dataset.keep = '';
                reset.click();
                delete reset.dataset.keep;
            }
            drawQuiz(slide,0);
        }
        if (control.matches('button') && event.detail > 0) control.blur();
    });
    one('#prediction').addEventListener('input', () => {
        if (one('#alarm').dataset.step === '2') {
            const field = one('#prediction');
            const value = field.value;
            one('#alarm [data-slide-step="0"]').click();
            field.value = value;
        }
    });
})();
