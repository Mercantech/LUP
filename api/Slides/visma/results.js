'use strict';
// Only rounded, aggregate test measures belong in this teaching deck.
// Report figures 1 and 2: accuracy, recall, precision and F1 for churn.
// The notebooks below used different test selections. Never pool their scores.
window.createVismaResults = ({find, all, svg, txt, dot, line, rect, enter, move, pressed, green, rust, pale, peach}) => {
    const report = [
        {name:'Random Forest', scores:[88.24,82.62,90.40,86.33], cells:{tn:92.84,fp:7.16,fn:17.38,tp:82.62}},
        {name:'XGBoost', scores:[88.54,82.45,91.21,86.61], cells:{tn:93.51,fp:6.49,fn:17.55,tp:82.45}}
    ];
    // Each pair is ordered Random Forest, XGBoost. Values are from the saved evaluation outputs.
    const notebooks = [
        {name:'A', accuracy:[88.35,88.50], auc:[0.9509,0.9512]},
        {name:'B', accuracy:[85.54,86.66], auc:[0.9277,0.9369]},
        {name:'C', accuracy:[84.91,86.76], auc:[0.9318,0.9388]}
    ];
    const format = (n,places=2)=>n.toFixed(places).replace('.',',');
    const pct = n=>format(n)+' %';
    const zoom=find('#zoomScale');
    let magnified=false;
    function comparison(step,play) {
        const [low,high]=magnified?[80,95]:[0,100];
        const ticks=magnified?[80,85,90,95]:[0,25,50,75,100];
        const x=v=>44+(v-low)/(high-low)*808;
        const scores=report.map(model=>model.scores[step]);
        let art=txt(44,37,magnified?'Udsnit · 80–95 %':'Hele skalaen · 0–100 %','','start');
        ticks.forEach(v=>art+=line(x(v),79,x(v),304,'#547373')+txt(x(v),342,v+' %'));
        report.forEach((model,i)=>{
            const y=114+i*126;
            art+=txt(59,y-8,model.name,'','start')+txt(836,y-8,pct(scores[i]),'big','end');
            art+=rect(44,y+10,808,42,'#335956')+
                rect(44,y+10,x(scores[i])-44,42,i?'var(--orange)':'var(--lime)','class="measure"');
        });
        const lead=report[Number(scores[1]>scores[0])].name+' fører med '+format(Math.abs(scores[1]-scores[0]))+' procentpoint';
        art+=txt(450,411,lead,'lead');
        svg('comparison',900,433,report.map((m,i)=>m.name+' '+pct(scores[i])).join('. ')+'. '+lead,art);
        pressed(zoom,magnified);
        zoom.textContent=magnified?'Vis hele skalaen':'Forstør forskellen';
        if(play) all('#comparison .measure').forEach((el,i)=>{
            el.style.transformOrigin='44px 0';
            move(el,[{transform:'scaleX(0)'},{transform:'none'}],730,i*125);
        });
    }
    zoom.onclick=()=>{magnified=!magnified;comparison(+find('#resultater').dataset.step,true);};

    const meanings = {
        fp:['Falsk alarm','aktive','blev fejlagtigt markeret som stoppet'],
        fn:['Overset frafald','stoppede','blev fejlagtigt vurderet som aktive'],
        tn:['Korrekt aktiv','aktive','blev genkendt som aktive'],
        tp:['Fundet frafald','stoppede','blev genkendt som stoppet']
    };
    let cell='fn';
    function matrix(step,play) {
        const current=report[step], other=report[1-step];
        for (const b of all('[data-cell]')) {
            const key=b.dataset.cell;
            pressed(b,key===cell);
            b.innerHTML='<strong>'+pct(current.cells[key])+'</strong>'+meanings[key][0];
            if(play) enter(find('strong',b),0,11);
        }
        const [name,actual,prediction]=meanings[cell];
        find('#cellTitle').textContent=name;
        find('#cellText').textContent=pct(current.cells[cell])+' af de '+actual+' '+prediction+' af '+current.name+'.';
        find('#cellCompare').textContent='Hos '+other.name+' var det '+pct(other.cells[cell])+'.';
    }
    all('[data-cell]').forEach(button=>button.onclick=()=>{
        cell=button.dataset.cell;
        matrix(+find('#testmatrix').dataset.step,false);
        enter(find('#cellCompare'),0,8);
    });

    const cost=find('#cost');
    function tradeoff(step,play) {
        const price=Number(cost.value);
        const title=price===5?'Samme fejlpris':price<5?'XGBoost koster mindst':'Random Forest koster mindst';
        let art=txt(24,52,'Sparede falske alarmer med XGBoost','','start');
        for(let i=0;i<5;i++) {
            art+=rect(26+i*83,87,74,77,green,'class="unit"')+txt(63+i*83,137,'1','light');
        }
        art+=txt(856,139,'5 point','big teal','end')+
            txt(24,243,'Ekstra overset frafald med XGBoost','','start');
        if(step) {
            for(let i=0;i<price;i++) art+=rect(26+i*83,271,74,77,rust,'class="unit"')+txt(63+i*83,321,'1','light');
            const diff=price-5;
            art+=txt(26,422,'Forskel i fejlpris','', 'start')+txt(858,422,diff===0?'0 point':Math.abs(diff)+' point '+(diff>0?'dyrere':'billigere'),'big','end');
        } else {
            art+=rect(26,271,74,77,rust)+txt(63,321,'?','light')+txt(856,322,'Hvad koster det?','big','end');
        }
        svg('tradeoff',900,464,step?'Fem sparede point mod '+price+' ekstra. '+title:'Fem sparede falske alarmer mod ét ekstra overset frafald.',art);
        find('#fejlpris output').textContent=price+' point';
        find('#preference').textContent=title;
        find('#costAnswer').textContent=price===5?'Fem sparede point opvejer præcis de fem ekstra.':price<5?
            'Besparelsen ved færre alarmer er størst.':'Det oversete frafald vejer tungere end besparelsen.';
        all('[data-cost]').forEach(b=>pressed(b,+b.dataset.cost===price));
        if(play) all('#tradeoff .unit').forEach((el,i)=>enter(el,i*37));
    }
    cost.oninput=()=>tradeoff(1,false);
    all('[data-cost]').forEach(b=>b.onclick=()=>{cost.value=b.dataset.cost;tradeoff(1,true);});

    function runs(step,play) {
        const metric=step?'auc':'accuracy', low=step ? .92 : 84, high=step ? .96 : 90;
        const label=v=>step?format(v,4):pct(v);
        const x=v=>107+(v-low)/(high-low)*730;
        let art=dot(112,29,12,green)+txt(138,37,'Random Forest','','start')+
            dot(461,29,12,rust)+txt(487,37,'XGBoost','','start');
        const text=[];
        notebooks.forEach((run,i)=>{
            const [rf,xgb]=run[metric], y=123+i*113;
            text.push(run.name+' · '+label(rf)+' mod '+label(xgb));
            art+=txt(29,y+11,run.name,'big')+line(107,y,837,y)+
                '<g class="run">'+line(x(rf),y-13,x(xgb),y+13,'#839c8a',5)+
                dot(x(rf),y-13,12,green)+txt(x(rf),y-35,label(rf),'teal')+
                dot(x(xgb),y+13,12,rust)+txt(x(xgb),y+55,label(xgb),'accent')+'</g>';
        });
        art+=txt(450,456,'Udsnit af skalaen · '+(step?'0,92–0,96':'84–90 %'));
        svg('runs',900,471,'Random Forest mod XGBoost. '+text.join('. '),art);
        if(play) all('#runs .run').forEach((el,i)=>enter(el,i*176,14));
    }
    return {resultater:comparison,testmatrix:matrix,fejlpris:tradeoff,koersler:runs};
};
