// Undervisningstavle. Hvert issue har én identitet, men to uafhængige felter.
(() => {
  'use strict';
  const priorities = ['Must','Should','Could','Won’t'];
  const statuses = ['Todo','In progress','Done'];
  const issues = [
    ['Se ledige sæt',7,0],
    ['Reservér og vis reference',9,0],
    ['Blokér dobbeltbooking',5,0],
    ['Test brugerrejsen',3,0],
    ['Send e-mailkvittering',5,1],
    ['Filtrér på udstyrstype',3,1],
    ['QR-opslag',4,2],
    ['Mørk tilstand',4,2],
    ['Særskilt mobilapp',18,3]
  ].map(([title,hours,p],i)=>({id:i+1,title,hours,priority:priorities[p],status:'Todo'}));
  const losses = {
    5:'Gæsten må gemme referencen fra skærmen.',
    6:'Gæsten må læse listen uden filter.',
    7:'Gæsten kan bruge udstyrsnummeret.',
    8:'Gæsten bruger standardtemaet.'
  };
  const make = (name,cls,value) => {
    const el = document.createElement(name);
    if (cls) el.className = cls;
    if (value !== undefined) el.textContent = value;
    return el;
  };
  function animate(el,frames,duration=420,delay=0) {
    el?.animate(frames,{duration,delay,fill:'backwards',easing:'cubic-bezier(.22,.74,.24,1)'});
  }
  function rise(el,delay=0) {
    animate(el,[{opacity:0,transform:'translateY(17px)'},{opacity:1,transform:'none'}],390,delay);
  }
  const tone = p=>'tone'+priorities.indexOf(p);
  const sum = rows=>rows.reduce((n,r)=>n+r.hours,0);
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const stage = document.querySelector('#stage');
  const scale = ()=>stage.getBoundingClientRect().width/1600;

  // Positionerne før og efter hvert klik forbinder det samme kort på tværs af visninger.
  function positions(scene) {
    return new Map([...scene.querySelectorAll('.ticket')].map(el=>[el.dataset.id,el.getBoundingClientRect()]));
  }
  function moveCards(board,old) {
    const factor=scale();
    const cards=[...board.querySelectorAll('.ticket')];
    const rects=cards.map(el=>el.getBoundingClientRect());
    cards.forEach((card,i)=>{
      const start=old.get(card.dataset.id),end=rects[i];
      if (!start) {
        rise(card,i*60);
        return;
      }
      const x=(start.left-end.left)/factor,y=(start.top-end.top)/factor;
      if (Math.abs(x)+Math.abs(y)<1) return;
      card.style.zIndex=Math.abs(x)>100?'4':'2';
      animate(card,[
        {transform:'translate('+x+'px,'+y+'px)'},
        {transform:'translate('+x*.44+'px,'+(y*.44-16)+'px) rotate(-2deg)',offset:.53,boxShadow:'0 14px 28px #0006'},
        {transform:'none'}
      ],Math.abs(x)>100?810:475);
    });
  }
  function ticket(item,byStatus,live,active) {
    const {id,title,priority,hours,status}=item;
    const canMove=live && id>=5 && id<=8;
    const card=make(canMove?'button':'div','ticket'+(active?' focus':''));
    Object.assign(card.dataset,{id,hours,priority,status});
    const line=make('div','card-line');
    line.append(make('i','issue-icon'),make('span','','#'+id),make('strong','',title));
    const meta=make('div','card-meta');
    meta.append(make('b',byStatus?tone(priority):'state',byStatus?priority:status),make('span','',hours+' t'));
    if (canMove) {
      card.type='button';
      const next=priority==='Won’t'?issues[id-1].priority:'Won’t';
      card.draggable=true;
      card.setAttribute('aria-label','Flyt #'+id+' '+title+' til '+next);
      meta.append(make('em','',priority==='Won’t'?'Tag med igen':'Udskyd'));
    }
    card.append(line,meta);
    return card;
  }
  function draw(scene,slide,params,motion) {
    const key=params.stepkey;
    const live=slide.dataset.mode==='lab';
    const byStatus=['todo','doing','done'].includes(key);
    const capacity=live || ['all32','qr','cut'].includes(key)?32:40;
    const delayed=new Set(key==='cut'?[7,8]:key==='qr'?[7]:[]);
    const displayCount=({empty:0,must:4,should:6,could:8})[key]??9;
    const partial=byStatus || key==='back';
    const focus3=partial || key==='focus3';
    const before=positions(scene);
    const nav=make('div','tabs');
    nav.append(make('span','project','Udstyrslån'),make('span','','Plan'),
      make('span',byStatus?'':'selected','Prioritering'),make('span',byStatus?'selected':'','Fremdrift'));
    const summary=make('strong','summary');
    summary.setAttribute('aria-live','polite');
    nav.append(summary);
    const root=make('div','board'+(byStatus?' three':'')+(live?' exercise':''));
    root.dataset.field=byStatus?'Status':'MoSCoW';
    scene.replaceChildren(nav,root);
    let dragId=null;
    const clearDrag=()=>{
      dragId=null;
      root.querySelectorAll('.target,.dragging').forEach(el=>el.classList.remove('target','dragging'));
    };
    function paint(old,play,changed) {
      const current=issues.slice(0,displayCount).filter(t=>!partial || [2,3,4].includes(t.id)).map(t=>{
        const item={...t};
        if (delayed.has(t.id)) item.priority='Won’t';
        if (partial && t.id===2) item.status='Done';
        if (partial && t.id===3) item.status=key==='todo'?'Todo':key==='doing'?'In progress':'Done';
        return item;
      });
      const total=sum(current.filter(t=>t.priority!=='Won’t'));
      root.dataset.planned=total;
      const diff=capacity-total;
      summary.textContent=partial?'Udsnit · 3 issues':total+' / '+capacity+' t'+
        (diff<0?'  ·  '+(-diff)+' t for meget':live && diff>0?'  ·  '+diff+' t fri':'');
      summary.classList.toggle('over',diff<0);
      const fields=byStatus?statuses:priorities;
      const lanes=fields.map((name,i)=>{
        const slots=current.filter(t=>name===(byStatus?t.status:t.priority));
        const lane=make('div','lane tone'+(byStatus?[3,1,2][i]:i));
        lane.dataset.lane=name;
        const top=make('div','colhead');
        top.append(make('i'),make('b','',name),make('small','',String(slots.length)));
        const hours=make('strong','',sum(slots)+' t');
        if(!byStatus) top.append(hours);
        lane.append(top);
        for (const item of slots) lane.append(ticket(item,byStatus,live,
          item.id===changed || (focus3&&item.id===3) || (!changed && (key==='qr'&&item.id===7 || key==='cut'&&item.id===8))));
        if (!slots.length) lane.append(make('p','placeholder',live && i===2?'Ingen Could-kort':'Ingen kort'));
        if(!byStatus && i===3 && !live && !partial && slots.length<4) lane.append(make('p','excluded','Uden for demoen'));
        lane.classList.toggle('dense',slots.length>4);
        return lane;
      });
      root.replaceChildren(...lanes);
      if (play) {
        moveCards(root,old);
        rise(summary);
        if (key==='sum') root.querySelectorAll('.colhead strong').forEach((el,i)=>
          animate(el,[{transform:'scale(1)'},{transform:'scale(1.25)',offset:.5},{transform:'scale(1)'}],460,i*140));
      }
      return diff;
    }
    paint(before,motion);
    if (!live) return;
    const cue=slide.querySelector('.cue:not([hidden])');
    const original=cue.textContent;
    function change(id,keyboard=false) {
      if (!(id in losses)) return;
      root.getAnimations({subtree:true}).forEach(a=>a.finish());
      const rects=positions(root);
      if (delayed.has(id)) delayed.delete(id); else delayed.add(id);
      const diff=paint(rects,!reduced.matches,id);
      const effect=delayed.has(id)?losses[id]:issues[id-1].title+' er med igen.';
      const time=Math.abs(diff)+(Math.abs(diff)===1?' time':' timer');
      const feedback=diff<0?'Find '+time+' mere.':diff>0?
        'Vi har '+time+' fri. Kan vi tage et vigtigt ønske med igen?':'Planen passer præcis. Hvilke ulemper accepterer I?';
      cue.textContent=effect+' '+feedback;
      if (keyboard) root.querySelector('[data-id="'+id+'"]').focus({preventScroll:true});
    }
    const destination=id=>delayed.has(id)?issues[id-1].priority:'Won’t';
    root.addEventListener('click',e=>{
      const card=e.target.closest('button.ticket');
      if (card && dragId===null) change(+card.dataset.id,e.detail===0);
    });
    root.addEventListener('dragstart',e=>{
      const card=e.target.closest('button.ticket');
      if (!card) return;
      dragId=+card.dataset.id;
      e.dataTransfer.setData('text/plain','#'+dragId);
      e.dataTransfer.effectAllowed='move';
      card.classList.add('dragging');
      for (const lane of root.children) lane.classList.toggle('target',lane.dataset.lane===destination(dragId));
    });
    root.addEventListener('dragover',e=>{
      if (dragId && e.target.closest('.lane')?.dataset.lane===destination(dragId)) {
        e.preventDefault();
        e.dataTransfer.dropEffect='move';
      }
    });
    root.addEventListener('drop',e=>{
      e.preventDefault();
      if (!dragId || e.target.closest('.lane')?.dataset.lane!==destination(dragId)) return;
      const id=dragId;
      clearDrag();
      change(id);
    });
    root.addEventListener('dragend',clearDrag);
    return ()=>{cue.textContent=original;};
  }
  window.MoscowBoard=Object.freeze({make,animate,rise,issues,priorities,tone,draw});
})();
