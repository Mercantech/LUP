(() => {
    'use strict';
    const {train,labels,move,enter,classify,fmt} = window.flowers;
    const green = '#006d5c', purple = '#5c3892', ink='#123e35';
    const X = x => 94+(x-10)*20, Y = y => 426-y*20;
    const xml = (tag,attrs,children='')=>'<'+tag+' '+attrs+'>'+children+'</'+tag+'>';
    const line = (x,y,a,b,attrs='')=>xml('line',`x1="${x}" y1="${y}" x2="${a}" y2="${b}" ${attrs}`);
    const caption = (x,y,t,attrs='')=>xml('text',`x="${x}" y="${y}" text-anchor="middle" ${attrs}`,t);
    const star = (x,y)=>xml('g',`transform="translate(${x} ${y})"`,
        '<path class="star" d="M0 -23 6 -7 23 -6 10 5 14 21 0 12 -14 21 -10 5 -23 -6 -6 -7Z" stroke-linejoin="round" fill="#ffca42" stroke="#573d03" stroke-width="3"/>');
    function axes(zoom) {
        let grid='<rect x="94" y="26" width="600" height="400" fill="#fffdf7" opacity=".14"/>';
        const [left,bottom,delta]=zoom?[20,6,1]:[10,0,5];
        const spacing=zoom?200/3:100;
        for(let i=0;i<=(zoom?9:6);i++){
            const x=94+i*spacing;
            grid+=line(x,426,x,26,'stroke="#24503b35"')+caption(x,458,left+i*delta);
        }
        for(let i=0;i<=(zoom?6:4);i++){
            const y=426-i*spacing;
            grid+=line(94,y,694,y,'stroke="#24503b35"')+caption(62,y+8,bottom+i*delta);
        }
        return grid+'<path d="M94 26 V426 H694" fill="none" stroke="#426154" stroke-width="3"/>'+
            caption(394,492,'Længde (mm)')+caption(0,0,'Bredde (mm)','transform="translate(24 226) rotate(-90)"');
    }
    function marker(x,y,id,label,dim) {
        const glyph=label===0 ? '<circle r="19" fill="'+green+'"/>' :
            '<path d="M0 -24 L23 17 Q24 20 20 20 H-20 Q-24 20 -23 17Z" fill="'+purple+'"/>';
        return xml('g',`transform="translate(${X(x)} ${Y(y)})" opacity="${dim?.22:1}"`,
            xml('g','class="marker"',glyph+caption(0,label===0?7:13,id,'fill="white" font-size="19" font-weight="bold"')));
    }

    // Sample the same classifier at each cell centre. The bitmap stays fixed as the query moves.
    const fields = new Map();
    function region(canvas,k) {
        canvas.hidden = !k;
        if(!k) return;
        const w=150,h=100;
        if(canvas.dataset.k===String(k)) return;
        canvas.width=w; canvas.height=h; canvas.dataset.k=String(k);
        const ctx=canvas.getContext('2d');
        if(!fields.has(k)) {
            const image=ctx.createImageData(w,h);
            for(let y=0;y<h;y++) for(let x=0;x<w;x++){
                const tulip=classify([10+(x+.5)/5,20-(y+.5)/5],k).score>=.5;
                image.data.set(tulip?[213,197,245,255]:[164,226,194,255],4*(y*w+x));
            }
            fields.set(k,image);
        }
        ctx.putImageData(fields.get(k),0,0);
    }
    function plot(host,step,animate,query=[25,9],k=5,show=false) {
        const mode=host.dataset.chart;
        const [x,y]=query;
        if(!host.firstChild) host.innerHTML='<canvas aria-hidden="true"></canvas><svg viewBox="0 0 730 500" role="img"></svg>';
        const svg=host.querySelector('svg'), canvas=host.querySelector('canvas');
        if(mode==='regions') { show=step>0; k=step===1?1:5; }
        if(mode==='nearest') k=[0,1,3,5][step];
        region(canvas,show?k:0);
        const hasVotes=mode==='nearest'||mode==='lab';
        const {neighbours,votes} = classify(query,k);
        let content=axes(mode==='distance');
        const guide='stroke="#a6481b" stroke-dasharray="8 5" stroke-width="4" class="guide"';
        if(mode==='point' && step<3){
            if(step>=1) content+=line(X(10),Y(0),X(23),Y(0),guide)+caption(X(23),Y(0)-15,'23','fill="#a6481b"');
            if(step>=2) content+=line(X(23),Y(0),X(23),Y(7),guide)+line(X(23),Y(7),X(10),Y(7),guide)+
                caption(63,Y(7)+6,'7','fill="#a6481b"')+marker(23,7,5,0,false);
        } else if(mode==='distance') {
            // Zoom both axes equally so the geometry still gives the true distance.
            const X=x=>94+(x-20)*200/3, Y=y=>426-(y-6)*200/3;
            if(step>=1) content+=line(X(25),Y(9),X(26),Y(9),guide)+line(X(26),Y(9),X(26),Y(11),guide)+
                caption(X(25.5),Y(9)+32,'1 mm')+caption(X(26)+52,Y(10)+8,'2 mm');
            if(step>=2) content+=line(X(25),Y(9),X(26),Y(11),'stroke-width="5" stroke="#42376a" class="guide"');
            if(step>=3) content+=line(X(25),Y(9),X(23),Y(7),'stroke-width="5" stroke="#42376a" class="guide"');
            content+=caption(X(25)-20,Y(9)-18,'A')+caption(X(26)+10,Y(11)-20,'6');
            if(step>=3) content+=caption(X(23)-17,Y(7)+23,'5');
            for(const [a,b] of [[26,11],...(step>=3?[[23,7]]:[])])
                content+=xml('circle',`cx="${X(a)}" cy="${Y(b)}" r="6" fill="${green}"`);
            content+=xml('circle',`cx="${X(25)}" cy="${Y(9)}" r="7" fill="#b55014"`);
        } else {
            if(hasVotes) for(const {a,b} of neighbours)
                content+=line(X(x),Y(y),X(a),Y(b),'stroke="#14291c" stroke-width="4" stroke-dasharray="8 4" class="guide"');
            train.forEach(([a,b,label],i)=>{
                const dim=hasVotes && k && !neighbours.some(n=>n.id===i+1);
                content+=marker(a,b,i+1,label,dim);
            });
            if(hasVotes||mode==='regions')content+=star(X(x),Y(y));
        }
        svg.innerHTML=content;
        svg.setAttribute('aria-label',hasVotes ? 'Punkt ('+x+', '+y+') med '+k+' naboer, heraf '+votes+' tulipaner.' :
            'Kronbladenes længde og bredde i millimeter. Cirkler er margueritter. Trekanter er tulipaner.');
        if(animate){
            if(show) move(canvas,[{clipPath:'inset(0 100% 0 0)'},{clipPath:'inset(0)'}],890);
            svg.querySelectorAll('.guide').forEach((el,i)=>{
                const d=el.getTotalLength();
                move(el,[{strokeDasharray:d+' '+d,strokeDashoffset:d},{strokeDasharray:d+' '+d,strokeDashoffset:0}],440,i*95);
            });
            if(!step||mode==='point') svg.querySelectorAll('.marker').forEach((el,i)=>
                move(el,[{transform:'scale(0)'},{transform:'scale(1.13)'},{transform:'scale(1)'}],400,i*48));
        }
        if(!hasVotes) return;
        const section=host.closest('section'), list=section.querySelector('.neighbours');
        list.innerHTML=neighbours.map(n=>`<span class="${n.label?'tulip':'daisy'}">${n.label?'▲':'●'} ${n.id}</span>`).join('');
        if(animate) [...list.children].forEach((node,i)=>enter(node,130+i*100));
        section.querySelector('.verdict').textContent=k ? votes+' af '+k+' stemmer på tulipan. Gæt: '+labels[Number(votes>k/2)]+'.' : 'Hvem er tættest på A?';
    }

    const lab=document.querySelector('#din-model'), rack=lab.querySelector('.plot');
    const horizontal=lab.querySelector('#length'),vertical=lab.querySelector('#width');
    let k=5, show=false;
    function update(animate) {
        const x=+horizontal.value,y=+vertical.value;
        lab.querySelector('#x-val').textContent=x+' mm';
        lab.querySelector('#y-val').textContent=y+' mm';
        lab.querySelectorAll('button[data-k]').forEach(node=>node.setAttribute('aria-pressed',String(+node.dataset.k===k)));
        lab.querySelector('.boundary').textContent=show?'Skjul grænse':'Vis grænse';
        plot(rack,0,animate,[x,y],k,show);
    }
    for(const input of [horizontal,vertical])input.oninput=()=>update(false);
    lab.querySelectorAll('button[data-k]').forEach(button=>button.onclick=()=>{k=+button.dataset.k;update(true)});
    lab.querySelector('.boundary').onclick=()=>{show=!show;update(true)};
    lab.querySelector('.reset').onclick=()=>{horizontal.value=25;vertical.value=9;k=5;show=false;update(true)};
    function drag(e) {
        const rect=rack.querySelector('svg').getBoundingClientRect();
        horizontal.value=Math.round(10+((e.clientX-rect.left)*730/rect.width-94)/20);
        vertical.value=Math.round((426-(e.clientY-rect.top)*500/rect.height)/20);
        update(false);
    }
    rack.onpointerdown=e=>{ if(e.button===0){rack.setPointerCapture(e.pointerId);drag(e)} };
    rack.onpointermove=e=>{ if(rack.hasPointerCapture(e.pointerId)) drag(e) };

    // The illustrations label the two classes. Training uses the numeric rows only.
    for(const node of document.querySelectorAll('.botanical')){
        const tulip=node.dataset.flower==='tulip';
        let blossom='';
        if(tulip) blossom='<path d="M68 57Q147 103 163 18Q178 70 241 56Q245 187 154 203Q53 198 68 57Z" fill="#aa3453"/>'+
            '<path d="M65 36Q178 115 158 203Q56 185 65 36Z" fill="#eb744f"/>'+
            '<path d="M240 34Q219 57 170 93Q114 132 140 201Q249 209 240 34Z" fill="#dc4a50"/>'+
            '<path d="M152 192Q154 140 196 98" fill="none" stroke="#ff9a66" stroke-width="5"/>';
        else {
            for(let i=0;i<16;i++) blossom+=xml('ellipse',`cx="150" cy="61" rx="17" ry="64" fill="#fffdf0" stroke="#c7b784" stroke-width="2" transform="rotate(${i*22.5} 150 120)"`);
            blossom+='<circle cx="150" cy="120" r="41" fill="#f3b536" stroke="#ce811b" stroke-width="4"/>';
            for(let i=1;i<=38;i++)blossom+=xml('circle',`cx="${150+5.5*Math.sqrt(i)*Math.cos(i*2.4)}" cy="${120+5.5*Math.sqrt(i)*Math.sin(i*2.4)}" r="3" fill="#ae6619"`);
        }
        node.innerHTML='<svg viewBox="0 -15 300 365" aria-hidden="true"><path d="M150 337Q142 275 154 138" stroke="#27634e" stroke-width="11" fill="none"/>'+
            '<path d="M150 327Q66 324 42 225Q126 241 150 327Z" fill="#488958"/><path d="M150 300Q165 218 257 194Q230 284 150 300Z" fill="#246544"/>'+blossom+'</svg>';
    }
    document.querySelector('.measure').innerHTML=`<svg viewBox="0 0 660 330" role="img" aria-label="Kronblad på 25 gange 9 millimeter">
        <path d="M69 163C136 139 267 37 442 76C573 103 559 220 438 239C265 267 138 189 69 163Z" fill="#ffcc75" stroke="#b9631e" stroke-width="4"/>
        <path d="M72 163Q224 126 462 143 M72 163Q194 162 481 171 M72 163Q234 206 426 199" fill="none" stroke="#ce7028" stroke-width="3"/>
        <g data-from="1"><path d="M69 267v28m0-14h464m0-14v28" stroke="${ink}" stroke-width="4"/>${caption(301,322,'25 mm')}</g>
        <g data-from="2"><path d="M555 70h28m-14 0v173m-14 0h28" stroke="${ink}" stroke-width="4"/>${caption(0,0,'9 mm','transform="translate(609 157) rotate(-90)"')}</g>
    </svg>`;
    window.drawPlot=({slide,step,animate})=>{
        const host=slide.querySelector('.plot');
        if(!host)return;
        if(host===rack)update(animate);
        else plot(host,step,animate);
    };
})();
