(() => {
  'use strict';
  const {make,animate,rise,issues,priorities,tone,draw}=window.MoscowBoard;
  const stage=document.querySelector('#stage');
  const chapters=['Åbent hus','Fire aftaler','Opsætning','GitHub Projects','Tidspres','Jeres tur'];
  const count=stage.querySelectorAll('section').length;
  const pad=n=>String(n).padStart(2,'0');
  function frame(slide,index,step,cues) {
    const n=+slide.dataset.chapter;
    stage.classList.toggle('dark',index===0);
    stage.querySelector('.progress strong').textContent=chapters[n];
    stage.querySelector('.progress div').replaceChildren(...chapters.map((_,i)=>make('i',n===i?'now':i<n?'past':'')));
    stage.querySelector('.count b').textContent=pad(index+1)+' / '+pad(count);
    stage.querySelector('.count small').textContent=index?'Trin '+(step+1)+' af '+cues.length:'';
    stage.querySelectorAll('[data-actor]').forEach(img=>img.hidden=img.dataset.actor!==cues[step]?.dataset.face);
  }
  // Tekster og eksempler kommer kun fra dette sæts lokale filer.
  const tag=p=>'<span class="pill '+tone(p)+'">'+p+'</span>';
  const badge=n=>'<span class="number">#'+n+'</span>';
  const pane=(title,body)=>'<div class="pane"><div class="bar">'+title+'</div><div class="inside">'+body+'</div></div>';
  const callout=(label,headline,sub)=>'<div class="callout"><b>'+label+'</b><strong>'+headline+'</strong><p>'+sub+'</p></div>';
  function booking(scene,key) {
    const attempt=(name,granted,ref)=>{
      const [style,title,body]=key==='ready'?['','Sæt 17 er ledigt','Reservér']:
        granted?['granted','Reserveret','Reference '+ref]:['denied','Sættet er optaget','Vælg et andet sæt'];
      return '<div class="customer '+style+'"><b>'+name+'</b><strong>'+title+'</strong><span>'+body+'</span></div>';
    };
    scene.innerHTML=attempt('Ida',true,'A17')+'<div class="kit"><b>Ét sæt</b><strong>17</strong><span>'+
      ({ready:'2 forsøg',bad:'2 reservationer',safe:'1 reservation'})[key]+'</span></div>'+attempt('Ali',key==='bad','B17');
  }
  const terms=[
    ['Must Have','Nødvendigt','Uden det kan Erik ikke godkende demoen.','Blokér dobbeltbooking'],
    ['Should Have','Vigtigt','En nødløsning virker, men det er besværligt for gæsten.','Send en kvittering'],
    ['Could Have','Ekstra værdi','Vi kan undvære det med en lille ulempe.','Slå op via QR'],
    ['Won’t Have This Time','Fravalgt nu','Vi har aftalt at vente til en senere levering.','Byg en mobilapp']
  ];
  function definitions(scene,step) {
    scene.innerHTML=terms.map(([full,short,body,example],i)=>
      '<div class="term tone'+i+(i===step?' current':'')+'"><div><b>'+priorities[i].charAt(0)+'</b><strong>'+full+'</strong></div>'+
      (i<=step?'<h3>'+short+'</h3><p>'+body+'</p><em>'+example+'</em>':'')+'</div>').join('');
  }
  function verdict(scene,p,step) {
    const item=issues[+p.stepkey-1];
    const i=priorities.indexOf(item.priority);
    scene.innerHTML=pane('Udstyrslån  /  Issues',badge(item.id)+'<strong>'+p.label+'</strong><p>'+p.hint+'</p>')+
      '<div class="vote">'+priorities.map((title,j)=>'<div class="tone'+j+(step && i===j?' chosen':'')+'">'+
        '<b>'+title+'</b><span>'+(step&&i===j?'✓  '+terms[j][1]:'')+'</span></div>').join('')+'</div>';
  }
  function chain(scene,step) {
    scene.innerHTML=issues.slice(0,4).map(({id,title,hours},i)=>
      '<div class="link'+(i<=step+1?' in':'')+'">'+badge(id)+'<strong>'+title+'</strong><span>'+hours+' timer</span></div>').join('');
  }
  function hours(scene,key,motion) {
    const high=key==='extra'||key==='over';
    const capacity=['must','math','split','risk'].includes(key)?40:32;
    const must=high?33:24, should=['must','math','over'].includes(key)?0:8;
    const could=['split','risk','cut'].includes(key)?8:0;
    const total=must+should+could;
    const msg={
      must:'7 + 9 + 5 + 3 = ?',
      math:'24 af 40 timer',
      split:'60 % Must  ·  20 % Should  ·  20 % Could',
      risk:'Kan vi stoppe otte timers arbejde i tide?',
      cut:'8 timer for meget',
      reduce:'32 timer uden Could',
      base:'24 timer til Must  +  8 timer til Should',
      extra:'9 timer for meget',
      over:'1 time for meget, selv med kun Must'
    }[key];
    const blocks=[must,should,could].map((n,i)=>n?
      '<div class="segment tone'+i+'" style="width:'+n/42*100+'%">'+priorities[i]+'<b>'+(key==='must'?'?':n)+' t</b></div>':'').join('');
    scene.innerHTML='<div class="meter"><div class="measure"><span>Kapacitet</span><strong>'+capacity+' persontimer</strong></div>'+
      '<div class="track">'+blocks+'<div class="limit" style="left:'+capacity/42*100+'%"><span>'+capacity+' t</span></div></div>'+
      '<div class="sumline'+(total>capacity?' alert':'')+'">'+msg+'</div>'+
      '<div class="formula">'+(high?'#2 vokser fra 9 til 18 timer. 7 + 18 + 5 + 3 = 33.':
        key==='must'?'#1 Ledige sæt · #2 Reservation · #3 Dobbeltbooking · #4 Test':
        key==='math'?'Hvor mange procent er det?':'Won’t er uden for den aktuelle leverance.')+'</div></div>';
    if (motion) {
      scene.querySelectorAll('.segment').forEach((el,i)=>animate(el,[{transform:'scaleX(0)'},{transform:'scaleX(1)'}],490,i*145));
      if(key==='cut')animate(scene.querySelector('.limit'),[{transform:'translateX(249px)'},{transform:'none'}],770);
    }
  }

  // Forenklede menuer til storskærmen. Bevar de engelske feltnavne fra GitHub.
  function setup(scene,p) {
    const options=priorities.map(tag).join(' ');
    const rows=(items,selected)=>items.map((s,i)=>'<div class="option'+(i===selected?' selected':'')+'">'+s+(i===selected?'<b>✓</b>':'')+'</div>').join('');
    const form=(name,value)=>'<div class="input"><small>'+name+'</small><b>'+value+'</b></div>';
    const mock={
      repo:['udstyrslaan  /  Issues','<span class="green">New issue</span>'+form('Title','Blokér dobbeltbooking')+form('Description','Kun én gæst får en reference.')],
      project:['Projects  /  New project',form('Project name','Udstyrslån')+rows(['Table','Board','Roadmap'],0)],
      add:['Udstyrslån  /  Plan',rows(['#1  Se ledige sæt','#2  Reservér og vis reference'], -1)+form('+ Add item','…/udstyrslaan/issues/3')],
      plus:['Plan  /  Table','<div class="add-field">Title <span>Status</span><b>+</b></div>'+rows(['Assignees','Milestone','New field'],2)],
      single:['New field',form('Field name','MoSCoW')+form('Field type','Single select  ▾')],
      options:['New field  /  MoSCoW','<div class="options">'+options+'</div><span class="green">Save</span>'],
      new:['Plan     /     + New view',form('Name','Prioritering')+rows(['Table','Board','Roadmap'],1)],
      column:['Prioritering  /  View',rows(['Layout     ·     Board','Column field     ·     MoSCoW','Group by','Fields'],1)],
      sum:['Prioritering  /  View',rows(['Fields','Field sum     ·     Estimat (t)'],1)+'<span class="green">Save changes</span>']
    }[p.stepkey];
    const heading={
      repo:'I jeres repository',project:'På profilen eller i organisationen',add:'I projektets tabel',plus:'Til højre for felterne',
      single:'Vælg felttype',options:'Fire muligheder',new:'En ekstra visning',column:'Hvad styrer kolonnerne?',sum:'Timer pr. kolonne'
    }[p.stepkey];
    scene.innerHTML=pane(...mock)+callout(heading,p.label,p.hint);
  }
  function issue(scene,step,comment) {
    const details=comment?[
      'QR-opslag udsættes.',
      'Holdet mister otte timer. Vi flytter QR-opslag fra Could til Won’t. Brugerne kan stadig slå et sæt op via udstyrsnummeret.',
      'Holdet mister otte timer. Brugerne kan stadig slå et sæt op via nummeret. Erik godkender, at QR-opslag udgår af Demo 1. Vi vurderer ønsket igen efter åbent hus.'
    ]:[
      'Som ansvarlig for udlånet vil jeg undgå, at to gæster møder op for at hente det samme sæt.',
      'Givet ét ledigt sæt, når to gæster forsøger at reservere samtidig, så …',
      'Givet ét ledigt sæt, når to gæster forsøger at reservere samtidig, så …'
    ];
    const checks=['præcis én reservation gemmes og får en reference','den anden gæst ser, at sættet er optaget','sættet er optaget, når listen genindlæses'];
    scene.innerHTML=pane(comment?'#7   QR-opslag':'#3   Blokér dobbeltbooking',
      '<b>'+(comment?'Kommentar fra planlægningsmødet':step?'Acceptkriterier':'Brugerbehov')+'</b><p>'+details[step]+'</p>'+
      (step===2&&!comment?checks.map(c=>'<div class="check">'+c+'</div>').join(''):''))+
      '<aside><small>MoSCoW</small>'+tag(comment?'Won’t':'Must')+'<small>Estimat (t)</small><b>'+(comment?4:5)+'</b><small>'+
      (comment?'Vurderet til':'Afhænger af')+'</small><b>'+(comment?'Demo 1':'#2 Reservation')+'</b></aside>';
  }
  function table(scene,kind,key) {
    const filters={blank:'Filter by keyword or by field',none:'no:moscow',active:'moscow:Must,Should',milestone:'milestone:"Demo 1" moscow:Must'};
    const filter=kind==='filter';
    const subset=filter?({blank:[3,8,9],none:[8],active:[1,2,3,4,5,6],milestone:[1,2,3,4]})[key]:[2,3,4];
    const people=['Ida','Ali','Lea','Ida','Ali','Lea','Ida','Lea','Ali'];
    const rows=subset.map(id=>{
      const item=issues[id-1];
      const blank=(filter && id===8) || (!filter && id===3 && key==='hours');
      const assigned=filter || id!==3 || key==='owner';
      return '<tr class="'+(!filter && id===3?'marked':'')+'"><td>'+badge(id)+item.title+'</td><td>'+
        (blank?'—':tag(item.priority))+'</td><td>'+(blank&&!filter?'—':item.hours)+'</td><td>Todo</td><td>'+
        (assigned?people[id-1]:'—')+'</td></tr>';
    }).join('');
    scene.innerHTML='<div class="sheet"><div class="search">'+(filter?filters[key]:'Plan     /     Table     /     Estimat (t)  ·  Number')+'</div>'+
      '<table><thead><tr><th>Title</th><th>MoSCoW</th><th>Estimat (t)</th><th>Status</th><th>Assignees</th></tr></thead><tbody>'+rows+'</tbody></table>'+
      '<small>'+(filter&&key==='blank'?'Udsnit af planen':filter?subset.length+' af 9 issues':'Udsnit · 3 issues')+'</small></div>';
  }
  function views(scene,step) {
    const examples=[
      ['Plan','Table','Hvem tager opgaven?','Assignees · Estimat (t)'],
      ['Prioritering','Board','Hvad kan vi udskyde?','Column field → MoSCoW'],
      ['Fremdrift','Board','Hvad er vi i gang med?','Column field → Status']
    ];
    scene.innerHTML=examples.map(([tab,layout,question,field],i)=>'<div class="view'+(i===step?' current':'')+'"><b>'+layout+'</b><h3>'+tab+
      '</h3><div class="diagram d'+i+'">'+Array.from({length:i===1?4:3},()=>'<i></i>').join('')+'</div><strong>'+field+'</strong><p>'+question+'</p></div>').join('');
  }
  function choice(scene,step) {
    const opts=[['Afgrænset lager','Brug et udvalg af sæt til demoen.','Hvis #2 tager 9 t igen, er Must 24 t.'],
      ['Centralt lager','Behold integrationen til skolens lager.','Must på 33 t kræver mere tid eller en ændret aftale.']];
    scene.innerHTML=opts.map(([title,body,result],i)=>'<div class="path'+(i<step?' on':'')+'"><b>Mulighed '+(i+1)+'</b><h3>'+title+
      '</h3><p>'+body+'</p><strong>'+(i<step?result:'Hvad kræver det?')+'</strong></div>').join('');
  }
  function workshop(scene,step) {
    const rounds=[['20 min','Læg en plan','9 krav · 40 timer'],['15 min','Vælg fra','I har 32 timer'],['10 min','Find to veje','Must kræver 33 timer'],['10 min','Vis tavlen','Begrund jeres valg']];
    scene.innerHTML=rounds.map(([time,action,deliver],i)=>'<div class="round tone'+i+(i===step?' current':'')+'"><b>'+time+'</b><strong>'+action+'</strong><span>'+deliver+'</span></div>').join('');
  }
  function exit(scene,step) {
    scene.innerHTML=pane('Udstyrslån  /  #3','<strong>Blokér dobbeltbooking</strong><div class="closing"><b>MoSCoW</b>'+tag('Must')+
      '<b>Status</b><span class="done">'+(step?'Done':'?')+'</span></div>')+
      callout(...[['Jeres svar','Hvilket felt ændrer sig?','Begge skærme er testet.'],
        ['To spørgsmål','Krav og fremdrift','Must var nødvendigt. Done viser, at arbejdet er udført.'],
        ['Et krav fra jeres projekt','Hvad sker der uden det?','Skriv jeres begrundelse i issuet.']][step]);
  }

  // Giv almindelige knapper deres normale tastaturadfærd, men behold klikkerens Page Up og Page Down.
  stage.addEventListener('keydown',e=>{
    if (!e.target.closest?.('button') || e.ctrlKey || e.altKey || e.metaKey || !['PageDown','PageUp','Escape'].includes(e.key)) return;
    e.preventDefault();
    e.stopPropagation();
    e.target.blur();
    if (!e.repeat && e.key!=='Escape') stage.dispatchEvent(new KeyboardEvent('keydown',{key:e.key,bubbles:true,cancelable:true}));
  });
  let reset;
  window.renderStep=({slide,step,index,animate:motion})=>{
    reset?.();
    reset=undefined;
    const cues=[...slide.querySelectorAll('.cue')];
    frame(slide,index,step,cues);
    if (!index) return;
    cues.forEach((c,i)=>c.hidden=i!==step);
    const scene=slide.querySelector('.scene'),kind=slide.dataset.mode;
    const cue=cues[step],p=cue.dataset,key=p.stepkey;
    if (kind==='lab' || kind==='board') {
      reset=draw(scene,slide,p,motion);
      if (motion) rise(cue);
      return;
    }
    switch (kind) {
      case 'photo':scene.innerHTML=callout(key,p.label,p.hint);break;
      case 'booking':booking(scene,key);break;
      case 'terms':definitions(scene,step);break;
      case 'verdict':verdict(scene,p,step);break;
      case 'chain':chain(scene,step);break;
      case 'hours':hours(scene,key,motion);break;
      case 'setup':setup(scene,p);break;
      case 'issue':case 'decision':issue(scene,step,kind==='decision');break;
      case 'table':case 'filter':table(scene,kind,key);break;
      case 'views':views(scene,step);break;
      case 'choice':choice(scene,step);break;
      case 'workshop':workshop(scene,step);break;
      case 'exit':exit(scene,step);break;
    }
    if (motion) {
      rise(cue,100);
      const focus=scene.querySelectorAll('.current,.chosen,.selected,.check,.customer,.path.on,.denied,.marked,.sumline,.callout,.link.in,.closing');
      if(!focus.length) rise(scene);
      else focus.forEach((el,i)=>rise(el,i*90));
    }
  };
})();
