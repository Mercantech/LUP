(() => {
  'use strict';
  // De samme rækker som i docs/slides/sql-joins/minicafe.sql.
  const customers = [
    { id: 1, name: 'Anna', city: 'Viborg' }, { id: 2, name: 'Bo', city: 'Aarhus' },
    { id: 3, name: 'Clara', city: 'Viborg' }
  ];
  const products = [{ id: 1, name: 'Espresso' }, { id: 2, name: 'Latte' }, { id: 3, name: 'Croissant' }];
  const orders = [
    { id: 10, customer_id: 1, product_id: 1, quantity: 2 },
    { id: 11, customer_id: 2, product_id: 2, quantity: 1 },
    { id: 12, customer_id: 1, product_id: 2, quantity: 1 },
    { id: 13, customer_id: null, product_id: 1, quantity: 1 }
  ];
  const newOrder = { id: 14, customer_id: 3, product_id: 1, quantity: 1 };
  const withCoffee = [...orders, newOrder];
  const table = window.SlideTable.draw;
  const svgNS = 'http://www.w3.org/2000/svg';

  // Gem rækkeindekserne til linjerne i diagrammet. Bevar hver umatchet række højst én gang.
  function join(type, source = orders) {
    const pairs = [];
    const matched = new Set();
    customers.forEach((c, customerIndex) => {
      const before = pairs.length;
      source.forEach((o, orderIndex) => {
        if (c.id !== o.customer_id) return;
        matched.add(orderIndex);
        pairs.push({ customerIndex, orderIndex, row: [c.name, o.id] });
      });
      if (before === pairs.length && (type === 'LEFT' || type === 'FULL'))
        pairs.push({ customerIndex, row: [c.name, null] });
    });
    if (type === 'RIGHT' || type === 'FULL') {
      source.forEach((o, orderIndex) => {
        if (!matched.has(orderIndex)) pairs.push({ orderIndex, row: [null, o.id] });
      });
    }
    return pairs;
  }

  const inner = join('INNER');
  const left = join('LEFT');
  const noOrders = left.filter(p => p.orderIndex === undefined);
  const items = customers.map(c => orders.filter(o => o.customer_id === c.id));
  const totals = customers.map((c, i) => {
    const count = items[i].length;
    const sum = count ? items[i].reduce((n, o) => n + o.quantity, 0) : null;
    return [c.name, Math.max(1, count), count, sum];
  });
  const townPairs = customers.flatMap(a => customers.filter(b => a.city === b.city).map(b => [a,b]));
  const product = o => products.find(p => p.id === o.product_id).name;
  const report = source => source.map(o => [
    o.id, customers.find(c => c.id === o.customer_id)?.name ?? null, product(o), o.quantity
  ]);
  const columns = (rows, ...indices) => rows.map(row => indices.map(i => row[i]));
  const pairRows = pairs => pairs.map(p => p.row);
  const joined = (title, pairs) => [title, ['Kunde','Ordre'], pairRows(pairs)];
  const withProduct = pairs => pairs.map(p =>
    [...p.row, p.orderIndex === undefined ? null : product(orders[p.orderIndex])]);
  const orderRows = source => source.map(o => [o.id, o.customer_id, o.product_id]);
  const byTown = pairs => pairs.map(([a,b]) => [a.name, b.name, a.city]);
  const sales = products.flatMap(p => {
    const matches = orders.filter(o => o.product_id === p.id);
    return matches.length ? matches.map(o => [p.name, o.id]) : [[p.name, null]];
  });
  const sets = {
    inner: joined('INNER JOIN', inner),
    left: joined('LEFT JOIN', left),
    right: joined('RIGHT JOIN', join('RIGHT')),
    full: joined('FULL JOIN', join('FULL')),
    keys: ['orders', ['id','customer_id'], orders.map(o => [o.id, o.customer_id])],
    without: joined('Resultat', noOrders),
    customers: ['customers', ['id','name'], customers.map(c => [c.id,c.name])],
    exists: ['EXISTS', ['Kunde','Findes der en ordre?'], customers.map((c,i) => [c.name, items[i].length ? 'Ja' : 'Nej'])],
    noCustomer: ['Resultat', ['Kunde'], columns(pairRows(noOrders), 0)],
    quantity: ['orders', ['id','customer_id','quantity'], orders.map(o => [o.id,o.customer_id,o.quantity])],
    onFilter: joined('Filter i ON', join('LEFT', orders.filter(o => o.quantity >= 2))),
    leftQty: ['LEFT JOIN', ['Kunde','Ordre','Antal'], left.map(p => [...p.row, orders[p.orderIndex]?.quantity ?? null])],
    whereFilter: joined('Filter i WHERE', left.filter(p => orders[p.orderIndex]?.quantity >= 2)),
    rowCounts: ['COUNT(*)', ['Kunde','Rækker'], columns(totals, 0,1)],
    counts: ['Pr. kunde', ['Kunde','Rækker','Ordrer'], columns(totals, 0,1,2)],
    sums: ['Pr. kunde', ['Kunde','Ordrer','Stk.'], columns(totals, 0,2,3)],
    sumsZero: ['Pr. kunde', ['Kunde','Ordrer','Stk.'], totals.map(([name,,count,sum]) => [name,count,sum ?? 0])],
    allOrders: ['orders', ['id','customer_id','product_id'], orderRows(orders)],
    rightSorted: ['Efter første JOIN', ['Ordre','Kunde'], columns(report(orders), 0,1)],
    report: ['Alle ordrer', ['Id','Kunde','Vare','Stk.'], report(orders)],
    chainInner: ['Med varematch', ['Kunde','Ordre','Vare'], withProduct(inner)],
    chainLeft: ['Alle kunder', ['Kunde','Ordre','Vare'], withProduct(left)],
    products: ['products', ['id','name'], products.map(p => [p.id,p.name])],
    orderProducts: ['orders', ['id','product_id'], orders.map(o => [o.id,o.product_id])],
    productOrders: ['LEFT JOIN', ['Vare','Ordre'], sales],
    unsold: ['Usolgt', ['Vare'], sales.filter(row => row[1] === null).map(row => [row[0]])],
    townPairs: ['Samme by', ['a.name','b.name','By'], byTown(townPairs)],
    oneTownPair: ['Resultat', ['a.name','b.name','By'], byTown(townPairs.filter(([a,b]) => a.id < b.id))],
    double: ['Annas par', ['a.id','b.id','a.quantity'], items[0].flatMap(a => items[0].map(b => [a.id,b.id,a.quantity]))],
    annaQty: ['Resultat', ['customer_id','stk'], [[customers[0].id,totals[0][3]]]],
    purchase: ['orders', ['id','customer_id','product_id'], orderRows([newOrder])],
    innerCoffee: joined('INNER JOIN', join('INNER', withCoffee)),
    leftCoffee: joined('LEFT JOIN', join('LEFT', withCoffee)),
    fullCoffee: joined('FULL JOIN', join('FULL', withCoffee)),
    afterCoffee: ['orders', ['id','customer_id','product_id'], orderRows(withCoffee)],
    rightCoffee: ['Første JOIN', ['Ordre','Kunde'], columns(report(withCoffee), 0,1)],
    final: ['Bonliste', ['Ordre','Kunde','Vare'], columns(report(withCoffee), 0,1,2)]
  };

  function drawSheet(host) {
    const [title, headings, rows] = sets[host.dataset.set];
    const marks = host.dataset.mark?.split(' ').map(Number) || [];
    const output = table(host, { title, columns: headings, rows, marks });
    if (rows.length === 5 || headings.length > 2) output.classList.add('dense');
  }

  function result(host, title, pairs, options = {}) {
    host.classList.toggle('preserved', title === 'LEFT JOIN');
    return table(host, {
      title, columns: ['Kunde', 'Ordre'], rows: pairs.map(p => p.row),
      suffix: pairs.length === 1 ? '1 række' : pairs.length + ' rækker', ...options
    });
  }

  // Omregn de skalerede tabelrækker til SVG-koordinater på den faste tavle.
  function link(svg, from, to, { previous, animate, delay = 0 }) {
    const bounds = svg.getBoundingClientRect();
    const a = from.getBoundingClientRect();
    const b = to.getBoundingClientRect();
    if (!bounds.width || !bounds.height) return;
    const x = (a.right - bounds.left) * svg.clientWidth / bounds.width;
    const y = (a.top + a.height / 2 - bounds.top) * svg.clientHeight / bounds.height;
    const endX = (b.left - bounds.left) * svg.clientWidth / bounds.width;
    const endY = (b.top + b.height / 2 - bounds.top) * svg.clientHeight / bounds.height;
    const middle = (x + endX) / 2;
    const group = document.createElementNS(svgNS, 'g');
    if (previous) group.classList.add('earlier');
    const path = document.createElementNS(svgNS, 'path');
    path.setAttribute('d', 'M' + x + ' ' + y + ' C' + middle + ' ' + y + ' ' + middle + ' ' + endY + ' ' + endX + ' ' + endY);
    path.setAttribute('pathLength', '1');
    // Et lyst mellemrum gør det muligt at følge to krydsende linjer.
    const bridge = path.cloneNode();
    bridge.classList.add('bridge');
    group.append(bridge, path);
    for (const [cx, cy] of [[x, y], [endX, endY]]) {
      const point = document.createElementNS(svgNS, 'circle');
      point.setAttribute('cx', cx);
      point.setAttribute('cy', cy);
      point.setAttribute('r', 8);
      group.append(point);
    }
    svg.append(group);
    if (animate && !previous) {
      for (const stroke of [bridge, path]) {
        stroke.style.strokeDasharray = '1';
        stroke.animate([{ strokeDashoffset: 1 }, { strokeDashoffset: 0 }],
          { duration: 480, delay, fill: 'backwards', easing: 'ease-in-out' });
      }
    }
  }

  function showMatches(slide, step, animate) {
    const build = slide.id === 'inner-join';
    const anonymous = slide.id === 'ordre-13';
    const matches = anonymous ? (step ? inner : []) : inner.slice(0, step);
    const active = build ? matches.slice(-1) : matches;
    const source = table(slide.querySelector('.customers'), {
      title: 'customers', columns: ['name', 'id'], rows: customers.map(c => [c.name, c.id]),
      marks: active.map(p => p.customerIndex), emphasis: [1]
    });
    const target = table(slide.querySelector('.orders'), {
      title: 'orders', columns: ['customer_id', 'id'], rows: orders.map(o => [o.customer_id, o.id]),
      marks: anonymous ? [orders.findIndex(o => o.customer_id === null)] : active.map(p => p.orderIndex),
      emphasis: anonymous ? [] : [0]
    });
    const board = slide.querySelector('.wires');
    board.replaceChildren();
    const output = build && result(slide.querySelector('.result'), 'Resultat', matches, {
      marks: [step - 1], suffix: ''
    });
    matches.forEach((pair, i) => {
      const previous = build && i < matches.length - 1;
      const customer = source.tBodies[0].rows[pair.customerIndex];
      const order = target.tBodies[0].rows[pair.orderIndex];
      link(board, customer, order, { previous, animate });
      if (build) {
        const row = output.tBodies[0].rows[i];
        link(board, order, row, { previous, animate, delay: 220 });
        if (animate && !previous) {
          row.animate([{ transform: 'translateX(-84px)', opacity: 0 }, { transform: 'translateX(0)', opacity: 1 }],
            { delay: 480, duration: 560, fill: 'backwards', easing: 'cubic-bezier(.15,.7,.25,1)' });
        }
      }
    });
  }

  function showComparison(slide, step, animate) {
    const first = slide.querySelector('.result');
    const second = slide.querySelector('.extra');
    second.hidden = step !== 2;
    if (step === 1) {
      result(first, 'LEFT JOIN', left, { marks: [3], animateRows: [3], animate });
    } else {
      result(first, 'INNER JOIN', inner);
    }
    if (step === 2) {
      result(second, 'LEFT JOIN', left, { marks: [3] });
      if (animate) {
        second.animate([{ transform: 'translateX(90px)', opacity: 0 }, { transform: 'translateX(0)', opacity: 1 }],
          { duration: 590, easing: 'cubic-bezier(.2,.8,.2,1)' });
      }
    } else {
      second.replaceChildren();
    }
  }

  function chain(slide, step, animate) {
    const order = orders[0];
    const customer = table(slide.querySelector('.customers'), {
      title: 'customers', columns: ['name', 'id'], rows: customers.map(c => [c.name, c.id]),
      marks: step >= 1 ? [0] : [], emphasis: [1]
    });
    const details = table(slide.querySelector('.orders'), {
      title: 'orders', columns: ['Felt', 'Bon 10'], rows: Object.entries(order),
      marks: step ? Array.from({length:step}, (_,i) => i+1) : []
    });
    const productTable = table(slide.querySelector('.products'), {
      title: 'products', columns: ['id','name'], rows: products.map(p => [p.id, p.name]),
      marks: step >= 2 ? [0] : [], emphasis: [0]
    });
    const wires = slide.querySelector('.wires');
    wires.replaceChildren();
    if (step >= 1) link(wires, customer.tBodies[0].rows[0], details.tBodies[0].rows[1], {animate:animate && step === 1});
    if (step >= 2) link(wires, details.tBodies[0].rows[2], productTable.tBodies[0].rows[0], {animate:animate && step === 2});
  }

  function selfJoin(slide, step, animate) {
    const draw = (selector, alias) => table(slide.querySelector(selector), {
      title: 'customers ' + alias, columns: alias === 'a' ? ['id','name','city'] : ['city','name','id'],
      rows: customers.map(c => alias === 'a' ? [c.id,c.name,c.city] : [c.city,c.name,c.id]),
      emphasis: [alias === 'a' ? 2 : 0]
    }).tBodies[0].rows;
    const aRows = draw('.customers','a');
    const bRows = draw('.neighbors','b');
    const wires = slide.querySelector('.wires');
    wires.replaceChildren();
    if (!step) return;
    for (const [a,b] of townPairs) {
      if ((step >= 2 && a.id === b.id) || (step === 3 && a.id > b.id)) continue;
      link(wires, aRows[customers.indexOf(a)], bRows[customers.indexOf(b)], {
        previous: a.id === b.id, animate
      });
    }
  }

  function matrix(slide, step) {
    const cross = slide.id === 'krydsprodukt';
    const rows = customers.map(c => [c.name + ' · ' + c.id, ...orders.map(o => {
      if (cross) return step === 2 || step === 1 && c.id === 1 ? c.name + ' · ' + o.id : '';
      if (!step || step === 1 && c.id !== 1) return '';
      return o.customer_id === null ? '?' : o.customer_id === c.id ? '✓' : '×';
    })]);
    const grid = table(slide.querySelector('.matrix'), {
      title:'Kunder × ordrer', columns:['Kunde · id', ...orders.map(o => 'Nr. ' + o.id)], rows
    });
    orders.forEach((o, i) => {
      const label = document.createElement('small');
      label.textContent = 'Kunde ' + (o.customer_id ?? 'NULL');
      grid.tHead.rows[0].cells[i+1].append(label);
    });
    for (const row of grid.tBodies[0].rows) {
      for (const cell of [...row.cells].slice(1)) {
        const value = cell.textContent;
        if (!value) continue;
        cell.className = value === '?' ? 'unknown' : value === '×' ? 'miss' : 'hit';
        if (!cross) cell.setAttribute('aria-label', {'?':'Ukendt','×':'Falsk','✓':'Sand'}[value]);
      }
    }
  }

  const modes = ['INNER','LEFT','RIGHT','FULL'];
  const stage = document.querySelector('#stage');
  const lab = stage.querySelector('#join-kort');
  const links = lab.querySelector('.links');
  const zones = lab.querySelector('.zones');
  const switchView = lab.querySelector('.view-switch');
  const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
  let diagram, model, frame, lastTime, owner = 0;

  // Only the active diagram needs a clock. A still frame also works in PDF and previews.
  function pulse(time) {
    if (lab.hidden || links.hidden || reducedMotion.matches) return;
    diagram.update((time - lastTime) / 1000, model);
    lastTime = time;
    frame = requestAnimationFrame(pulse);
  }

  function drawDiagram() {
    cancelAnimationFrame(frame);
    if (lab.hidden || links.hidden) return;
    diagram ??= JoinVisual.mount(links.querySelector('canvas'), { theme:'light' });
    diagram.resize();
    diagram.update(0, model);
    links.setAttribute('aria-label', model.customers.map(c => {
      const orders = model.orders.filter(o => o.customer_id === c.id).map(o => o.id);
      return c.name + (orders.length ? ' har ordre ' + orders.join(' og ') : ' har ingen ordrer');
    }).join('. ') + (model.owner ? '.' : '. Ordre 13 har ingen kunde.'));
    lastTime = performance.now();
    if (!reducedMotion.matches) frame = requestAnimationFrame(pulse);
  }
  reducedMotion.addEventListener('change', drawDiagram);

  function drawGroups() {
    const all = JoinVisual.simModel({owner}, 'full').rows;
    const groups = [
      all.filter(r => r.order === null).map(r => r.customer),
      all.filter(r => r.id !== null && r.order !== null).map(r => r.customer + ' · ' + r.order),
      all.filter(r => r.id === null).map(r => r.order)
    ];
    const included = [model.kind === 'left' || model.kind === 'full', true,
      model.kind === 'right' || model.kind === 'full'];
    [...zones.children].forEach((group,i) => {
      group.classList.toggle('missing', !included[i]);
      group.replaceChildren(group.querySelector('h3'));
      for (const value of groups[i].length ? groups[i] : ['—']) {
        const label = document.createElement('span');
        label.textContent = value;
        group.append(label);
      }
    });
  }

  function explore(type, animate) {
    model = JoinVisual.simModel({owner}, type.toLowerCase());
    lab.querySelectorAll('[data-mode]').forEach(button => {
      button.setAttribute('aria-pressed', String(button.dataset.mode === type));
    });
    lab.querySelectorAll('[data-owner]').forEach(button => {
      button.setAttribute('aria-pressed', String(Number(button.dataset.owner) === owner));
    });
    if (links.hidden) drawGroups();
    else drawDiagram();
    const pairs = model.rows.map(r => ({row:[r.customer, r.order]}));
    const marks = pairs.flatMap((p,i) => p.row.includes(null) ? [i] : []);
    const output = result(lab.querySelector('.answer'), type + ' JOIN', pairs, { marks, animateRows:marks, animate });
    for (const tr of output.tBodies[0].rows) {
      tr.classList.add(tr.cells[0].classList.contains('is-null') ? 'only-order' :
        tr.cells[1].classList.contains('is-null') ? 'only-customer' : 'matched');
    }
  }

  switchView.addEventListener('click', () => {
    links.hidden = !links.hidden;
    zones.hidden = !links.hidden;
    switchView.textContent = links.hidden ? 'Vis forbindelser' : 'Vis grupper';
    if (links.hidden) drawGroups();
    drawDiagram();
  });
  lab.querySelectorAll('button').forEach(button => {
    button.addEventListener('click', event => {
      if (button.hasAttribute('data-owner')) {
        owner = Number(button.dataset.owner);
        explore(modes[Number(lab.dataset.step)], false);
      }
      if (event.detail) stage.focus({preventScroll:true});
    });
    // Lad klikkeren virke efter et valg via tabulatortasten.
    button.addEventListener('keydown', event => {
      if (['PageDown','PageUp','ArrowLeft','ArrowRight','ArrowDown','ArrowUp','Home','End','Escape','f','F'].includes(event.key)) {
        event.preventDefault();
        stage.focus({preventScroll:true});
        stage.dispatchEvent(new KeyboardEvent('keydown', { key:event.key, bubbles:true, repeat:event.repeat }));
      }
    });
  });

  function counts(slide, step) {
    const host = slide.querySelector('.totals');
    host.replaceChildren();
    modes.forEach((type, i) => {
      const row = document.createElement('div');
      const name = document.createElement('b');
      name.textContent = type;
      row.append(name);
      const pairs = join(type);
      const visible = step >= [1,2,2,3][i];
      if (visible) {
        for (const {row:[customer, order]} of pairs) {
          const block = document.createElement('span');
          block.className = customer === null ? 'only-order' : order === null ? 'only-customer' : 'matched';
          block.textContent = order === null ? 'Clara' : order;
          row.append(block);
        }
      }
      const total = document.createElement('strong');
      total.textContent = visible ? pairs.length : '?';
      row.append(total);
      host.append(row);
    });
  }

  function orderPairs(slide, step) {
    const data = items[0];
    const rows = data.map(a => ['a · ' + a.id, ...data.map(b => step ? a.id + ' / ' + b.id : '')]);
    const grid = table(slide.querySelector('.pair-grid'), {
      title:'Annas ordrepar', columns:['Ordre', ...data.map(b => 'b · ' + b.id)], rows
    });
    if (step) data.forEach((a,i) => data.forEach((b,j) => {
      grid.tBodies[0].rows[i].cells[j+1].className = step === 1 || a.id < b.id ? 'hit' : 'removed';
    }));
  }

  const slides = [...stage.querySelectorAll('[data-slide]')];
  const segments = stage.querySelector('.segments');
  for (let i = 0; i < slides.length; i++) segments.append(document.createElement('i'));
  function position(slide, index, step) {
    stage.classList.toggle('dark', slide.classList.contains('night'));
    stage.querySelector('.chapter span').textContent = slide.dataset.chapter;
    [...segments.children].forEach((tick,i) => {
      tick.className = i === index ? 'current' : i < index ? 'past' : '';
    });
    stage.querySelector('.position strong').textContent = (index + 1) + ' / ' + slides.length;
    stage.querySelector('.position span').textContent = slide.dataset.steps ?
      'Trin ' + (step + 1) + ' af ' + (Number(slide.dataset.steps) + 1) : '';
  }
  window.renderStep = ({ slide, index, step, animate }) => {
    position(slide,index,step);
    if (slide !== lab) cancelAnimationFrame(frame);
    const onStep = values => values.split(' ').includes(String(step));
    slide.querySelectorAll('[data-when]').forEach(node => { node.hidden = !onStep(node.dataset.when); });
    slide.querySelectorAll('[data-line]').forEach(node => {
      node.classList.toggle('active', onStep(node.dataset.line));
    });
    slide.querySelectorAll('[data-set]:empty').forEach(drawSheet);
    switch (slide.id) {
      case 'minicafeen':
      case 'inner-join':
      case 'ordre-13':
        showMatches(slide, step, animate);
        break;
      case 'left-join': showComparison(slide, step, animate); break;
      case 'ordrekaeden': chain(slide, step, animate); break;
      case 'to-roller': selfJoin(slide, step, animate); break;
      case 'krydsprodukt':
      case 'matchmatrix': matrix(slide, step); break;
      case 'join-kort': explore(modes[step], animate); break;
      case 'antal-raekker': counts(slide, step); break;
      case 'ordrepar': orderPairs(slide, step); break;
    }
    if (animate && step) {
      const elements = slide.querySelectorAll('.view:not([hidden]) > .sheet, .active, .hit, .totals span, .quiz [data-when]:not([hidden])');
      elements.forEach((el,i) => el.animate(
        [{ opacity:0.35, transform:'translateY(12px)' }, { opacity:1, transform:'none' }],
        {duration:340, delay:Math.min(i,8)*28, easing:'ease-out', fill:'backwards'}
      ));
    }
  };
})();
