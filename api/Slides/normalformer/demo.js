// Alt i et trin kan tegnes direkte fra dets adresse og trin. Ingen ventetid før et svar.
(() => {
  'use strict';
  const stage = document.querySelector('#stage');
  const slides = [...stage.querySelectorAll('[data-slide]')];
  const chapters = ['Minicaféen', 'Anomalier', 'Første normalform', 'Nøgler', 'Anden normalform',
    'Tredje normalform', 'SQL i praksis', 'Videre end 3NF', 'Din tur'];
  const meter = stage.querySelector('.segments');
  for (const _ of chapters) meter.append(document.createElement('i'));

  function status(slide, index, step) {
    const focus = Number(slide.dataset.chapter);
    stage.classList.toggle('on-dark', slide.classList.contains('dark'));
    stage.querySelector('.chapter span').textContent = chapters[focus];
    [...meter.children].forEach((el,i) => el.className = i === focus ? 'current' : i < focus ? 'past' : '');
    const counter = stage.querySelector('.counter');
    const page = document.createElement('b');
    page.textContent = String(index + 1).padStart(2, '0');
    counter.replaceChildren(page, ' / ' + slides.length);
    stage.querySelector('.step').textContent = +slide.dataset.steps ? 'Trin ' + (step + 1) + ' af ' + (1 + +slide.dataset.steps) : '';
  }
  // Udvidet minicafé. Beløb i hele øre, så regnestykket på bonen er eksakt.
  const kunder = [[1,'Anna','Viborg'], [2,'Bo','Aarhus']];
  const varer = [[1,'Espresso',2800],[2,'Latte',3500],[3,'Croissant',2250]];
  const boner = [[10,1],[11,2],[12,1]];
  const linjer = [[10,1,2,2800],[10,3,1,2250],[11,2,1,3500],[12,2,2,3200]];
  const kr = n => (n/100).toFixed(2).replace('.',',');
  const menu = varer.map(([id,n,p]) => [id,n,kr(p)]);
  const details = linjer.map(([b,v,a,p]) => [b,v,a,kr(p)]);
  const lookup = (rows,id) => rows.find(r => r[0] === id);
  const flat = linjer.map(([b,v,a,p]) => {
    const k = lookup(boner,b)[1];
    const [,navn,by] = lookup(kunder,k);
    const [,vare,liste] = lookup(varer,v);
    return [b,k,navn,by,v,vare,kr(liste),a,kr(p)];
  });
  const project = (...keys) => flat.map(r => keys.map(k => r[k]));
  const change = (rows, col, value, ...indices) => rows.map((r,i) =>
    r.map((v,j) => j === col && indices.includes(i) ? value : v));
  const short = project(0,2,3,5,7);
  const bonKunder = boner.map(([b,k]) => [b,...lookup(kunder,k)]);
  const pairs = project(0,4);
  const combined = boner.flatMap(([b,k]) =>
    flat.filter(r => r[1] === k).map(r => [b,r[4]]));
  const fd = [[1,'Anna','Viborg'],[1,'Anna','Viborg'],[3,'Clara','Viborg']];
  const tables = {
    'ark':['Ordreark','Bon|Navn|By|Vare|Antal',short],
    'rettet':['Ordreark','Bon|Navn|By|Vare|Antal',change(short,2,'Randers',0)],
    'flyttet':['Ordreark','Bon|Navn|By|Vare|Antal',change(short,2,'Randers',0,1,3)],
    'forslag':['Ny linje','Bon|Navn|Vare|Antal',[[null,null,'Chokoladebolle',null]]],
    'efter':['Ordreark','Bon|Navn|By|Vare|Antal',short.filter(r => r[3] !== 'Croissant')],
    'liste':['Én række pr. bon','Bon|Kunde|Varer',[[10,'Anna','2 Espresso, 1 Croissant'],[11,'Bo','1 Latte'],[12,'Anna','2 Latte']]],
    'gentag':['Faste pladser','Bon|Vare 1|Antal 1|Vare 2|Antal 2',[[10,'Espresso',2,'Croissant',1],[11,'Latte',1,null,null]]],
    'flad':['Én række pr. vare på en bon','Bon|Kunde|Navn|By|Vare|Varenavn|Listepris|Antal|Stykpris',flat],
    'kort':['Ordrelinjer','Bon|Vare|Antal|Stykpris',details],
    'id':['Med løbenummer','Id|Bon|Vare|Varenavn|Antal',project(0,4,5,7).map((r,i)=>[i+91,...r])],
    'dublet':['Forsøg på indsættelse','Bon|Vare|Antal',[[10,1,2],[10,1,1]]],
    'by':['Udsnit af køb','Kunde|Navn|By',fd],
    'fejl':['Udsnit af køb','Kunde|Navn|By',change(fd,2,'Randers',1)],
    'gentagne':['Fire linjer','Bon|Kunde|Navn|By',project(0,1,2,3)],
    'hoved':['Bon med kundedata','Bon|Kunde|Navn|By',bonKunder],
    'varer':['Vare','Vare|Varenavn|Listepris',menu],
    'varelinjer':['Fire linjer','Bon|Vare|Varenavn|Listepris',project(0,4,5,6)],
    'kunder':['Kunde','Kunde|Navn|By',kunder],
    'opdateret':['Kunde','Kunde|Navn|By',change(kunder,2,'Randers',0)],
    'boner':['Bon','Bon|Kunde',boner],
    'kaffe':['Vare','Vare|Varenavn|Listepris',change(menu,2,'30,00',0)],
    'priser':['Linje med vareopslag','Bon|Varenavn|Antal|Stykpris|Listepris',project(0,5,7,8,6)],
    'korrekt':['Oprindelige par','Bon|Vare',pairs],
    'falsk':['JOIN på kunde','Bon|Vare',combined],
    'kv':['Kundens varer','Kunde|Vare',project(1,4)],
    'udskrift':['Resultat','Bon|Navn|Varenavn|Antal|Stykpris',project(0,2,5,7,8)],
    'bon10':['Linjer på bon 10','Varenavn|Antal|Beløb',linjer.filter(r=>r[0]===10).map(([,v,a,p])=>[lookup(varer,v)[1],a,kr(a*p)])],
    'sum':['Fra linjernes stykpriser','Bon|Beløb i kr.',boner.map(([b])=>[b,kr(linjer.reduce((s,[id,,a,p])=>s+(b===id?a*p:0),0))])],
    'favorit':['Foretrukken barista','Kunde|Drik|Barista',[['Anna','Latte','Mia'],['Anna','Espresso','Ali'],['Bo','Latte','Mia']]],
    'barista':['Speciale','Barista|Drik',[['Mia','Latte'],['Ali','Espresso'],['Noa','Latte']]],
    'valg':['Kundens valg','Kunde|Barista',[['Anna','Mia'],['Anna','Ali'],['Bo','Mia']]],
    'to':['Kundens valg','Kunde|Barista',[['Anna','Mia'],['Anna','Ali'],['Bo','Mia'],['Anna','Noa']]],
    'multi':['Muligheder','Drik|Mælk|Sirup',[['Latte','Havre','Karamel'],['Latte','Havre','Vanilje'],['Latte','Soja','Karamel'],['Latte','Soja','Vanilje']]],
    'maelk':['Mælkevalg','Drik|Mælk',[['Latte','Havre'],['Latte','Soja']]],
    'sirup':['Smagsvalg','Drik|Sirup',[['Latte','Karamel'],['Latte','Vanilje']]],
    'levering':['Tilladte leverancer','Bager|Vare|Café',[['Ida','Brød','Vest'],['Ida','Bolle','Øst'],['Kim','Brød','Øst']]],
    'ekstra':['Resultat fra tre par','Bager|Vare|Café',[['Ida','Brød','Vest'],['Ida','Bolle','Øst'],['Kim','Brød','Øst'],['Ida','Brød','Øst']]],
    'hold':['Kursusark','Elev|Kursus|Titel|Point',[['Eva',4,'SQL',8],['Ole',4,'SQL',6],['Eva',7,'Git',9]]],
    'kursus':['Kursus','Kursus|Titel',[[4,'SQL'],[7,'Git']]],
    'score':['Resultat','Elev|Kursus|Point',[['Eva',4,8],['Ole',4,6],['Eva',7,9]]]
  };

  function drawTable(host) {
    const [title,header,rows] = tables[host.dataset.set];
    const columns = header.split('|');
    const table = SlideTable.draw(host,{title:host.dataset.caption || title,columns,rows});
    const body = [...table.tBodies[0].rows];
    // Markér fx "key:0,1 hot:2.3" som to nøglekolonner og én celle (række.kolonne).
    for (const spec of (host.dataset.mark || '').split(' ').filter(Boolean)) {
      const [color, targets] = spec.split(':');
      for (const target of targets.split(',')) {
        const [r,c] = target.split('.');
        if (c === undefined) {
          for (const row of table.rows) row.cells[r].classList.add(color);
        } else if (c === '*') body[r].classList.add(color);
        else body[r].cells[c].classList.add(color);
      }
    }
    // Ens kolonnenavne og værdier giver bevægelsen en entydig start og slutning.
    for (const row of table.rows) {
      for (const cell of row.cells)
        cell.dataset.move = columns[cell.cellIndex] + '/' + cell.textContent;
    }
  }

  // Afstanden måles i tavlens egne koordinater, også i fuldskærm og små vinduer.
  const dimensions = () => stage.getBoundingClientRect().width / stage.offsetWidth;
  function model(host, animate) {
    const edges = Number(host.dataset.links);
    const entities = [
      ['Kunde','kunde_id','navn','by'], ['Bon','bon_id','kunde_id'],
      ['Linje','bon_id','vare_id','antal','stykpris'], ['Vare','vare_id','varenavn','listepris']
    ];
    host.replaceChildren();
    const nodes = entities.map(([title,...fields],i) => {
      const entity = document.createElement('div');
      entity.className = 'entity';
      const head = document.createElement('h3');
      head.textContent = title;
      entity.append(head);
      host.append(entity);
      return fields.map((field,k)=>{
        const row = document.createElement('div');
        row.className = 'attr';
        const label = document.createElement('span');
        label.textContent = field;
        if (!k || (i===2 && k===1)) label.className = 'pk';
        row.append(label);
        entity.append(row);
        return row;
      });
    });
    const NS = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(NS,'svg');
    svg.setAttribute('aria-hidden','true');
    host.append(svg);
    const root = svg.getBoundingClientRect();
    const scale = dimensions();
    const mark = (tag,attrs) => {
      const el = document.createElementNS(NS,tag);
      for (const [k,v] of Object.entries(attrs)) el.setAttribute(k, v);
      svg.append(el);
      return el;
    };
    const links = [[nodes[0][0],nodes[1][1]],[nodes[1][0],nodes[2][0]],[nodes[3][0],nodes[2][1]]];
    for (const [i,[one,many]] of links.slice(0,edges).entries()) {
      const fk = document.createElement('small');
      fk.textContent = 'FK';
      many.append(fk);
      many.classList.add('active');
      const start = one.getBoundingClientRect(), end = many.getBoundingClientRect();
      const direction = start.x < end.x ? 1 : -1;
      const x1 = ((direction===1 ? start.right : start.left)-root.left)/scale;
      const x2 = ((direction===1 ? end.left : end.right)-root.left)/scale;
      const y1 = (start.y+start.height/2-root.y)/scale;
      const y2 = (end.y+end.height/2-root.y)/scale;
      const mid = (x1+x2)/2;
      const line = mark('path',{d:'M'+x1+' '+y1+' H'+mid+' V'+y2+' H'+x2});
      mark('circle',{cx:x1,cy:y1,r:6});
      mark('path',{d:'M'+x2+' '+(y2-14)+' L'+(x2-direction*21)+' '+y2+' L'+x2+' '+(y2+14)});
      mark('text',{x:x1+direction*22,y:y1-14,'text-anchor':'middle'}).textContent='1';
      mark('text',{x:x2-direction*27,y:y2-14,'text-anchor':'middle'}).textContent='N';
      if (animate && (edges===1 || i>0)) {
        const length = line.getTotalLength();
        line.animate([{strokeDasharray:length,strokeDashoffset:length},{strokeDasharray:length,strokeDashoffset:0}],
          {duration:640, delay:i===2?260:0, fill:'backwards', easing:'ease-out'});
      }
    }
  }

  function positions(panel) {
    const entries = new Map();
    for (const el of panel.querySelectorAll('[data-move]')) {
      const id = el.dataset.move;
      if (!entries.has(id)) entries.set(id,[]);
      entries.get(id).push(el.getBoundingClientRect());
    }
    return entries;
  }
  const motion = (el,frames,duration=510,delay=0) =>
    el.animate(frames,{duration,delay,fill:'backwards',easing:'cubic-bezier(.2,.8,.2,1)'});

  // Flyt den samme værdi fra kilderækken til dens nye plads på tavlen.
  // En midlertidig tekst oven over begge tabeller kan krydse deres kanter.
  function transfer(view, step) {
    const id = view.closest('section').id;
    const tables = view.querySelectorAll('tbody');
    if (tables.length !== 2) return;
    const links = [];
    if (step === 1 && id === 'varedata') {
      // Første forekomst af hvert varenummer. Vare 3 skifter række.
      for (const [from,to] of [[0,0],[1,2],[2,1]])
        for (let c=0;c<3;c++) links.push([from,c+1,to,c]);
    } else if (step === 1 && id === 'bondata') {
      for (const [from,to] of [[0,0],[2,1],[3,2]])
        for (let c=0;c<4;c++) links.push([from,c,to,c]);
    } else if (step === 1 && id === 'kunde-og-bon') {
      for (let r=0;r<2;r++)
        for (let c=0;c<3;c++) links.push([r,c+1,r,c]);
    } else if (step === 1 && id === 'flytning') {
      for (const line of [0,1,3]) links.push([0,2,line,2]);
    } else if (step === 2 && id === 'varedata') {
      for (const [r,v] of [[0,0],[1,2],[2,1],[3,1]]) links.push([r,1,v,0]);
    }
    const scale = dimensions();
    const root = stage.getBoundingClientRect();
    for (const [row,col,r,c] of links) {
      const from = tables[0].rows[row].cells[col];
      const to = tables[1].rows[r].cells[c];
      const a = from.getBoundingClientRect(), b = to.getBoundingClientRect();
      const dx = (a.x-b.x+(a.width-b.width)/2)/scale;
      const dy = (a.y-b.y+(a.height-b.height)/2)/scale;
      const tag = document.createElement('span');
      tag.className = 'flying';
      tag.textContent = from.textContent;
      tag.setAttribute('aria-hidden','true');
      Object.assign(tag.style, { left:(b.x-root.x)/scale+'px', top:(b.y-root.y)/scale+'px',
        width:b.width/scale+'px', height:b.height/scale+'px' });
      stage.append(tag);
      const delay = 165 + row*130;
      const move = motion(tag, [
        {opacity:0,transform:'translate('+dx+'px,'+dy+'px)'},
        {opacity:1,transform:'translate('+dx+'px,'+dy+'px)',offset:.15},
        {opacity:1,transform:'translate(0,0)',offset:.83},
        {opacity:0,transform:'translate(0,0)'}
      ],800,delay);
      move.finished.then(()=>tag.remove(),()=>tag.remove());
      motion(to,[{opacity:0},{opacity:1}],160,delay+565);
    }
  }

  function transition(view, previous, step) {
    const scale = dimensions();
    const enter = (el,index) => motion(el,[{opacity:0,transform:'translateY(16px)'},{opacity:1,transform:'none'}],390,index*65);
    const splitting = step && view.querySelectorAll('table').length > 1;
    let shifted = 0;
    for (const el of view.querySelectorAll('[data-move]')) {
      const src = previous.get(el.dataset.move)?.shift();
      if (splitting && el.closest('table')) continue;
      const dst = el.getBoundingClientRect();
      if (!src) {
        if (el.closest('.piece, tbody') && step)
          motion(el, [{opacity:0,transform:'translateY(-13px)'},{opacity:1,transform:'none'}],400,55*(el.parentNode.rowIndex||1));
        continue;
      }
      const dx = (src.x-dst.x+(src.width-dst.width)/2)/scale;
      const dy = (src.y-dst.y+(src.height-dst.height)/2)/scale;
      if (Math.abs(dx)+Math.abs(dy) < 6) continue;
      shifted++;
      motion(el,[{transform:'translate('+dx+'px,'+dy+'px)',opacity:.35},{transform:'none',opacity:1}],635,
        Math.min(el.parentNode.rowIndex||0,5)*48);
    }
    if (!shifted && !step) view.querySelectorAll('.sheet,.mode,.schema,.sql,.receipt,.model').forEach(enter);
    view.querySelectorAll('.arrow').forEach((el,i) => motion(el,
      [{opacity:0,transform:'scaleX(.2) translateX(-24px)'},{opacity:1,transform:'none'}],445,i*115));
    view.querySelectorAll('.key,.hot,.bad,.lit').forEach((el,i) => motion(el,[{opacity:.52},{opacity:1}],410,Math.min(i,8)*36));
    view.querySelectorAll('.note,.big,.remark').forEach(enter);
    transfer(view, step);
    const cue = view.querySelector('.cue');
    if (cue.textContent) enter(cue,1);
  }

  window.renderStep = ({ slide, index, step, animate }) => {
    for (const tag of stage.querySelectorAll('.flying')) tag.remove();
    const view = slide.querySelector('[data-at="' + step + '"]');
    const before = slide.querySelector('.view:not([hidden])');
    const previous = animate && step && before ? positions(before) : new Map();
    status(slide, index, step);
    for (const panel of slide.querySelectorAll('.view')) panel.hidden = panel !== view;
    for (const host of view.querySelectorAll('[data-set]:empty')) drawTable(host);
    for (const diagram of view.querySelectorAll('.model')) model(diagram, animate);
    if (animate) transition(view,previous,step);
  };
})();
