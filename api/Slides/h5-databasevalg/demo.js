(() => {
  'use strict';
  const stage = document.getElementById('stage');
  const slides = [...stage.querySelectorAll('[data-slide]')];
  const readings = window.coldReadings;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const time = row => row.measured_at.slice(11, 16);
  const number = value => value.toFixed(1).replace('.', ',');
  const byTime = (a, b) => a.measured_at.localeCompare(b.measured_at);
  const deliveries = [0, 1, 3, 3, 2, 4, 5].map(i => readings[i]);
  const unique = [...new Map(deliveries.map(row => [row.event_id, row])).values()];
  const ordered = unique.slice().sort(byTime);
  const latest = ordered.at(-1);
  const peak = Math.max(...ordered.map(row => row.temp_c));
  const alarm = ordered.findIndex((row, i) => {
    const prev = ordered[i - 1];
    return prev && prev.sensor_id === row.sensor_id &&
      Date.parse(row.measured_at) - Date.parse(prev.measured_at) === 60000 &&
      row.temp_c > 8 && prev.temp_c > 8;
  });

  function move(node, x, y = 0, delay = 0) {
    if (reduced.matches || !node) return;
    node.animate([{ transform: 'translate(' + x + 'px,' + y + 'px)' }, { transform: 'translate(0,0)' }],
      { duration: 680, delay, easing: 'cubic-bezier(.27,.08,.2,1)', fill: 'backwards' });
  }
  function trace(node) {
    const length = node.getTotalLength();
    node.animate([{ strokeDasharray: length, strokeDashoffset: length },
      { strokeDasharray: length, strokeDashoffset: 0 }], { duration: 700, easing: 'ease-out' });
  }
  const meter = document.querySelector('#progress');
  meter.innerHTML = '<i></i>'.repeat(slides.length);
  const route = document.querySelector('.route');
  const stations = [
    ['Arduino', 'Aflæs'], ['Raspberry Pi', 'Pak og send'], ['RabbitMQ', 'Levér'],
    ['C#-service', 'Validér'], ['PostgreSQL', '+ TimescaleDB'], ['Grafana', 'Vis historik']
  ];
  route.innerHTML = stations.map(([name, job], i) =>
    `<div><i>${i + 1}</i><strong>${name}</strong><small>${job}</small></div>`).join('') +
    '<b class="packet">m-104</b>';

  function drawRoute(step, animate) {
    const stops = [0, 2, 4, 5];
    const current = stops[step];
    const nodes = [...route.querySelectorAll('div')];
    nodes.forEach((node, i) => node.classList.toggle('visited', i <= current));
    const packet = route.querySelector('.packet');
    packet.style.left = (nodes[current].offsetLeft + nodes[current].offsetWidth / 2) + 'px';
    packet.textContent = step === 3 ? '8,6 °C' : 'm-104';
    if (animate && step) move(packet, nodes[stops[step - 1]].offsetLeft - nodes[current].offsetLeft);
  }

  // A snapshot at 08:03 with one supplemental photo on the same trip.
  const snapshot = ordered.slice(0, 4);
  const event = snapshot.at(-1);
  const photos = [{ trip_id: 'T-42', event_id: event.event_id, object_key: 'T-42/m-104.jpg' }];
  const models = [
    ['Række', 'Én måling pr. række', 'event_id     m-104\nsensor_id    TC-07\nmeasured_at  08:03\ntemp_c       8.6', 'text', 'Indsæt med unikt id'],
    ['Dokument', 'Ét JSON-dokument pr. id', '{ "_id": "m-104",\n  "sensor_id": "TC-07",\n  "measured_at": "08:03",\n  "temp_c": 8.6 }', 'json', 'Opret nyt dokument'],
    ['Nøgle', 'Én værdi pr. sensor', 'latest:TC-07\n↓\nm-104  08:03  8.6', 'text', 'Erstat kun ved nyere tid'],
    ['Objektreference', 'Tur og id peger på en fil', 'T-42  m-104\n↓\nT-42/m-104.jpg', 'text', 'Upload og gem nøglen']
  ];
  const store = document.getElementById('store-lab');
  const choices = store.querySelector('.models');
  const needs = [...store.querySelectorAll('[data-need]')];
  const next = store.querySelector('.primary');
  choices.innerHTML = models.map(([name, hint, value, syntax, write], i) =>
    `<button data-model="${i}"><strong>${name}</strong><span>${hint}</span><i aria-hidden="true">${["▦","{ }","K → V","▧"][i]}</i><pre data-syntax="${syntax}">${value}</pre><span class="tag">${write}</span></button>`).join('');
  let need = 0;
  let model = 2;
  let phase = 0;

  function evaluateModel() {
    const history = snapshot.filter(row => row.sensor_id === event.sensor_id).sort(byTime);
    const hits = photos.filter(photo => photo.trip_id === 'T-42');
    const storage = model === 0 ? 'rækker' : 'dokumenter';
    if (need === 2) {
      if (model === 3) return [hits.length + ' foto', 'Slå trip_id op i metadata. Hent ' + hits[0].object_key + ' med objektnøglen. Nye fotos kræver både fil og reference.'];
      return ['Ingen fotos i dette design', model === 2 ?
        'Seneste værdi indeholder ingen tur eller fotoliste. Tilføj metadata pr. tur og en reference til filen.' :
        'De viste ' + storage + ' har ingen billednøgle. Kobl sensoren til turen via måletiden, og find fotos på trip_id.'];
    }
    if (model === 3) return ['Temperaturen mangler', 'Objektnøglen angiver kun filen. Gem målinger særskilt og forbind dem med event_id, hvis de skal kunne slås op.'];
    if (model === 2 && need === 1) return ['Kun 1 af ' + history.length + ' målinger', 'Samme nøgle erstatter forrige værdi. Gem hver måling med eget id, og gør sensor og tid søgbare.'];
    if (need === 1) return [history.length + ' ' + storage + ' · ' + history.map(row => number(row.temp_c)).join(' → ') + ' °C',
      'Filtrér på sensor og sortér på måletid. Indsæt én gang pr. id, og vedligehold et indeks på sensor og tid.'];
    return [number(history.at(-1).temp_c) + ' °C kl. ' + time(history.at(-1)), model === 2 ?
      'Ét nøgleopslag. Sammenlign måletid ved hver opdatering, så en sen besked ikke ruller værdien tilbage.' :
      'Find sensorens ' + storage + ' og tag den nyeste efter måletid. Et sorteret indeks kan spare arbejde. Historikken bevares.'];
  }

  function showModelMotion() {
    const source = store.querySelector('.parcel b');
    const position = source.getBoundingClientRect();
    const scale = stage.getBoundingClientRect().width / 1600;
    if (phase === 1) [...choices.children].forEach((item, i) => {
      const field = item.querySelector('pre');
      const target = field.getBoundingClientRect();
      move(field, (position.left - target.left) / scale, (position.top - target.top) / scale, 75 * i);
    });
    if (phase === 2) {
      const answer = store.querySelector('.feedback b');
      const target = answer.getBoundingClientRect();
      const from = choices.children[model].getBoundingClientRect();
      move(answer, (from.left-target.left) / scale, -106);
    }
  }
  function drawStore(step, animate) {
    phase = step;
    needs.forEach((item, i) => item.setAttribute('aria-pressed', i === need));
    [...choices.children].forEach((item, i) => {
      item.setAttribute('aria-pressed', i === model);
      item.querySelector('i').hidden = !!step;
      item.querySelector('pre').hidden = item.querySelector('.tag').hidden = !step;
    });
    const [result, reason] = evaluateModel();
    const feedback = store.querySelector('.feedback');
    feedback.innerHTML = [
      'Vælg behov og gæt en model. Hvad kan du hente kl. 08.03, når de første fire målinger er ankommet?',
      'Følg m-104 i alle fire modeller. Hvad kan du nu svare på med dit valg? Se især, hvilke felter der mangler.',
      '<b>' + result + '</b> · ' + reason
    ][step];
    next.textContent = ['Vis lagring', 'Vis resultat', 'Gæt igen'][step];
    next.dataset.slideStep = (step + 1) % 3;
    if (animate) showModelMotion();
  }
  store.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (!button) return;
    if (button === next) {
      const active = store.getAnimations({subtree:true}).filter(a => a.playState === 'running');
      if (active.length) {
        active.forEach(a => a.finish());
        e.stopPropagation();
      } else document.addEventListener('click', showModelMotion, {once:true});
    } else if (button.classList.contains('reset')) {
      need = 0;
      model = 2;
    } else {
      if (button.hasAttribute('data-need')) need = Number(button.dataset.need);
      if (button.hasAttribute('data-model')) model = Number(button.dataset.model);
      drawStore(phase, phase === 2);
    }
  });

  function drawColumns(host, step, animate) {
    host.replaceChildren();
    ordered.forEach((row, i) => {
      [row.event_id, row.sensor_id, time(row), number(row.temp_c)].forEach((value, j) => {
        const cell = document.createElement('span');
        cell.textContent = value;
        if (j === 3) cell.className = 'temp';
        const k = step ? j * ordered.length + i : i * 4 + j;
        const x = k % 4 * 189, y = Math.floor(k / 4) * 67;
        cell.style.left = x + 'px';
        cell.style.top = y + 'px';
        host.append(cell);
        if (animate && step === 1) move(cell, j * 189 - x, i * 67 - y, 35 * i);
        if (animate && step === 2 && j === 3) move(cell, 0, -25, i * 55);
      });
    });
  }
  function drawDeliveries(host, step, animate) {
    const order = [deliveries, unique, ordered][step];
    host.innerHTML = order.map((row, i) =>
      `<div><b>${row.event_id}</b><span>${time(row)}</span><strong>${number(row.temp_c)}°</strong></div>`).join('');
    [...host.children].forEach((item, i) => {
      const row = order[i];
      if (step === 1 && row === event) item.className = 'duplicate-kept';
      if (step === 2 && row === readings[2]) item.className = 'late';
      if (animate && step === 1) move(item, (deliveries.indexOf(row) - i) * 206 - 103);
      if (animate && step === 2) move(item, (unique.indexOf(row) - i) * 206);
    });
  }

  function drawChart(host, step, animate) {
    const x = i => 115 + i * 244;
    const y = t => 310 - (t - 4) * 49;
    const points = ordered.map((r, i) => x(i) + ',' + y(r.temp_c));
    host.innerHTML = `<svg role="img" aria-label="Temperatur pr. minut for TC-07 med grænse ved otte grader" viewBox="0 0 1456 390">
      <path d="M37 ${y(8)}H1419" stroke="#b93d16" stroke-width="3" stroke-dasharray="14 12"/>
      <text x="20" y="${y(8)-14}" fill="#b93d16">8 °C</text>
      <polyline points="${points.join(' ')}"/>
      ${ordered.map((row, i) => `<g text-anchor="middle">
        <circle class="${step && row.temp_c > 8 ? 'hot' : ''}" cx="${x(i)}" cy="${y(row.temp_c)}" r="16"/>
        <text x="${x(i)}" y="${y(row.temp_c) - 25}">${number(row.temp_c)} °C</text>
        <text x="${x(i)}" y="365">${time(row)}</text></g>`).join('')}
      ${step === 2 ? `<path class="alarm-pair" d="M${x(alarm-1)} 128v55h244v-55"/><text text-anchor="middle" x="${x(alarm)-122}" y="229" fill="#b93d16">+ 1 minut</text>` : ''}
    </svg>`;
    if (animate && !step) trace(host.querySelector('polyline'));
    if (animate && step === 1) host.querySelectorAll('.hot').forEach(node => move(node, 0, y(8) - node.cy.baseVal.value));
    if (animate && step === 2) trace(host.querySelector('.alarm-pair'));
  }

  function drawWindows(host, step, animate, summary) {
    host.innerHTML = [0, 2, 4].map(i => {
      const pair = ordered.slice(i, i + 2);
      const mean = (pair[0].temp_c + pair[1].temp_c) / 2;
      const title = time(pair[0]) + ' → før 08:0' + (i + 2);
      return `<div><b>${title}</b>${pair.map(row =>
        `<span class="${!summary && row === readings[2] ? 'moving' : ''}">${summary ? number(row.temp_c) + ' °C' : row.event_id}</span>`).join('')}
        ${summary ? '<strong>' + (step ? mean.toFixed(2).replace('.', ',') + ' °C' : '?') + '</strong>' :
          '<small>' + (step === 2 ? (i === 2 ? 'Læs denne blok' : 'Udelukket') : 'Blok ' + (1 + i/2)) + '</small>'}</div>`;
    }).join('');
    if (!summary) {
      const late = host.querySelector('.moving');
      if (!step) late.style.transform = 'translate(96px,151px)';
      if (animate && step === 1) move(late, 96, 151);
    } else if (animate && step) {
      host.querySelectorAll('strong').forEach((node, i) => move(node, 0, step === 1 ? -80 : -20, 70 * i));
    }
  }

  const pg = 'https://www.postgresql.org/docs/current/';
  const tiger = 'https://www.tigerdata.com/docs/';
  const sources = [
    ['PostgreSQL · Primærnøgler', pg + 'ddl-constraints.html#DDL-CONSTRAINTS-PRIMARY-KEYS'],
    ['PostgreSQL · DISTINCT ON', pg + 'sql-select.html#SQL-DISTINCT'],
    ['PostgreSQL · Indeksets pris', pg + 'indexes-intro.html'],
    ['PostgreSQL · Flere kolonner', pg + 'indexes-multicolumn.html'],
    ['PostgreSQL · EXPLAIN ANALYZE', pg + 'using-explain.html#USING-EXPLAIN-ANALYZE'],
    ['PostgreSQL · JSON og jsonb', pg + 'datatype-json.html'],
    ['TimescaleDB · Hypertabeller', tiger + 'learn/hypertables/understand-hypertables'],
    ['TimescaleDB · Unikke indeks', tiger + 'build/performance-optimization/hypertables-and-unique-indexes'],
    ['TimescaleDB · time_bucket', tiger + 'reference/timescaledb/hyperfunctions/time-series-utilities/time_bucket'],
    ['TimescaleDB · Opdateringsvindue', tiger + 'build/continuous-aggregates/refresh-policies'],
    ['MongoDB · Dokumenter', 'https://www.mongodb.com/docs/manual/data-modeling/embedding/'],
    ['Redis · Værdier pr. nøgle', 'https://redis.io/docs/latest/develop/data-types/strings/'],
    ['Amazon S3 · Objektnøgler', 'https://docs.aws.amazon.com/AmazonS3/latest/userguide/Welcome.html#BasicsKeys'],
    ['ClickHouse · Kolonnelagring', 'https://clickhouse.com/docs/get-started/about/intro#row-oriented-vs-column-oriented-storage'],
    ['PostGIS · ST_DWithin', 'https://postgis.net/docs/ST_DWithin.html'],
    ['RabbitMQ · Genlevering', 'https://www.rabbitmq.com/docs/reliability#consumer'],
    ['Grafana · PostgreSQL', 'https://grafana.com/docs/grafana/latest/datasources/postgres/'],
    ['LUP · H5 · Fag 20556', 'https://lup.dk/notes/857b17e8-5137-4ead-940b-4f2f58175e23']
  ];
  const url = document.querySelector('.url');
  url.value = sources[0][1];
  sources.forEach(([label, address], i) => {
    const link = document.createElement('a');
    link.href = address;
    link.textContent = label;
    link.classList.toggle('active', i === 0);
    // The sandbox blocks popups. Keep the link selectable without navigating the frame.
    link.addEventListener('click', e => {
      e.preventDefault();
      document.querySelector('.sources .active').classList.remove('active');
      link.classList.add('active');
      url.value = address;
      url.focus();
      url.select();
    });
    document.querySelector('.sources').append(link);
  });

  const content = document.querySelector('.files pre');
  function selectFile(file) {
    document.querySelectorAll('[data-file]').forEach(button => button.setAttribute('aria-pressed', file === button.dataset.file));
    content.dataset.syntax = file === 'start.sql' ? 'sql' : file === 'trips.csv' ? 'text' : 'json';
    content.textContent = window.coldFiles[file];
    window.SlideSyntax.highlight(content);
    content.scrollTop = 0;
  }
  document.querySelectorAll('[data-file]').forEach(button => button.addEventListener('click', () => selectFile(button.dataset.file)));
  selectFile('start.sql');
  document.querySelector('#select-file').addEventListener('click', () => {
    const range = document.createRange();
    range.selectNodeContents(content);
    window.getSelection().removeAllRanges();
    window.getSelection().addRange(range);
  });

  const [stamp, value, max] = document.querySelectorAll('.tasks input');
  const [one, two] = document.querySelectorAll('.tasks .hint');
  const decimal = field => /^-?\d+(?:[.,]\d+)?$/.test(field.value.trim()) ? Number(field.value.trim().replace(',', '.')) : NaN;
  function hint(node, message, ok) {
    node.textContent = message;
    node.classList.toggle('ok', ok);
  }
  document.querySelector('#check-results').addEventListener('click', () => {
    const correctTime = stamp.value.trim().replace('.', ':') === time(latest);
    const correctValue = decimal(value) === latest.temp_c;
    const correctPeak = decimal(max) === peak;
    hint(one, !correctTime ? 'Kontrollér tiden i UTC. Sortér efter måletid faldende, og brug formatet hh:mm.' :
      !correctValue ? 'Tidspunktet er rigtigt. Hent temperaturen fra den samme række.' :
        'Korrekt. Tid og temperatur svarer til ' + latest.event_id + '.', correctTime && correctValue);
    hint(two, correctPeak ? 'Korrekt. Du har fundet den højeste temperatur i vinduet.' :
      !Number.isFinite(decimal(max)) ? 'Skriv temperaturen som et tal uden enhed.' :
        'Find den højeste værdi blandt alle målingerne i vinduet. Kontrollér både filter og aggregat.', correctPeak);
  });
  document.querySelector('#reset-results').addEventListener('click', () => {
    stamp.value = value.value = max.value = one.textContent = two.textContent = '';
  });
  for (const field of [stamp, value, max]) field.addEventListener('input', () => {
    (field === max ? two : one).textContent = '';
  });

  const solutions = window.coldFiles['solutions.sql'].split('\n\n');
  function drawAnswer(slide, step, animate) {
    const first = slide.id === 'seneste';
    const result = slide.querySelector('.result');
    const code = solutions[first ? 0 : 1];
    slide.querySelector('code').textContent = step === 1 ?
      (first ? code.replace(' DISTINCT ON (sensor_id)', '') : code.replace('MAX(temp_c) AS peak_c', 'temp_c')) : code;
    const rows = first ? ordered.slice().reverse() : ordered;
    const output = step === 2;
    const selectPeak = !first && output;
    SlideTable.draw(result, {
      title: ['Rådata · UTC', first ? 'Sorteret · UTC' : 'Inden for intervallet', 'Resultat · UTC'][step],
      columns: selectPeak ? ['peak_c'] : step === 1 && !first ? ['temp_c'] : ['sensor_id', 'measured_at', 'temp_c'],
      rows: selectPeak ? [[peak]] : (output ? [latest] : step ? rows : ordered).map(row =>
        step === 1 && !first ? [row.temp_c] : [row.sensor_id, output ? row.measured_at.replace('T', ' ').replace('Z', '+00') : time(row), row.temp_c]),
      marks: output ? [0] : [],
      emphasis: step === 1 && first ? [1] : [],
      animate
    });
    if (animate && step) [...result.querySelectorAll('tbody tr')].forEach((row, i) => {
      const offset = step === 1 && first ? (rows.length-1-2*i)*row.offsetHeight : 0;
      move(row, output ? 95 : 0, offset);
    });
  }

  const answers = { 'quiz-model':1, 'quiz-indeks':2, 'quiz-alarm':0 };
  const votes = {};
  function drawVote(slide, step) {
    slide.querySelectorAll('.quiz button').forEach((button, i) => {
      const selected = votes[slide.id] === i;
      const correct = answers[slide.id] === i;
      button.setAttribute('aria-pressed', selected);
      button.classList.toggle('correct', step && correct);
      button.classList.toggle('wrong', step && selected && !correct);
    });
  }
  stage.addEventListener('click', e => {
    const button = e.target.closest('button');
    if (!button) return;
    if (e.detail) button.blur();
    if (!button.closest('.quiz')) return;
    const slide = button.closest('[data-slide]');
    if (+slide.dataset.step === 0) {
      votes[slide.id] = [...slide.querySelectorAll('button')].indexOf(button);
      drawVote(slide, 0);
    }
  });

  window.renderStep = context => {
    const {slide, index, step, animate} = context;
    const find = selector => slide.querySelector(selector);
    document.querySelector('#counter').textContent = (index + 1) + ' / ' + slides.length + '    ·    Trin ' + (step + 1) + '/' + (Number(slide.dataset.steps || 0) + 1);
    document.querySelector('#chapter').textContent = slide.dataset.chapter;
    [...meter.children].forEach((item, i) => item.className = i === index ? 'now' : i < index ? 'past' : '');
    slide.querySelectorAll('[data-when]').forEach(el => {el.hidden = +el.dataset.when !== step;});
    slide.querySelectorAll('[data-from]').forEach(el => {
      const start = +el.dataset.from;
      el.toggleAttribute('hidden', step < start);
      if (!animate || step !== start) return;
      if (el.localName === 'path') trace(el);
      if (el.localName === 'circle') el.animate([{r:'0px'}, {r:'200px'}], {duration:680});
      if (el.closest('.writes')) move(el, -160, -45);
      if (el.closest('.overlap,.design,.records,.collision')) move(el, 0, -55);
    });

    switch (slide.id) {
      case 'h5-databasevalg':
        find('.trail').innerHTML = (step ? ordered : [latest]).map(row => '<i>' + row.event_id + '</i>').join('');
        if (animate && step) slide.querySelectorAll('i').forEach((item, i) => move(item, (5-i)*92));
        break;
      case 'dataflow': drawRoute(step, animate); break;
      case 'lager': drawStore(step, animate); break;
      case 'dokument':
        find('.cache span').textContent = step === 1 ? '08:02 · 8.2' : '08:03 · 8.6';
        if (animate && step) move(find('.cache span'), -178);
        break;
      case 'foto':
        find('.packet').textContent = step === 2 ? photos[0].object_key : 'T-42';
        if (animate && step) move(find('.packet'), step === 1 ? -421 : -621);
        break;
      case 'kolonner': drawColumns(find('.orientation'), step, animate); break;
      case 'leverancer': drawDeliveries(find('.rail'), step, animate); break;
      case 'alarm': drawChart(find('.chart'), step, animate); break;
      case 'chunks': drawWindows(find('.time-blocks'), step, animate, false); break;
      case 'interval': window.drawInterval(context); break;
      case 'vinduer': drawWindows(find('.buckets'), step, animate, true); break;
      case 'aggregation': window.drawAggregate(context); break;
      case 'bevaring':
        if (animate && step === 1) find('.retention div:last-child span').animate([{transform:'none'}, {transform:'translateY(-76px)'}], {duration:600});
        if (animate && step === 2) find('.retention div:nth-child(3) span').animate([{clipPath:'inset(0 0 0 50%)'}, {clipPath:'inset(0)'}], {duration:680});
        break;
      case 'seneste': case 'maksimum': drawAnswer(slide, step, animate); break;
      default: if (Object.hasOwn(answers, slide.id)) drawVote(slide, step);
    }
  };
})();
