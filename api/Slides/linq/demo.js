(() => {
    'use strict';
    const stage = document.querySelector('#stage');
    const slides = [...stage.querySelectorAll('section')];
    const imprint = document.querySelector('#imprint');
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const jams = [
        { name: 'Blackberry', stock: 5, color: '#653060' },
        { name: 'Raspberry', stock: 0, color: '#b52851' },
        { name: 'Strawberry', stock: 2, color: '#cc3926' },
        { name: 'Blueberry', stock: 8, color: '#39468d' },
        { name: 'Apricot', stock: 1, color: '#da7014' }
    ];
    const available = jams.filter(j => j.stock >= 2);
    const ranked = [...available].sort((a,b) => b.stock - a.stock);
    const top = ranked.slice(0,2);
    const names = items => items.map(j => j.name).join(', ');
    const find = id => document.getElementById(id);
    const text = (el, value) => { el.textContent = value; };
    function element(tag, value, className) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (value !== undefined) text(node, value);
        return node;
    }
    function code(value) {
        const node = element('code', value);
        node.dataset.syntax = 'csharp';
        return node;
    }
    function motion(node, frames, duration = 440, delay = 0) {
        if (!reduced.matches)
            node.animate(frames, { duration, delay, easing:'cubic-bezier(.22,.82,.29,1)', fill:'backwards' });
    }
    function enter(node, delay = 0) {
        motion(node, [{opacity:0,transform:'translateY(17px)'}, {opacity:1,transform:'none'}], 360, delay);
    }
    function feedback(section, message, result = '') {
        const status = section.querySelector('[role=status]');
        text(status, message);
        status.dataset.result = result;
        enter(status);
    }
    const pad = number => String(number).padStart(2, '0');
    slides.forEach((slide,index) => {
        const head = imprint.cloneNode(true);
        head.removeAttribute('id');
        head.className = 'imprint';
        head.hidden = false;
        text(head.querySelector('b'), pad(index + 1) + ' / ' + slides.length);
        slide.prepend(head);
        for (let i=0; i<=Number(slide.dataset.steps); i++) {
            const dot = element('button');
            dot.type = 'button';
            dot.setAttribute('aria-label', 'Trin ' + (i + 1));
            dot.dataset.slideStep = String(i);
            head.querySelector('small').append(dot);
        }
    });
    imprint.remove();

    // Shared clock for the clicker and the local interactive controls.
    // Page keys still work after touching a slider or typing into a field.
    stage.addEventListener('keydown', e => {
        if (!['PageDown','PageUp'].includes(e.key) || !e.target.closest('button,input')) return;
        e.preventDefault();
        e.stopPropagation();
        window.dispatchEvent(new KeyboardEvent('keydown', { key:e.key, repeat:e.repeat }));
    });
    stage.addEventListener('click', e => {
        if (e.detail && e.target.closest('button')) e.target.closest('button').blur();
    });

    function drawRack(rack, items, animate, styleFor = () => '', format = 'jar') {
        // Use unscaled layout coordinates. The parent player scales the whole 1600px stage.
        const old = new Map([...rack.children].map(node => [node.dataset.name,
            { left:node.offsetLeft, top:node.offsetTop, state:node.className, format:node.dataset.format }]));
        const nodes = items.map(j => {
            const jar = element('div', undefined, 'item ' + styleFor(j));
            jar.dataset.name = j.name;
            jar.dataset.format = format;
            jar.style.setProperty('--fruit', j.color);
            if (format === 'jar') {
                const glass = element('div', undefined,'glass');
                glass.append(element('i'), element('b', j.stock));
                jar.append(glass, element('span', j.name));
            } else {
                jar.append(code(format === 'name' ? '"' + j.name + '"' : String(j.stock)));
            }
            return jar;
        });
        rack.replaceChildren(...nodes);
        rack.dataset.count = String(items.length);
        if (!animate) return;
        nodes.forEach((node,i) => {
            const before = old.get(node.dataset.name);
            if (!before) {
                motion(node,[{transform:'translateY(-56px) rotate(5deg)',opacity:0},{transform:'translateY(6px)',opacity:1,offset:.77},{transform:'none'}],570,i*68);
            } else if (before.format !== format) {
                motion(node,[{transform:'scaleX(.08)',opacity:0},{transform:'scaleX(1)',opacity:1}],540,i*85);
            } else {
                const x = before.left - node.offsetLeft, y = before.top - node.offsetTop;
                if (x || y) {
                    const mid = x > 0 ? -42 : 27;
                    motion(node,[{transform:'translate('+x+'px,'+y+'px)'},{transform:'translate('+x*.5+'px,'+(y*.5+mid)+'px)',offset:.46},{transform:'none'}],760,i*48);
                } else if (before.state !== node.className || rack.dataset.mode === 'sum') {
                    motion(node,[{transform:'translateY(-25px) rotate(-4deg)'},{transform:'translateY(4px)',offset:.72},{transform:'none'}],480,i*44);
                }
            }
        });
    }
    const picked = new Set();
    function intro(section, step, animate) {
        const rack = section.querySelector('.shelf');
        const items = [jams, available, top][step];
        drawRack(rack, items, animate, j => step === 0 && picked.has(j) ? 'picked' : '');
        if (step) return;
        for (const [i,node] of [...rack.children].entries()) {
            const j = items[i];
            const toggle = () => {
                if (picked.has(j)) picked.delete(j);
                else picked.add(j);
                node.classList.toggle('picked', picked.has(j));
                node.setAttribute('aria-pressed',String(picked.has(j)));
                motion(node,[{transform:'translateY(-20px)'},{transform:'none'}],280);
            };
            node.tabIndex = 0;
            node.setAttribute('role','button');
            node.setAttribute('aria-pressed',String(picked.has(j)));
            node.onclick = toggle;
            node.onkeydown = e => {
                if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); e.stopPropagation(); toggle(); }
            };
        }
    }
    function drawLesson(slide, step, animate) {
        const rack = slide.querySelector('.shelf');
        const current = jams[step-1];
        const condition = slide.querySelector('.condition');
        const readout = slide.querySelector('.readout');
        const comparison = () => current.stock + ' >= 2   →   ' + (current.stock >= 2);
        switch (slide.id) {
        case 'boden':
            intro(slide,step,animate);
            break;
        case 'liste':
            drawRack(rack,[jams[2]],animate);
            break;
        case 'loekke':
            drawRack(rack,current ? [current] : [],animate);
            text(condition,current ? comparison() : 'Hvem er først?');
            text(slide.querySelector('.receipt'),names(jams.slice(0,step).filter(j=>j.stock>=2)) || 'Tom liste');
            if (current && current.stock>=2 && animate) enter(slide.querySelector('.receipt'),210);
            break;
        case 'filter':
            drawRack(rack,jams,animate,j => jams.indexOf(j)>=step ? '' : j.stock>=2 ? 'pass' : 'fail');
            text(condition,current ? current.name + '   ·   ' + comparison() : 'Første test?');
            break;
        case 'select':
            drawRack(rack,available,animate,undefined,['jar','name','stock'][step]);
            break;
        case 'kaede': {
            const subset = [jams, available, ranked, top, top, top][step];
            drawRack(rack,subset,animate,undefined,step>=4?'name':'jar');
            readout.replaceChildren(code(['List<Jam>','IEnumerable<Jam>','IOrderedEnumerable<Jam>','IEnumerable<Jam>','IEnumerable<string>','List<string>'][step]));
            if (step===5 && animate) enter(rack);
            break;
        }
        case 'byt':
            drawRack(rack,step ? available.slice(0,2) : available,animate);
            drawRack(slide.querySelector('[data-mode=late]'),[available,ranked,top][step],animate);
            break;
        case 'et-svar':
            drawRack(rack,jams,animate,j => jams.indexOf(j) < step ? j.stock===0 ? 'pass' : 'fail' : step===2 ? 'untested' : '');
            text(condition,['Hvor stopper vi?', '5 == 0   →   false', '0 == 0   →   true     ·     Stop efter to varer'][step]);
            break;
        case 'antal':
            drawRack(rack,jams,animate,j => step===1 ? j.stock>=2 ? 'pass':'fail' : '');
            text(condition,['Hvor mange opfylder kravet?',available.length+' smage',jams.map(j=>j.stock).join(' + ')+' = '+jams.reduce((s,j)=>s+j.stock,0)+' glas'][step]);
            break;
        case 'tid':
            slide.querySelectorAll('.timeline b').forEach((value,i)=>{
                const next = [step>=3 ? 6 : 5, step===4 ? 4 : '?',step>=2 ? 3 : '?'][i];
                if (animate && value.textContent!==String(next)) motion(value,[{transform:'scale(.4)'},{transform:'scale(1.2)'},{transform:'none'}],500);
                text(value,next);
            });
            break;
        case 'lavt-lager':
            if (step) drawRack(slide.querySelector('[data-mode=low]'),jams.filter(j=>j.stock>0 && j.stock<=2).sort((a,b)=>a.stock-b.stock),animate);
            else drawRack(rack,jams,animate);
            break;
        case 'transport': {
            const rows = slide.querySelector('.rows'), received = slide.querySelector('.received');
            const records = jams.map((j,i)=>[i+1, j.name, j.stock].join('   '));
            rows.replaceChildren(...records.map((r,i)=>element('div',r,step===2 && !top.includes(jams[i])?'muted':'')));
            const sent = [[],records, top.map(j=>j.name)][step];
            received.replaceChildren(...sent.map(r=>element('div',r)));
            text(readout,['Hvor meget?', '5 hele varer', '2 navne'][step]);
            text(slide.querySelector('.traffic'), step ? '⟶' : '?');
            if (animate) [...received.children].forEach((node,i)=>motion(node,[{transform:'translateX(-710px)',opacity:0},{opacity:1,offset:.5},{transform:'none'}],680,i*108));
            break;
        }
        }
        if (animate && readout) enter(readout,140);
    }
    const lambda = find('proev-pilen');
    let argument = 0, expression = 0;
    function runLambda(animate = true) {
        const j = jams[argument];
        const [body, value, type] = [
            ['j.Stock >= 2',String(j.stock>=2),'bool'],
            ['j.Name','"'+j.name+'"','string'],
            ['j.Stock',String(j.stock),'int']
        ][expression];
        const output = lambda.querySelector('.output');
        const typeLabel = element('span','Type  ');
        typeLabel.append(code(type));
        output.replaceChildren(code(value), typeLabel);
        drawRack(lambda.querySelector('.shelf'),[j],animate);
        text(lambda.querySelector('pre'),'j => ' + body);
        const calculation = lambda.querySelector('.calculation');
        calculation.replaceChildren(code(expression===0 ? j.stock + ' >= 2' : value));
        lambda.querySelectorAll('[data-expression]').forEach((button,i)=>button.setAttribute('aria-pressed',String(i===expression)));
        window.SlideSyntax.highlight(lambda);
        if (animate) {
            enter(calculation,160);
            motion(output,[{transform:'translateX(-96px)', opacity:0},{transform:'none',opacity:1}],440,340);
        }
    }
    find('next-jam').onclick = () => { argument = (argument+1)%jams.length; runLambda(); };
    lambda.querySelectorAll('[data-expression]').forEach((button,i)=>button.onclick = () => {
        expression = i;
        runLambda();
    });
    lambda.querySelector('.reset').onclick = () => { argument = expression = 0; runLambda(); };

    const lab = find('vaerksted');
    const minimum = find('minimum'), limit = find('limit'), order = find('order');
    let descending = true;
    function updateLab(animate = true) {
        const min = minimum.valueAsNumber, max = limit.valueAsNumber;
        const result = jams.filter(j=>j.stock>=min)
            .sort((a,b)=>descending ? b.stock-a.stock : a.stock-b.stock).slice(0,max);
        text(order,descending ? 'Flest først' : 'Færrest først');
        text(lab.querySelector('[for="minimum"] output'), min);
        text(lab.querySelector('[for="limit"] output'), max);
        text(find('live-code'),[
            'var names = jams',
            '    .Where(j => j.Stock >= ' + min + ')',
            '    .' + (descending?'OrderByDescending':'OrderBy') + '(j => j.Stock)',
            '    .Take(' + max + ')',
            '    .Select(j => j.Name)',
            '    .ToList();'
        ].join('\n'));
        window.SlideSyntax.highlight(find('live-code'));
        drawRack(lab.querySelector('.shelf'),result,animate);
        text(lab.querySelector('.result'),names(result) || 'Tom liste');
    }
    for (const slider of [minimum,limit]) slider.oninput = () => updateLab();
    order.onclick = () => { descending = !descending; updateLab(); };
    lab.querySelector('.reset').onclick = () => {
        descending = true;
        minimum.value = limit.value = '2';
        updateLab();
    };

    // Only the exercise's small comparison grammar is accepted. No evaluation of user code.
    const task = find('skriv'), input = find('predicate');
    const operations = {
        '==':(a,b)=>a===b, '!=':(a,b)=>a!==b,
        '>':(a,b)=>a>b, '>=':(a,b)=>a>=b, '<':(a,b)=>a<b, '<=':(a,b)=>a<=b
    };
    function showPredicate(items, message, result) {
        drawRack(task.querySelector('.shelf'),items,true);
        feedback(task,message,result);
    }
    function checkPredicate() {
        const value = input.value.trim();
        const match = /^j\.Stock\s*(==|!=|>=|<=|>|<)\s*(-?\d+)$/.exec(value);
        if (!match || !Number.isInteger(Number(match[2])) || Number(match[2])>2147483647 || Number(match[2])< -2147483648) {
            let error = 'Skriv j.Stock, en sammenligning og et heltal. Brug stort S i Stock.';
            if (value.includes('=>')) error = 'Pilen er der allerede. Skriv kun sammenligningen efter den.';
            else if (/^j\.Stock\s*=(?!=)/.test(value)) error = 'Ét lighedstegn tildeler en værdi. Sammenlign to tal med ==.';
            else if (!value) error = 'Hvad skal j.Stock være lig med, når hylden er tom?';
            return showPredicate([],error,'invalid');
        }
        const [,op,valueText] = match;
        const number = Number(valueText);
        const items = jams.filter(j=>operations[op](j.stock,number));
        if (op==='==' && number===0)
            showPredicate(items,'Rigtigt. Kun Raspberry har præcis nul glas. Where beholder hele varen.','correct');
        else if (items.length===1 && items[0].stock===0)
            showPredicate(items,'Samme resultat i dag. Dit filter kan også tage negative tal med. Test præcis nul med ==.','close');
        else showPredicate(items, (items.length ? 'Du valgte ' + items.length + (items.length===1?' smag. ':' smage. ') : 'Ingen varer passer. ') +
            (items.some(j=>j.stock>0) ? 'Mindst én har stadig glas. Hvilket tal betyder udsolgt?' : 'Nul skal være med.'),'incorrect');
    }
    input.onkeydown = e => { if (e.key==='Enter') checkPredicate(); };
    find('check').onclick = checkPredicate;
    find('hint').onclick = () => feedback(task,'Sammenlign j.Stock med tallet nul. I C# betyder ==, at to værdier er ens.','hint');
    function clearPredicate() {
        showPredicate(jams, 'Brug j.Stock, en sammenligning og et heltal.','');
    }
    input.oninput = () => {
        if (task.querySelector('.feedback').dataset.result) clearPredicate();
    };
    task.querySelector('.reset').onclick = () => { input.value = ''; clearPredicate(); input.focus(); };

    for (const quiz of stage.querySelectorAll('.quiz')) {
        const answers = [...quiz.querySelectorAll('[data-feedback]')];
        function answer(selected) {
            answers.forEach(b => b.setAttribute('aria-pressed',String(b===selected)));
            const ok = selected?.hasAttribute('data-correct');
            feedback(quiz, selected?.dataset.feedback || 'Vælg et svar og forklar dit valg.',selected ? ok ? 'correct':'incorrect':'');
        }
        for (const choice of answers) choice.onclick = () => answer(choice);
        quiz.querySelector('.reset').onclick = () => answer(null);
    }
    const puzzle = find('byg');
    const lines = [
        ['.Where(j => j.Stock >= 2)','Sortér nu de varer, der er tilbage, så det største lager står først.'],
        ['.OrderByDescending(j => j.Stock)','Vælg nu de to første varer i den sorterede rækkefølge.'],
        ['.Take(2)','Hvilken del af hver vare skal stå på skiltet?'],
        ['.Select(j => j.Name)','Saml de to navne i en ny liste.'],
        ['.ToList();','Sådan! Ida ser Blueberry og Blackberry. Prøv at forklare, hvornår filteret kører.']
    ];
    let count = 0;
    function buildChain() {
        const target = puzzle.querySelector('pre');
        text(target,'var names = jams'+lines.slice(0,count).map(([line])=>'\n    '+line).join(''));
        window.SlideSyntax.highlight(target);
        puzzle.querySelectorAll('.puzzle button').forEach(button=>button.disabled=Number(button.dataset.index)<count);
        puzzle.querySelector('.undo').disabled = count === 0;
        feedback(puzzle,count ? lines[count-1][1] : 'Vælg først det led, der tjekker Idas krav til lageret.',count===lines.length ? 'correct':'');
        if (count) enter(target);
    }
    for (const i of [3,0,4,2,1]) {
        const button = element('button');
        button.type = 'button';
        button.dataset.index = String(i);
        button.append(code(lines[i][0]));
        button.onclick = () => {
            if (count === i) { count++; buildChain(); return; }
            const tip = i===4 ? 'Vent med at gemme listen, til den indeholder de to navne.' :
                i===3 && count<2 ? 'Efter Select har du tekster. Du skal stadig kunne læse Stock.' :
                i===3 ? 'Det kan også virke. I denne løsning tager vi dog de to varer før navnene.' :
                i===2 ? 'Hvis du tager to nu, kan Blueberry forsvinde, før du får sorteret.' :
                'Sortering kan også stå først. I denne løsning filtrerer vi før sorteringen.';
            feedback(puzzle,tip,'incorrect');
        };
        puzzle.querySelector('.puzzle').append(button);
    }
    puzzle.querySelector('.undo').disabled = true;
    puzzle.querySelector('.undo').onclick = () => { count = Math.max(0,count-1); buildChain(); };
    puzzle.querySelector('.reset').onclick = () => { count=0; buildChain(); };

    let lastSlide;
    window.renderStep = ({slide,step,animate}) => {
        const changed = lastSlide !== slide;
        lastSlide = slide;
        slide.querySelectorAll('[data-at],[data-from]').forEach(node => {
            const show = node.hasAttribute('data-from') ? step>=Number(node.dataset.from) :
                node.dataset.at.split(' ').includes(String(step));
            node.hidden = !show;
            if (animate && show && node.tagName!=='SPAN') enter(node);
        });
        slide.querySelectorAll('[data-slide-step]').forEach(button => {
            button.setAttribute('aria-pressed',String(Number(button.dataset.slideStep)===step));
        });
        for (const mark of slide.querySelectorAll('mark')) {
            mark.classList.toggle('lit',Number(mark.dataset.lit)===step);
            if (animate && mark.classList.contains('lit'))
                motion(mark,[{backgroundColor:'#fff9cf'},{backgroundColor:'#ffcf73'}],450);
        }
        if (animate && changed) {
            for (const node of slide.querySelectorAll('h2,.spread > div:first-child, .center > pre,.title,.recap'))
                enter(node);
            const guide = slide.querySelector('footer img, .title + img, :scope > img');
            if (guide) motion(guide,[{transform:'translateY(45px) rotate(4deg)',opacity:0},{transform:'none',opacity:1}],540);
        }
        if (animate && slide.id==='pil') enter(slide.querySelector('.lambda-parts'));
        if (animate && slide.id==='ef-core') {
            motion(slide.querySelector('i'),[{transform:'scale(.7)'},{transform:'scale(1.25)'},{transform:'scale(1)'},{transform:'scale(1.18)'},{transform:'none'}],850);
        }
        if (slide.id==='skriv' && !task.querySelector('.feedback').dataset.result) drawRack(task.querySelector('.shelf'),jams,animate);
        if (slide.id==='proev-pilen') runLambda(animate);
        if (slide.id==='vaerksted') updateLab(animate);
        drawLesson(slide,step,animate);
    };
})();
