// A deck owns its colors and sizing. Rendering the same step twice never duplicates rows.
(() => {
  function draw(host, {
    title, columns, rows, suffix, marks = [], emphasis = [], animateRows = [], animate = false
  }) {
    const table = document.createElement('table');
    table.className = 'slide-table';
    const caption = table.createCaption();
    caption.textContent = title;
    if (suffix) {
      const label = document.createElement('small');
      label.textContent = suffix;
      caption.append(label);
    }

    const heading = table.createTHead().insertRow();
    columns.forEach((value, i) => {
      const cell = document.createElement('th');
      cell.scope = 'col';
      cell.textContent = value;
      cell.classList.toggle('is-key', emphasis.includes(i));
      heading.append(cell);
    });

    const body = table.createTBody();
    rows.forEach((values, i) => {
      const row = body.insertRow();
      row.classList.toggle('is-marked', marks.includes(i));
      values.forEach((value, j) => {
        const cell = row.insertCell();
        cell.textContent = value === null ? 'NULL' : value;
        cell.classList.toggle('is-key', emphasis.includes(j));
        cell.classList.toggle('is-null', value === null);
      });
    });
    host.replaceChildren(table);
    if (animate && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
      animateRows.forEach((index, i) => {
        body.rows[index]?.animate([
          { transform: 'translateY(-13px)', opacity: 0 },
          { transform: 'translateY(0)', opacity: 1 }
        ], { duration: 540, delay: i * 120, fill: 'backwards', easing: 'cubic-bezier(.2,.8,.2,1)' });
      });
    }
    return table;
  }

  window.SlideTable = Object.freeze({ draw });
})();
