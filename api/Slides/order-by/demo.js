(() => {
  // The same SQL-H1 café. The unsorted order is only one possible example.
  const anna = [1, 'Anna', 'Viborg'];
  const bo = [2, 'Bo', 'Aarhus'];
  const clara = [3, 'Clara', 'Viborg'];
  const unsorted = [clara, anna, bo];
  const byName = [anna, bo, clara];
  const byCity = [bo, clara, anna];
  const states = {
    'retning': [unsorted, byName, [...byName].reverse()],
    'to-kolonner': [byCity, [bo, anna, clara], byCity],
    'forudsig': [null, [anna, clara, bo]]
  };

  window.renderStep = ({ slide, step, animate }) => {
    slide.querySelectorAll('[data-when]').forEach(node => {
      node.hidden = !node.dataset.when.split(' ').includes(String(step));
    });
    const steps = states[slide.id];
    const rows = steps?.[step];
    if (!rows) return;

    const previous = steps[step - 1];
    const visible = window.SlideTable.draw(slide.querySelector('.ledger'), {
      title: 'Resultat', columns: ['id', 'name', 'city'], rows,
      marks: [rows.indexOf(anna)],
      emphasis: slide.id === 'retning' ? (step ? [1] : []) : (step ? [1, 2] : [2]),
      animateRows: previous ? [] : [0, 1, 2], animate
    });
    if (!animate || !previous || matchMedia('(prefers-reduced-motion: reduce)').matches) return;

    // Draw the final ordering first. Finishing an animation at any time gives the exact result.
    rows.forEach((customer, position) => {
      const row = visible.tBodies[0].rows[position];
      const offset = (previous.indexOf(customer) - position) * row.offsetHeight;
      if (!offset) return;
      row.animate([
        { transform: 'translateY(' + offset + 'px)' },
        { transform: 'translate(' + (customer === anna ? -24 : 18) + 'px, ' + offset / 2 + 'px)' },
        { transform: 'translate(0,0)' }
      ], { duration: 940, easing: 'cubic-bezier(.35,.03,.22,1)' });
    });
  };
})();
