(() => {
    'use strict';
    const stage = document.getElementById('stage');
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const format = value => value.toLocaleString('da-DK');
    const metric = (title, value, note) =>
        `<div class="measure"><h3>${title}</h3><strong>${value}</strong><p>${note}</p></div>`;
    const examples = {
        app: {
            caption: 'HTTP · Plads 42',
            buttons: ['Kør bilen ud', 'Hent status', 'Afbryd API', 'Start API'],
            preset: [[], [0], [0,1], [0,1,2,1]],
            start: () => ({ sensor:17, last:17, online:true, failed:false }),
            act(s, i) {
                if (i === 0) s.sensor++;
                if (i === 1) {
                    s.failed = !s.online;
                    if (s.online) s.last = s.sensor;
                }
                if (i >= 2) s.online = i === 3;
            },
            render(s, buttons) {
                const state = seq => seq % 2 ? 'Optaget' : 'Ledig';
                buttons[0].textContent = s.sensor % 2 ? 'Kør bilen ud' : 'Kør bilen ind';
                buttons[2].disabled = !s.online;
                buttons[3].disabled = s.online;
                return [
                    metric('Måling ved pladsen',state(s.sensor),'Måling ' + s.sensor) +
                    metric('API',s.online ? 'Klar' : 'Nede',s.online ? 'Kender måling ' + s.sensor : 'Intet svar') +
                    metric('Appens visning',s.failed ? 'Ukendt' : state(s.last),'Sidst hentet · ' + s.last),
                    s.failed ? 'Ingen respons. Appen beholder nummeret fra sidste opslag. Start API’et, og hent status igen.' :
                    !s.online ? 'Appen har stadig den gamle visning. Prøv at hente en ny status.' :
                    s.last !== s.sensor ? 'Bilen flyttede sig. Hvilket tal afslører, at appen endnu ikke har spurgt igen?' :
                    s.last === 17 ? 'Appen har hentet måling 17. Flyt bilen, og hold øje med appens målingsnummer.' :
                    'Svaret er hentet. Den viste status kan være forældet allerede ved næste ændring.'
                ];
            }
        },
        genforsoeg: {
            caption: 'POST · Simuleret betaling på 25 kr.',
            buttons: ['Gem, men tab svaret', 'Prøv igen', 'Genbrug nøgle'],
            preset: [[], [0], [0,1], [2,0,1]],
            start: () => ({ calls:0, sameKey:false }),
            act(s, i) {
                if (i === 2) { s.sameKey = !s.sameKey; s.calls = 0; }
                else s.calls++;
            },
            render(s, buttons) {
                buttons[0].disabled = s.calls > 0;
                buttons[1].disabled = s.calls === 0;
                buttons[2].setAttribute('aria-pressed',String(s.sameKey));
                const charges = s.sameKey ? Math.min(1,s.calls) : s.calls;
                return [
                    metric('Afsendte kald',format(s.calls),s.sameKey ? 'Samme nøgle · P42-1' : 'Uden nøgle') +
                    metric('Appens svar',['Afventer','Timeout'][s.calls] || '201',s.calls > 1 ? 'Betaling nr. ' + charges : 'Intet svar endnu') +
                    metric('Bogført i alt',format(charges*25)+' kr.',charges === 1 ? '1 postering' : format(charges)+' posteringer'),
                    !s.calls ? 'Her accepterer API’et hvert nyt betalingskald. Slå “Genbrug nøgle” til eller fra for at begynde et nyt forsøg.' :
                    s.calls === 1 ? 'API’et nåede at gemme. Appen fik aldrig svaret. Hvad kan et klik mere koste?' :
                    s.sameKey ? 'Serveren genkender nøglen og returnerer det gemte resultat. Samme betaling, selv efter flere forsøg.' :
                    'Hvert nyt kald opretter en post i dette API. Slå nøglen til, og prøv samme forløb igen.'
                ];
            }
        },
        polling: {
            caption: 'Ét minut · Bilen kører ved 13 sekunder',
            buttons: ['Hvert sekund','Hvert 5. sekund','Hvert 15. sekund','Hvert 30. sekund'],
            preset: [[1],[3],[0]],
            start: () => ({interval:5}),
            act(s,i) { s.interval = [1,5,15,30][i]; },
            render(s, buttons) {
                const n = s.interval, next = Math.ceil(13/n)*n;
                buttons.forEach((b,i)=>b.setAttribute('aria-pressed',String(n === [1,5,15,30][i])));
                const dots = Array.from({length:60/n},(_,i)=>
                    `<i style="left:${100*(i+1)*n/60}%" class="${(i+1)*n === next ? 'first' : ''}"></i>`).join('');
                return [`<div class="timeline">
                    <div class="clock"><b>0 s</b><em>Bilen kører · 13 s</em><b>60 s</b></div>
                    <div class="ticks">${dots}</div>
                    <div class="clock"><b>HTTP · ${60/n} opslag</b><b>Opdaget ved ${next} s</b><b>Ventetid · ${next-13} s</b></div>
                    <div class="ticks single"><i class="first" style="left:21.6667%"></i></div>
                    <div class="clock"><b>MQTT · 1 ændring</b><b>Udsendt ved 13 s</b></div>
                </div>`,
                'Vi antager en aktiv forbindelse, ser bort fra netværkstid og tæller fra efter 0 til og med 60 s. MQTT kræver også en broker og vedligehold af forbindelsen.'];
            }
        },
        filtre: {
            caption: 'MQTT · Vælg et abonnementsfilter',
            buttons: ['garage/spaces/42/status','garage/spaces/+/status','garage/spaces/#','garage/+/status'],
            preset:[[0],[1],[2],[3]],
            start: () => ({filter:[]}),
            act(s,i) { s.filter = this.buttons[i].split('/'); },
            render(s,buttons) {
                buttons.forEach(b=>b.setAttribute('aria-pressed',String(b.textContent===s.filter.join('/'))));
                const topics = ['garage/spaces/42/status','garage/spaces/43/status','garage/spaces/42/power','garage/gate/status'];
                const rows = topics.map(topic=>{
                    const parts = topic.split('/');
                    const match = s.filter.every((level,i)=>level==='#' || (i<parts.length && (level==='+' || level===parts[i]))) &&
                        (parts.length===s.filter.length || s.filter.at(-1)==='#');
                    return `<div class="topic-row"><code data-syntax="text">${topic}</code><strong>${match ? 'Modtager' : 'Springer over'}</strong></div>`;
                }).join('');
                return ['<div class="topics">'+rows+'</div>',
                    'Plus matcher ét niveau. Et afsluttende # matcher nul eller flere niveauer. Brug tegnene i filtre, aldrig i navnet på et emne, du udgiver til.'];
            }
        }
    };

    // Each presenter step has its own worksheet. Returning to it restores the experiment.
    const experiments = new Map();
    function localLab({slide,step,animate}) {
        const lab = examples[slide.id];
        const host = slide.querySelector('.lab-view');
        const key = slide.id + '/' + step;
        if (!experiments.has(key)) {
            const state = lab.start();
            for (const action of lab.preset[step]) lab.act(state,action);
            experiments.set(key,state);
        }
        if (!host.firstChild) {
            host.classList.add('worksheet');
            host.innerHTML = `<div class="console" data-syntax-theme="dark">
                <div class="bar"><span>${lab.caption}</span><b>Simulation</b></div>
                <div class="instrument" aria-live="polite"></div></div>
                <div class="controls">${lab.buttons.map(t=>'<button type="button">'+t+'</button>').join('')}
                <button type="button" class="again">Nulstil</button></div><p class="feedback" aria-live="polite"></p>`;
            host.querySelectorAll('button').forEach((btn,idx)=>btn.addEventListener('click',()=>{
                const current = Number(slide.dataset.step);
                const name = slide.id + '/' + current;
                if (idx === lab.buttons.length) {
                    experiments.set(name,lab.start());
                    if (slide.id === 'filtre') lab.act(experiments.get(name),0);
                } else lab.act(experiments.get(name),idx);
                localLab({slide,step:current,animate:!reduced.matches});
            }));
        }
        const controls = Array.from(host.querySelectorAll('button:not(.again)'));
        const [view, message] = lab.render(experiments.get(key),controls);
        const box = host.querySelector('.instrument');
        box.innerHTML = view;
        host.querySelector('.feedback').textContent = message;
        window.SlideSyntax.highlight(box);
        if (animate) rise(box);
    }
    function rise(el) {
        el?.animate([{transform:'translateY(12px)',opacity:.35},{transform:'translateY(0)',opacity:1}],{duration:280,easing:'ease-out'});
    }
    function answer(slide, choice) {
        const right = Number(slide.querySelector('.answers').dataset.right);
        const buttons = slide.querySelectorAll('.answers button');
        buttons.forEach((button,i)=>{
            button.classList.toggle('correct',i===right && i===choice);
            button.classList.toggle('wrong',i!==right && i===choice);
            button.setAttribute('aria-pressed',String(i===choice));
        });
        if (choice !== null) slide.querySelector('.take p:not([hidden])').textContent = buttons[choice].dataset.feedback;
    }
    for (const slide of stage.querySelectorAll('.quiz')) {
        const notes = slide.querySelectorAll('.take p');
        for (const p of notes) p.dataset.original = p.textContent;
        slide.querySelectorAll('.answers button').forEach((btn,i)=>btn.addEventListener('click',()=>answer(slide,i)));
    }
    stage.addEventListener('keydown',e=>{
        if (!e.target.closest('button,input,select') || e.altKey || e.ctrlKey || e.metaKey || e.repeat) return;
        if (!['PageDown','PageUp','Escape','ArrowLeft','ArrowRight'].includes(e.key)) return;
        if (e.target.matches('input:not([type=checkbox]),select') && e.key.startsWith('Arrow')) return;
        e.preventDefault();
        e.stopPropagation();
        window.dispatchEvent(new KeyboardEvent('keydown',{key:e.key}));
    });

    window.renderStep = context => {
        const {slide,step,animate} = context;
        for (const el of slide.querySelectorAll('[data-show]')) el.hidden = step !== Number(el.dataset.show);
        for (const el of slide.querySelectorAll('[data-after]')) el.hidden = step < Number(el.dataset.after);
        for (const el of slide.querySelectorAll('[data-turn]')) el.classList.toggle('lit',el.dataset.turn === String(step));
        if (Object.hasOwn(examples,slide.id)) localLab(context);
        if (slide.id==='tls-lab') window.tlsLab(context);
        if (['mqtt-lab','amqp-lab'].includes(slide.id)) window.brokerLab(context);
        if (slide.id==='finale') window.garageLab(context);
        if (slide.classList.contains('quiz')) {
            answer(slide,step ? Number(slide.querySelector('.answers').dataset.right) : null);
            for (const note of slide.querySelectorAll('.take p')) note.textContent = note.dataset.original;
        }
        if (!animate) return;
        rise(slide.querySelector('.take p:not([hidden]),.ribbon p:not([hidden])'));
        const line = slide.querySelector('.signal.lit i');
        line?.animate([{transform:'scaleX(0)'},{transform:'scaleX(1)'}],{duration:560,easing:'ease-out'});
        if (slide.id==='mysteriet' && step===1) slide.querySelector('.linecar').animate(
            [{transform:'translateY(0)'},{transform:'translateY(500px)'}],{duration:620,easing:'ease-in'});
    };
})();
