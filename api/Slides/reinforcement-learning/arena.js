// Schematic side views, one example per training phase. Baker et al. (2020), fig. 1 and §5.
// https://arxiv.org/abs/1909.07528
(() => {
    'use strict';
    const phases = [
        ['Rød jager blå', 'Blå løber væk. Rød skal bare kunne se blå for at få point.', 'Hvordan kan blå bryde synslinjen uden at løbe hurtigere?'],
        ['Blå bygger et fort', 'Blå spærrer åbningen med en kasse og låser den fast. Nu standser røds blik ved muren.', 'Hvilket redskab kan hjælpe rød over muren?'],
        ['Rød bruger en rampe', 'Rød skubber en rampe hen til fortet, løber op og springer over muren.', 'Hvad kan blå gøre ved rampen, mens rød står stille?'],
        ['Blå låser rampen', 'Blå flytter rampen ud til kanten og låser den. Herfra er springet til fortet for langt.', 'Hvordan kan rød stadig udnytte den låste rampe?'],
        ['Rød surfer på en kasse', 'Rød stiller en løs kasse ved rampen, hopper op på den og glider helt hen til fortet.', 'Hvilken genstand kan blå nu låse for at stoppe rød?'],
        ['Blå låser alle kasser', 'Blå låser også kasserne uden for fortet. Nu kan rød hverken flytte rampen eller surfe.', 'Får blå ekstra point for at låse en kasse?']
    ];
    const choices = [
        ['Skub kassen væk fra rampen', 'Kassen er stadig løs. Rød kan tage den med tilbage til rampen og surfe.'],
        ['Lås også den løse kasse', 'Det virker. Kassen står fast, så rød mister sin vej hen over muren.'],
        ['Gem dig helt i hjørnet', 'Rød kommer højt nok op på den løse kasse til at se selv det fjerneste hjørne.']
    ];
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const ink = '#133e35';
    const floor = 338;
    const translate = (x, y) => `translate(${x}px,${y}px)`;
    const padlock = `<g stroke="${ink}" stroke-width="4">
        <path d="M-11 -4v-10a11 11 0 0 1 22 0v10" fill="none" stroke-width="6"/>
        <rect x="-18" y="-7" width="36" height="28" rx="5" fill="#ffdc61"/>
        <path d="M0 4v7" stroke-linecap="round"/><circle cy="3" r="2"/></g>`;
    // All coordinates refer to the ground contact point, including during a jump.
    const seeker = `<ellipse cy="-2" rx="37" ry="5" fill="#263e3c33"/>
        <path d="M-17 -12l-8 9h12m23-9 5 9h12" stroke="#752325" stroke-width="7" stroke-linecap="round"/>
        <circle cy="-44" r="37" fill="#ed6049" stroke="#702a2a" stroke-width="4"/>
        <path d="M-31 -26q34 24 65 -9Q15 7 -22 -18" fill="#bb3329"/>
        <path d="M-23 -60q6 -10 19 -11" fill="none" stroke="#ffaf76" stroke-linecap="round" stroke-width="5"/>
        <circle cx="13" cy="-46" r="21" fill="#fffdf5" stroke="#702a2a" stroke-width="3"/>
        <circle cx="21" cy="-46" r="11" fill="#321b29"/><circle cx="24" cy="-50" r="3.5" fill="white"/>`;
    const hider = `<ellipse cy="-2" rx="37" ry="5" fill="#263e3c33"/>
        <path d="M-17 -12l-8 9h12m23-9 5 9h12" stroke="#153c77" stroke-width="7" stroke-linecap="round"/>
        <rect x="-36" y="-79" width="72" height="70" rx="22" fill="#4585e0" stroke="#153c77" stroke-width="4"/>
        <path d="M-33 -27q39 11 65 -19v14q0 20 -19 20h-27q-17 0 -19 -15" fill="#245cb0"/>
        <path d="M-21 -69h24" stroke="#a2d4ff" stroke-width="5" stroke-linecap="round"/>
        <rect x="-39" y="-60" width="57" height="34" rx="14" fill="#fffdf5" stroke="#153c77" stroke-width="3"/>
        <path d="M-29 -48v10m24-10v10" fill="none" stroke="#133151" stroke-width="7" stroke-linecap="round"/>`;
    const ramp = `<path d="M0 0 160 -120V0Z" fill="#ffcf60" stroke="#815315" stroke-width="5" stroke-linejoin="round"/>
        <path d="M55 -13 146 -81v68Z" fill="#eb9c39" stroke="#ac6b1c" stroke-width="3"/>
        <path d="M3 -1 160 -119" stroke="#815315" stroke-width="10" stroke-linecap="round"/>
        <path d="M3 -1 160 -119" stroke="#ffecaa" stroke-dasharray="9 13" stroke-width="4"/>`;
    function box(size, wall = false) {
        const half = size / 2;
        return `<rect x="${-half}" y="${-size}" width="${size}" height="${size}" rx="7"
            fill="${wall ? '#66958c' : '#c98950'}" stroke="${wall ? ink : '#633b20'}" stroke-width="5"/>
            <rect x="${-half+11}" y="${11-size}" width="${size-22}" height="${size-22}" rx="3"
                fill="${wall ? '#498175' : '#b97036'}" stroke="${wall ? ink : '#80451d'}" stroke-width="3"/>
            <path d="M${-half+12} -12l${size-24} ${24-size}m${24-size} 0l${size-24} ${size-24}"
                stroke="${wall ? '#a5d7c6' : '#f5bc76'}" stroke-width="8"/>`;
    }
    const grid = `<path stroke="#b3d3be" stroke-width="1" opacity=".65" d="${
        Array.from({length: 21}, (_,i) => 'M'+(i*40+22)+' 0v338').join('') +
        Array.from({length: 9}, (_,i) => 'M0 '+(i*40+18)+'h844').join('')}"/>
        <path d="M0 338H844V396H0Z" fill="#bce0c7"/>
        <path d="M0 338H844" stroke="${ink}" stroke-width="5"/>
        <path d="${Array.from({length: 30}, (_,i) => 'M'+(i*30)+' 342l-20 20').join('')}" stroke="#88b99a" stroke-width="3"/>`;
    const label = (x, y, text, toX, toY) =>
        `<path d="M${x} ${y+13}V${y+28}L${toX} ${toY}" fill="none" stroke="${ink}" stroke-width="2.5"/>
         <circle cx="${toX}" cy="${toY}" r="5" fill="${ink}"/>
         <text text-anchor="middle" x="${x}" y="${y}">${text}</text>`;
    const setup = host => {
        host.innerHTML = `<div class="field"><svg viewBox="0 0 844 396" role="img"></svg><div class="rewards"></div></div><div class="lesson"></div>`;
    };
    function play(host, phase, animate, option) {
        for (const effect of host.getAnimations({subtree:true})) effect.cancel();
        const motion = animate && !reduced.matches;
        const scene = host.querySelector('svg');
        const scores = host.querySelector('.rewards');
        const prep = option === null;
        const seen = phase % 2 === 0;
        const blue = option === 2 || phase === 2 ? 785 : 755;
        const red = [255, 350, 670, 357, 472, 485][phase];
        const surfing = phase === 4;
        const platform = phase === 5 || surfing;
        const rampX = phase === 2 ? 365 : 56;
        const boxX = surfing ? 472 : 330;
        const redY = floor - (surfing ? 120 : 0);
        const duration = [1250, 1300, 2150, 2350, 3200, 1500][phase];
        const looseBoxStart = option === 0 ? 404 : 330;
        const actors = [];
        function actor(id, body, x, y, frames = []) {
            actors.push({id, frames});
            return `<g class="hs-${id}" style="transform:${translate(x,y)}">${body}</g>`;
        }
        let board = grid;
        let annotations = '';
        if (phase >= 2) {
            const path = phase === 2 ? [[0, 165, floor], [.36, rampX, floor]] :
                phase === 3 ? [[0, 365, floor], [.35, rampX, floor]] : [];
            board += actor('ramp', ramp, rampX, floor, path);
            if (phase >= 3) board += actor('ramp-lock', padlock, 182, 288);
        }
        if (platform) {
            const path = surfing ? [[0, looseBoxStart, floor], [.18, 279, floor],
                [.65, 279, floor], [1, boxX, floor]] : [];
            board += actor('box', box(120), boxX, floor, path);
            if (phase === 5 && !prep) board += actor('box-lock', padlock, boxX, 276);
        }
        if (phase > 0) {
            const path = phase === 1 ? [[0, 404, floor], [.67, 584, floor]] : [];
            board += actor('wall', box(88, true), 584, floor, path);
            board += actor('wall-lock', padlock, 584, 294);
        }
        const redPath = [
            [[0, 48, floor], [.48, 143, floor], [1, red, floor]],
            [[0, 100, floor], [.67, 100, floor], [1, red, floor]],
            [[0, 130, floor], [.36, 330, floor], [.42, 365, floor], [.64, 525, 218],
                [.72, 554, 166], [.8, 586, 152], [.88, 619, 190], [.94, 646, 246], [1, red, floor]],
            [[0, 270, floor], [.78, 270, floor], [1, red, floor]],
            // After pushing the box, cut to the other side of the ramp in this side view.
            [[0, looseBoxStart+101, floor], [.18, 380, floor], [.23, 380, floor, 0],
                [.24, 46, floor, 0], [.29, 56, floor], [.49, 216, 218], [.54, 238, 191],
                [.57, 253, 190], [.65, 279, 218], [1, red, redY]],
            [[0, 490, floor], [.42, 432, floor], [.52, 443, floor], [.6, 432, floor], [1, red, floor]]
        ][phase];
        const bluePath = [
            [[0, 370, floor], [.58, 584, floor], [1, blue, floor]],
            [[0, 493, floor], [.67, 673, floor], [1, blue, floor]],
            [],
            [[0, 570, floor], [.35, 258, floor], [.44, 258, floor], [.79, blue, floor]],
            option===2 ? [[0, 706, floor], [.38, blue, floor]] : [],
            []
        ][phase];
        if (!prep) {
            const target = seen ? blue - 18 : 536;
            const y = redY - 46;
            const edge = floor - 44;
            board += `<g class="hs-sight"><path d="M${red+20} ${y} L${target} ${edge-28}v${surfing ? 38 : 56}Z" fill="#db472b" opacity=".2"/>
                <path d="M${red+20} ${y}L${target} ${edge}" stroke="#ab2c23" stroke-width="5" stroke-dasharray="10 8"/>
                ${seen ? '' : '<path d="M526 284l20 20m0 -20 -20 20" fill="none" stroke="#94271c" stroke-linecap="round" stroke-width="6"/>'}</g>`;
        }
        board += actor('red', seeker, red, redY, redPath);
        board += actor('blue', hider, blue, floor, bluePath);
        if (phase === 0) annotations = label(460, 110, 'Fri synslinje', 470, 281);
        if (phase === 1) annotations = label(534, 102, 'Låst kasse', 584, 237);
        if (phase === 2) annotations = label(418, 99, 'Rampe', 471, 239) +
            '<path d="M513 178Q587 5 660 223m-18 -14 18 14 5 -24" stroke="#ad3727" stroke-dasharray="10 7" stroke-width="5" fill="none"/>';
        if (phase >= 3) annotations = label(141, 93, 'Låst rampe', 190, 223);
        if (phase === 3) annotations += label(525, 122, 'For langt at springe', 543, 237);
        if (surfing) annotations += label(405, 72, 'Løs kasse', 425, 203) +
            '<path d="M285 251h106m-17 -16 17 16 -17 16" stroke="#8c4b1f" stroke-linecap="round" stroke-width="6" fill="none"/>';
        if (phase === 5) annotations += label(425, 107, prep ? 'Løs kasse' : 'Låst kasse', 351, 204);
        board += `<g class="hs-labels">${annotations}</g>`;
        scene.innerHTML = board;
        scene.setAttribute('aria-label', prep ? 'Blå gemmer sig bag en mur. Rampen er låst. Én kasse er løs.' :
            phases[phase][1] + (seen ? ' Rød kan se blå.' : ' Blå er skjult.'));
        scores.innerHTML = `<span>Rød søger <strong>${prep ? '0' : seen ? '+1' : '−1'}</strong></span>
            <b>${prep ? 'Forberedelse' : seen ? 'Blå er synlig' : 'Blå er skjult'}</b>
            <span>Blå gemmer sig <strong>${prep ? '0' : seen ? '−1' : '+1'}</strong></span>`;
        if (!motion || prep) return;
        for (const {id, frames} of actors) {
            if (!frames.length) continue;
            const node = scene.querySelector('.hs-'+id);
            node.animate(frames.map(([offset,x,y,opacity=1]) => ({offset, opacity, transform:translate(x,y)})), {duration, easing:'linear'});
        }
        function reveal(selector, fraction) {
            const target = scene.querySelector(selector);
            if (target) target.animate([{opacity:0}, {opacity:1}], {fill:'backwards', delay: duration*fraction, duration:210});
        }
        if (phase === 1) reveal('.hs-wall-lock', .66);
        if (phase === 3) {
            reveal('.hs-ramp-lock', .35);
            reveal('.hs-red', .74);
            reveal('.hs-wall', .76);
            reveal('.hs-wall-lock', .8);
        }
        if (phase === 5) reveal('.hs-box-lock', 0);
        reveal('.hs-labels', phase===2 ? .4 : .94);
        reveal('.hs-sight', .985);
        scores.animate([{opacity:0}, {opacity:1}], {fill:'backwards', delay:duration, duration:220});
    }

    function present(host, step, animate) {
        const [title, summary, question] = phases[step];
        const note = host.querySelector('.lesson');
        note.innerHTML = `<div class="phase" style="--done:${100*(step+1)/6}%">Fase ${step+1} af 6</div>
            <div class="prompt">${title}</div><div class="summary">${summary}</div>
            <div class="question">${question}</div>
            <button type="button" class="replay"><span aria-hidden="true">↻</span>Se igen</button>`;
        note.querySelector('.replay').onclick = () => play(host,step,true);
        play(host, step, animate);
    }

    let selected = null;
    function exercise(host, animate) {
        const note = host.querySelector('.lesson');
        if (!note.firstChild) {
            note.innerHTML = `<div class="prompt">Du er på det blå hold</div>
                <div class="choices">${choices.map(([name],i) =>
                    `<button type="button" data-choice="${i}"><b>${'ABC'[i]}</b>${name}</button>`).join('')}</div>
                <div class="response" role="status"></div><button type="button" class="reset">Nulstil</button>`;
            for (const button of note.querySelectorAll('[data-choice],.reset')) {
                button.onclick = () => {
                    selected = button.hasAttribute('data-choice') ? Number(button.dataset.choice) : null;
                    exercise(host, true);
                };
            }
        }
        for (const button of note.querySelectorAll('[data-choice]'))
            button.setAttribute('aria-pressed', String(Number(button.dataset.choice) === selected));
        const response = note.querySelector('.response');
        response.textContent = selected === null ? 'Rampen er allerede låst. Rød kan stadig bruge den til at komme op på en kasse. Hvad gør du?' : choices[selected][1];
        response.dataset.result = selected === null ? '' : selected === 1 ? 'correct' : 'incorrect';
        play(host, selected === null || selected === 1 ? 5 : 4, animate, selected);
    }

    window.drawArena = ({slide, step, animate}) => {
        if (slide.id !== 'gemmeleg' && slide.id !== 'modtraek') return;
        const host = slide.querySelector('#arena, #tactics');
        if (!host.firstElementChild) setup(host);
        if (slide.id === 'gemmeleg') present(host, step, animate);
        else exercise(host, animate);
    };
})();
