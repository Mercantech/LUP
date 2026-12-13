// Raymonds café · samme rækker og id'er som i SQL-H1 og docs/slides/sql-select/cafe.sql.
(() => {
  'use strict';
  const stage = document.querySelector('#stage');
  const sections = [...stage.querySelectorAll('[data-slide]')];
  const face = Object.fromEntries([...stage.querySelectorAll('[data-face]')].map(img => [img.dataset.face,img]));
  const chapters = ['Læs en tabel','Vælg kolonner','Find kunder','Søg i menuen','Sortér svaret','Prøv selv'];
  const lessMotion = matchMedia('(prefers-reduced-motion: reduce)');
  const customers = [
    [1,'Anna Jensen','Viborg','anna@example.com','2024-01-10'],
    [2,'Bo Nielsen','Aarhus','bo@example.com','2024-02-15'],
    [3,'Clara Holm','Viborg',null,'2024-03-01'],
    [4,'David Lund','Aalborg','david@example.com','2024-03-20'],
    [5,'Eva Mikkelsen','Aarhus','eva@example.com','2024-04-01'],
    [6,'Freja Olsen','Viborg','freja@example.com','2024-04-12']
  ].map(([id,name,city,email,created_at]) => ({id,name,city,email,created_at}));
  const products = [
    [1,'Espresso','Drikke','28.00',true],
    [2,'Latte','Drikke','35.00',true],
    [3,'Croissant','Bagværk','22.50',true],
    [4,'Sandwich','Mad','48.00',true],
    [5,'Te','Drikke','25.00',true],
    [6,'Chokoladebolle','Bagværk','18.00',false],
    [7,'Smoothie','Drikke','42.00',true],
    [8,'Saladsandwich','Mad','52.00',true]
  ].map(([id,name,category,price,in_stock]) => ({id,name,category,price,in_stock}));
  const data = {customers,products};
  const columns = {customers:['id','name','city'],products:['name','category','price']};
  const spaceList = text => text ? text.split(' ') : [];
  const pad = x => String(x).padStart(2,'0');
  const numberOfRows = n => n+' '+(n===1?'række':'rækker');
  const make = (name,cls,value) => {
    const el = document.createElement(name);
    if (cls) el.className = cls;
    if (value !== undefined) el.textContent = value;
    return el;
  };
  function animate(el, frames, duration=390, delay=0) {
    el?.animate(frames,{duration,delay,fill:'backwards',easing:'cubic-bezier(.22,.74,.24,1)'});
  }
  function rise(el,delay) {
    animate(el,[{opacity:0,transform:'translateY(17px)'},{opacity:1,transform:'none'}],370,delay);
  }
  function headers(index,step,cues) {
    const ch = +sections[index].dataset.chapter;
    stage.querySelector('.progress strong').textContent = chapters[ch];
    stage.querySelector('.progress div').replaceChildren(...chapters.map((_,n) =>
      make('i',n===ch?'now':n<ch?'past':'')));
    stage.querySelector('.count b').textContent = pad(index+1)+' / '+pad(sections.length);
    stage.querySelector('.count small').textContent = index ? 'Trin '+(step+1)+' af '+cues.length : '';
    for (const img of Object.values(face)) img.hidden = true;
    if (index) face[cues[step].dataset.actor].hidden = false;
  }

  // Alle forespørgsler og deres mellemtrin er skrevet på forhånd i index.html.
  // Id'erne på et trin angiver rækkernes rækkefølge i den visuelle forklaring.
  function example(spec) {
    const sql = spec.sql;
    const table = sql.includes('FROM products') ? 'products' : 'customers';
    const rows = data[table];
    const fields = sql.slice(7,sql.indexOf(' FROM ')).replace(/^DISTINCT /,'');
    const parts = fields==='*' ? Object.keys(rows[0]) : fields.split(', ');
    const pick = parts.map(s => s.split(' AS ')[0]);
    const labels = parts.map(s => s.split(' AS ').at(-1));
    const show = fields==='*' ? pick : spec.show ? spaceList(spec.show) : columns[table];
    const focus = spaceList(spec.focus);
    const ids = spec.hits===undefined ? rows.map(r=>r.id) : spaceList(spec.hits).map(Number);
    const mid = spaceList(spec.mid).map(Number);
    return {sql,table,rows,show,pick,labels,focus,ids,mid};
  }
  function sheet(host,title,suffix,fields,rows,labels=fields) {
    const table = SlideTable.draw(host,{
      title,suffix,columns:labels,rows:rows.map(r=>fields.map(k=>r[k]))
    });
    table.querySelectorAll('tr').forEach((tr,i)=>{
      if (i) tr.dataset.id = rows[i-1].id;
      [...tr.cells].forEach((cell,j)=>{
        cell.dataset.key = fields[j];
        cell.replaceChildren(make('span','value',cell.textContent));
      });
    });
    return table;
  }
  function light(table,fields,cls) {
    table.querySelectorAll('[data-key]').forEach(td=>{
      if (fields.includes(td.dataset.key)) td.classList.add(cls);
    });
  }
  function mark(table,keep,focus) {
    table.classList.add('filtered');
    for (const row of table.tBodies[0].rows) {
      const match = keep.includes(+row.dataset.id);
      row.classList.add(match?'match':'miss');
      if (match) for (const cell of row.cells)
        if (focus.includes(cell.dataset.key)) cell.classList.add('tested');
    }
  }
  function source(host,ex,phase) {
    const {table,show,rows,pick,focus,mid,ids} = ex;
    const t = sheet(host,table,show.length===5?'Alle kolonner':'Udsnit · '+numberOfRows(rows.length),show,rows);
    if (phase==='cols') light(t,pick,'pick');
    if (phase==='where') light(t,focus,'tested');
    if (phase==='groups' || (phase==='answer' && ex.sql.includes('DISTINCT'))) {
      for (const tr of t.tBodies[0].rows) tr.dataset.group = rows[tr.rowIndex-1].city;
    } else if (['mid','hits','answer'].includes(phase) && focus.length) {
      if (phase==='answer' && ex.sql.includes('ORDER BY') && !ex.sql.includes('LIMIT')) light(t,pick,'pick');
      else mark(t,phase==='mid'?mid:ids,phase==='mid'?focus.slice(0,1):focus);
    } else if (phase==='answer') light(t,pick,'pick');
    return t;
  }

  // Flyt de valgte cellers faktiske tekst fra udgangstabellen til dens plads
  // i resultatet. Selve slutbilledet er komplet, også når bevægelse er slået fra.
  function transfer(from,to) {
    const scale = stage.getBoundingClientRect().width/1600;
    for (const row of to.rows) {
      const origin = row.rowIndex ? from.querySelector('tr[data-id="'+row.dataset.id+'"]') : from.rows[0];
      for (const cell of row.cells) {
        const original = origin.querySelector('[data-key="'+cell.dataset.key+'"] span');
        const label = cell.firstChild;
        const a = original.getBoundingClientRect(), b = label.getBoundingClientRect();
        const x = (a.left-b.left)/scale, y = (a.top-b.top)/scale;
        animate(label,[
          {opacity:0,transform:'translate('+x+'px,'+y+'px)'},
          {opacity:1,offset:.12},
          {transform:'translate(0,0)',opacity:1}
        ],620,row.rowIndex*68+cell.cellIndex*60);
        animate(cell,[{backgroundColor:'#ffda7c'}, {backgroundColor:getComputedStyle(cell).backgroundColor}],510,450+row.rowIndex*68);
      }
    }
  }
  function code(text,phase) {
    const line = make('code','sql');
    line.dataset.syntax = 'sql';
    line.dataset.syntaxTheme = 'dark';
    line.style.setProperty('--size',Math.min(39,Math.floor(2480/text.length))+'px');
    let active = '';
    for (const token of text.split(/('[^']*'|\b[A-Za-z_]+\b|\b\d+\b)/)) {
      if (!token) continue;
      if (['SELECT','FROM','WHERE','ORDER','LIMIT','AND','OR'].includes(token)) active = token;
      const word = make('span','',token);
      if ((phase==='cols' && active==='SELECT') || (phase==='table' && active==='FROM') ||
          (phase==='where' && ['WHERE','ORDER'].includes(active)) || (phase==='mid' && active==='WHERE') ||
          (phase==='hits' && ['AND','OR','LIMIT'].includes(active))) word.classList.add('hot');
      line.append(word);
    }
    return line;
  }
  function hint(label,help,{labelSyntax,hintSyntax}={}) {
    const aside = make('div','hint');
    const title = make('strong','',label), detail = make('span','',help);
    if (labelSyntax) title.dataset.syntax=labelSyntax;
    if (hintSyntax) detail.dataset.syntax=hintSyntax;
    aside.append(title,detail);
    return aside;
  }
  function reveal(board,ex,params,motion=false) {
    const phase=params.phase, answer=phase==='answer', wide=board.classList.contains('wide');
    const left=make('div','source');
    const from = source(left,ex,phase);
    board.replaceChildren();
    if (!answer || !wide) board.append(left);
    if (wide && !answer) {
      if (motion) rise(left);
      return;
    }
    if (!wide) board.append(make('div',answer?'arrow':'arrow pending'));
    if (answer) {
      const right=make('div','result');
      const resultRows = ex.ids.map(id=>ex.rows.find(r=>r.id===id));
      const to = sheet(right,'Resultat',numberOfRows(ex.ids.length),ex.pick,resultRows,ex.labels);
      if (!ex.ids.length) right.append(make('p','empty','Ingen kunder fundet'));
      board.append(right);
      if (motion) {
        if (wide || !ex.ids.length) rise(right);
        else transfer(from,to);
      }
    } else {
      const aside = hint(params.label,params.hint,params);
      board.append(aside);
      if (motion) {
        rise(aside);
        if (phase==='where' || phase==='mid') {
          const field = ex.focus[0];
          from.querySelectorAll('tbody [data-key="'+field+'"]').forEach((cell,i)=>{
            animate(cell,[{outline:'4px solid transparent',outlineOffset:'-4px'},
              {outline:'4px solid #aa5700',outlineOffset:'-4px',offset:.35},
              {outline:'4px solid transparent',outlineOffset:'-4px'}],350,i*100);
          });
        }
        from.querySelectorAll('tbody tr.match, tbody .pick, tbody .tested, tr[data-group]').forEach((node,i)=>{
          if (node.parentElement.classList.contains('match')) return;
          animate(node,[{opacity:.42},{opacity:1}],330,i*42);
        });
      }
    }
  }
  function query(scene,spec,params,motion) {
    const ex=example(spec);
    const sql=params.phase==='guess' ? 'SELECT ____ FROM ____ WHERE ____;' : ex.sql;
    const line=code(sql,params.phase);
    const board=make('div',spec.mode==='wide'?'board wide':'board');
    scene.replaceChildren(line,board);
    reveal(board,ex,params,motion);
    if (motion && params.phase!=='answer') rise(line.querySelector('.hot') || line);
  }

  function intro(scene,phase) {
    for (const [table,fields,label] of [['customers',['name','city'],'Én række pr. kunde'],['products',['name','price'],'Én række pr. vare']]) {
      const current = (phase==='choose' && table==='customers') || (phase==='price' && table==='products');
      const box = make('div',current?'sample current':'sample');
      const t = sheet(box,table,'3 eksempler',fields,data[table].slice(0,3));
      if (current && phase==='price') mark(t,[1],['price']);
      if (current && phase==='choose') light(t,['city'],'pick');
      box.append(make('p','',label));
      scene.append(box);
    }
  }
  function atlas(scene,params) {
    const left=make('div','source'),phase=params.phase;
    const t=sheet(left,'customers','Udsnit · 6 rækker',columns.customers,customers);
    if (phase==='cols') light(t,['city'],'pick');
    if (phase==='row' || phase==='cell') mark(t,[3],phase==='cell'?['city']:[]);
    if (phase==='hits') mark(t,[1,3,6],['city']);
    scene.append(left,hint(params.label,params.hint,params));
  }
  function words(scene,phase) {
    scene.append(make('p','ask','“Jeg vil se alle kundernes navne.”'));
    const line=make('div','parse');
    for (const [part,label] of [['SELECT name','Hvad vil jeg se?'],['FROM customers;','Hvor står det?']]) {
      const piece=make('div','piece');
      const show=phase==='table' || (phase==='cols' && part.startsWith('SELECT'));
      piece.append(make('span','',label),code(show?part:'…',phase));
      line.append(piece);
    }
    scene.append(line);
  }
  function bug(scene,phase) {
    const panel=make('div','fault');
    panel.append(code('SELECT name FROM customers',''),code("WHERE city =",''));
    const line = panel.lastElementChild;
    const value = make('span',phase==='fix'?'literal':phase==='bug'?'wrong':'',phase==='fix'?" 'Viborg'":' Viborg');
    if (phase==='bug') value.dataset.syntax='text';
    line.append(value,';');
    scene.append(panel, hint(...({
      ask:['Hvor er fejlen?','Kig efter tekstværdien'],
      bug:['Ukendt kolonne','PostgreSQL leder efter viborg'],
      fix:['Tekst i SQL',"'Viborg'",{hintSyntax:'sql'}]
    })[phase]));
  }
  function recap(scene,cues,step) {
    cues.forEach(({dataset},i)=>{
      const row=make('div',i===step?'part current':'part');
      row.append(make('b','',String(i+1)),make('strong','',dataset.hint),code(i<=step?dataset.label:'…',''));
      scene.append(row);
    });
  }

  // To lukkede valg giver eleverne mulighed for at skifte forespørgsel på tavlen.
  // Til fritekst og PostgreSQL bruges samme data i det tilhørende øvelsesark.
  function menu(label,items,current) {
    const field=make('select');
    field.setAttribute('aria-label',label);
    for(const item of items) field.add(new Option(item,item));
    field.value=current;
    return field;
  }
  function lab(scene,step,cue,motion) {
    const toolbar=make('div','sql lab');
    toolbar.dataset.syntax='sql';
    toolbar.dataset.syntaxTheme='dark';
    const pick=menu('Vælg kolonner',['name','city','name, city','city, name','id, name'],step?'name, city':'name');
    const city=menu('Vælg by',['Viborg','Aarhus','Aalborg','Odense'],step?'Aarhus':'Viborg');
    const run=make('button','','Kør');
    run.type='button';
    for (const control of [pick,city,run]) control.dataset.syntax='text';
    toolbar.append(make('b','','SELECT'),pick,make('b','','FROM'),'customers',make('b','','WHERE'),
      make('span','',"city ='"),city,make('span','',"';"),run);
    const board=make('div','board');
    board.setAttribute('aria-live','polite');
    scene.append(toolbar,board);
    const fixedText=cue.textContent;
    const update=(phase,play,own=false)=>{
      const ids=customers.filter(row=>row.city===city.value).map(r=>r.id);
      const sql='SELECT '+pick.value+" FROM customers WHERE city = '"+city.value+"';";
      const ex=example({sql,focus:'city',hits:ids.join(' ')});
      reveal(board,ex,{phase,label:phase==='hits'?'Se på city':'Hvem kommer med?',hint:phase==='hits'?'Hvilke navne passer?':'Gæt først. Tryk så på Kør.'},play);
      if (own) {
        cue.textContent=phase==='answer'
          ? 'Vi fandt '+numberOfRows(ids.length)+' med byen '+city.value+'. Prøv at ændre én ting ad gangen. Hvad sker der med rækkerne, hvis I kun ændrer kolonnerne?'
          : 'Peg på de rækker, hvor city er '+city.value+'. Hvad skal overskriften i svaret være? Tryk Kør, når I har gættet.';
      }
    };
    pick.onchange=city.onchange=()=>update('ask',false,true);
    run.onclick=()=>update('answer',!lessMotion.matches,true);
    update(cue.dataset.phase,motion);
    return ()=>{cue.textContent=fixedText;};
  }
  stage.addEventListener('keydown',e=>{
    if (!e.target.closest?.('select,button') || e.ctrlKey || e.altKey || e.metaKey) return;
    if (!['PageDown','PageUp','Escape'].includes(e.key)) return;
    e.preventDefault();
    e.stopPropagation();
    e.target.blur();
    if (!e.repeat && e.key!=='Escape')
      stage.dispatchEvent(new KeyboardEvent('keydown',{key:e.key,bubbles:true,cancelable:true}));
  });

  let resetLab;
  window.renderStep = ({slide,index,step,animate:motion})=>{
    resetLab?.();
    resetLab=undefined;
    const cues = [...slide.querySelectorAll('.cue')];
    headers(index,step,cues);
    if (!index) return;
    cues.forEach((p,i)=>{ p.hidden=i!==step; });
    const scene=slide.querySelector('.scene'), cue=cues[step], params=cue.dataset;
    scene.replaceChildren();
    switch (slide.dataset.mode) {
      case 'intro': intro(scene,params.phase); break;
      case 'atlas': atlas(scene,params); break;
      case 'words': words(scene,params.phase); break;
      case 'bug': bug(scene,params.phase); break;
      case 'recap': recap(scene,cues,step); break;
      case 'lab': resetLab=lab(scene,step,cue,motion); break;
      default: query(scene,slide.dataset,params,motion);
    }
    if (motion) {
      rise(cue,70);
      if (!slide.dataset.sql && slide.dataset.mode!=='lab') {
        rise(scene.querySelector('.current, .hint, .piece .hot, .literal') || scene);
      }
    }
  };
})();
