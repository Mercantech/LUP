(() => {
    'use strict';
    const { rows, parts, risk, evaluate, clusters } = globalThis.vismaExample;
    const find = (selector, root = document) => root.querySelector(selector);
    const all = (selector, root = document) => [...root.querySelectorAll(selector)];
    const stage = find('#stage'), slides = all('[data-slide]');
    const row = id => rows.find(r => r.id === id);
    const plus = n => n > 0 ? '+' + n : String(n).replace('-', '−');
    const names = ['Login', 'Klik', 'Sager', 'Pladser'];
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const pressed = (button, on) => button.setAttribute('aria-pressed', String(on));
    const setChoice = (buttons, active) => buttons.forEach(b => pressed(b, b === active));
    const move = (node, frames, duration = 420, delay = 0) => {
        if (!reduced.matches) node.animate(frames, { duration, delay, fill:'backwards', easing:'cubic-bezier(.2,.72,.28,1)' });
    };
    const enter = (node, delay = 0, distance = 18) => move(node,
        [{ opacity:0, transform:'translateY(' + distance + 'px)' }, { opacity:1, transform:'none' }], 400, delay);
    function grow(node, start = 0) {
        move(node, [{ transform:'scaleX(' + start + ')' }, { transform:'none' }], 620);
    }
    function feedback(section, message, wrong = false) {
        const status = find('[role=status]', section);
        status.textContent = message;
        status.classList.toggle('wrong', wrong);
        if (message) enter(status, 0, 7);
    }

    // Buttons keep keyboard focus. A presenter remote can always advance with PageDown.
    slides.forEach((s, i) => {
        const header = find('#mast').cloneNode(true);
        header.removeAttribute('id');
        header.hidden = false;
        if (s.classList.contains('deep')) {
            find('span',header).textContent = s.classList.contains('measured') ? 'Visma · faktiske testresultater' : 'Visma · fiktive øvedata';
        }
        find('strong', header).textContent = (i + 1) + ' / ' + slides.length;
        find('button', header).hidden = s.id === 'overblik';
        if (s.id === 'overblik') find('.steps', header).style.marginLeft = 'auto';
        for (let j = 0; j <= +s.dataset.steps; ++j) {
            const b = document.createElement('button');
            b.dataset.slideStep = j;
            b.textContent = j + 1;
            b.setAttribute('aria-label', 'Trin ' + (j + 1) + ' af ' + (+s.dataset.steps + 1));
            find('.steps', header).append(b);
        }
        s.prepend(header);
    });
    let manualStep = false;
    stage.addEventListener('keydown', e => {
        if (!['PageDown','PageUp'].includes(e.key) || !e.target.closest('button,input')) return;
        e.preventDefault();
        e.stopPropagation();
        window.dispatchEvent(new KeyboardEvent('keydown', { key:e.key, repeat:e.repeat }));
    });
    stage.addEventListener('click', e => {
        if (e.detail) e.target.closest('button')?.blur();
        manualStep = !!e.target.closest('[data-slide-step],[data-slide-jump]');
    });

    const replies = {
        conclusion: {
            future: [false, '88,54 % dækker begge klasser. Andelen af fundne frafald er recall.'],
            history: [true, 'Ja. Testen måler, om vi genkender historisk status. Vi mangler en test på en senere periode.'],
            effect: [false, 'Vi har målt modellens svar. Vi har endnu ikke sammenlignet hjælp med og uden en samtale.']
        },
        pick: {
            A: [true, 'A bruger produktet mindre. En samtale kan afklare hvorfor.'],
            B: [false, 'Brugen hos B stiger. Hvad ville du gerne vide om A først?']
        },
        category: {
            unknown: [true,'Det kunne være begge dele. Prøv at hente flere titler.'],
            club: [false,'Det kan være en klub, men skoler holder også planlægningsmøder.'],
            school: [false,'Muligt. Et planlægningsmøde alene siger ikke, at det er en skole.']
        },
        education: {
            school: [true,'Ja, især eksamensplanen peger på en skole. Vi kan stadig tage fejl.'],
            club: [false,'Kunne en klub have en eksamensplan? Vælg den mest oplagte forklaring.'],
            unknown: [true,'Godt at være forsigtig. Nu er der dog flere tegn på undervisning.']
        },
        leak: {
            status: [true, 'Ja. Status afslører allerede, om kunden stoppede.'],
            clicks: [false, 'Klik målt før beslutningen kan være et nyttigt signal.'],
            tickets: [false, 'Antallet af tidligere sager fortæller ikke, hvordan det endte.'],
            logins: [false, 'Et lavt antal login kan have flere forklaringer.']
        },
        talk: {
            certain: [false, 'Du antager, at I har besluttet at stoppe. Det kan scoren ikke afgøre.'],
            help: [true, 'Du spørger til et konkret problem og lader kunden fortælle, om der er brug for hjælp.'],
            fix: [false, 'Flere login sænker øvelsens score. Det er ikke sikkert, at de løser kundens problem.']
        }
    };
    for (const q of all('[data-quiz]')) {
        const buttons = all('[data-answer]', q);
        for (const button of buttons) button.onclick = () => {
            const kind = q.dataset.quiz==='category' && +q.closest('section').dataset.step ? 'education' : q.dataset.quiz;
            const [ok, message] = replies[kind][button.dataset.answer];
            setChoice(buttons, button);
            button.classList.toggle('wrong', !ok);
            feedback(q, message, !ok);
        };
    }
    const fields = all('[data-field]');
    const fieldInfo = {
        name: 'Navnet hjælper ikke med at måle, hvor ofte produktet bliver brugt.',
        text: 'Fritekst kan indeholde private oplysninger. Vi kan tælle sagerne uden at læse dem.',
        logins: 'Antal login viser, hvor tit kunderne åbner produktet.',
        tickets: 'Et antal pr. bruger gør det lettere at sammenligne store og små virksomheder.'
    };
    function showFields(reveal) {
        fields.forEach(b => pressed(b, reveal && ['logins','tickets'].includes(b.dataset.field)));
        feedback(find('#privat'), '');
    }
    fields.forEach(b => {
        const key = b.dataset.field;
        const ok = ['logins','tickets'].includes(key);
        b.classList.toggle('wrong', !ok);
        b.onclick = () => {
            fields.filter(el => el.classList.contains('wrong') && el !== b).forEach(el => pressed(el, false));
            pressed(b, b.getAttribute('aria-pressed') !== 'true');
            const complete = fields.filter(el => !el.classList.contains('wrong') && el.getAttribute('aria-pressed') === 'true').length === 2;
            feedback(find('#privat'), ok && complete ? 'Begge antal er valgt. Nu kan vi undersøge brug og support uden at vise navne eller beskeder.' : fieldInfo[key], !ok);
        };
    });
    find('#privat [data-reset]').onclick = () => showFields(false);

    // Every chart includes an accessible description of the current view.
    const svg = (id, w, h, alt, content) => {
        find('#' + id).innerHTML = '<svg viewBox="0 0 ' + w + ' ' + h + '" role="img" aria-label="' + alt + '">' + content + '</svg>';
    };
    const txt = (x, y, label, cls = '', anchor = 'middle') =>
        `<text x="${x}" y="${y}" class="${cls}" text-anchor="${anchor}">${label}</text>`;
    const rect = (x,y,w,h,fill,attr='') => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="7" fill="${fill}" ${attr}/>`;
    const dot = (x,y,r,fill,attr='') => `<circle cx="${x}" cy="${y}" r="${r}" fill="${fill}" ${attr}/>`;
    const line = (x,y,x2,y2,stroke='var(--rule)',width=2) =>
        `<line x1="${x}" x2="${x2}" y1="${y}" y2="${y2}" stroke="${stroke}" stroke-width="${width}"/>`;
    const green = 'var(--green)', rust = 'var(--rust)', pale = 'var(--pale)', peach = 'var(--peach)';
    function annualPlan(step, animate) {
        const club = step===1;
        const events = club ? ['Træningslejr','Sommerstævne','Sæsonstart','Vagtplan'] : ['Praktikmøde','Eksamen','Skolestart','Terminsprøve'];
        const ring = (radius,color,width,index) =>
            `<circle cx="320" cy="236" r="${radius}" fill="none" stroke="${color}" stroke-width="${width}" pathLength="12" stroke-dasharray=".93 12" transform="rotate(${index*30-90} 320 236)"/>`;
        let art = dot(320,236,107,'var(--deep)') + txt(320,245,club?'Klub':'Skole','big light');
        const colors = [green, rust, '#695392', '#967014'];
        for (let i=0; i<12; ++i) {
            const a = (i+.5)*Math.PI/6;
            const month = ['Jan','Feb','Mar','Apr','Maj','Jun','Jul','Aug','Sep','Okt','Nov','Dec'][i];
            art += '<g class="month">' + ring(144,'#deeadc',60,i) +
                txt(320+144*Math.sin(a),245-144*Math.cos(a),month) +
                ring(190,colors[Math.floor(i/3)],22,i) + '</g>';
        }
        events.forEach((v,i) => {
            const right = i<2, top = i===0 || i===3;
            const x = right ? 468 : 172, y = top ? 98 : 374;
            art += '<g class="event">' + line(x,y,right ? 510 : 130,top ? 53 : 419,colors[i],4)
                + dot(x,y,9,colors[i]) + txt(right ? 530 : 110, top ? 38 : 451,v) + '</g>';
        });
        svg('wheel',640,473,(club?'Klub':'Skole')+' · '+ events.join(', '),art);
        if (animate) {
            all('#wheel .month').forEach((el,i) => enter(el,i*42,6));
            all('#wheel .event').forEach((el,i) => enter(el,i*105+200));
        }
    }
    function season(step, animate) {
        const image = find('.frames img');
        const pos = n => 'translate('+ (-(n%3)*100/3)+'%,'+ (-Math.floor(n/3)*50)+'%)';
        const start = [0,0,2][step], end = [0,2,5][step];
        image.style.transform = pos(end);
        if (animate && step) {
            const frames = Array.from({length:end-start+1},(_,i) => ({ transform:pos(start+i), easing:'steps(1,end)' }));
            image.animate(frames,{duration:380*(end-start),easing:'linear'});
        }
    }
    function trend(step, animate) {
        const y = v => 335 - 16 * v, x = i => 65 + i * 190;
        let art = [0,6,12,18].map(v => line(55,y(v),747,y(v)) + txt(20,y(v)+8,v)).join('');
        for (let i=0; i<4; i++) art += txt(x(i),384,'Måling ' + (i+1),'', i ? 'middle' : 'start');
        for (const [id, values, color] of [['B',[12,14,16,18],green], ['A',[12,9,6,3],rust]]) {
            const end = values.at(-1);
            art += `<g opacity="${step===1 && id==='B' ? .35 : 1}"><polyline points="${values.map((v,i)=>x(i)+','+y(v)).join(' ')}" fill="none" stroke="${color}" stroke-width="8" stroke-linejoin="round"/>`;
            values.forEach((v,i) => {
                art += dot(x(i),y(v),11,color);
                if (i > 0 && i < 3) art += txt(x(i),y(v)+(id==='A'?40:-22),v);
            });
            art += txt(703,y(end)+9,id + ' · ' + end,id==='A'?'accent':'teal') + '</g>';
        }
        svg('trend',790,409,'A falder fra 12 til 3 login. B stiger fra 12 til 18.',art);
        if (animate) {
            all('#trend polyline').forEach(el => {
                const length = el.getTotalLength();
                move(el, [{strokeDasharray:length,strokeDashoffset:length},{strokeDasharray:length,strokeDashoffset:0}], 950);
            });
            all('#trend circle').forEach((el,i) => enter(el, i%4*155, 6));
        }
    }
    const selections = { samling:'A', laboratorium:'A' };
    for (const picker of all('[data-picker]')) {
        const section = picker.closest('section');
        for (const id of picker.dataset.picker) {
            const b = document.createElement('button');
            b.textContent = 'Kunde ' + id;
            b.dataset.company = id;
            b.onclick = () => {
                selections[section.id] = id;
                if (section.id === 'samling') join(+section.dataset.step, true);
                else loadCustomer(true);
            };
            picker.append(b);
        }
    }
    function selected(section) {
        const id = selections[section];
        all('#' + section + ' [data-company]').forEach(b => pressed(b, b.dataset.company === id));
        return row(id);
    }
    function join(step, animate) {
        const r = selected('samling');
        const sources = [
            ['BigQuery · aktivitet','ABI','Klik pr. måned', v => v.clicks],
            ['SQL Server · login','IAB','Login pr. måned', v => v.logins],
            ['BigQuery · aftale','BIA','Færre pladser', v => v.down ? 'Ja' : 'Nej']
        ];
        find('.tables').innerHTML = sources.map(([label, ids, field, value]) =>
            `<table><caption>${label}</caption><thead><tr><th>Nøgle</th><th>${field}</th></tr></thead><tbody>` +
            [...ids].map(id => `<tr class="${step && r.id === id ? 'match' : ''}"><td>${id}</td><td>${value(row(id))}</td></tr>`).join('') +
            '</tbody></table>').join('');
        const result = find('#joined');
        result.innerHTML = step === 2 ?
            `<strong>Kunde ${r.id}</strong><span>${r.clicks} klik</span><span>${r.logins} login</span><span>Færre pladser · ${r.down?'Ja':'Nej'}</span>` :
            `<strong>Kunde ${r.id}</strong><span>${step ? 'Tre træffere på samme nøgle' : 'Find bogstavet i hver tabel'}</span>`;
        if (animate) {
            all('.match').forEach((el,i) => enter(el, i*105,8));
            all('#joined span').forEach((el,i) => enter(el, i*100,step===2 ? -42 : 10));
        }
    }
    function periods(step, animate) {
        find('#unit').textContent = step ? 'Login pr. bruger på 30 dage' : 'Login pr. bruger i hele perioden';
        find('#periods').innerHTML = [['X',9,90],['Y',6,10]].map(([id,count,days]) => {
            const v = step ? count / days * 30 : count;
            const missing = id === 'Y' && step === 2;
            const width = missing ? 0 : v * 4.65;
            return `<div><b>${id}</b><div class="bar" style="--width:${width}%"><i style="width:var(--width)"></i><b>${missing?'Ukendt':v}</b></div></div>`;
        }).join('');
        if (animate) all('#periods i').forEach((el,i) => grow(el,step===1 ? [3,1/3][i] : 0));
    }
    function splitData(step, animate) {
        find('#splitRows').innerHTML = Array.from({length:10}, (_,i) =>
            `<span class="${step ? i<7 ? 'train' : 'test' : ''}">${!step ? '·' : i<7 ? '✓' : step===1 ? '?' : '→'}</span>`).join('');
        if (animate) all('#splitRows span').forEach((n,i) => enter(n,i*52,i<7 ? 27 : -27));
    }
    function forest(step, animate) {
        const tree = (x, y) => {
            let item = '';
            for (const d of [-1,1]) {
                const fill = green;
                item += line(x,y,x+d*64,y+69,fill,6);
                for (const side of [-1,1]) item += line(x+d*64,y+69,x+d*64+side*30,y+119,fill,5) + dot(x+d*64+side*30,y+119,12,fill);
                item += dot(x+d*64,y+69,17,fill);
            }
            return item + dot(x,y,21,green);
        };
        let art, alt;
        if (!step) {
            alt = 'Kunde A har under seks login. Træet følger ja-grenen til venstre.';
            art = txt(395,45,'Under 6 login?', 'big') + line(395,94,189,221,green,8) + line(395,94,601,221,'var(--rule)',8)
                + dot(395,94,23,green) + txt(240,128,'Ja','teal') + txt(550,128,'Nej')
                + rect(43,210,292,90,green) + txt(189,263,'A · næste spørgsmål','light')
                + rect(455,210,292,90,pale) + txt(601,263,'Anden gren');
        } else {
            const rf = step===1;
            alt = rf ? 'Gennemsnittet af 80, 20 og 100 procent er cirka 66,7 procent.' : 'Hvert nyt træ tilføjer en justering af det hidtidige bud.';
            art = [135,395,655].map((x,i) => '<g class="tree">' + tree(x,46)
                + txt(x,219,rf ? [80,20,100][i]+' %' : ['Første bud','Justér','Justér igen'][i]) + '</g>').join('');
            if (!rf) art += txt(264,113,'→','big') + txt(525,113,'→','big');
            art += rect(55,251,680,80,pale) + txt(395,302,rf ? 'Gennemsnit · 66,7 %' : 'Samlet bud fra træerne','big');
        }
        svg('forest',790,354,alt,art);
        if (animate) all('#forest .tree, #forest>svg>rect').forEach((el,i) => enter(el,i*(step===2?220:70)));
    }
    function dial(step, animate) {
        const r = 100 * window.vismaTrees.boost(row('A')).at(-1).probability, active = 100-r;
        const percent = v => v.toFixed(2).replace('.',',')+' %';
        const arc = (v, offset, stroke) => `<circle cx="250" cy="228" r="177" fill="none" stroke="${stroke}" stroke-width="44" pathLength="100" stroke-dasharray="${v} 100" stroke-dashoffset="${-offset}" transform="rotate(-90 250 228)"/>`;
        const art = arc(100,0,'#2c5354') + arc(active,0,'var(--lime)') + (step ? arc(r,active,'var(--orange)') : '')
            + txt(250,238,percent(step===1?r:active),step===1?'big risk':'big')
            + txt(250,293,['Aktiv','Frafald','Health Score'][step]);
        svg('dial',500,455,'Kunde A · ' + percent(active) + ' aktiv' + (step ? ' og '+percent(r)+' frafald' : ''), art);
        if (animate && step<2) move(all('#dial circle').at(-1),[{strokeDasharray:'0 100'},{strokeDasharray:(step?r:active)+' 100'}],840);
    }
    const inputs = all('#laboratorium input');
    function lab(animate) {
        const sample = Object.fromEntries(inputs.map(input =>
            [input.name, input.type === 'checkbox' ? input.checked : Number(input.value)]));
        inputs.slice(0,3).forEach(input => find('output', input.parentElement).textContent = input.value);
        const score = risk(sample);
        const bar = find('#gauge div');
        const old = parseFloat(bar.style.width);
        bar.style.width = score + '%';
        if (animate) grow(bar, old ? old/score : 0);
        find('#points').textContent = score + ' point';
        find('#calculation').innerHTML = [30,...parts(sample)].map((v,i) =>
            `<span>${i ? names[i-1] : 'Start'}<b class="${v<0?'negative':''}">${i ? plus(v) : v}</b></span>`).join('');
        find('#opposite').textContent = 'Health Score i øvelsen · ' + (100-score) + ' af 100';
    }
    function loadCustomer(animate) {
        const sample = selected('laboratorium');
        for (const input of inputs) {
            if (input.type==='checkbox') input.checked = sample[input.name];
            else input.value = sample[input.name];
        }
        lab(animate);
    }
    inputs.forEach(input => {
        input.oninput = () => {
            find('#gauge div').getAnimations().forEach(a => a.cancel());
            lab(false);
        };
    });
    find('#laboratorium [data-reset]').onclick = () => loadCustomer(true);
    loadCustomer(false);

    function waterfall(step, animate) {
        const sample = row('AIB'[step]);
        const values = [30,...parts(sample),risk(sample)];
        const x = n => 170 + n*7.7;
        let start = 0, art = '';
        values.forEach((v,i) => {
            if (i===5) start = 0;
            const y = 9 + i*60, end = start+v;
            const color = i===5 || i===0 ? 'var(--ink)' : v>=0 ? rust : green;
            art += txt(0,y+29,['Start',...names,'Risiko'][i],'','start');
            art += '<g class="part">' + rect(x(Math.min(start,end)),y,Math.max(3,Math.abs(v)*7.7),39,color)
                + txt(778,y+29,i===0 || i===5 ? v : plus(v),i>0 && i<5 ? v>0?'accent':'teal':'','end') + '</g>';
            if (i<5) art += line(x(end),y+39,x(end),y+60);
            start = end;
        });
        svg('waterfall',790,361,'Kunde '+sample.id+' · 30 plus bidragene '+parts(sample).join(', ')+' giver '+risk(sample)+' point.',art);
        if (animate) all('#waterfall .part').forEach((el,i) => enter(el,i*115,10));
    }
    const groups = clusters();
    function detail(id) {
        const company = row(id);
        all('[data-member]').forEach(b => pressed(b,b.dataset.member===id));
        find('#groupDetails').innerHTML = '<strong>Kunde ' + id + '</strong><span>Start 30</span>' +
            parts(company).map((v,i) => '<span>'+names[i]+' '+plus(v)+'</span>').join('') +
            '<strong>'+risk(company)+' point</strong>';
    }
    function grouping(step, animate) {
        const area = find('.clusters');
        area.innerHTML = step ? ['Få login','Hyppigere brug','Færre pladser og flere sager'].map((title,i) =>
            `<div class="zone" style="left:${i*495}px">${title}</div>`).join('') : '';
        rows.forEach(({id},i) => {
            const b = document.createElement('button');
            b.dataset.member = id;
            b.textContent = id;
            const group = groups.findIndex(g => g.includes(id));
            const bucket = groups[group];
            const first = 41 + i*142;
            const x = step ? group*495 + 185 + (bucket.indexOf(id)-(bucket.length-1)/2)*100 : first;
            b.style.left = x + 'px';
            b.style.top = (step ? 112 : 87) + 'px';
            b.onclick = () => { detail(id); enter(find('#groupDetails'),0,7); };
            area.append(b);
            if (animate && step) move(b,[{ transform:'translate('+(first-x)+'px,-35px)' },{transform:'none'}],780,i*47);
            else if (animate) enter(b,i*40);
        });
        detail('A');
    }

    const threshold = find('#threshold');
    const ranked = [...rows].sort((a,b) => risk(b)-risk(a));
    function decision(reveal, animate) {
        const limit = +threshold.value;
        find('#graense output').textContent = limit;
        all('[data-limit]').forEach(b => pressed(b, limit === +b.dataset.limit));
        const {tp,fp,fn} = evaluate(limit);
        const width = 5, x = 70;
        let art = '', description = '';
        ranked.forEach((r,i) => {
            const score = risk(r), flag = score >= limit, y = 6 + i*41;
            const label = reveal ? r.churn ? 'Stoppet' : 'Aktiv' : flag ? 'Følg op' : 'Afvent';
            description += r.id+' '+score+' · '+label+'. ';
            art += txt(18,y+23,r.id)
                + rect(x,y,score*width,30,flag ? green : '#c1d5cd','class="rank"')
                + txt(611,y+23,score) + txt(672,y+23,label,reveal && flag!==r.churn ? 'accent' : flag?'teal':'','start');
        });
        art += line(x+limit*width,0,x+limit*width,412,rust,4);
        svg('ranking',800,420,description,art);
        if (animate) all('#ranking .rank').forEach((el,i) => {
            el.style.transformOrigin = x + 'px 0';
            move(el,[{transform:'scaleX(0)'},{transform:'none'}],510,i*47);
        });
        const count = tp+fp;
        find('#totals').innerHTML = '<b>'+count+' af 10 til opfølgning</b>' + (reveal ?
            'Fundne frafald · '+tp+' af '+(tp+fn)+'<br>Falske alarmer · '+fp+' &nbsp; Oversete · '+fn :
            count===4 ? 'Det passer med fire samtaler.' : count>4 ? 'Listen er for lang til fire samtaler.' : 'Der er tid til flere samtaler.');
    }
    threshold.oninput = () => decision(+find('#graense').dataset.step,false);
    all('[data-limit]').forEach(b => b.onclick = () => {
        threshold.value = b.dataset.limit;
        threshold.oninput();
        enter(find('#totals'),0,8);
    });
    function errors(step, animate) {
        let art = '<span></span><b>Stoppet</b><b>Aktiv</b>';
        for (const flag of [true,false]) {
            art += '<b>' + (flag ? 'Følg op' : 'Afvent') + '</b>';
            for (const outcome of [true,false]) {
                const ids = rows.filter(r => (risk(r)>=60)===flag && r.churn===outcome).map(r=>r.id);
                const miss = flag!==outcome;
                const lit = miss && (flag ? step===1 : step===2);
                art += `<div class="${miss?'miss':''} ${lit?'selected':''}"><strong>${ids.length}</strong>${ids.join(' · ')}</div>`;
            }
        }
        find('#matrix').innerHTML = art;
        if (animate) all(step ? '#matrix .selected':'#matrix div').forEach((el,i)=>enter(el,i*100));
    }

    function inspect(filter, id, animate) {
        const visible = rows.filter(r => filter==='all' || r.churn === (filter==='churn'));
        const r = visible.find(item => item.id===id) || visible[0];
        all('[data-filter]').forEach(b => pressed(b,b.dataset.filter===filter));
        find('#countLabel').textContent = visible.length+' virksomheder';
        const list = find('#companyList');
        list.replaceChildren();
        for (const item of visible) {
            const b = document.createElement('button');
            b.textContent = item.id;
            b.dataset.profile = item.id;
            pressed(b,item===r);
            b.onclick = () => {
                inspect(filter,item.id,true);
                find('[data-profile="'+item.id+'"]').focus({preventScroll:true});
            };
            list.append(b);
        }
        const values = [r.logins, r.clicks, r.tickets, r.down ? 'Ja' : 'Nej'];
        find('#profile').innerHTML = '<h3>Kunde '+r.id+' · '+risk(r)+' risikopoint</h3>' +
            '<p>'+ (r.churn?'Stoppet':'Aktiv') +' &nbsp; / &nbsp; Startværdi 30 &nbsp; / &nbsp; Bidrag i point</p>' +
            parts(r).map((v,i) => `<div><span>${['Login','Klik','Sager pr. bruger','Færre pladser'][i]} · ${values[i]}</span><b class="${v<0?'negative':''}">${plus(v)}</b></div>`).join('');
        if (animate) all('#profile div').forEach((el,i)=>enter(el,i*65,9));
    }
    all('[data-filter]').forEach(b => b.onclick = () => inspect(b.dataset.filter,find('[data-profile][aria-pressed=true]')?.dataset.profile,true));
    inspect('all','A',false);

    function trial(step, animate) {
        let art = '';
        [2,4].forEach((count,i) => {
            const y = i*154+35;
            art += txt(12,y,i?'Sædvanlig support':'Tilbud om ekstra samtale','','start');
            for (let k=0;k<20;k++) {
                const stopped = step && k<count;
                art += dot(28+k*30,y+55,12,stopped?rust:green);
                if (stopped) art += line(21+k*30,y+55,35+k*30,y+55,'white',4);
            }
            art += txt(700,y+65,step===2 ? count*5+' %' : step===1 ? count+' / 20' : '20','big');
        });
        if (step) art += txt(12,338,'Orange med streg = stoppet','accent','start');
        svg('trial',790,355,step ? '2 af 20 stoppede med tilbud, 4 af 20 uden.' : 'To grupper med 20 i hver.',art);
        if (animate) all('#trial circle').forEach((el,i)=>enter(el,i*14,step ? 8 : i%2 ? -40 : 40));
    }

    const drawing = { find, all, svg, txt, dot, line, rect, enter, move, pressed, row, rows, green, rust, pale, peach };
    const chapters = { ...window.createTreeLab(drawing), ...window.createVismaResults(drawing) };
    let lastId;
    window.renderStep = ({slide, step, animate}) => {
        const fresh = slide.id !== lastId;
        lastId = slide.id;
        all('[data-at]',slide).forEach(n => n.hidden = !n.dataset.at.split(',').includes(String(step)));
        all('[data-slide-step]',slide).forEach(b => pressed(b, +b.dataset.slideStep===step));
        const draw = {
            ...chapters, aarshjul:annualPlan, saeson:season, tegn:trend, samling:join, maaned:periods, traening:splitData, modeller:forest, score:dial,
            forklaring:waterfall, grupper:grouping, graense:decision, fejl:errors, effekt:trial
        };
        if (['kategori','samtale','konklusion'].includes(slide.id)) {
            const q = find('[data-quiz]',slide);
            setChoice(all('button',q),null);
            feedback(q,'');
        }
        if (slide.id==='privat') showFields(step>0);
        if (slide.id==='facit') {
            const q = find('.record');
            setChoice(all('button',q),step ? find('[data-answer=status]',q) : null);
            feedback(q,'');
        }
        if ((slide.id==='samtale' || slide.id==='konklusion') && step) {
            const q = find('.answers',slide);
            setChoice(all('button',q),find(slide.id==='samtale' ? '[data-answer=help]' : '[data-answer=history]',q));
            feedback(q,'');
        }
        // The shared player settles direct jumps synchronously. Animate only the artwork
        // after a local step button, keeping the underlying state final and reversible.
        const paint = play => {
            draw[slide.id]?.(step,play);
            if (!play) return;
            all('.events [data-at]:not([hidden]) p',slide).forEach((el,i) => enter(el,i*130));
            if (fresh) {
                all('h2,.coverText,.plot>.eyebrow,.record button,.trainingText>div,.answers button,.checklist [data-field],.index button,.sliders label,.meter',slide)
                    .forEach((el,i) => enter(el,i*58));
                all('footer img,.copy img,.index img,.scene',slide).forEach(el => enter(el,35,34));
            }
            all('[data-at]:not([hidden])',slide).forEach(el=>enter(el,0,13));
        };
        if (manualStep && !reduced.matches) {
            paint(false);
            queueMicrotask(() => paint(true));
        } else paint(animate);
        manualStep = false;
    };
})();
