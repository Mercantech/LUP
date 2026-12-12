(() => {
  // SQL-H1/web/public/forloeb/joins/assets/minicafe.sql, projected onto the columns in use.
  const customers = [{ id: 1, name: 'Anna' }, { id: 2, name: 'Bo' }, { id: 3, name: 'Clara' }];
  const orders = [{ id: 10, customer_id: 1 }, { id: 11, customer_id: 2 },
    { id: 12, customer_id: 1 }, { id: 13, customer_id: null }];
  const newOrder = { id: 14, customer_id: 3 };

  // Each pair carries its two source indexes, so highlighting and SELECT use the same match.
  function join(right, keepCustomers) {
    return customers.flatMap((c, customerIndex) => {
      const pairs = right.flatMap((o, orderIndex) =>
        c.id === o.customer_id ? [{ customerIndex, orderIndex, row: [c.name, o.id] }] : []);
      if (keepCustomers && !pairs.length) pairs.push({ customerIndex, row: [c.name, null] });
      return pairs;
    });
  }
  const inner = join(orders, false);
  const left = join(orders, true);
  const withCoffee = [...orders, newOrder];
  const table = window.SlideTable.draw;
  const svgNS = 'http://www.w3.org/2000/svg';

  function result(host, title, pairs, options = {}) {
    host.classList.toggle('preserved', title === 'LEFT JOIN');
    return table(host, {
      title, columns: ['Kunde', 'Ordre'], rows: pairs.map(p => p.row),
      suffix: pairs.length === 1 ? '1 række' : pairs.length + ' rækker', ...options
    });
  }

  // Read geometry *after* scaling and map it back to the SVG's own coordinate system.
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
    // At crossings a small paper-colored gap keeps each connection legible.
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

  window.renderStep = ({ slide, step, animate }) => {
    const motion = animate && !matchMedia('(prefers-reduced-motion: reduce)').matches;
    const onStep = values => values.split(' ').includes(String(step));
    slide.querySelectorAll('[data-when]').forEach(node => { node.hidden = !onStep(node.dataset.when); });
    slide.querySelectorAll('[data-line]').forEach(node => {
      node.classList.toggle('active', onStep(node.dataset.line));
    });

    switch (slide.id) {
      case 'minicafeen':
      case 'inner-join':
      case 'ordre-13':
        slide.querySelector('.orders').classList.toggle('unmatched', slide.id === 'ordre-13');
        showMatches(slide, step, motion);
        break;
      case 'left-join':
        showComparison(slide, step, motion);
        break;
      case 'uden-ordrer':
        result(slide.querySelector('.result'), step === 2 ? 'Resultat' : 'LEFT JOIN',
          step === 2 ? left.filter(pair => pair.row[1] === null) : left,
          { marks: step === 2 ? [0] : [], animateRows: step === 2 ? [0] : [], animate: motion });
        break;
      case 'ny-ordre':
        if (step === 0) {
          table(slide.querySelector('.purchase'), {
            title: 'orders', columns: ['id', 'customer_id'], rows: [[newOrder.id, newOrder.customer_id]]
          });
        } else {
          result(slide.querySelector('.result'), 'INNER JOIN', join(withCoffee, false),
            { marks: [3], animateRows: [3], animate: motion });
          result(slide.querySelector('.extra'), 'LEFT JOIN', join(withCoffee, true),
            { marks: [3], animateRows: [3], animate: motion });
        }
        break;
    }
  };
})();
