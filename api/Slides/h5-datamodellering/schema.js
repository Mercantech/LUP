(() => {
  'use strict';

  const tasks = ['temp_c', 'sensor_id', 'truck_id', 'region_name'];
  const tables = {
    dim_sensor: ['sensor_key', 'sensor_id'],
    fact_reading: ['event_id', 'measured_at', 'temp_c', 'trip_key', 'sensor_key'],
    dim_trip: ['trip_key', 'trip_id', 'truck_id', 'depot_name', 'region_name']
  };
  const hints = {
    temp_c: 'Temperaturen kan ændre sig fra minut til minut. Hvor gemmer vi én værdi pr. måling?',
    sensor_id: 'Flere ture kan bruge den samme sensor. Hvilken tabel identificerer sensoren?',
    truck_id: 'I vores model har hver tur én bil. Hvilken tabel beskriver turen?',
    region_name: 'Regionen beskriver turens depot. Hvor står depotet i stjernen?'
  };
  const explanations = {
    temp_c: 'Temperaturen hører til én måling. Vi kan teste den mod grænsen på 8,0 °C.',
    sensor_id: 'TC-07 identificerer sensoren. Mange målinger peger på samme sensor med nøglen 7.',
    truck_id: 'TR-07 kører hele turen T-42. Bilens id står én gang på turen og kan findes via nøglen 17.',
    region_name: 'I stjernen står region og depot på turen. Flere ture kan derfor gentage det samme regionsnavn.',
    event_id: 'm-103 identificerer én måling. En ny kopi af samme hændelse skal ikke oprette endnu en række.',
    measured_at: 'Måletiden hører til den enkelte måling. Den afgør rækkefølgen, selv når beskeder ankommer for sent.',
    trip_key: 'Fremmednøglen 17 peger på præcis én tur. Alle seks målinger kan bruge den samme nøgle.',
    sensor_key: 'Fremmednøglen 7 peger på sensoren TC-07. Sensorens primærnøgle er unik i dimensionen.',
    trip_id: 'T-42 er turens id i kildesystemet. I faktatabellen bruger vi i stedet surrogatnøglen 17.',
    depot_name: 'Viborg beskriver turens depot. I stjernen kan vi læse depot og region fra samme række.'
  };
  const sample = {
    sensor_key: 7, sensor_id: 'TC-07', event_id: 'm-103', measured_at: '08:02 UTC',
    temp_c: '8.2', trip_key: 17, trip_id: 'T-42', truck_id: 'TR-07', depot_name: 'Viborg',
    region_name: 'Central', depot_key: 1, region_key: 2
  };
  const placed = new Set();
  const choices = new Map();
  const comparison = new Map();
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const reset = '<button type="button" class="sc-reset" data-slide-step="0">Nulstil</button>';

  function edge(d, side, active, join) {
    return `<path d="${d}" class="${active ? 'sc-lit' : ''}" data-join="${join}" pathLength="1"></path>` +
      side.map(([x, y], i) => `<text x="${x}" y="${y}">${i ? '1' : 'N'}</text>`).join('');
  }

  function table(name, fields, build, links = [], focus) {
    const title = build
      ? `<button type="button" data-place="${name}" class="sc-name">${name}<span>${build.selected ? 'Vælg' : 'Vis nøgle'}</span></button>`
      : `<div class="sc-name">${name}</div>`;
    const rows = fields.map(field => {
      if (build && build.missing.includes(field))
        return '<div class="sc-row sc-empty" aria-label="Ledig plads">···</div>';
      const key = name === 'fact_reading' ? 'event_id' : name.slice(4) + '_key';
      const role = field === key ? 'PK' : field.endsWith('_key') ? 'FK' : '';
      const linked = links.includes(field);
      const style = 'sc-row' + (linked ? ' sc-link' : '') + (focus === field ? ' sc-focus' : '');
      const body = `<span class="sc-key">${role}</span><span>${field}</span><span class="sc-value">${sample[field]}</span>`;
      return build
        ? `<button type="button" class="${style}" data-inspect="${field}" data-move="${field}">${body}</button>`
        : `<div class="${style}" data-move="${field}">${body}</div>`;
    }).join('');
    return `<div class="sc-table sc-${name}${build?.wrong === name ? ' sc-miss' : ''}">${title}${rows}</div>`;
  }

  function buildState(step) {
    const missing = tasks.filter((field, i) => i >= step && !placed.has(field));
    const { pending, focus, wrong } = choices.get(step) || { focus: tasks[step - 1] };
    const selected = missing.includes(pending) ? pending : missing[0];
    return { missing, selected, focus, wrong: selected === pending && wrong };
  }

  function star(step) {
    const state = buildState(step);
    const { missing, selected, focus, wrong } = state;
    const links = tables.dim_sensor.includes(focus) ? ['sensor_key']
      : tables.dim_trip.includes(focus) ? ['trip_key']
      : focus || choices.get(step)?.pending ? ['sensor_key', 'trip_key'] : [];
    const bank = tasks.map(field => {
      const open = missing.includes(field);
      return `<button type="button" data-pick="${field}" aria-pressed="${field === selected}"
        ${open ? `data-move="${field}"` : 'class="sc-done"'}>${field}</button>`;
    }).join('');
    const message = wrong ? hints[selected] : explanations[focus] || 'Hver række i midten beskriver én måling. Hvilke felter beskriver i stedet turen eller sensoren?';
    const action = selected ? `Placér <b>${selected}</b> ved at vælge et tabelnavn.` : 'Alle felter er placeret.';
    return `<div class="sc-tools"><strong>Vælg felt</strong>${bank}${reset}</div>
      <div class="sc-task">${action} Klik på et udfyldt felt for at følge forbindelsen.</div>
      <svg class="sc-lines" viewBox="0 0 1456 495" aria-hidden="true">
        ${edge('M522 419 C418 419 460 288 360 288', [[497,402], [383,272]], links.includes('sensor_key'), 'sensor_key')}
        ${edge('M934 367 C1000 367 1000 211 1068 211', [[960,389], [1046,193]], links.includes('trip_key'), 'trip_key')}
      </svg>
      ${Object.entries(tables).map(([name, fields]) => table(name, fields, state, links, focus)).join('')}
      <div class="sc-note ${wrong ? 'sc-error' : ''}" role="status">
        <strong>${wrong ? 'Prøv igen' : focus || 'Fakta eller dimension?'}</strong> ${message}
      </div>`;
  }

  function query(snow) {
    const region = snow ? 'r.region_name' : 't.region_name';
    const joins = snow ? `
<mark data-route="depot_key">JOIN dim_depot AS d USING (depot_key)</mark>
<mark data-route="region_key">JOIN dim_region AS r USING (region_key)</mark>` : '';
    return `SELECT ${region},
       COUNT(*) FILTER (
         WHERE f.temp_c > 8.0
       ) AS exceedance_count
FROM fact_reading AS f
JOIN dim_trip AS t USING (trip_key)${joins}
GROUP BY ${region};`;
  }

  function result(snow) {
    const readings = window.coldLab['readings.jsonl'].trim().split(/\r?\n/).map(line => JSON.parse(line));
    const trip = snow ? { depot_key: sample.depot_key } : { region_name: sample.region_name };
    const depots = { [sample.depot_key]: { region_key: sample.region_key } };
    const regions = { [sample.region_key]: sample.region_name };
    const region = snow ? regions[depots[trip.depot_key].region_key] : trip.region_name;
    const count = readings.filter(row => row.temp_c > 8).length;
    return `<table class="sc-result"><thead><tr><th>region_name</th><th>exceedance_count</th></tr></thead>
      <tbody><tr><td>${region}</td><td>${count}</td></tr></tbody></table>`;
  }

  function compareState(step) {
    return comparison.get(step) || { snow: step === 2, show: step > 0 };
  }

  function compare(step) {
    const { snow, show } = compareState(step);
    const links = snow ? ['trip_key', 'depot_key', 'region_key'] : ['trip_key'];
    const detail = snow
      ? 'Tre JOINs følger tur → depot → region. Hvert depot peger på én region, så vi kan vedligeholde regionsnavnet ét sted.'
      : 'Ét JOIN er nok, fordi turen selv indeholder regionsnavnet. Hvad betyder det, hvis navnet ændres for 500 ture?';
    return `<div class="sc-tools">
        <button type="button" data-mode="star" aria-pressed="${!snow}">Stjerne</button>
        <button type="button" data-mode="snow" aria-pressed="${snow}">Snowflake</button>
        <span>Simulation · udsnit ved m-103</span>
        <button type="button" data-calculate>Beregn</button>${reset}
      </div>
      <svg class="sc-lines" viewBox="0 0 1456 560" aria-hidden="true">
        ${edge('M302 212 C345 212 346 167 389 167', [[321,193], [371,152]], true, 'trip_key')}
        ${snow ? edge('M709 257 C753 257 753 418 709 418', [[725,242], [726,443]], true, 'depot_key') +
          edge('M389 508 C337 508 358 418 302 418', [[370,532], [320,401]], true, 'region_key') : ''}
      </svg>
      ${table('fact_reading', ['event_id','trip_key','temp_c'], null, links)}
      ${table('dim_trip', ['trip_key','trip_id', ...(snow ? ['depot_key'] : ['depot_name','region_name'])], null, links)}
      ${snow ? table('dim_depot', ['depot_key','depot_name','region_key'], null, links) +
        table('dim_region', ['region_key','region_name'], null, links) : ''}
      <pre class="sc-query" data-syntax="sql" data-syntax-theme="dark">${query(snow)}</pre>
      <div class="sc-output" role="status">${show ? result(snow) : 'Hvor mange af de seks målinger tæller med?'}</div>
      <div class="sc-note">${show ? detail : 'Følg nøglerne fra målingen frem til regionen. Gæt resultatet, før du vælger Beregn.'}</div>`;
  }

  // Capture the same field before its slot changes. Keys may occur on both sides of an edge.
  function positions(host) {
    return new Map(Array.from(host.querySelectorAll('[data-move]'), el => [el.dataset.move, el.getBoundingClientRect()]));
  }

  function move(host, before, previousLinks) {
    const scale = host.getBoundingClientRect().width / host.offsetWidth;
    const timing = { duration: 720, easing: 'cubic-bezier(.2,.8,.2,1)', fill: 'backwards' };
    for (const row of host.querySelectorAll('[data-move]:not([data-move$="_key"])')) {
      const from = before.get(row.dataset.move);
      if (!from) continue;
      const to = row.getBoundingClientRect();
      const dx = (from.left - to.left) / scale, dy = (from.top - to.top) / scale;
      if (Math.abs(dx) + Math.abs(dy) > 1) row.animate([
        { transform: `translate(${dx}px,${dy}px)`, background: '#ffdfa8', zIndex: 5 },
        { transform: 'none', zIndex: 5 }
      ], timing);
    }
    for (const path of host.querySelectorAll('.sc-lit')) {
      if (previousLinks.has(path.dataset.join)) continue;
      path.animate([{ strokeDashoffset: 1 }, { strokeDashoffset: 0 }], timing);
      host.querySelector(`[data-route="${path.dataset.join}"]`)?.animate(
        [{ clipPath: 'inset(0 100% 0 0)' }, { clipPath: 'inset(0)' }], timing);
    }
  }

  window.renderSchema = ({ slide, step, animate }) => {
    const host = slide.querySelector('.schema');
    const build = slide.id === 'byg-stjernen';
    const run = animate && !reduced.matches && host.hasChildNodes();
    host.getAnimations({ subtree: true }).forEach(animation => animation.finish());
    const before = run && positions(host);
    const previousLinks = new Set(Array.from(host.querySelectorAll('.sc-lit'), path => path.dataset.join));
    host.classList.toggle('sc-build', build);
    host.classList.toggle('sc-compare', !build);
    host.innerHTML = build ? star(step) : compare(step);
    window.SlideSyntax.highlight(host);
    if (run) move(host, before, previousLinks);

    host.onclick = event => {
      const button = event.target.closest('button');
      if (!button) return;
      const { pick, inspect, place, mode } = button.dataset;
      if (button.hasAttribute('data-slide-step')) {
        if (build) { placed.clear(); choices.clear(); }
        else comparison.clear();
        return;
      }
      if (build) {
        const { missing, selected } = buildState(step);
        if (place) {
          if (!selected) choices.set(step, { focus: tables[place][0] });
          else if (tables[place].includes(selected)) {
            placed.add(selected);
            choices.set(step, { focus: selected });
          } else choices.set(step, { pending: selected, wrong: place });
        } else if (missing.includes(pick)) choices.set(step, { pending: pick });
        else choices.set(step, { focus: pick || inspect, pending: selected });
      } else {
        const state = compareState(step);
        comparison.set(step, mode ? { ...state, snow: mode === 'snow' } : { ...state, show: true });
      }
      const control = button.getAttributeNames().find(name => name.startsWith('data-'));
      const group = button.closest('.sc-table');
      window.renderSchema({ slide, step, animate: true });
      if (event.detail === 0) {
        const row = group ? '.' + group.classList[1] + ' ' : '';
        host.querySelector(`${row}[${control}="${button.getAttribute(control)}"]`)?.focus({ preventScroll: true });
      }
    };
  };
})();
