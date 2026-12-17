(() => {
    'use strict';
    const {terminal,moves,route,follow,step,trainer,table}=window.garden;
    const {find,all,move,enter,feedback,arrows,fmt}=window.ui;
    const centres=id=>[76+158*(id%4),76+158*Math.floor(id/4)];
    const art={
        0:'<path d="M25 42Q28 9 57 8M58 44Q56 24 48 16" stroke="#226c42" stroke-width="5" fill="none"/><path d="M48 18Q44 -4 12 6Q22 28 48 18" fill="#418346"/><circle cx="25" cy="51" r="20" fill="#b02940"/><circle cx="61" cy="53" r="21" fill="#cb3449"/><path d="M14 48l6-6m30 7 6-6" stroke="#ffd5b5" stroke-width="6" stroke-linecap="round"/>',
        5:'<path d="M3 63L9 39L31 12L60 8L81 35L87 64Z" fill="#5a645b"/><path d="M9 39L31 12L60 8L38 42Z" fill="#a0a999"/><path d="M38 42L60 8L81 35L67 51Z" fill="#808b7b"/>',
        6:'<ellipse cx="46" cy="43" rx="43" ry="25" fill="#ab5527"/><ellipse cx="46" cy="42" rx="37" ry="19" fill="#642d18"/><ellipse cx="46" cy="48" rx="31" ry="14" fill="#391e1a"/>',
        7:'<path d="M46 1C39 15 16 32 16 49C16 87 76 87 76 49C76 32 55 15 46 1" fill="#0876ad"/><path d="M28 49Q30 61 43 63" fill="none" stroke="#a7eaff" stroke-width="6" stroke-linecap="round"/>'
    };
    const labels={0:'Bær +2',5:'Sten',6:'Hul −6',7:'Vand +10'};
    const actor=find('#kapitler footer img');
    function row(slide,values,selected=[]) {
        find('.qrow',slide).innerHTML=values.map((v,i)=>'<span class="'+(selected.includes(i)?'best':'')+'">'+
            arrows[i]+' '+['Op','Højre','Ned','Venstre'][i]+'<strong>'+fmt(v,2)+'</strong></span>').join('');
    }
    function board(slide,{position=4,trail=[],policy,animate=false,jump=[],visits,showLabels=true}={}){
        const host=find('.board',slide);
        if(!host.firstChild){
            host.innerHTML='<div class="cells"></div><svg aria-hidden="true" class="trail" viewBox="0 0 626 468"></svg>';
            const sprite=actor.cloneNode();
            sprite.className='actor';
            sprite.alt='Kamæleonen';
            host.append(sprite);
            for(let i=0;i<12;i++){
                const adjustable=policy && i in policy;
                const cell=document.createElement(adjustable?'button':'div');
                cell.dataset.tile=i;
                find('.cells',host).append(cell);
            }
        }
        const sprite=find('.actor',host);
        sprite.getAnimations().forEach(a=>a.cancel());
        sprite.hidden=position==null;
        const place=(id)=>{
            const [x,y]=centres(id);
            const half=policy?47:60;
            return {left:x-half+'px',top:y-half+'px'};
        };
        if(position!=null) {
            Object.assign(sprite.style,place(position));
            sprite.alt='Kamæleonen i felt '+position;
            if(animate&&jump.length>1){
                const frames=jump.map(place);
                if(jump[0]===position && jump.length===2)frames.splice(1,0,{...place(position),transform:'rotate(-9deg) scale(.8)'});
                move(sprite,frames,Math.min(2600,340*(jump.length-1)),0,'linear');
            }
        }
        const svg=find('svg.trail',host);
        svg.innerHTML=trail.length>1?'<polyline points="'+trail.map(n=>centres(n).join(',')).join(' ')+'"/>':'';
        if(animate&&jump.length>2 && svg.firstChild){
            const d=svg.firstChild.getTotalLength();
            move(svg.firstChild,[{strokeDasharray:d+' '+d,strokeDashoffset:d},{strokeDasharray:d+' '+d,strokeDashoffset:0}],Math.min(2600,340*(jump.length-1)),0,'linear');
        }
        all('[data-tile]',host).forEach((cell,i)=>{
            const label=labels[i];
            let content='<small class="id">'+i+'</small>';
            cell.style.backgroundColor='';
            cell.className='cell c'+i+(i===5?' rock':'')+(trail.includes(i)&&!label?' passed':'')+(i===position?' current':'');
            if(label)content+='<svg aria-hidden="true" viewBox="0 0 92 80">'+art[i]+'</svg>'+(showLabels?'<span class="caption">'+label+'</span>':'');
            else if(visits) {
                content+='<b class="visit">'+visits[i]+'</b>';
                if(visits[i])cell.style.backgroundColor='hsl(146 53% '+(88-24*Math.sqrt(visits[i]/Math.max(...visits)))+'%)';
            } else if(policy&&i in policy){
                content+='<b class="arrow">'+arrows[policy[i]]+'</b>';
                cell.setAttribute('aria-label','Felt '+i+' · '+['op','højre','ned','venstre'][policy[i]]+' · drej pil');
            } else if(i===4)content+='<span class="caption">Start</span>';
            else if(i<4 && policy)content+='<span class="unknown">–</span>';
            if(slide.id==='hukommelse'&&i===9)content+='<b>Nøgle</b>';
            if(slide.id==='hukommelse'&&i===11)content+='<b>Låge</b>';
            cell.innerHTML=content;
        });
    }

    const play=find('#drivhus');
    let history=[];
    function drawTrip(animate=false,old){
        const route=follow((_,i)=>history[i]);
        const {path,total,end,transitions}=route;
        const finished=end in terminal || history.length>=30;
        const t=transitions.at(-1);
        board(play,{position:end,trail:path,animate,jump:animate?[old,end]:[]});
        find('.steps-taken',play).textContent=history.length;
        find('.state-id',play).textContent=end;
        find('.total',play).textContent=total;
        find('.undo',play).disabled=!history.length;
        for(const b of all('[data-move]',play))b.disabled=finished;
        const msg=!t?'Vælg en retning. Du begynder på felt 4.':t.done?
            (end===7?'Du nåede vandet. +10.':end===6?'Du faldt i hullet. −6.':'Du fandt bærrene. +2.')+' Turen er slut.':
            finished?'30 skridt. Vi stopper turen uden et slutfelt.':
            end===t.state?'Vejen er blokeret. Du bliver i '+end+' og betaler 1 point.':
            t.state+' → '+end+'. Skridtet kostede 1 point. Hvad vælger du nu?';
        feedback(play,msg,t?.done?(end===6?'wrong':'right'):'',animate);
    }
    for(const b of all('[data-move]',play))b.onclick=()=>{
        const old=+find('.state-id',play).textContent;
        history.push(+b.dataset.move);
        drawTrip(true,old);
    };
    find('.undo',play).onclick=()=>{history.pop();drawTrip(true,+find('.state-id',play).textContent)};
    find('.reset',play).onclick=()=>{history=[];drawTrip()};
    window.addEventListener('keydown',e=>{
        if(play.hidden||e.altKey||e.ctrlKey||e.metaKey||e.repeat)return;
        const i='wdsa'.indexOf(e.key.toLowerCase());
        if(i>=0)find('[data-move="'+i+'"]',play).click();
    });
    const strategy=find('#politik');
    const empty=()=>({4:0,8:0,9:0,10:0,11:0});
    let policy=empty(),attempt;
    const outcome=end=>({0:'Bær',6:'Hul',7:'Vand'})[end]||'Tidsstop';
    function drawPolicy(animate=false) {
        const path=attempt?.path||[];
        board(strategy,{policy,position:attempt?.end??null,trail:path,animate,jump:path});
        for(const b of all('button[data-tile]',strategy))b.onclick=()=>{
            const id=+b.dataset.tile;
            policy[id]=(policy[id]+1)%4;
            attempt=null;
            drawPolicy();
            move(find('.arrow',b),[{transform:'rotate(-90deg)'},{transform:'none'}],230);
        };
        const message=!attempt?'Hver pil er en fast regel for ét felt. Grå streger er felter uden vej fra start.':
            attempt.end in terminal?outcome(attempt.end)+' efter '+attempt.rewards.length+' skridt. Din rute giver '+attempt.total+' point.':
            'Samme felt igen. Med faste pile gentages løkken. Drej en pil på ruten.';
        feedback(strategy,message,attempt?.end===7?'right':'',false);
    }
    find('.run',strategy).onclick=()=>{
        attempt=follow(s=>policy[s]);
        const cycle=attempt.path.findIndex((s,i,a)=>a.indexOf(s)!==i);
        if(cycle>=0)attempt.path=attempt.path.slice(0,cycle+1);
        attempt.end=attempt.path.at(-1);
        drawPolicy(true);
    };
    find('.reset',strategy).onclick=()=>{attempt=null;policy=empty();drawPolicy()};

    const lab=find('#traening'), eps=find('#train-e');
    let training,experiment,testing=false;
    function refresh(){
        training=trainer(eps.value/100);
        experiment=training.run(0);
        testing=false;
        drawTraining();
    }
    function drawTraining(animate=false){
        const {Q,history,water,result}=experiment;
        const path=testing?result.path:[];
        board(lab,{position:testing?result.end:4,trail:path,animate,jump:path});
        find('label output',lab).textContent=eps.value+' %';
        find('.water',lab).textContent=water;
        find('.episodes',lab).textContent=history.length;
        find('.estimate',lab).textContent=fmt(Q[4][2],3);
        row(lab,Q[4],history.length?[window.garden.best(Q[4])]:[]);
        find('button.run',lab).disabled=!history.length;
        const text=testing?'Test uden udforskning. '+outcome(result.end)+' efter '+result.rewards.length+' skridt, '+result.total+' point.':
            history.length?'Vi står i 4. Gul viser første maksimum. Hvilken rute tror du, agenten vælger?':'Start med 500 ture. Herunder ser du værdierne for de fire valg fra felt 4.';
        feedback(lab,text,'',false);
        if(animate&&!testing)all('.qrow span',lab).forEach((el,i)=>enter(el,i*75));
    }
    eps.oninput=refresh;
    for(const b of all('[data-batch]',lab))b.onclick=()=>{testing=false;experiment=training.run(+b.dataset.batch);drawTraining(true)};
    find('.run',lab).onclick=()=>{testing=true;drawTraining(true)};
    find('.reset',lab).onclick=()=>{eps.value=20;refresh()};
    const visits=find('#besoeg');
    let visitRate=20;
    function visitMap(animate){
        const result=trainer(visitRate/100).run(500);
        all('[data-visits]',visits).forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.visits===visitRate)));
        board(visits,{position:null,visits:result.visits});
        const label=find('.visit-details',visits);
        label.textContent='Valg fra felt 11: '+result.visits[11]+'. Vandet blev nået '+result.water+' gange.';
        if(animate)all('.visit',visits).forEach((el,i)=>enter(el,i*75));
    }
    all('[data-visits]',visits).forEach(b=>b.onclick=()=>{visitRate=+b.dataset.visits;visitMap(true)});
    const seeds=find('#flere');
    let sampleRate=60;
    function sample(animate){
        const results=Array.from({length:8},(_,i)=>trainer(sampleRate/100,i+1).run(500));
        all('[data-experiment]',seeds).forEach(b=>b.setAttribute('aria-pressed',String(+b.dataset.experiment===sampleRate)));
        find('.seeds-grid',seeds).innerHTML=results.map(({water,result},i)=>
            '<div class="'+(result.end===7?'water':'')+'">Starttal '+(i+1)+'<strong>'+outcome(result.end)+'</strong>'+water+' til vand</div>').join('');
        find('.seed-notes',seeds).textContent=results.filter(r=>r.result.end===7).length+' af 8 vælger vand i testen. Nederst ses antal vandture under træning.';
        if(animate)all('.seeds-grid>div',seeds).forEach((el,i)=>enter(el,i*70));
    }
    all('[data-experiment]',seeds).forEach(b=>b.onclick=()=>{sampleRate=+b.dataset.experiment;sample(true)});

    const bonus=find('#bonus'), rate=find('#bonus-value');
    function demoBonus(animate=false){
        const score=5*(rate.value-1);
        board(bonus,{position:4});
        find('label output',bonus).textContent=rate.value;
        find('.bonus-score',bonus).innerHTML='Fem forsøg mod stenen<br><strong>5 × ('+rate.value+' − 1) = '+score+' point</strong><br><br>Fem skridt til vandet giver 6 point.';
        if(animate) {
            const sprite=find('.actor',bonus);
            move(sprite,Array.from({length:11},(_,i)=>({transform:i%2?'translateX(60px) rotate(10deg)':'none'})),1700,0,'linear');
            enter(find('.bonus-score strong',bonus),1300);
        }
    }
    rate.oninput=()=>demoBonus();
    find('.hit',bonus).onclick=()=>demoBonus(true);
    find('.reset',bonus).onclick=()=>{rate.value=0;demoBonus()};
    function drawWorld({slide,step:i,animate}){
        if(!find('.board',slide)&&slide!==seeds)return;
        switch(slide.id){
            case 'drivhus':drawTrip();break;
            case 'politik':drawPolicy();break;
            case 'traening':experiment?drawTraining():refresh();break;
            case 'besoeg':visitMap(animate);break;
            case 'flere':sample(animate);break;
            case 'bonus':demoBonus();break;
            case 'kort':board(slide,{showLabels:i>0});break;
            case 'episode':{
                const path=route.path.slice(0,i+1);
                board(slide,{position:path.at(-1),trail:path,animate,jump:path.slice(-2)});
                find('.pathlog',slide).textContent=path.join(' → ');
                const rewards=route.rewards.slice(0,i);
                find('.sumline',slide).textContent=i?rewards.map(r=>r<0?'−1':'+10').join(' ')+' = '+rewards.reduce((a,b)=>a+b,0)+' point':'Vi begynder med 0 point.';
                if(animate)enter(find('.sumline',slide));
                break;
            }
            case 'forsinkelse':board(slide,{position:i===2?10:7,trail:i?route.path:[11,7],animate,jump:i===1?route.path:[]});break;
            case 'q-tabel':board(slide,{position:i<2?11:7,trail:i===2?[11,7]:[],animate,jump:i===2?[11,7]:[]});
                row(slide,[i===2?5:0,0,0,0],i===2?[0]:[]);
                find('.qrow',slide).hidden=!i;
                if(i===2&&animate)enter(find('.qrow span',slide));
                break;
            case 'naeste':board(slide,{position:i?11:10,trail:i?[10,11]:[],animate,jump:i===1?[10,11]:[]});row(slide,[5,0,0,0],[0]);break;
            case 'hukommelse':board(slide,{position:11,trail:i?[9,10,11]:[],animate,jump:i===1?[9,10,11]:[]});break;
            default:board(slide);
        }
    }
    window.drawWorld=drawWorld;
})();
