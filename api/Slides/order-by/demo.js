(() => {
  'use strict';
  const stage = document.querySelector('#stage');
  const slides = [...stage.querySelectorAll('[data-slide]')];
  const meter = stage.querySelector('.segments');
  for (const _ of slides) meter.append(document.createElement('i'));

  // Minicaféen fra SQL-H1. Hver visning angiver de viste felter og rækkernes id'er.
  // Ved uafgjorte placeringer viser vi bevidst flere gyldige udfald.
  const customers = [
    { id: 1, name: 'Anna', city: 'Viborg' },
    { id: 2, name: 'Bo', city: 'Aarhus' },
    { id: 3, name: 'Clara', city: 'Viborg' }
  ];
  const orders = [
    { id: 10, customer_id: 1, product_id: 1, quantity: 2 },
    { id: 11, customer_id: 2, product_id: 2, quantity: 1 },
    { id: 12, customer_id: 1, product_id: 2, quantity: 1 },
    { id: 13, customer_id: null, product_id: 1, quantity: 1 }
  ];
  const totals = [1, 2].map(product_id => ({
    product_id, kopper: orders.filter(o => o.product_id === product_id).reduce((sum, o) => sum + o.quantity, 0)
  }));

  function sheet(data, columns, ids, emphasis, marks = [], title = 'Resultat') {
    const rows = ids.map(id => {
      const row = data.find(r => r.id === id);
      return columns.map(key => row[key]);
    });
    return { title, columns, rows, emphasis, marks: ids.flatMap((id, i) => marks.includes(id) ? [i] : []), ids };
  }
  const customer = (ids, emphasis, title) =>
    sheet(customers, ['id', 'name', 'city'], ids, emphasis, [1], title);
  const city = ids => sheet(customers, ['city'], ids, [0]);
  const order = (ids, emphasis, marks, title) =>
    sheet(orders, ['id', 'customer_id', 'quantity'], ids, emphasis, marks, title);
  const quantity = (ids, emphasis, marks, title) =>
    sheet(orders, ['id', 'quantity'], ids, emphasis, marks, title);
  const owner = ids => sheet(orders, ['id', 'customer_id'], ids, [1], [13]);
  const names = customers.map(c => ({ ...c, tegn: c.name.length }));
  const all = [10, 11, 12, 13];
  const known = [10, 11, 12];
  const views = {
    'uden-sortering': [
      customer([1, 2, 3], [], 'Mulighed A'),
      customer([3, 1, 2], [], 'Mulighed B'),
      customer([1, 2, 3], [0], 'Efter id')
    ],
    retning: [
      customer([3, 1, 2], [], 'Ét muligt resultat'),
      customer([1, 2, 3], [1]),
      customer([3, 2, 1], [1])
    ],
    tekst: [null, city([2, 1]), city([1, 2])],
    'to-kolonner': [
      customer([2, 3, 1], [2], 'Ét muligt resultat'),
      customer([2, 1, 3], [1, 2]),
      customer([2, 3, 1], [1, 2])
    ],
    forudsig: [
      null,
      customer([2, 3, 1], [2], 'Kunder før sortering'),
      customer([1, 3, 2], [1, 2])
    ],
    ordrer: [
      order(all, [0], [13], 'Caféens boner'),
      order([10, 12, 13, 11], [2], [10], 'Ét muligt resultat'),
      order([10, 12, 13, 11], [2], [12, 13, 11], 'Delt andenplads')
    ],
    'top-to': [
      quantity([10, 11], [1], [11], 'Mulighed A'),
      quantity([10, 13], [1], [13], 'Mulighed B'),
      quantity([10, 11], [0, 1], [11]),
      quantity([10, 13], [0, 1], [13])
    ],
    'delt-plads': [
      quantity([10, 11], [1], [11], 'Ét muligt resultat'),
      quantity(all, [1], [11, 12, 13], 'Tre deler andenpladsen'),
      quantity([10, 11], [0, 1], [11])
    ],
    null: [owner([10, 12, 11, 13]), owner([13, 11, 10, 12]), owner([11, 10, 12, 13])],
    filtrer: [
      order(all, [], [], 'Alle boner'),
      order(known, [1], [], 'Efter WHERE'),
      order([12, 11, 10], [0, 2], [12, 11], 'Efter ORDER BY'),
      order([12], [0, 2], [12], 'Efter LIMIT')
    ],
    udtryk: [
      sheet(names, ['name'], [1, 2, 3], [0]),
      sheet(names, ['name', 'tegn'], [1, 2, 3], [0], [2]),
      sheet(names, ['name', 'tegn'], [2, 1, 3], [1], [2])
    ],
    salg: [
      sheet(orders, ['id', 'product_id', 'quantity'], all, [1], [10, 13], 'Boner før gruppering'),
      null,
      { title: 'Resultat', columns: ['product_id', 'kopper'], rows: totals.map(t => [t.product_id, t.kopper]), emphasis: [1], marks: [0] }
    ],
    'find-fejlen': [null, quantity([13], [1], [13]), quantity([10], [1], [10])],
    'din-tur': [
      order(all, [], [], 'Alle boner'),
      order(known, [1], [], 'Efter filteret'),
      order(known, [], [], 'Boner før sortering'),
      order([10, 12], [0, 2], [10, 12], 'Caféens top to')
    ]
  };

  function drawTable(host, current, previous, animate) {
    const table = SlideTable.draw(host, current);
    if (!animate) return;
    // Tabellen har altid sin endelige orden. Kun de synlige rækker bevæger sig.
    [...table.tBodies[0].rows].forEach((row, i) => {
      const from = previous?.ids?.indexOf(current.ids?.[i]) ?? -1;
      if (from === i) return;
      const offset = from === -1 ? -12 : (from - i) * row.offsetHeight;
      row.animate([
        { transform: 'translateY(' + offset + 'px)', opacity: from === -1 ? 0 : 1 },
        { transform: 'translate(' + (row.classList.contains('is-marked') ? -24 : 18) + 'px, ' + offset / 2 + 'px)' },
        { transform: 'translate(0,0)', opacity: 1 }
      ], { duration: 760, easing: 'cubic-bezier(.35,.03,.22,1)' });
    });
  }

  window.renderStep = ({ slide, index, step, animate }) => {
    stage.querySelector('.chapter b').textContent = slide.dataset.chapter;
    [...meter.children].forEach((el, i) => el.className = i === index ? 'current' : i < index ? 'past' : '');
    stage.querySelector('.counter small').textContent = 'Trin ' + (step + 1) + ' af ' + (Number(slide.dataset.steps) + 1);
    stage.querySelector('.counter b').textContent = String(index + 1).padStart(2, '0') + ' / ' + slides.length;
    slide.querySelectorAll('[data-when]').forEach(node => {
      node.toggleAttribute('hidden', !node.dataset.when.split(' ').includes(String(step)));
    });
    const steps = views[slide.id];
    if (steps?.[step]) drawTable(slide.querySelector('.ledger'), steps[step], steps[step - 1], animate);
    if (animate && slide.id === 'foelg-raekken' && step) {
      slide.querySelectorAll(step === 1 ? '.trace' : 'path:not(.trace)').forEach(path => {
        const length = path.getTotalLength();
        path.animate([{ strokeDasharray: length, strokeDashoffset: length }, { strokeDasharray: length, strokeDashoffset: 0 }],
          { duration: 720, easing: 'ease-out' });
      });
    }
    if (animate && slide.id === 'side-to' && step === 2) {
      slide.querySelector('.window').animate([{ translate: '-100% 0' }, { translate: '0 0' }], { duration: 620, easing: 'ease-out' });
    }
  };
})();
