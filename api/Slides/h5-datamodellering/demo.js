(() => {
  'use strict';
  const stage = document.querySelector('#stage');
  const get = (scope, selector) => scope.querySelector(selector);
  const all = (scope, selector) => [...scope.querySelectorAll(selector)];
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const readings = coldLab['readings.jsonl'].trim().split(/\r?\n/).map(line => JSON.parse(line));
  const arrivals = [0, 1, 3, 3, 2, 4, 5].map(i => readings[i]);
  const shipments = ['D-1', 'D-2'];
  const hot = row => row.temp_c > 8;
  const time = row => row.measured_at.slice(11, 16);
  const format = (n, digits = 1) => n.toFixed(digits).replace('.', ',');
  const label = row => row.event_id;
  const countHot = rows => rows.filter(hot).length;
  const unique = rows => [...new Map(rows.map(row => [label(row), row])).values()];
  const byTime = (a, b) => Date.parse(a.measured_at) - Date.parse(b.measured_at);
  function audit(rows) {
    const clean = unique(rows).sort(byTime);
    const previous = new Map();
    const alarm = clean.find(row => {
      const prev = previous.get(row.sensor_id);
      previous.set(row.sensor_id, row);
      return prev && hot(prev) && hot(row) && Date.parse(row.measured_at) - Date.parse(prev.measured_at) === 60000;
    });
    const count = countHot(clean);
    return clean.length + ' målinger · ' + count + (count === 1 ? ' overskridelse · ' : ' overskridelser · ') +
      (alarm ? 'alarm kl. ' + time(alarm).replace(':', '.') + ' UTC' : 'ingen alarm');
  }

  // Positions are in stage coordinates even in a scaled or fullscreen iframe.
  function positions(slide) {
    const scale = stage.getBoundingClientRect().width / 1600;
    return new Map(all(slide, '[data-move]').map(el => {
      const rect = el.getBoundingClientRect();
      return [el.dataset.move, { x: rect.x / scale, y: rect.y / scale }];
    }));
  }
  function move(slide, before) {
    const after = positions(slide);
    for (const el of all(slide, '[data-move]')) {
      const start = before.get(el.dataset.move) || before.get(el.dataset.origin);
      const end = after.get(el.dataset.move);
      if (!start || !end || (start.x === end.x && start.y === end.y)) continue;
      el.animate([{ transform: 'translate(' + (start.x - end.x) + 'px,' + (start.y - end.y) + 'px)' },
        { transform: 'none' }], { duration: 720, easing: 'cubic-bezier(.2,.72,.24,1)' });
    }
    for (const path of all(slide, '[data-draw]')) {
      const length = path.getTotalLength();
      path.animate([{ strokeDasharray: length, strokeDashoffset: length },
        { strokeDasharray: length, strokeDashoffset: 0 }], { duration: 650, easing: 'ease-out' });
    }
  }
  const motion = () => stage.getAnimations({subtree:true}).filter(a => a.playState === 'running');
  function finish() { for (const a of motion()) a.finish(); }
  function press(slide, name, value) {
    for (const button of all(slide, '[data-' + name + ']')) {
      button.setAttribute('aria-pressed', String(button.dataset[name] === value));
    }
  }
  function feedback(slide, text, good) {
    const node = get(slide, '.feedback');
    node.textContent = text;
    node.className = 'feedback' + (good == null ? '' : good ? ' right' : ' wrong');
  }
  function svg(w, h, content, title) {
    return `<svg viewBox="0 0 ${w} ${h}" role="img" aria-label="${title}">${content}</svg>`;
  }
  function plot(slide, rows, threshold, maxLine = false) {
    const x = i => 100 + i * 122;
    const y = t => 381 - (t - 3) * 51;
    const grid = [4, 6, 8].map(t => `<path d="M58 ${y(t)}H758" class="grid"/><text x="8" y="${y(t)+9}">${t}</text>`).join('');
    const path = rows.map((row,i) => (i ? 'L' : 'M') + x(i) + ' ' + y(row.temp_c)).join(' ');
    const dots = rows.map((row,i) => `<g class="${threshold && hot(row) ? 'hot' : ''}">
      <circle cx="${x(i)}" cy="${y(row.temp_c)}" r="13"/>
      <text x="${x(i)}" y="${y(row.temp_c)-26}" text-anchor="middle" class="value">${format(row.temp_c)}</text>
      <text x="${x(i)}" y="426" text-anchor="middle">${time(row)}</text></g>`).join('');
    const limit = maxLine ? Math.max(...rows.map(r => r.temp_c)) : 8;
    get(slide, '.plot').innerHTML = svg(780,460,`<text x="5" y="42">°C</text>${grid}
      ${threshold ? `<path data-draw class="limit" d="M58 ${y(limit)}H758"/>` : ''}
      <path class="line" d="${path}"/>${dots}`, rows.map(r => time(r)+' '+format(r.temp_c)+' °C').join(', '));
  }
  function tile(row, key = label(row), flag = false) {
    return `<div class="tile${flag ? ' high' : ''}" data-move="${key}">
      <span>${label(row)}</span><strong>${format(row.temp_c)}°</strong><small>${time(row)}</small></div>`;
  }
  function grain(slide, step) {
    const mode = ['', 'event', 'trip', 'hour'][step];
    press(slide, 'grain', mode);
    const groups = new Map();
    for (const row of readings) {
      const key = mode === 'trip' ? 'T-42' : mode === 'hour' ? row.sensor_id + ' · ' + row.measured_at.slice(0,13).replace('T',' ') + ' UTC' : row.event_id;
      if (!groups.has(key)) groups.set(key, []);
      groups.get(key).push(row);
    }
    const summary = step > 1;
    const bins = [...groups].map(([key,rows]) => `<div class="bin">
      ${rows.map(r => tile(r)).join('')}
      ${!step ? '' : summary ?
        `<b>${key} &nbsp;·&nbsp; ${rows.length} målinger &nbsp;·&nbsp; ${countHot(rows)} over grænsen &nbsp;·&nbsp; maks. ${format(Math.max(...rows.map(r => r.temp_c)))} °C</b>` :
        '<b>1 række</b>'}</div>`).join('');
    get(slide,'.buckets').innerHTML = `<div class="bins level-${step}">${bins}</div>`;
    const questions = ['Alarmens minut?', 'Antal pr. tur?', 'Maks. pr. sensortime?'];
    const answers = [[], [true,true,true], [false,true,false], [false,false,true]][step];
    get(slide,'.capabilities').innerHTML = questions.map((text,i) =>
      `<div>${text}<b class="${!step ? '' : answers[i] ? 'yes' : 'no'}">${!step ? '?' : answers[i] ? 'Ja' : 'Nej'}</b></div>`).join('');
    get(slide,'.cue').textContent = [
      'Vælg en rækkeenhed. Kan du stadig svare på alle tre spørgsmål, når du kun beholder de nye rækker?',
      'Seks rækker bevarer id, tidspunkt, værdi, tur og sensor. Du kan selv danne begge oversigter bagefter.',
      'Én turrække. De enkelte tidspunkter og sensorfordelingen er væk. En tur kan krydse en timegrænse.',
      'Én række pr. sensor og UTC-time. Vi har mistet rækkefølgen og turnummeret. Flere ture kan ligge i samme time.'
    ][step];
  }
  function temperature(slide, step) {
    const method = ['SUM', 'AVG', 'MAX'][step];
    const temps = readings.map(r => r.temp_c);
    const sum = temps.reduce((s,n) => s+n,0);
    const value = [sum, sum/temps.length, Math.max(...temps)][step];
    plot(slide, readings, step === 2, true);
    press(slide, 'calc', method);
    get(slide, 'pre').textContent = 'SELECT ' + method + "(temp_c)\nFROM readings\nWHERE trip_id = 'T-42';";
    get(slide, '.metric').textContent = format(value,step === 1 ? 2 : 1) + ' °C';
    feedback(slide, [
      'Summen lægger temperaturer fra forskellige minutter sammen. Ingen måling var så høj.',
      'Gennemsnittet beskriver de seks observationer under ét. Det skjuler spidsen.',
      'Maksimum er den varmeste måling, m-104. Alene fortæller den ikke, hvor længe det var varmt.'
    ][step], step === 2);
  }
  function pipeline(slide, step) {
    const stations = ['Arduino','Raspberry Pi','RabbitMQ','C#-service','PostgreSQL','Grafana'];
    const active = [0,2,3,5][step];
    get(slide,'.route').innerHTML = stations.map((name,i) => `<div class="${i<=active?'visited':''}">
      ${i===active?'<b data-move="packet">m-103</b>':''}<i></i>${name}</div>`).join('');
    const row = {...readings[2]};
    if (step >= 2) row.trip_id = 'T-42';
    get(slide,'pre').textContent = JSON.stringify(row,null,2);
  }
  function stream(slide, step) {
    const rows = step ? unique(arrivals) : arrivals;
    if (step >= 2) rows.sort(byTime);
    const tiles = rows.map((r,i) => tile(r, i===3 && !step ? 'duplicate' : label(r), step===3 && hot(r))).join('');
    get(slide,'.stream').innerHTML = tiles + (step ? '<div class="removed" data-move="duplicate">m-104<br>×</div>' : '');
    get(slide,'.alarm-result').textContent = audit(arrivals);
  }
  function alarm(slide, step) {
    const v = get(slide,'input').value.trim().replace(',','.');
    const valid = /^\d+(\.\d)?$/.test(v) && +v >= 3 && +v <= 9;
    const rows = arrivals.map(r => label(r)==='m-103' && step && valid ? {...r, temp_c:+v} : r);
    plot(slide,unique(rows).sort(byTime),true);
    if (!step) return feedback(slide, 'Grafen viser startdata. Forudsig udfaldet, før du beregner med den nye værdi.');
    if (!valid) return feedback(slide,'Skriv en værdi fra 3,0 til 9,0 med højst én decimal. Grafen viser startdata.',false);
    feedback(slide, audit(rows) + '. ' + (+v>8 ? 'Begge minutter er over grænsen.' : 'Kun m-104 er over grænsen.'),true);
  }

  function relations(slide, step) {
    const lab = slide.id === 'facit-model';
    const box = (x,y,title,sub) => `<g transform="translate(${x} ${y})">
      <rect width="286" height="118" rx="10"/><text x="143" y="46" class="entity">${title}</text>
      <text x="143" y="88">${sub}</text></g>`;
    const edge = (path, x, y, endX, endY, n = '0…*') =>
      `<path data-draw d="${path}"/><text x="${x}" y="${y}">1</text><text x="${endX}" y="${endY}">${n}</text>`;
    let drawing = box(436,198,lab?'trips':'Tur', lab?'PK trip_id':'T-42');
    if (!lab) drawing += box(4,198,'Kølebil','TR-07') + edge('M290 257H436',309,240,394,240);
    if (step) {
      drawing += box(935,27,lab?'readings':'Måling',lab?'PK event_id':'m-103') +
        edge('M722 229H825V123H935',744,212,891,161);
      if (lab) drawing += '<text x="1052" y="196">FK (trip_id, sensor_id)</text>';
      else drawing += box(436,27,'Sensor','TC-07') + edge('M722 65H935',744,48,892,48);
    }
    if (step===2) drawing += box(935,347,lab?'deliveries':'Leverance',lab?'PK delivery_id':'D-1') +
      edge('M722 284H825V406H935',744,267,892,388) + (lab?'<text x="1078" y="504">FK trip_id</text>':'');
    if (lab) drawing += '<text x="200" y="246">Én række pr. tur</text><text x="200" y="286">0…* = nul eller flere</text>';
    get(slide,'.relations').innerHTML = svg(1230,510,drawing,lab?'Fremmednøgler i kildetabellerne':'Kardinaliteter mellem tur og hændelser');
  }
  function facts(slide, step) {
    const fields = [['event_id','m-103'],['measured_at','08:02 UTC'],['temp_c','8.2'],['trip_id','T-42'],['sensor_id','TC-07']];
    const cell = ([field,value]) => `<div data-move="${field}"><small>${field}</small><b>${value}</b></div>`;
    const block = (name,fields) => '<div><h3>' + name + '</h3><div class="cells">' + fields.map(cell).join('') + '</div></div>';
    get(slide,'.classification').innerHTML = !step ? block('Hændelse med turnummer',fields) :
      block('Fakta · hændelse og mål',fields.slice(0,3)) +
      (step === 1 ? block('Kontekst',fields.slice(3)) : block('Tur', fields.slice(3,4)) + block('Sensor',fields.slice(4)));
  }
  function keys(slide, step) {
    get(slide,'.lookup').innerHTML = `
      <div class="source-row">m-103 <b data-move="source-trip">T-42</b></div>
      <div class="key-row"><strong>dim_trip</strong><span>trip_id<b ${step?'data-move="match" data-origin="source-trip"':''}>T-42</b></span>
        <span>trip_key · PK<b data-move="key">17</b></span></div>
      <div class="key-row"><strong>fact_reading</strong><span>event_id<b>m-103</b></span>
        <span>trip_key · FK<b>${step===2?'<i data-move="foreign" data-origin="key">17</i>':'?'}</b></span></div>`;
  }
  const questions = {
    'designvalg': [1, 'Når dim_trip gemmer regionen direkte, gentages den for hver tur. Et fælles depot giver ét sted at opdatere. Star giver en kortere vej til regionen.'],
    'svar-alarm': [1, 'Maksimum viser, om grænsen blev passeret. To overskridelser kan ligge langt fra hinanden. Vi har brug for de enkelte måletider for at påvise alarmen.'],
    'svar-region': [0, 'Fra målingen følger vi trip_key, depot_key og region_key. Hvert opslag skal matche én række. Tre opslag giver stadig én række pr. måling.'],
    'svar-par': [2, 'Hver af de seks målinger fik to match på trip_id. EXISTS tester kun, om mindst ét match findes. Vi får seks målinger og to overskridelser.']
  };
  const answers = new Map();
  function question(slide, step) {
    const [correct, explanation] = questions[slide.id];
    const answer = answers.get(slide.id);
    press(slide, 'answer', answer);
    for (const b of all(slide,'[data-answer]')) b.classList.toggle('correct', !!step && Number(b.dataset.answer)===correct);
    const prefix = answer == null ? '' : Number(answer) === correct ? 'Rigtigt. ' : 'Se på, hvad én række indeholder. ';
    feedback(slide,step ? prefix+explanation : answer == null ? 'Vælg et svar, eller lad klassen stemme.' : 'Valget er gemt. Begrund dit svar.', step && answer != null ? Number(answer)===correct : null);
    if (slide.id === 'designvalg') get(slide,'.depots').innerHTML = ['T-42','T-43'].map((t,i) =>
      `<div>${t} <b data-move="d${i}">${step?'→ 5':'Viborg · Central'}</b></div>`).join('') +
      (step ? '<div data-move="depot" data-origin="d0">5 · Viborg → Central</div>' : '');
  }

  function paired(slide, step) {
    const prediction = get(slide,'input').value.trim();
    const pairs = readings.flatMap(r => shipments.map(id => ({...r, delivery_id:id})));
    const sample = readings[2];
    let html = '';
    for (const r of readings) {
      const shown = step === 3 || (step === 2 && r === sample);
      const key = label(r);
      const cell = (id, index) => `<div class="pair ${r===sample && step>=2?'trace':''}" data-move="${key}-${index}" data-origin="${key}-0">
        ${key} <span>${r.temp_c.toFixed(1)}</span> ${id ? '<b>'+id+'</b>' : ''}</div>`;
      html += `<div class="pair-column">${shown ? shipments.map(cell).join('') : cell('',0)}</div>`;
    }
    get(slide,'.pairs').innerHTML = `<div class="delivery-row">
      <strong>trip_id = T-42</strong>${step ? shipments.map(id=>'<b data-move="'+id+'" data-origin="trip-id">'+id+'</b>').join('') : '<b data-move="trip-id">0 leverancer</b>'}
      <span data-move="count">${step===3 ? pairs.length+' par · '+countHot(pairs)+' over grænsen' : readings.length+' målinger · '+countHot(readings)+' over grænsen'}</span></div>
      <div class="pair-grid">${html}</div>`;
    get(slide,'[data-add]').disabled = step > 0;
    get(slide,'[data-join]').disabled = step===0 || step>=2;
    get(slide,'[data-all]').hidden = step !== 2;
    const valid = /^\d+$/.test(prediction);
    const good = valid && +prediction === pairs.length;
    const result = prediction === '' ? '' : good ? 'Rigtigt. ' : 'Dit gæt ramte ikke antallet af par. ';
    feedback(slide,[
      'Seks målinger er registreret. Tilføj begge leverancer på T-42, og gæt antallet af rækker.',
      'Giv et bud, før du kører forespørgslen. Hvilket felt bruges til at danne par?',
      'Følg m-103. Den matcher både D-1 og D-2, fordi begge har samme trip_id. Hvad med de andre fem?',
      result + readings.length+' × '+shipments.length+' giver '+pairs.length+' par. Begge varme målinger tælles også to gange.'
    ][step], step===3 && prediction ? good : null);
  }

  const counts = 'COUNT(*) AS reading_count,\n  COUNT(*) FILTER (WHERE temp_c > 8.0) AS exceedance_count';
  function sql(method, zero = false) {
    if (method === 'group') return `WITH m AS (
  SELECT trip_id, ${counts.replace('\n','\n  ')}
  FROM readings GROUP BY trip_id
), d AS (
  SELECT trip_id, COUNT(*) AS delivery_count
  FROM deliveries${zero?' WHERE FALSE':''} GROUP BY trip_id
)
SELECT m.*, COALESCE(d.delivery_count, 0) AS delivery_count
FROM m LEFT JOIN d USING (trip_id);`;
    const clause = {
      join: '\nJOIN deliveries d USING (trip_id)',
      exists: '\nWHERE EXISTS (\n  SELECT 1 FROM deliveries d\n  WHERE d.trip_id = r.trip_id\n)',
      nojoin: ''
    }[method];
    return 'SELECT r.trip_id, ' + counts + '\nFROM readings r' + clause + '\nGROUP BY r.trip_id;';
  }
  function report(slide, method, quantity) {
    const rows = method === 'join' ? readings.flatMap(r => Array(quantity).fill(r))
      : method === 'exists' && !quantity ? [] : readings;
    const host = get(slide,'.report');
    if (!rows.length) {
      host.textContent = '0 rows';
      return;
    }
    const cells = [['trip_id','T-42'],['reading_count',rows.length],['exceedance_count',countHot(rows)]];
    if (method==='group') cells.push(['delivery_count',quantity]);
    host.innerHTML = cells.map(([name,value]) => `<div><span>${name}</span><b data-move="${name}" class="v${value}">${value}</b></div>`).join('');
  }
  const reports = new Map();
  function repair(slide, step) {
    const { purpose, method, quantity } = reports.get(step) || {
      purpose:['eligible','all','eligible','both'][step], method:['join','nojoin','exists','group'][step], quantity:2
    };
    get(slide,'#purpose').value = purpose;
    get(slide,'#quantity').value = quantity;
    press(slide,'method',method);
    get(slide,'pre').textContent = sql(method);
    report(slide, method, quantity);
    const good = {eligible:'exists', all:'nojoin', both:'group'}[purpose] === method;
    const advice = {
      all:'Alle målte ture skal med. Leverancerne er overflødige.',
      eligible:'Test, om mindst én leverance findes, uden at danne par.',
      both:'Begge optællinger skal være på turniveau før dit JOIN.'
    }[purpose];
    const why = {
      join:quantity === 0 ? 'Et indre JOIN fjerner turen.' : quantity===1 ? 'Kun ét match skjuler problemet. Prøv to.' : 'Hver måling optræder to gange.',
      nojoin:'Forespørgslen tæller alle målinger, uanset leverancer.',
      exists:'EXISTS udelader ture uden leverancer og gentager aldrig målingen.',
      group:'En række pr. tur på begge sider bevarer måletallene og viser også leverancerne.'
    }[method];
    const extra = purpose==='all' && method==='group';
    feedback(slide, why + (good ? ' Det opfylder formålet.' : extra ? ' Det virker, men du kan undvære leverancerne.' : ' ' + advice), good || extra);
  }
  function rollup(slide, step) {
    const group = (name,rows) => '<div><h3>'+name+'</h3><div>'+rows.map((v,i)=>
      `<b data-move="${name+i}">${v}</b>`).join('')+'</div></div>';
    get(slide,'.rollup').innerHTML = group('readings',step?['T-42 · 6 målinger · 2 over grænsen']:readings.map(label))+
      group('deliveries',step?['T-42 · 2 leverancer']:shipments)+
      (step===2?'<div data-move="out" data-origin="readings0">T-42 &nbsp;·&nbsp; 6 &nbsp;·&nbsp; 2 &nbsp;·&nbsp; 2</div>':'');
  }
  function distinct(slide, step) {
    const same = get(slide,'input').checked;
    const mode = ['pair','event','value','value'][step];
    press(slide,'projection',mode);
    const fields = {pair:'r.event_id, d.delivery_id', event:'r.event_id', value:'r.temp_c'}[mode];
    get(slide,'pre').textContent = 'SELECT DISTINCT ' + fields + '\nFROM readings r JOIN deliveries d USING (trip_id);';
    const set = new Map();
    for (const [i,r] of readings.entries()) {
      const temp = same && i===5 ? readings[4].temp_c : r.temp_c;
      for (const id of shipments) {
        const value = mode==='pair' ? label(r)+' · '+id : mode==='event' ? label(r) : temp.toFixed(1);
        if (!set.has(value)) set.set(value,label(r)+id);
      }
    }
    get(slide,'.unique').innerHTML = '<strong>'+set.size+' rækker</strong><div>'+
      [...set].map(([value,key])=>`<span data-move="${key}">${value}</span>`).join('')+'</div>';
    get(slide,'.cue').textContent = mode==='pair' ? 'Alle par er forskellige. Hvad sker der, hvis vi kun vælger event_id?' :
      mode==='event' ? 'Seks unikke id’er ser rigtigt ud. JOIN danner stadig tolv par. En tur uden leverancer ville helt mangle.' :
      same ? 'Simulation. To målinger på 4,7 °C bliver til én værdi. Vi mister en reel hændelse, fordi vi sammenligner temperaturer i stedet for id’er.' :
      'Seks temperaturer, fordi alle værdier tilfældigvis er forskellige. Prøv at give m-106 samme værdi som m-105.';
  }

  let file = 'setup.sql';
  function showFile(slide, name) {
    const pre = get(slide,'.file');
    if (pre.dataset.file === name) return;
    press(slide, 'file', name);
    pre.dataset.file = name;
    pre.dataset.syntax = name.endsWith('.sql') ? 'sql' : name.endsWith('.jsonl') ? 'json' : 'text';
    pre.textContent = coldLab[name].trimEnd();
    pre.scrollTop = 0;
    pre.scrollLeft = 0;
  }
  function verify(slide, step, animate) {
    const hotRows = readings.flatMap((r,i) => hot(r) ? [i] : []);
    SlideTable.draw(get(slide,'.verify'), {
      title:'readings', suffix:'T-42 · 2027-03-17 UTC',
      columns:['event_id','measured_utc','temp_c','exceeded'],
      rows:readings.map(r => [label(r),time(r),r.temp_c.toFixed(1),step===2 ? String(hot(r)) : '?']),
      marks: step===2 ? hotRows : [], animateRows:hotRows, animate: animate && step===2
    });
  }
  function finalSQL(slide,step) {
    const query = sql('group',step===2);
    get(slide,'pre').textContent = step ? query : query.split('), d AS')[0] + ')\nSELECT * FROM m;';
    report(slide,'group',step===2?0:2);
  }

  const handlers = {
    beslutning: (s,n) => plot(s,readings,n>0), grain, temperatur:temperature,
    'fra-sensor':pipeline, ankomst:stream, alarm, sammenhaenge:relations, fakta:facts, noegler:keys,
    leverancer:paired, 'ret-join':repair, 'to-optaellinger':rollup, distinct,
    startfiler: s => showFile(s,file), 'facit-model':relations, 'facit-tal':verify,
    'facit-sql':finalSQL, kontrolfil: s => showFile(s,'solution.sql')
  };
  const slides = all(stage,'[data-slide]');
  const chapters = all(stage,'nav button');
  let active;
  function draw({slide,index,step,animate}) {
    const before = animate && active?.slide === slide ? positions(slide) : null;
    active = {slide,index,step};
    const chapter = chapters.filter(b => slides.indexOf(document.getElementById(b.dataset.slideJump)) <= index).at(-1);
    for (const b of chapters) b.classList.toggle('here',b===chapter);
    stage.classList.toggle('dark',slide.classList.contains('night'));
    get(stage,'.meter').textContent = (index+1)+' / '+slides.length;
    get(stage,'.meter').dataset.phase = slide.dataset.steps==='0' ? '' : 'Trin '+(step+1)+'/'+(Number(slide.dataset.steps)+1);
    for (const el of all(slide,'[data-at]')) el.hidden = Number(el.dataset.at)!==step;
    for (const el of all(slide,'[data-from]')) el.hidden = Number(el.dataset.from)>step;
    if (get(slide,'.schema')) return window.renderSchema({ slide, step, animate });
    if (slide.classList.contains('question')) question(slide,step);
    if (slide.id==='distinct') get(slide,'input').checked = duplicateChoice.get(step) ?? (step===3);
    handlers[slide.id]?.(slide,step,animate);
    if (before) move(slide,before);
  }
  const duplicateChoice = new Map();
  // Use the common player's step controls so the parent and offline export stay in sync.
  function go(step, animate = true) {
    finish();
    const {slide} = active;
    const before = animate && !reduced.matches && positions(slide);
    const control = document.createElement('button');
    control.hidden = true;
    control.dataset.slideStep = step;
    slide.append(control);
    control.click();
    control.remove();
    if (before) move(slide,before);
  }
  function setReport(method) {
    const {slide,step} = active;
    reports.set(step,{method:method || get(slide,'.methods [aria-pressed=true]').dataset.method,
      purpose:get(slide,'#purpose').value, quantity:Number(get(slide,'#quantity').value)});
    go(step);
  }
  stage.addEventListener('change',e => {
    if (e.target.matches('#purpose,#quantity')) setReport();
    if (e.target.id==='same') {
      duplicateChoice.set(active.step,e.target.checked);
      go(active.step);
    }
  });
  stage.addEventListener('input',e => {
    if (e.target.id==='reading' && active.step) go(0,false);
    if (e.target.id==='prediction' && active.step>1) go(1,false);
  });
  stage.addEventListener('keydown',e => {
    if (e.key!=='Enter' || e.repeat) return;
    if (e.target.id==='prediction' && active.step===1) get(active.slide,'[data-join]').click();
    if (e.target.id==='reading') go(1);
  });
  stage.addEventListener('click', e => {
    const {slide,step} = active;
    const link = e.target.closest('.sources a');
    if (link) {
      e.preventDefault();
      const url = get(slide,'#url');
      url.value = link.href;
      url.select();
      return;
    }
    const b = e.target.closest('button');
    if (!b) return;
    if (e.detail && !b.closest('.schema')) b.blur();
    const d = b.dataset;
    if ('slideStep' in d || 'slideJump' in d || b.closest('.schema')) return;
    if ('reset' in d) {
      answers.delete(slide.id);
      if (slide.id==='ret-join') reports.clear();
      if (slide.id==='distinct') duplicateChoice.clear();
      for (const input of all(slide,'input')) input.value = input.defaultValue;
      go(0,false);
    } else if (d.grain) go(['','event','trip','hour'].indexOf(d.grain));
    else if (d.calc) go(['SUM','AVG','MAX'].indexOf(d.calc));
    else if ('run' in d || 'add' in d) go(1);
    else if ('join' in d) {
      const v = get(slide,'input').value.trim();
      if (!/^\d+$/.test(v)) return feedback(slide,'Giv et gæt i hele, ikke-negative tal, før du kører JOIN.',false);
      go(2);
    } else if ('all' in d) go(3);
    else if (d.method) setReport(d.method);
    else if (d.projection) {
      const target = ['pair','event','value'].indexOf(d.projection);
      duplicateChoice.set(target,get(slide,'input').checked);
      go(target);
    } else if ('answer' in d) {
      answers.set(slide.id,d.answer);
      go(0,false);
    } else if (d.file) {
      file = d.file;
      go(0,false);
    } else if ('select' in d) {
      const pre = get(slide,'.file');
      pre.focus({preventScroll:true});
      const selection = getSelection();
      selection.selectAllChildren(pre);
    }
  });
  window.renderStep = draw;
})();
