'use strict';
// Diagrams use the same ten invented customers as the classroom calculator.
window.createTreeLab = ({find, all, svg, txt, dot, line, rect, enter, move, pressed, row, rows, green, rust, pale, peach}) => {
    const {rate, gini, split, forest, boost} = window.vismaTrees;
    const ink = 'var(--ink)', paper = 'var(--paper)', muted = 'var(--rule)', lime = 'var(--lime)';
    const number = (v, places=1) => v.toFixed(places).replace('.',',').replace('-','−');
    const pct = (v, places=1) => number(100*v,places)+' %';
    const signed = n => (n>0?'+':'')+number(n,2);
    const labels = {logins:'Login',clicks:'Klik',tickets:'Sager'};
    const question = t => labels[t.field]+' < '+number(t.cut)+'?';
    const box = (x,y,w,h,fill,label,cls='') => rect(x-w/2,y,w,h,fill) + txt(x,y+h/2+9,label,cls);
    const group = (name,items) => '<g class="'+name+'">'+items+'</g>';
    function show(id, title, art, play) {
        svg(id,900,466,title,art);
        if (!play) return;
        all('#'+id+' .appear').forEach((el,i) => enter(el,Math.min(i*73,480),13));
        all('#'+id+' .trace').forEach((el,i) => {
            const len=el.getTotalLength();
            move(el,[{strokeDasharray:len,strokeDashoffset:len},{strokeDasharray:len,strokeDashoffset:0}],490,i*210);
        });
    }
    function token(r,x,y,size=23) {
        return dot(x,y,size,r.churn?rust:green,'stroke="white" stroke-width="2"')+txt(x,y+8,r.id,'light');
    }
    const cards = (data,cx,y,gap=55) => data.map((r,i) => token(r,cx+(i-(data.length-1)/2)*gap,y)).join('');
    const probes = {};
    function sample(id) {
        const r = row(probes[id]);
        const host = find('#'+id);
        all('[data-case]',host).forEach(b=>pressed(b,b.dataset.case===r.id));
        find('.probeFacts',host).textContent=r.logins+' login · '+r.clicks+' klik · '+r.tickets+' sager';
        return r;
    }

    // Fixed teaching tree. The split search below shows why a fitted tree may differ.
    const leafIndex = r => r.logins<6 ? (r.clicks<40 ? 0 : 1) : (r.clicks<50 ? 2 : 3);
    const leaves = [0,1,2,3].map(i=>rows.filter(r=>leafIndex(r)===i));
    function route(step,play) {
        const r=sample('beslutningstrae'), leaf=leafIndex(r), side=Math.floor(leaf/2);
        let art='';
        const branch = (x,y,x2,y2,active) => {
            const points = 'M'+x+' '+y+' V'+((y+y2)/2)+' H'+x2+' V'+y2;
            return '<path d="'+points+'" fill="none" stroke="'+(active?green:muted)+'" stroke-width="'+(active?8:4)+'" class="'+(active?'trace':'')+'"/>';
        };
        [225,675].forEach((x,i) => {
            const lit=step>=1 && side===i;
            art+=branch(450,83,x,177,lit)+txt(x,119,i?'Nej':'Ja',lit?'teal':'');
            for(let k=0;k<2;k++){
                const index=i*2+k, lx=x+(k?110:-110), chosen=step>=2 && leaf===index;
                const band=leaves[index], positive=rate(band)===1;
                art+=branch(x,240,lx,339,chosen) + txt(lx,278,k?'Nej':'Ja',chosen?'teal':'');
                art+=group('appear',rect(lx-99,339,198,103,step===3 ? (positive?peach:pale) : '#e5e9df',
                    chosen?'stroke="'+ink+'" stroke-width="4"':'') + txt(lx,382,step===3 ? (positive?'Stoppet':'Aktiv') : 'Blad '+(index+1))+
                    txt(lx,420,step===3 ? band.map(c=>c.id).join(' · ') : '?',positive && step===3?'accent':'teal'));
            }
            art+=box(x,177,283,63,lit?green:pale,'Klik < '+(i?50:40)+'?',lit?'light':'');
        });
        art+=box(450,14,310,69,ink,'Login < 6?','light');
        const px=[331,225+450*side,115+220*leaf,115+220*leaf][step];
        const py=[47,177,339,339][step];
        art+=group('marker',dot(px,py,22,lime,'stroke="'+green+'" stroke-width="3"')+txt(px,py+8,r.id));
        const count=leaves[leaf].length;
        find('#leafVerdict').textContent='Kunde '+r.id +(count===1?' står alene i bladet.':' ender sammen med '+(count-1)+' andre.')+
            ' I bladet er '+(rate(leaves[leaf]) ? 'alle stoppet.' : 'alle aktive.')+' Det er træets gæt.';
        show('routeTree','Kunde '+r.id+' i et beslutningstræ med to niveauer af spørgsmål.',art,play);
        if(play && (step===1 || step===2)) {
            const dx=(step===1?450:225+450*side)-px, dy=(step===1?83:240)-py;
            const offset=(x,y)=>({transform:'translate('+x+'px,'+y+'px)'});
            move(find('#routeTree .marker'),[offset(dx,dy),offset(dx,dy/2),offset(0,dy/2),offset(0,0)],860);
        }
    }

    const cuts=[6,40,2], cutSlider=find('#cutValue');
    const fields=['logins','clicks','tickets'];
    function division(step,play) {
        const field=fields[step], low=[3,11,1][step], high=[18,90,3][step], cut=cuts[step];
        Object.assign(cutSlider,{min:low,max:high,value:cut});
        find('#cutReadout').textContent=cut;
        const {left,right,impurity}=split(rows,field,cut);
        const ordered=rows.toSorted((a,b)=>a[field]-b[field]);
        const point=i=>63+86*i;
        const wall=point(left.length)-43;
        let art=txt(19,35,labels[field]+' · sorteret fra færrest til flest','','start');
        art+=rect(20,66,wall-20,123,'#d7eae3')+rect(wall,66,880-wall,123,'#e6e3f3')+line(wall,52,wall,205,ink,5);
        ordered.forEach((v,i)=>{art+=group('appear',token(v,point(i),106,28)+txt(point(i),169,v[field]));});
        [left,right].forEach((band,i)=>{
            const x=223+i*453;
            art+=txt(x,251,i?'Nej · '+cut+' eller flere':'Ja · under '+cut);
            const w=375, stop=rate(band)*w;
            art+=rect(x-w/2,277,w,45,green)+rect(x-w/2,277,stop,45,rust);
            art+=txt(x,372,band.filter(v=>v.churn).length+' af '+band.length+' stoppet','big');
            art+=txt(x,425,pct(rate(band))+' i gruppen');
        });
        find('#cutResult').textContent=impurity===0 ? 'Fuld adskillelse på øvedata. Begge grupper har kun ét udfald.' :
            'Gini efter delingen · '+number(impurity,3)+'. Prøv at gøre tallet mindre.';
        show('division',labels[field]+' under '+cut+' deler de ti kunder i grupper på '+left.length+' og '+right.length,art,play);
    }
    cutSlider.oninput=()=>{
        const step=+find('#deling').dataset.step;
        cuts[step]=+cutSlider.value;
        division(step,false);
    };
    find('[data-best]').onclick=()=>{
        const step=+find('#deling').dataset.step;
        const options=rows.map(r=>r[fields[step]]).filter(v=>v>=+cutSlider.min);
        cuts[step]=options.sort((a,b)=>split(rows,fields[step],a).impurity-split(rows,fields[step],b).impurity)[0];
        division(step,true);
    };
    function purity(step,play) {
        const part = split(rows,step===3?'clicks':'logins',[0,6,4,40][step]);
        const groups=step?[part.left,part.right]:[rows];
        let art='';
        groups.forEach((band,i)=>{
            const y=43+i*134;
            art+=group('appear',txt(20,y,step?(i?'Nej':'Ja'):'Alle','','start') +
                cards(band,370,y-6,51) + txt(876,y,'Gini '+number(gini(band),3),'','end')+
                rect(20,y+35,846,26,'#dbe4db')+rect(20,y+35,gini(band)*1692,26,green));
        });
        if(step)art+=txt(450,309,groups.map(a=>number(a.length/10)+' × '+number(gini(a),3)).join('  +  '));
        const score=step?part.impurity:gini(rows);
        art+=group('appear',box(450,343,850,98,pale,(step?'Vægtet Gini ≈ ':'Gini ved roden = ')+number(score,3),'big'));
        show('purity','Orange stoppede og grønne aktive. Gini '+number(score,3),art,play);
    }
    function surface(step,play) {
        const x=v=>80+38*v,y=v=>397-3.63*v;
        const area=(x1,y1,x2,y2)=>rect(x(x1),y(y2),x(x2)-x(x1),y(y1)-y(y2),peach);
        let art=rect(x(0),y(100),760,363,pale);
        if(step) art+=area(0,0,6,step>=2?40:100)+line(x(6),y(0),x(6),y(100),ink,4);
        if(step>=2) art+=area(6,0,20,50)+line(x(0),y(40),x(6),y(40),ink,4)+line(x(6),y(50),x(20),y(50),ink,4);
        art+=txt(39,31,'Klik')+txt(866,455,'Login','','end');
        [0,20,40,50,80].forEach(v=>art+=txt(44,y(v)+8,v));
        [0,3,6,9,12,15,18].forEach(v=>art+=txt(x(v),435,v));
        const marked=step===3?[...rows,{id:'K',logins:11,clicks:45,churn:false}]:rows;
        marked.forEach(r=>{
            const guess=step===0?false:step===1?r.logins<6:rate(leaves[leafIndex(r)])>0.5;
            const px=x(r.logins),py=y(r.clicks);
            if(guess!==r.churn)art+=dot(px,py,26,'none','stroke="'+ink+'" stroke-width="3"');
            art+=group('appear',token(r,px,py,19));
        });
        show('surface','På øvedata har træet '+[6,8,10,10][step]+' rigtige ud af 10.'+(step===3?' Den nye kunde K er en fejl.':''),art,play);
    }
    function sampling(step,play) {
        const tree=forest(rows[0])[step];
        const repeats=rows.filter(r=>tree.draw.filter(id=>id===r.id).length>1);
        const absent=rows.filter(r=>!tree.draw.includes(r.id));
        const x=i=>76+83*i;
        let art=txt(36,37,'Ti mulige øvekunder','','start');
        tree.draw.forEach((v,i)=>{art+=line(x(rows.indexOf(row(v))),103,x(i),246,muted,3);});
        rows.forEach((r,i)=>{
            art+=token(r,x(i),91,29);
            if(absent.includes(r))art+=line(x(i)-27,114,x(i)+27,68,ink,4);
        });
        tree.draw.forEach((v,i)=>{
            const r=row(v);
            art+=group('chip',(repeats.includes(r)?dot(x(i),257,36,lime):'')+token(r,x(i),257,28));
        });
        art+=txt(36,335,'Udtræk til træ '+(step+1)+' · '+new Set(tree.draw).size+' forskellige kunder','','start') +
            box(450,368,832,78,pale,'Mulige spørgsmål om '+tree.fields.map(f=>labels[f].toLowerCase()).join(' og '));
        find('#drawDetail').textContent='Gentaget · '+repeats.map(r=>r.id).join(', ')+'. Udeladt · '+absent.map(r=>r.id).join(', ')+'.';
        show('sampling','Udtræk '+tree.draw.join(' ')+'. Valg mellem '+tree.fields.map(f=>labels[f]).join(' og '),art,play);
        if(play) all('#sampling .chip').forEach((el,i)=>{
            const dx=x(rows.indexOf(row(tree.draw[i])))-x(i);
            move(el,[{transform:'translate('+dx+'px,-166px)'},{transform:'none'}],640,i*49);
        });
    }

    function grove(step,play){
        const r=sample('skov'), trees=forest(r);
        const probs=trees.map(t=>t.probability);
        const avg=probs.reduce((a,b)=>a+b)/trees.length;
        let art='';
        trees.forEach((t,i)=>{
            const x=150+i*300, left=r[t.field]<t.cut;
            art+=group('appear',txt(x,36,'Træ '+(i+1)) + box(x,59,266,61,ink,question(t),'light'));
            [t.left,t.right].forEach((band,k)=>{
                const px=x+(k?68:-68), selected=left===(k===0);
                const frac=band.filter(v=>v.churn).length+' / '+band.length;
                art+=line(x,120,px,194,selected?green:muted,selected?6:3)+
                    txt(px,153,k?'Nej':'Ja',selected?'teal':'')+
                    box(px,198,121,58,selected?green:pale,step?frac:'?',selected?'light':'');
            });
            if(step>0)art+=group('appear',txt(x,314,pct(t.probability,0),'big'));
            if(step===2)art+=line(x,329,450,382,green,4);
        });
        if(step===2)art+=group('appear',box(450,375,430,77,lime,'Skoven · '+pct(avg),'big'));
        find('#forestMath').textContent='('+probs.map(p=>pct(p,0)).join(' + ')+') ÷ 3 ≈ '+pct(avg)+' i risiko for kunde '+r.id+'.';
        show('grove','Kunde '+r.id+'. '+(step===2 ? find('#forestMath').textContent : 'Tre træer vælger et blad hver.'),art,play);
    }

    function corrections(step,play) {
        const sorted=rows.toSorted((a,b)=>a.clicks-b.clicks);
        let art=txt(25,34,'Kundernes klik pr. måned','','start');
        if(step===2) art+=rect(15,62,343,328,peach)+rect(369,62,516,328,pale)+line(363,59,363,393,ink,4);
        sorted.forEach((r,i)=>{
            const x=63+86*i;
            art+=txt(x,106,r.clicks)+token(r,x,165,29);
            art+=step===0 ? txt(x,264,'50 %') :
                group('appear',txt(x,248,r.churn?'−0,5':'+0,5',r.churn?'accent':'teal')+
                txt(x,337,r.churn?'↑':'↓','big'));
        });
        if(step===2) art+=txt(180,437,'Hæv risikoen','accent')+txt(622,437,'Sænk risikoen','teal');
        else art+=txt(450,425,step?'Pilene viser, hvilken vej buddet skal flyttes.':'Orange · stoppet      Grøn · aktiv');
        show('corrections','Fire stoppede og seks aktive på hver sin side af 37,5 klik.',art,play);
    }
    function leafMath(step,play){
        const t=boost(row('A'))[0];
        let art='';
        t.left.forEach((r,i)=>{
            const x=130+213*i;
            art+=token(r,x,51,30)+txt(x,128,'−0,5','big');
            if(step>0)art+=group('appear',txt(x,194,'0,25','big teal'));
            art+=line(x,step?220:158,450,275,muted,3);
        });
        const formula=['Gradient i alt    −2','Krumning i alt    1','−(−2) ÷ (1 + 1) = +1','0,5 × (+1) = +0,5'][step];
        art+=group('appear',box(450,261,698,94,ink,formula,'big light'));
        art+=txt(450,420,['Fire gange −0,5','Krumning pr. række · p × (1 − p)','Vægt = −gradient i alt ÷ (krumning i alt + lambda)','Ændring = læringsrate × vægt'][step]);
        show('leafMath',formula,art,play);
    }
    function boostPath(step,play){
        const r=sample('boost');
        const levels=[{margin:0,probability:0.5},...boost(r)];
        const t=levels[step];
        let art=txt(15,34,'Spørgsmål','','start')+txt(485,34,'Skridt')+txt(655,34,'Rå score')+txt(823,34,'Risiko');
        levels.slice(0,step+1).forEach((v,i)=>{
            const y=55+i*76;
            art+=group('appear',rect(8,y,885,63,i===step?lime:pale)+
                txt(29,y+41,i?question(v)+'  '+(r[v.field]<v.cut?'Ja':'Nej'):'Før første træ','','start')+
                txt(485,y+41,i?signed(v.delta):'–')+txt(655,y+41,number(v.margin,2))+txt(823,y+41,pct(v.probability,2)));
        });
        art+=line(58,406,842,406,muted,12)+line(58,406,58+784*t.probability,406,green,12)
            +dot(58+784*t.probability,406,15,green)+txt(58,453,'0 %')+txt(450,453,'50 %')+txt(842,453,'100 %');
        find('#boostTitle').textContent=step?'Efter træ '+step:'Start ved nul';
        find('#boostMath').textContent=step ?
            'Træet lægger '+signed(t.delta)+' til den rå score. S-kurven omregner den nye score til '+pct(t.probability,2)+' i risiko.' :
            'Vi lægger træernes skridt sammen på en rå skala. En S-formet kurve, kaldet sigmoid, omsætter nul til 50 % risiko.';
        show('boostPath','Kunde '+r.id+' efter '+step+' træer. Risiko '+pct(t.probability,2),art,play);
        if(play && step)move(find('#boostPath circle'),[{transform:'translateX('+784*(levels[step-1].probability-t.probability)+'px)'},{transform:'none'}],690);
    }
    const rawInput=find('#rawScore');
    function sigmoidPlot(step,play) {
        const raw=Number(rawInput.value);
        const probability=v=>1/(1+Math.exp(-v));
        const x=v=>464+96*v, y=v=>394-330*probability(v);
        let art=txt(30,34,'Risiko for frafald','','start');
        for(const v of [0,.25,.5,.75,1]) {
            const lineY=394-330*v;
            art+=line(80,lineY,848,lineY)+txt(71,lineY+9,pct(v,0),'','end');
        }
        for(const v of [-4,-2,0,2,4]) art+=txt(x(v),435,number(v,0));
        const points=Array.from({length:161},(_,i)=>i/20-4).map(n=>x(n)+','+y(n)).join(' ');
        art+='<polyline class="trace" points="'+points+'" fill="none" stroke="'+green+'" stroke-width="8"/>';
        art+=line(x(raw),394,x(raw),y(raw),rust,4)+line(80,y(raw),x(raw),y(raw),rust,4)+dot(x(raw),y(raw),14,rust);
        const label=pct(probability(raw),2);
        art+=box(raw>0?x(raw)-127:x(raw)+127,y(raw)-31,183,60,ink,label,'light');
        find('#sigmoid output').textContent=number(raw,1);
        all('[data-raw]').forEach(b=>pressed(b,Number(b.dataset.raw)===raw));
        find('#sigmoidReadout').textContent='Rå score '+number(raw,1)+' giver '+label+' i risiko.';
        show('sigmoidPlot',find('#sigmoidReadout').textContent,art,play);
    }
    rawInput.oninput=()=>sigmoidPlot(0,false);
    all('[data-raw]').forEach(b=>b.onclick=()=>{
        rawInput.value=b.dataset.raw;
        sigmoidPlot(0,false);
        enter(find('#sigmoidReadout'),0,8);
    });

    function learning(step,play){
        const eta=[.1,.5,1][step];
        const losses=[Math.log(2),...boost(rows[0],eta).map(t=>t.loss)];
        const x=i=>99+i*233, y=loss=>400-412*loss;
        let art=txt(20,33,'Gennemsnitligt log-tab på træningsdata','','start');
        for(const v of [0,.2,.4,.6,.8])art+=line(77,y(v),876,y(v))+txt(33,y(v)+7,number(v));
        const points=losses.map((loss,i)=>x(i)+','+y(loss)).join(' ');
        art+='<polyline class="trace" points="'+points+'" fill="none" stroke="'+green+'" stroke-width="8"/>';
        losses.forEach((loss,i)=>{
            art+=group('appear',dot(x(i),y(loss),13,green)+txt(x(i),y(loss)-22,number(loss,3))+txt(x(i),451,i?'Træ '+i:'Start'));
        });
        find('#learningTitle').textContent='Læringsrate '+number(eta);
        find('#lossText').textContent='Vi bruger '+pct(eta,0)+' af hvert skridt. Efter tre træer er tabet faldet fra '+number(losses[0],3)+' til '+number(losses[3],3)+'.';
        show('lossPlot',find('#lossText').textContent,art,play);
    }

    const chapters={beslutningstrae:route,deling:division,gini:purity,dybde:surface,
        stikproever:sampling,skov:grove,gradient:corrections,bladvaegt:leafMath,boost:boostPath,sigmoid:sigmoidPlot,laeringsrate:learning};
    for (const host of all('[data-probe]')) {
        const slide=host.closest('section');
        probes[slide.id]=host.dataset.probe[0];
        for (const id of host.dataset.probe) {
            const b=document.createElement('button');
            b.dataset.case=id;
            b.textContent=id;
            b.setAttribute('aria-label','Kunde '+id);
            b.onclick=()=>{probes[slide.id]=id;chapters[slide.id](+slide.dataset.step,true);};
            host.append(b);
        }
    }
    return chapters;
};
