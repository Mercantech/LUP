(() => {
  'use strict';

  const time = minute => '08:0' + minute;
  const number = value => value.toFixed(1).replace('.', ',');
  const block = minute => Math.floor(minute / 2);
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');

  function setup(lab) {
    const readings = window.coldReadings;
    const comparison = [3.8, 4.0, 4.6, 4.2, 4.3, 4.5];
    const temperatures = [...readings.map(row => row.temp_c), ...comparison];
    const label = (minute, selected) =>
      `<option value="${minute}" ${minute === selected ? 'selected' : ''}>${time(minute)}</option>`;
    const cells = readings.map((_, i) => `<b>${time(i)}</b>`).join('');

    lab.innerHTML = `
      <div class="range-options">
        <label>Fra <select id="range-from">${readings.map((_, i) => label(i, 2)).join('')}</select></label>
        <label>Til før <select id="range-to">${readings.map((_, i) => label(i + 1, 4)).join('')}</select></label>
        <div role="group" aria-label="Adgangsvej">
          <button data-access="all">Hele tabellen</button>
          <button data-access="time">Indeks på tid</button>
          <button data-access="both">Indeks på sensor + tid</button>
          <button data-access="blocks">Tidsblokke</button>
        </div>
        <button data-slide-step="0" id="range-reset">Nulstil</button>
      </div>
      <div class="range-matrix">
        <div class="range-caption"><strong>Temperatur i °C</strong><span>TC-19 er syntetisk</span></div>
        <div class="range-grid">
          <strong>UTC</strong>${cells}
          <strong>TC-07</strong>
          ${temperatures.map((value, i) => (i === 6 ? '<strong>TC-19</strong>' : '') +
            `<span class="range-value">${number(value)}</span>`).join('')}
          <strong>Resultat</strong>
          ${readings.map(() => '<span class="range-out"></span>').join('')}
          <i></i><i></i><i></i>
        </div>
        <div class="range-legend">
          <span>Datagrundlag</span><span>Kandidat</span><span>Med i svaret</span>
        </div>
      </div>
      <div class="range-query">
        <pre data-syntax="sql" data-syntax-theme="dark"><code></code></pre>
        <p><strong>Pædagogisk model</strong> · Vi tæller mulige rækker før det sidste filter. Kør <code data-syntax="sql">EXPLAIN ANALYZE</code> i PostgreSQL for at måle den valgte plan.</p>
      </div>
      <div class="range-actions">
        <label>Dit gæt <input inputmode="numeric" id="range-guess" placeholder="0–12" aria-label="Gæt antal kandidater" aria-describedby="range-feedback"></label>
        <div id="range-feedback" aria-live="polite"></div>
        <button class="primary" data-slide-step="1" id="range-next"></button>
      </div>`;

    const from = lab.querySelector('#range-from');
    const to = lab.querySelector('#range-to');
    const guess = lab.querySelector('#range-guess');
    const feedback = lab.querySelector('#range-feedback');
    const next = lab.querySelector('#range-next');
    const buttons = lab.querySelectorAll('[data-access]');
    const grid = lab.querySelector('.range-grid');
    const ticks = grid.querySelectorAll('b');
    const values = grid.querySelectorAll('.range-value');
    const outputs = grid.querySelectorAll('.range-out');
    const query = lab.querySelector('pre code');
    let method = 'all';
    let step = 0;

    function move() {
      if (reduced.matches || !step) return;
      if (step === 1) {
        grid.querySelectorAll('.candidate').forEach((cell, index) => {
          cell.animate([
            { backgroundColor: '#fff', color: '#102942', transform: 'translateY(-9px)' },
            { transform: 'translateY(0)' }
          ], { duration: 300, delay: index * 36, fill: 'backwards', easing: 'ease-out' });
        });
      } else {
        outputs.forEach((cell, index) => {
          if (!cell.textContent) return;
          const distance = values[index].offsetTop - cell.offsetTop;
          cell.animate([{ transform: `translateY(${distance}px)` }, { transform: 'translateY(0)' }],
            { duration: 620, delay: 34 * index, fill: 'backwards', easing: 'cubic-bezier(.36,.03,.24,1)' });
        });
      }
    }

    function paint(target, animate) {
      step = target;
      for (const animation of grid.getAnimations({ subtree: true })) animation.finish();
      const start = Number(from.value);
      const end = Number(to.value);
      const valid = start < end;
      const inRange = minute => minute >= start && minute < end;
      const inBlock = minute => block(minute) >= block(start) && block(minute) <= block(end - 1);
      const candidate = index => {
        const minute = index % 6;
        if (method === 'blocks') return inBlock(minute);
        if (method === 'time') return inRange(minute);
        if (method === 'both') return index < 6 && inRange(minute);
        return true;
      };
      const count = temperatures.filter((_, i) => candidate(i)).length;
      const match = readings.filter((_, i) => inRange(i)).length;
      buttons.forEach(button => button.setAttribute('aria-pressed', String(button.dataset.access === method)));
      grid.classList.toggle('blocks', method === 'blocks');
      ticks.forEach((tick, i) => tick.classList.toggle('in-range', inRange(i)));
      values.forEach((cell, i) => {
        cell.classList.toggle('candidate', valid && step > 0 && candidate(i));
        cell.classList.toggle('outside', valid && step > 0 && !candidate(i));
      });
      outputs.forEach((cell, i) => {
        cell.textContent = step === 2 && inRange(i) ? number(temperatures[i]) : '';
      });
      query.textContent = `SELECT measured_at, temp_c
FROM readings
WHERE sensor_id = 'TC-07'
  AND measured_at >= '2027-03-17 ${time(start)}Z'
  AND measured_at <  '2027-03-17 ${time(end)}Z'
ORDER BY measured_at;`;
      window.SlideSyntax.highlight(query.parentElement);
      const input = guess.value.trim();
      const badGuess = !!input && !/^(?:[0-9]|1[012])$/.test(input);
      guess.setAttribute('aria-invalid', String(badGuess));
      to.setAttribute('aria-invalid', String(!valid));
      next.textContent = ['Vis kandidater', 'Vis resultat', 'Gæt igen'][step];
      next.dataset.slideStep = String((step + 1) % 3);
      next.disabled = step < 2 && (!valid || badGuess);
      const reasons = {
        all: 'Alle rækker skal testes mod både tid og sensor.',
        time: 'Tidsindekset afgrænser minutterne for begge sensorer.',
        both: 'I B-træet finder vi TC-07 og følger kun det valgte tidsinterval.',
        blocks: 'Hver stiplet blok dækker to minutter. Vi læser hele blokke med overlap.'
      };
      const verdict = !input ? '' : Number(input) === count ? 'Rigtigt! ' : `Du gættede ${input}. `;
      feedback.classList.toggle('invalid', !valid || badGuess);
      if (!valid) feedback.textContent = 'Sluttiden skal ligge efter starttiden. Vælg et senere minut.';
      else if (badGuess) feedback.textContent = 'Skriv et helt tal fra 0 til 12, eller lad feltet stå tomt.';
      else if (!step) feedback.innerHTML = '<strong>Hvor mange rækker skal vi undersøge?</strong> ' +
        (method === 'blocks' ? 'Hver stiplet blok dækker to minutter og begge sensorer.' : 'Tæl kandidater, før vi filtrerer resten fra.');
      else if (step === 1) feedback.innerHTML = `<strong>${verdict}${count} kandidatrække${count === 1 ? '' : 'r'}.</strong> ${reasons[method]}`;
      else feedback.innerHTML = `<strong>${match} af ${count} kandidat${count === 1 ? '' : 'er'} opfylder begge krav.</strong> Kun TC-07 fra ${time(start)} til lige før ${time(end)} kommer med.`;
      if (animate && valid) move();
    }

    lab.addEventListener('click', event => {
      const button = event.target.closest('button');
      if (!button) return;
      if (event.detail) button.blur();
      if (button.dataset.access) {
        method = button.dataset.access;
        paint(step, true);
      } else if (button === next) {
        const running = grid.getAnimations({ subtree: true }).filter(animation => animation.playState === 'running');
        if (running.length) {
          running.forEach(animation => animation.finish());
          event.stopPropagation();
          return;
        }
        if (step === 2) guess.value = '';
        // The shared player draws direct step selections without animation.
        // Play the transition after its stage handler has settled the new state.
        document.addEventListener('click', move, { once: true });
      } else {
        method = 'all';
        from.value = '2';
        to.value = '4';
        guess.value = '';
      }
    });
    from.addEventListener('change', () => paint(step, true));
    to.addEventListener('change', () => paint(step, true));
    guess.addEventListener('input', () => paint(step, false));
    return paint;
  }

  let paint;
  window.drawInterval = ({ slide, step, animate }) => {
    paint ??= setup(slide.querySelector('#range-lab'));
    paint(step, animate);
  };
})();
