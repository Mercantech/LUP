(() => {
    'use strict';
    const {move,enter,find,all,fmt,feedback,arrows}=window.ui;
    const {randomStream,route,choose,discounted,guided}=window.garden;
    const stage=find('#stage'), sections=all('[data-slide]');
    sections.forEach((section,i)=>{
        const header=find('#template').cloneNode(true);
        header.removeAttribute('id');
        header.hidden=false;
        find('span',header).textContent=(i+1)+' / '+sections.length;
        const steps=+section.dataset.steps;
        if(steps) for(let j=0;j<=steps;j++){
            const b=document.createElement('button');
            b.dataset.slideStep=j;
            b.textContent=j+1;
            b.setAttribute('aria-label','Trin '+(j+1)+' af '+(steps+1));
            find('.steps',header).append(b);
        }
        section.prepend(header);
    });
    stage.addEventListener('keydown',e=>{
        if(!['PageUp','PageDown'].includes(e.key)||!e.target.closest('button,input'))return;
        e.preventDefault();
        e.stopPropagation();
        window.dispatchEvent(new KeyboardEvent('keydown',{key:e.key,repeat:e.repeat}));
    });
    stage.addEventListener('click',e=>{if(e.detail)e.target.closest('button')?.blur()});
    for(const quiz of all('.quiz')) {
        const initial=find('[role=status]',quiz).textContent;
        const options=all('[data-reply]',quiz);
        function choose(button) {
            for(const b of options)b.className='';
            const result=button?('correct' in button.dataset?'right':'wrong'):'';
            if(button)button.className=result;
            feedback(quiz,button?.dataset.reply||initial,result);
        }
        for(const b of options)b.onclick=()=>choose(b);
        find('.reset',quiz).onclick=()=>choose();
    }

    for(const b of all('.select'))b.onclick=()=>{
        const field=find('input',b.parentNode);
        field.focus();
        field.select();
    };
    const slider=(id,change)=>{
        const input=find('#'+id);
        const update=(animate=false)=>{
            const out=find('output[for="'+id+'"]');
            out.textContent=change(Number(input.value),animate);
        };
        input.oninput=()=>update(false);
        return update;
    };
    const gamma=slider('gamma-value',(n)=>{
        const value=discounted(route.rewards,n/100);
        find('.discount-chart').innerHTML=[['Bær efter ét skridt',2],['Vand efter fem skridt',value]].map(([label,v])=>
            '<div><span>'+label+' &nbsp; '+fmt(v,3)+'</span><div class="track"><i class="'+(v<0?'minus':'')+'" style="left:'+(40+Math.min(0,v)*10)+'%;width:'+Math.abs(v)*10+'%"></i></div></div>').join('')+
            '<div class="ruler">'+Array.from({length:6},(_,i)=>'<b>'+(2*i-4)+'</b>').join('')+'</div>';
        find('.weighted').textContent='Vandets sidste +10 tæller som '+fmt(10*(n/100)**4,3);
        feedback(find('#gamma'),value>2?'Nu giver vandruten det højeste afkast.':'Nu giver bærrene det højeste afkast.','',false);
        return fmt(n/100);
    });
    find('#gamma .reset').onclick=()=>{find('#gamma-value').value=90;gamma()};
    const eps=find('#eps');
    let series=0;
    const drawChoices=slider('eps',(n,animate)=>{
        const rng=randomStream(42+series);
        const trials=Array.from({length:100},()=>choose([2,0,0,0],n/100,rng));
        find('.draws').innerHTML=trials.map(({action,explore})=>'<b class="'+(explore?'random':'')+'">'+arrows[action]+'</b>').join('');
        find('.draw-summary').textContent=trials.filter(t=>t.explore).length+' tilfældige valg · '+trials.filter(t=>t.action===0).length+' op i alt';
        find('.odds').textContent='Chance for op = '+fmt(100-n*3/4,2)+' %';
        if(animate)all('.draws b').forEach((el,i)=>enter(el,i*8));
        return n+' %';
    });
    find('#epsilon .sample').onclick=()=>{series++;drawChoices(true)};
    find('#epsilon .reset').onclick=()=>{eps.value=20;series=0;drawChoices()};
    function lineChart(animate=false){
        const rate=find('#alpha').value/100, n=Number(find('#repeat').value);
        const q=Array.from({length:13},(_,i)=>10*(1-(1-rate)**i));
        find('#alfa output[for=alpha]').textContent=fmt(rate);
        find('#alfa output[for=repeat]').textContent=n;
        const x=i=>62+47*i,y=v=>385-v*34;
        let content='';
        for(let v=0;v<=10;v+=2)content+='<text x="35" y="'+(y(v)+8)+'" text-anchor="end">'+v+'</text><path d="M62 '+y(v)+'h564" stroke="#adbfab"/>';
        for(let i=0;i<=12;i+=2)content+='<text x="'+x(i)+'" y="420" text-anchor="middle">'+i+'</text>';
        content+='<text x="62" y="29">Skøn for op fra 11</text><text x="346" y="463" text-anchor="middle">Antal besøg</text>';
        content+='<polyline stroke="#006d5c" stroke-width="7" stroke-linejoin="round" fill="none" points="'+q.slice(0,n+1).map((v,i)=>x(i)+','+y(v)).join(' ')+'"/>';
        for(let i=0;i<=n;i++)content+='<circle r="9" stroke="#123e35" stroke-width="3" cx="'+x(i)+'" cy="'+y(q[i])+'" fill="#ffcf61"/>';
        find('.curve').innerHTML='<svg class="chart" role="img" aria-label="Udvikling fra nul mod ti" viewBox="0 0 680 476">'+content+'</svg>';
        find('.learn-output').textContent='Nyt skøn = '+fmt(q[n],3);
        if(animate)all('.curve circle').forEach((el,i)=>enter(el,i*74));
    }
    all('#alfa input').forEach(el=>el.oninput=()=>lineChart());
    find('#alfa .reset').onclick=()=>{find('#alpha').value=50;find('#repeat').value=2;lineChart(true)};
    function numberline(step,animate){
        find('.numberline').innerHTML=Array.from({length:11},(_,i)=>'<span style="left:'+i*10+'%">'+i+'</span>').join('')+
            '<b style="left:'+(step===3?50:0)+'%"></b>';
        if(step===3&&animate)move(find('.numberline b'),[{left:'0%'},{left:'50%'}],880);
    }
    const calc=find('#regn'), answer=find('input',calc);
    const prompt=find('[role=status]',calc).textContent;
    function check(){
        const s=answer.value.trim().replace(',','.');
        if(!/^\d*\.?\d+$/.test(s))return feedback(calc,prompt,'wrong');
        const n=Number(s);
        if(n===1.75)return feedback(calc,'Rigtigt. Vi retter halvdelen af afstanden fra 0 til 3,5. Det giver 1,75.','right');
        const tip=n===3.5?'Det er målet. Hvor stor en del af afstanden skal vi bruge?':
            n===5?'Fem er skønnet i felt 11. Vi retter værdien af højre fra felt 10.':'Begynd med 0. Læg halvdelen af forskellen mellem 3,5 og 0 til.';
        feedback(calc,tip,'wrong');
    }
    find('.primary',calc).onclick=check;
    answer.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();e.stopPropagation();check()}};
    answer.oninput=()=>feedback(calc,prompt);
    find('.hint',calc).onclick=()=>feedback(calc,'Målet er allerede regnet ud. Gang dets afstand fra nul med 0,5.');
    find('.reset',calc).onclick=()=>{answer.value='';feedback(calc,prompt)};

    const passes=slider('passes',(n,animate)=>{
        const q=guided(n);
        find('.wave').innerHTML=route.transitions.map(({state,action,next})=>{
            const v=q[state][action];
            return '<div class="'+(v>0?'positive':'')+'">'+state+' → '+next+'<strong>'+fmt(v,3)+'</strong><div class="signal"><i style="width:'+
                Math.abs(v)*10+'%;background:'+(v<0?'#ab4014':'#006d5c')+'"></i></div></div>';
        }).join('');
        find('.wave-info').textContent=n===0?'Alle skøn er 0. Første tur går fra felt 4 mod vandet.':n===1?'Kun det sidste skøn er positivt. Her kom de 10 point med det samme.':
            n<9?'Det første skøn er stadig negativt. De sidste dele af ruten har et forspring.':
            n<13?'Nu er værdien af ned fra 4 positiv. Er den bedre end 2 point for bær?':'Nu er skønnet for ned fra 4 bedre end 2 point for bær.';
        all('[data-pass]').forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.pass===n)));
        if(animate)all('.wave>div').forEach((el,i)=>enter(el,(4-i)*90));
        return n;
    });
    all('[data-pass]').forEach(b=>b.onclick=()=>{find('#passes').value=b.dataset.pass;passes(true)});

    const puzzle=find('#byg'), code=find('.assembled',puzzle);
    const lines=[
        'action = choose_action(Q, state, epsilon, rng)',
        'next_state, reward, done = step(state, action)',
        'update(Q, state, action, reward, next_state, done)',
        'state = next_state','if done:\n    break'
    ];
    const names=['Vælg en handling','Spørg miljøet','Opdatér Q-tabellen','Gem næste tilstand','Stop ved et slutfelt'];
    const hints=['Begynd med agentens valg.','Nu skal du finde ud af, hvad handlingen fører til.',
        'Brug den gamle og den nye tilstand til at lære af trinnet.','Nu må vi overskrive den gamle tilstand.','Til sidst kontrollerer vi, om turen er slut.',
        'Rigtigt. Sidste belønning indgår i opdateringen, før turen slutter.'];
    let progress=0;
    function build(animate){
        code.textContent=lines.slice(0,progress).join('\n')+(progress<5?(progress?'\n':'')+'# Step '+(progress+1)+' ...':'');
        window.SlideSyntax.highlight(code);
        all('[data-line]',puzzle).forEach(b=>b.disabled=+b.dataset.line<progress);
        find('.undo',puzzle).disabled=!progress;
        if(animate){feedback(puzzle,hints[progress],progress===5?'right':'');enter(code)}
    }
    for(const i of [3,0,4,2,1]){
        const b=document.createElement('button');
        b.dataset.line=i;
        b.textContent=names[i];
        b.onclick=()=>{
            if(progress===i){progress++;build(true);return}
            feedback(puzzle,i===3?'Vent med at overskrive den gamle tilstand, til vi har rettet den rigtige række.':hints[progress],'wrong');
        };
        find('.scramble',puzzle).append(b);
    }
    find('.undo',puzzle).onclick=()=>{progress=Math.max(0,progress-1);build(true)};
    find('.reset',puzzle).onclick=()=>{progress=0;build(true)};
    build(false);

    const sight=find('#udsyn');
    let preparing=false;
    const visibility=slider('wall',(n,animate)=>{
        const center=70+n*3.1, half=97;
        const uncovered=[96,354].filter(y=>Math.abs(center-(225+y)/2)>half);
        const red=preparing?0:uncovered.length?1:-1;
        const sign=n=>n>0?'+1':n<0?'−1':'0';
        const rays=[96,354].map(y=>{
            const visible=uncovered.includes(y);
            const end=visible?[580,y]:[330,(225+y)/2];
            return '<line x1="80" y1="225" x2="'+end[0]+'" y2="'+end[1]+'" stroke="#b53f26" stroke-width="6" stroke-dasharray="11 8"/>'+
                '<circle cx="580" cy="'+y+'" r="41" fill="#165799"/><text x="580" y="'+(y+10)+'" text-anchor="middle" fill="white">Blå</text>';
        }).join('');
        find('.sight').innerHTML='<svg class="chart" viewBox="0 0 660 450" role="img" aria-label="Rød kan se '+uncovered.length+' blå">'+
            '<rect x="3" y="3" width="654" height="444" rx="22" fill="#e1eed0"/>'+rays+
            '<circle cx="80" cy="225" r="44" fill="#a22928"/><text x="80" y="234" fill="white" text-anchor="middle">Rød</text>'+
            '<rect x="319" y="'+(center-half)+'" width="22" height="194" rx="8" fill="#654b35"/></svg>';
        find('.team-score',sight).innerHTML='<b style="color:#165799">Blå '+sign(-red)+'</b><b style="color:#a22928">Rød '+sign(red)+'</b><span>'+
            (preparing?'Forberedelse. Ingen point.':'Rød ser '+uncovered.length+' ud af 2 blå.')+'</span>';
        find('.prep',sight).setAttribute('aria-pressed',String(preparing));
        find('.prep',sight).textContent=preparing?'Start jagten':'Forberedelse';
        if(animate)enter(find('.team-score',sight));
        return n+' %';
    });
    find('.prep',sight).onclick=()=>{preparing=!preparing;visibility(true)};
    find('.reset',sight).onclick=()=>{preparing=false;find('#wall').value=15;visibility(true)};
    const pairs=find('#forsog');
    const questions=all('tr',pairs).slice(1);
    function pairExercise(){
        questions.forEach((tr,i)=>{
            const rate=[0,20,60,80,100][i];
            tr.innerHTML='<td>'+rate+' %</td><td class="guess"><button>Bær</button><button>Vand</button></td><td>…</td><td>…</td>';
            all('button',tr).forEach((button,j)=>{
                button.setAttribute('aria-label','Gæt '+button.textContent.toLowerCase()+' ved '+rate+' %');
                button.onclick=()=>{
                    const {water,result}=window.garden.trainer(rate/100).run(500);
                    const waterWins=result.end===7;
                    const correct=waterWins===Boolean(j);
                    tr.cells[2].textContent=water+' af 500';
                    tr.cells[3].textContent=waterWins?'Vand':'Bær';
                    tr.cells[3].className=correct?'right':'wrong';
                    all('button',tr).forEach(b=>b.disabled=true);
                    button.setAttribute('aria-pressed','true');
                    feedback(pairs,(correct?'Rigtigt. ':'Prøv at forklare forskellen. ')+
                        'Ved '+rate+' % når agenten vandet '+water+' gange under træningen. Testen giver '+result.total+' point.',correct?'right':'');
                    enter(tr.cells[3]);
                };
            });
        });
    }
    pairExercise();
    find('.reset',pairs).onclick=()=>{pairExercise();feedback(pairs,'Vælg bær eller vand i hver række.')};
    const exam=find('#proeve');
    const tasks=[
        ['Agenten fandt bærrene på første tur. Den har aldrig set vandet.',1,'Flere forsøg kan afsløre en bedre rute.'],
        ['Agenten kan ikke se, om den bærer nøglen. Lågen åbner kun med nøgle.',0,'Tilføj nøglen til det, agenten får at vide.'],
        ['Agenten samler bonus ved stenen i stedet for at finde vand.',2,'Belønningen gør det attraktivt at blive ved stenen.']
    ];
    let task=0;
    function ask(){
        find('.exam-case',exam).textContent=tasks[task]?.[0]??'Alle tre problemer er løst. Giv nu et eksempel fra jeres egen hverdag.';
        all('[data-cause]',exam).forEach(b=>b.disabled=task===tasks.length);
    }
    ask();
    all('[data-cause]',exam).forEach(b=>b.onclick=()=>{
        const [,key,reason]=tasks[task];
        if(+b.dataset.cause===key){task++;ask();feedback(exam,'Rigtigt. '+reason,'right')}
        else feedback(exam,['Har agenten fået alle nødvendige oplysninger?','Hvad kan agenten opdage, hvis den prøver noget nyt?','Hvilken adfærd giver faktisk flest point?'][key],'wrong');
    });
    find('.reset',exam).onclick=()=>{task=0;ask();feedback(exam,'Vælg en ændring.')};
    let previous;
    window.renderStep=ctx=>{
        const {slide,step,animate}=ctx, changed=previous!==slide;
        previous=slide;
        for(const node of all('[data-at],[data-from]',slide)){
            const first='from' in node.dataset;
            const show=first?step>=+node.dataset.from:step===+node.dataset.at;
            node.hidden=!show;
            if(animate && show && (!first || step===+node.dataset.from || changed))enter(node);
        }
        for(const b of all('[data-slide-step]',slide))b.setAttribute('aria-pressed',String(+b.dataset.slideStep===step));
        for(const mark of all('mark',slide)){
            const lit=step===+mark.dataset.lit;
            mark.classList.toggle('lit',lit);
            if(animate&&lit)move(mark,[{backgroundColor:'#fffad4'},{backgroundColor:'#ffcf61'}],540);
        }
        if(animate&&changed) {
            for(const node of all('h2,.split>div,.center>pre,.cover-copy>*',slide))enter(node);
            for(const el of all('footer img,.figure,.chapters img',slide))
                move(el,[{transform:'translateY(38px) rotate(3deg)',opacity:0},{transform:'none',opacity:1}],640);
            all('.quiz [data-reply],nav button,.mode,.prize,.part,.side,.scramble button',slide).forEach((el,i)=>enter(el,i*83));
        }
        switch(slide.id){
            case 'gamma':gamma();break;
            case 'epsilon':drawChoices(animate);break;
            case 'alfa':lineChart(animate);break;
            case 'q-trin':numberline(step,animate);break;
            case 'boelge':passes(animate);break;
            case 'udsyn':visibility(animate);break;
        }
        window.drawWorld(ctx);
        window.drawArena(ctx);
    };
})();
