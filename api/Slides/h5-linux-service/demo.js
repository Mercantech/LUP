(() => {
    'use strict';
    const stage = document.querySelector('#stage');
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');

    function move(node, from, duration = 650) {
        node.animate([from, { transform: 'none' }], { duration, easing: 'cubic-bezier(.2,.7,.25,1)' });
    }

    function drawRoute(rail, step, animate) {
        const route = rail.dataset.route.split(' ').map(Number);
        const point = route[step];
        const stops = rail.querySelectorAll('.station');
        const width = rail.clientWidth / stops.length;
        stops.forEach((stop, i) => {
            stop.classList.toggle('reached', i <= point);
            stop.classList.toggle('here', i === point);
        });
        const track = rail.querySelector('.track');
        track.style.insetInline = width / 2 + 'px';
        const line = track.querySelector('i');
        const tag = track.querySelector('strong');
        line.style.width = tag.style.left = width * point + 'px';
        if (rail.closest('#pi')) tag.textContent = step ? '8,2 °C' : '8200';
        if (animate && step) {
            move(tag, { transform: 'translateX(' + width * (route[step - 1] - point) + 'px)' });
            move(line, { transform: 'scaleX(' + route[step - 1] / point + ')' });
        }
    }

    window.renderStep = ({ slide, step, animate }) => {
        for (const el of slide.querySelectorAll('[data-at]')) el.hidden = +el.dataset.at !== step;
        for (const el of slide.querySelectorAll('[data-from]')) {
            el.style.visibility = step >= +el.dataset.from ? 'visible' : 'hidden';
        }
        const rail = slide.querySelector('.rail');
        if (rail) drawRoute(rail, step, animate);
        if (slide.id === 'natten' && animate && step) move(slide.querySelector('#truck'), {transform:'translateX(-270px)'}, 900);
        if (slide.id === 'tur' && step === 1 && animate) {
            move(slide.querySelector('.threshold'), {transform:'translateY(200px)'});
        }
        if (slide.id === 'unit') {
            for (const row of slide.querySelectorAll('[data-line]')) {
                const active = [[], [6, 7, 8], [9, 10, 11], [14]][step].includes(+row.dataset.line);
                row.classList.toggle('selected', active);
                if (active && animate) move(row, { transform: 'translateX(-15px)' }, 350);
            }
        }
        for (const copy of slide.querySelectorAll('[data-copy]')) {
            const i = +copy.dataset.copy;
            const live = step > i;
            copy.classList.toggle('live', live);
            copy.textContent = (live ? 'temperature' : 'readings.csv') +
                (i === 2 ? (live ? ' · PID 735' : ' · PID 728') : '');
            if (animate && i === step - 1) move(copy, {transform:i ? 'translateX(-465px)' : 'translateY(-55px)'});
        }
        if (slide.classList.contains('work')) window.drawServiceLab(slide, step, animate);
    };

    // Read the displayed files so the copyable exercise stays identical to the lesson.
    const files = {
        'readings.csv': document.querySelector('#startfiler pre').textContent,
        'agent.py': ['.part-a', '.part-b'].map(s => document.querySelector(s).textContent).join('\n\n'),
        'sensor-agent.service': document.querySelector('.unit').textContent,
        'sensor-agent.1': document.querySelector('.manpage').textContent
    };
    const pack = document.querySelector('#package');
    function showFiles(all) {
        pack.value = Object.entries(files).slice(0, all ? 4 : 2)
            .map(([name, text]) => "cat > " + name + " <<'END_FILE'\n" + text + "\nEND_FILE").join('\n');
    }
    showFiles(false);
    stage.addEventListener('keydown', event => {
        if (event.target.matches('textarea,input') && event.key === 'Escape') {
            event.stopPropagation();
            event.target.blur();
        }
    });
    stage.addEventListener('click', event => {
        const button = event.target.closest('button');
        if (button && event.detail) button.blur();
        if (button?.dataset.pack) {
            showFiles(button.dataset.pack === 'all');
            pack.focus();
            pack.select();
        }
        const ref = event.target.closest('.references a');
        if (ref && window !== parent) {
            // LUP's sandbox disallows popups. Supply the link for keyboard copy instead.
            event.preventDefault();
            const field = ref.closest('section').querySelector('.address');
            field.value = ref.href;
            field.select();
        }
        if (event.target.matches('.address, #package')) event.target.select();
    });

    // A lab button uses the same step counter as the presenter controls.
    window.goToLabStep = (slide, step) => {
        const jump = document.createElement('button');
        jump.hidden = true;
        jump.dataset.slideStep = step;
        slide.append(jump);
        jump.click();
        jump.remove();
        if (!reduced.matches) window.animateServiceLab(slide.querySelector('.lab'), step);
    };
})();
