(() => {
    'use strict';
    const {move,enter,evaluate,test,fmt,labels,types}=window.flowers;
    const find=(s,root=document)=>root.querySelector(s);
    const all=(s,root=document)=>[...root.querySelectorAll(s)];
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
    const pulse=node=>move(node,[{transform:'scale(.88)'},{transform:'scale(1.05)'},{transform:'none'}],420);
    function feedback(section,message,state='') {
        const status=find('[role=status]',section);
        status.textContent=message;
        status.className=state;
        enter(status);
    }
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

    // All examples and metrics use the same ten predictions from the five-neighbour model.
    const reference=evaluate();
    const names={TN:'Sand negativ',FP:'Falsk positiv',FN:'Falsk negativ',TP:'Sand positiv'};
    const meaning={TN:'Rigtige nej-svar',FP:'Falske alarmer',FN:'Oversete tulipaner',TP:'Fundne tulipaner'};
    const english={TN:'true negative',FP:'false positive',FN:'false negative',TP:'true positive'};
    const example=id=>reference.rows.find(row=>row.id===id);
    const pair=row=>'<h3>Blomst '+row.id+'</h3><span>Facit &nbsp; · &nbsp; '+labels[row.actual]+'</span><span>Gæt &nbsp; · &nbsp; '+labels[row.predicted]+'</span>';
    function matrix(slide,counts,highlight=[],animate=false) {
        const host=find('.matrix',slide);
        if(!host.firstChild) {
            const tag=slide.id==='optalt'?'button':'div';
            host.innerHTML='<div class="column-labels"><span>Gæt<br>marguerit</span><span>Gæt<br>tulipan</span></div>'+
                '<div class="counts">'+types.map((key,i)=>(i%2?'':'<span>Facit<br>'+labels[i/2].toLowerCase()+'</span>')+
                '<'+tag+' data-key="'+key+'" title="'+names[key]+'">'+key+'<strong data-count="'+key+'"></strong></'+tag+'>').join('')+'</div>';
        }
        for(const cell of all('[data-key]',host)) {
            const key=cell.dataset.key, selected=highlight.includes(key);
            cell.classList.toggle('selected',selected);
            cell.classList.toggle('blank',counts[key]===undefined);
            if(cell.tagName==='BUTTON')cell.setAttribute('aria-pressed',String(selected));
            const total=find('strong',cell);
            const next=String(counts[key]??'');
            if(animate && (next!==total.textContent || selected))pulse(cell);
            total.textContent=next;
        }
    }
    function teachMatrix(slide,step,animate) {
        const ids=['A','F','D','C'].slice(0,step);
        const row=example(ids.at(-1));
        const values=Object.fromEntries(ids.map(id=>[example(id).key,id]));
        matrix(slide,values,[row?.key],animate);
        const text=find('.example',slide);
        text.innerHTML=step?pair(row)+'<strong>'+row.key+' · '+names[row.key]+'</strong><small>'+english[row.key]+'</small>':
            '<h3>To spørgsmål</h3><span>Hvad er blomsten i virkeligheden?</span><span>Hvad gættede modellen på?</span>';
        if(animate)enter(text);
    }
    const overview=find('#optalt');
    function inspect(key,animate) {
        matrix(overview,reference.counts,[key],animate);
        const rows=reference.rows.filter(r=>r.key===key);
        find('.letters',overview).innerHTML=rows.map(r=>'<b>'+r.id+'</b>').join('');
        find('.explanation',overview).textContent=meaning[key]+'. Facit er '+labels[rows[0].actual].toLowerCase()+
            ', og modellen gætter på '+labels[rows[0].predicted].toLowerCase()+'.';
        if(animate)all('.letters b',overview).forEach((el,i)=>enter(el,i*90));
    }
    inspect('TP',false);
    all('button[data-key]',overview).forEach(b=>b.onclick=()=>inspect(b.dataset.key,true));

    const sorter=find('#sorter'), order=['D','F','B','I'].map(example);
    const sortPrompt=find('[role=status]',sorter).textContent;
    let sorted=0;
    function sortCard(animate) {
        const card=find('.sort-card',sorter);
        card.innerHTML=sorted===order.length?'<h3>Alle fire er placeret</h3><span>'+order.map(r=>r.id+' → '+r.key).join(' &nbsp; · &nbsp; ')+'</span>':
            pair(order[sorted])+'<small>Kort '+(sorted+1)+' af 4</small>';
        all('[data-answer]',sorter).forEach(b=>b.disabled=sorted===order.length);
        if(animate)enter(card);
    }
    sortCard(false);
    all('[data-answer]',sorter).forEach(b=>b.onclick=()=>{
        const row=order[sorted];
        if(row.key===b.dataset.answer){
            feedback(sorter,'Rigtigt. '+row.id+' er '+row.key+', fordi modellen '+(row.predicted===row.actual?'ramte rigtigt':'tog fejl')+
                ' med gættet '+labels[row.predicted].toLowerCase()+'.','right');
            sorted++;
            sortCard(true);
        } else {
            const wrongSign=b.dataset.answer[1]!==row.key[1];
            feedback(sorter,wrongSign?'Gættet er '+labels[row.predicted].toLowerCase()+'. Det giver et '+(row.predicted?'P':'N')+' til sidst. Prøv igen.':
                'Du har det sidste bogstav. Giver gæt og facit samme klasse? Brug T ved samme klasse og F ved forskellige klasser.','wrong');
        }
    });
    find('.reset',sorter).onclick=()=>{sorted=0;sortCard(true);feedback(sorter,sortPrompt)};
    const calc=find('#regn'), answer=find('input',calc);
    const ask=find('[role=status]',calc).textContent;
    function check() {
        const s=answer.value.trim().replace(/\s*%$/,'').replace(',','.');
        if(!/^\d+(\.\d+)?$/.test(s)||Number(s)>100) return feedback(calc,ask,'wrong');
        const n=Number(s);
        if(n===40)return feedback(calc,'Rigtigt. Modellen fandt 2 af 5 tulipaner. Recall er 2 / (2 + 3) = 40 %.','right');
        const hint=n===70?'70 % er accuracy. Se kun på rækken med tulipaner.':
            n===100?'Begge tulipangæt er rigtige. Det giver 100 % precision. Hvor mange overså modellen?':
            n===0.4?'Du har andelen. Gang med 100 for at få procent.':'Del antallet af fundne tulipaner med alle de faktiske tulipaner, og gang med 100.';
        feedback(calc,hint,'wrong');
    }
    find('.primary',calc).onclick=check;
    answer.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();e.stopPropagation();check()}};
    answer.oninput=()=>feedback(calc,ask);
    find('.hint',calc).onclick=()=>feedback(calc,'Tæl de to felter i nederste række. Hvor mange af dem ligger i feltet TP?');
    find('.reset',calc).onclick=()=>{answer.value='';feedback(calc,ask)};

    const bars=(score)=>'<div class="bar"><i style="height:'+(score*100)+'%"></i></div>';
    function cards(step,animate) {
        const host=find('.cards');
        host.innerHTML=reference.rows.map(({score,id,predicted,actual})=>'<div><strong>'+fmt(score)+'</strong>'+bars(score)+'<b>'+id+'</b>'+
            (step>0?'<small>Gæt<br>'+labels[predicted]+'</small>':'')+
            (step>1?'<small class="'+(actual===predicted?'right':'wrong')+'">Facit '+(actual===predicted?'✓':'✕')+'<br>'+labels[actual]+'</small>':'')+'</div>').join('');
        if(animate)all(step?'small:last-child':'i',host).forEach((el,i)=>step?enter(el,i*65):grow(el,i));
    }
    const grow=(el,i)=>move(el,[{transform:'scaleY(0)'},{transform:'scaleY(1)'}],460,i*55);
    const lab=find('#taerskel'), threshold=find('#threshold'), rack=find('.score-bars',lab);
    const metrics=['Accuracy','Precision','Recall','F1'];
    function scoreLab(animate,init=false) {
        const limit=Number(threshold.value)/100;
        const result=evaluate(limit);
        find('.cut-value',lab).textContent=fmt(limit);
        threshold.setAttribute('aria-valuetext',fmt(limit));
        if(!rack.firstChild)rack.innerHTML=result.rows.map(row=>'<div><span>'+fmt(row.score)+'</span>'+bars(row.score)+'<b></b></div>').join('')+'<em></em>';
        const line=find('em',rack), pos=(1-limit)*143;
        const prev=Number(line.dataset.y??pos);
        line.style.top='calc(1.35em + '+(pos+7)+'px)';
        line.dataset.y=pos;
        if(animate && prev!==pos)move(line,[{transform:'translateY('+(prev-pos)+'px)'},{transform:'none'}],260);
        result.rows.forEach((row,i)=>{
            const node=rack.children[i], wrong=row.key.startsWith('F');
            node.className=row.predicted?'tulip':'daisy';
            node.title=row.id+' · Facit '+labels[row.actual]+' · Gæt '+labels[row.predicted]+' · '+row.key;
            node.setAttribute('aria-label',node.title);
            const label=find('b',node);
            label.className=wrong?'wrong':'';
            label.textContent=row.id+(wrong?' ✕':' ✓');
            if(animate && init)grow(find('i',node),i);
        });
        matrix(lab,result.counts,[],animate);
        find('.stats',lab).innerHTML=metrics.map((m,i)=>'<div>'+m+'<strong>'+result.metrics[i]+'</strong></div>').join('');
        const mistakes=result.rows.filter(r=>r.key.startsWith('F')).map(r=>r.id);
        find('.changes',lab).textContent='Forkerte gæt på '+mistakes.join(', ')+'.';
    }
    threshold.oninput=()=>scoreLab(true);
    find('.reset',lab).onclick=()=>{threshold.value=50;scoreLab(true)};
    let swapped=false;
    const swap=find('#pris .swap');
    swap.onclick=()=>{
        swapped=!swapped;
        cost(find('#pris'),2,true);
    };
    function cost(slide,step,animate){
        const inverse=step===2&&swapped;
        find('.fp-cost',slide).textContent=(inverse?4:1)+' point';
        find('.fn-cost',slide).textContent=(inverse?1:4)+' point';
        swap.textContent=inverse?'Brug drivhusets priser':'Byt priserne';
        swap.setAttribute('aria-pressed',String(inverse));
        find('.cost-grid',slide).innerHTML=[.4,.5,.8].map(t=>{
            const {counts,price,metrics}=evaluate(t);
            const sum=inverse?'4 × '+counts.FP+' + '+counts.FN+' = '+(4*counts.FP+counts.FN):
                counts.FP+' + 4 × '+counts.FN+' = '+price;
            return '<div class="'+(step===2&&t===(inverse?.8:.4)?'best':'')+'"><strong>Tærskel '+fmt(t)+'</strong>Accuracy '+metrics[0]+
                '<br>'+counts.FP+' FP &nbsp; · &nbsp; '+counts.FN+' FN<strong>'+(step?sum:'? point')+'</strong></div>';
        }).join('');
        find('.cost-sum span',slide).textContent=step<2?'Pris = FP + 4 × FN':inverse?
            '0,8 er billigst. Vi undgår alle falske alarmer.':'0,4 er billigst. Vi finder alle fem tulipaner.';
        if(animate)all('.cost-grid>div',slide).forEach((el,i)=>enter(el,i*125));
    }

    const puzzle=find('#byg'), code=find('.assembled',puzzle);
    const lines=['model.fit(X_train, y_train)','scores = model.predict_proba(X_val)[:, 1]',
        'pred = (scores >= 0.4).astype(int)','print(confusion_matrix(y_val, pred))'];
    const hints=['Begynd med at træne modellen på de kendte blomster.','Nu skal du bruge alle scorerne fra valideringssættet.',
        'Omsæt hver score til 0 eller 1 med tærsklen 0,4.','Sammenlign de nye gæt med de kendte svar.',
        'Korrekt. Ved 0,4 finder du alle fem tulipaner og får tre falske alarmer.'];
    let progress=0;
    function build(animate) {
        code.textContent=lines.slice(0,progress).join('\n')+(progress<4?(progress?'\n':'')+'# Step '+(progress+1)+' ...':'');
        window.SlideSyntax.highlight(code);
        all('[data-line]',puzzle).forEach(b=>b.disabled=+b.dataset.line<progress);
        find('.undo',puzzle).disabled=!progress;
        if(animate){feedback(puzzle,hints[progress],progress===4?'right':'');enter(code)}
    }
    for(const i of [2,0,3,1]) {
        const b=document.createElement('button');
        b.dataset.line=i;
        b.dataset.syntax='python';
        b.textContent=lines[i];
        b.onclick=()=>{
            if(i===progress){progress++;build(true);return}
            feedback(puzzle,['','Modellen skal trænes, før den kan give scorer.','Du mangler scorerne til sammenligningen.',
                'Du skal først have et gæt for hver valideringsblomst.'][i]+' '+hints[progress],'wrong');
        };
        find('.scramble',puzzle).append(b);
    }
    find('.undo',puzzle).onclick=()=>{progress=Math.max(0,progress-1);build(true)};
    find('.reset',puzzle).onclick=()=>{progress=0;build(true)};
    build(false);

    const trays=all('#blade [data-tray]');
    for (const tray of trays)tray.onclick=()=>{
        find('#blade .decision').textContent=tray.dataset.tray==='left'?'Samme valg som Kamæleonen':'Kig på bladets afrundede kant';
        for(const button of trays)button.setAttribute('aria-pressed',String(button===tray));
        find('#blade .buttons [data-slide-step="3"]').click();
    };
    function frames(slide,step,animate) {
        const img=find('.frames img',slide);
        const pos=i=>'translate('+(-(i%3)*100/3)+'%,'+(-Math.floor(i/3)*50)+'%)';
        const index=[0,2,3,5][step];
        img.style.transform=pos(index);
        if(animate && step) {
            const start=[0,0,2,3][step];
            const sequence=Array.from({length:index-start+1},(_,j)=>({transform:pos(start+j),easing:'steps(1,end)'}));
            move(img,sequence,340*(index-start),0,'linear');
        }
    }
    function scale(slide,step,animate) {
        const pin=find('.cut-pin',slide);
        const t=[.5,.6,.8][step], from=pin.style.left;
        pin.textContent='Tærskel '+fmt(t);
        pin.style.left=t*100+'%';
        find('.scale-demo',slide).style.setProperty('--cut',pin.style.left);
        if(animate&&from)move(pin,[{left:from},{left:pin.style.left}],550);
    }
    function multi(slide,step,animate) {
        const flowers=['Marguerit','Mælkebøtte','Rose','Solsikke','Tulipan'];
        find('.multi',slide).innerHTML=[12,4,9,18,57].map((n,i)=>'<div class="'+(step===2&&i===4?'winner':'')+
            '"><span>'+flowers[i]+'</span><i style="width:'+n+'%"></i><b>'+n+' %</b></div>').join('');
        if(animate && !step)all('.multi i',slide).forEach((el,i)=>move(el,[{transform:'scaleX(0)'},{transform:'none'}],600,100*i));
        if(animate && step===2)pulse(find('.winner',slide));
    }
    const focus={accuracy:['TN','TP'],precision:['FP','TP'],recall:['FN','TP']};
    let previous;
    window.renderStep=ctx=>{
        const {slide,step,animate}=ctx, changed=previous!==slide;
        previous=slide;
        for(const node of all('[data-at],[data-from]',slide)){
            const first='from' in node.dataset;
            const show=first?step>=+node.dataset.from:step===+node.dataset.at;
            node.toggleAttribute('hidden',!show);
            if(animate && show && (!first || step===+node.dataset.from || changed))enter(node);
        }
        for(const b of all('[data-slide-step]',slide))b.setAttribute('aria-pressed',String(+b.dataset.slideStep===step));
        if(slide.id==='blade' && step===0){
            for(const button of trays)button.removeAttribute('aria-pressed');
            find('.decision',slide).textContent='En forudsigelse';
        }
        for(const mark of all('mark',slide)){
            const lit=step===+mark.dataset.lit;
            mark.classList.toggle('lit',lit);
            if(animate&&lit)move(mark,[{backgroundColor:'#fffad4'},{backgroundColor:'#ffcf61'}],540);
        }
        if(animate&&changed) {
            for(const node of all('h2,.split>div,.center>pre,.cover-copy>*',slide))enter(node);
            for(const el of all('footer img,.figure,.chapters img,.garden',slide))
                move(el,[{transform:'translateY(38px) rotate(3deg)',opacity:0},{transform:'none',opacity:1}],640);
            all('.quiz [data-reply],nav button,.seeds i,.journey span,.vote-demo span,.plan li,.notation>div,.hundred i',slide)
                .forEach((el,i)=>enter(el,i*(slide.id==='skaev'?8:slide.id==='opdeling'?24:88)));
            all('.botanical svg',slide).forEach((el,i)=>move(el,[{transform:'scale(.3) rotate(-17deg)',opacity:0},{transform:'none',opacity:1}],570,i*200));
        }
        if(animate && slide.id==='skaev' && step===2)pulse(find('.hundred i:last-child',slide));
        if(animate && slide.id==='opdeling' && step)all('.split-data>div:nth-child('+step+') i',slide).forEach((el,i)=>enter(el,i*55));
        if(focus[slide.id])matrix(slide,reference.counts,step?focus[slide.id]:[],animate);
        switch(slide.id){
            case 'blade': frames(slide,step,animate);break;
            case 'graensevaerdi': scale(slide,step,animate);break;
            case 'validering': cards(step,animate);break;
            case 'matrix': teachMatrix(slide,step,animate);break;
            case 'regn': matrix(slide,evaluate(.8).counts,[],animate);break;
            case 'taerskel': scoreLab(animate,true);break;
            case 'pris': cost(slide,step,animate);break;
            case 'test': matrix(slide,evaluate(.4,test).counts,[],animate&&step===1);break;
            case 'fem': multi(slide,step,animate);break;
        }
        window.drawPlot(ctx);
        window.drawPixels(ctx);
    };
})();
