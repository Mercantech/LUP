(() => {
    'use strict';
    const lab = document.querySelector('#scale .lab');
    const fields = [
        ['Biler', 10000, 100000], ['Sensorer pr. bil', 6, 100],
        ['Interval i sekunder', 60, 3600], ['Byte pr. måling', 100, 10000]
    ];
    lab.innerHTML = `
        <div class="measures">${fields.map(([name, value, max]) =>
            '<label>' + name + '<input type="number" value="' + value + '" min="1" max="' + max + '" required></label>').join('')}
        </div>
        <div class="guess"><b>Nyttelast i forhold til én standardbil?</b>
            <button aria-pressed="false">Mindre</button><button aria-pressed="false">Samme</button><button aria-pressed="false">Større</button>
            <button class="primary" data-slide-step="1">Beregn</button><button data-slide-step="0">Nulstil</button>
        </div>
        <button data-slide-step="0" hidden>Redigér</button>
        <div class="scale-result">
            <div class="answer">
                <small></small><strong></strong><span></span>
                <div class="graphic"><i></i><i></i></div>
                <div class="key"><b>Nyttelast</b><b>Ekstra til transport</b></div>
            </div>
            <div class="arithmetic">
                <p></p><p></p><p></p>
                <button data-slide-step="2">Kontrolberegning</button>
            </div>
        </div>
        <div role="status"></div>
        <div class="assumptions">Jævn trafik i 24 timer · 1 GB = 10⁹ B · 40 B ekstra pr. besked på nettet · Lager uden indeks, kopier og komprimering</div>`;
    const get = selector => lab.querySelector(selector);
    const inputs = [...lab.querySelectorAll('input')];
    const guesses = [...lab.querySelectorAll('[aria-pressed]')];
    const status = get('[role=status]');
    const base = [1, 6, 60, 100];
    const number = value => value.toLocaleString('da-DK', {maximumFractionDigits: 4});
    function size(value) {
        const unit = Math.min(4, Math.floor(Math.log10(value) / 3));
        return number(value / 1000 ** unit) + ' ' + ['B', 'kB', 'MB', 'GB', 'TB'][unit];
    }
    function edit() {
        if (lab.closest('section').dataset.step !== '0') get('[hidden][data-slide-step="0"]').click();
        validate();
    }
    function validate() {
        let error = '';
        inputs.forEach((input, i) => {
            const invalid = !input.validity.valid;
            input.setAttribute('aria-invalid', String(invalid));
            if (invalid && !error) error = fields[i][0] + ' skal være et helt tal fra 1 til ' + number(+input.max) + '.';
        });
        status.classList.toggle('error', !!error);
        status.textContent = error || 'Vælg et gæt før beregningen. Brug → efter klassens mundtlige gæt. Esc slipper et felt.';
        return !error;
    }
    function choose(index) {
        guesses.forEach((button, i) => button.setAttribute('aria-pressed', String(index === i)));
    }
    guesses.forEach((button, i) => button.onclick = () => { choose(i); edit(); });
    inputs.forEach(input => input.oninput = () => { choose(-1); edit(); });
    get('.guess [data-slide-step="0"]').onclick = () => {
        inputs.forEach(input => input.value = input.defaultValue);
        choose(-1);
    };
    get('.guess .primary').onclick = event => {
        if (!validate() || !get('[aria-pressed=true]')) {
            event.stopPropagation();
            if (!status.classList.contains('error')) status.textContent = 'Vælg Mindre, Samme eller Større, før du beregner.';
        }
    };
    let activeCount;
    function count(value, start, animate) {
        const output = get('.answer strong');
        // A finish event can arrive after the previous step has already been redrawn.
        if (activeCount) activeCount.onfinish = null;
        output.textContent = size(value);
        if (!animate || reduced.matches || value === start) return;
        const motion = output.animate([{transform:'translateY(12px)'}, {transform:'none'}], 690);
        activeCount = motion;
        const update = () => {
            if (motion !== activeCount || motion.playState !== 'running') return;
            output.textContent = size(start + (value - start) * motion.currentTime / 690);
            requestAnimationFrame(update);
        };
        motion.onfinish = () => { output.textContent = size(value); };
        requestAnimationFrame(update);
    }
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    document.addEventListener('click', event => {
        if (event.target.closest('#scale .guess .primary') && !reduced.matches)
            window.drawScale({step:1, animate:true});
    });
    window.drawScale = ({step, animate}) => {
        const valid = validate();
        const show = valid && step > 0;
        const [trucks, sensors, interval, bytes] = show ? inputs.map(input => +input.value) : base;
        const rate = trucks * sensors / interval;
        const daily = rate * 86400;
        const payload = daily * bytes;
        const overhead = daily * 40;
        const ratio = payload / 864000;
        const guess = guesses.findIndex(button => button.getAttribute('aria-pressed') === 'true');
        get('.answer small').textContent = show ? 'Nyttelast pr. døgn' : 'Reference · én standardbil pr. døgn';
        count(payload, 864000, animate && show && step === 1);
        get('.answer span').textContent = number(rate) + ' målinger/s  ·  ' + number(daily) + ' pr. døgn';
        const chart = get('.graphic');
        chart.setAttribute('aria-label','Trafik pr. døgn ' + size(payload + overhead));
        const total = payload + overhead;
        [payload,overhead].forEach((value,i) => {
            const bar = chart.children[i];
            bar.style.width = 100 * value / total + '%';
            bar.textContent = value / total > .23 ? size(value) : '';
            if (animate && show && step === 1) bar.animate([{width:0}, {width:bar.style.width}], 670);
        });
        const lines = lab.querySelectorAll('.arithmetic p');
        lines[0].textContent = 'Biler × sensorer ÷ interval = målinger/s';
        lines[1].textContent = [number(trucks), '×', number(sensors), '÷', number(interval), '× 86.400 ×', number(bytes), 'B'].join(' ');
        lines[2].textContent = 'Net pr. døgn: ' + size(payload) + ' + ' + size(overhead) + ' = ' + size(total);
        if (show) {
            const right = Math.sign(payload - 864000) + 1;
            const prefix = guess === -1 ? 'Sammenlign med referencebilen.' : guess === right ? 'Rigtigt gæt.' : 'Tjek dit gæt. Svaret er ' + guesses[right].textContent.toLowerCase() + '.';
            status.textContent = prefix + ' ' + size(payload) + ' mod 864 kB pr. døgn.' + (ratio >= 1 ? ' Faktor ' + number(ratio) + '.' : '');
        }
        get('.arithmetic button').hidden = !show || step !== 1;
        if (valid && step === 2) {
            lines[0].textContent = 'Kontrol fra én sensor pr. døgn';
            lines[1].textContent = '86.400 ÷ ' + number(interval) + ' = ' + number(86400 / interval) + ' målinger pr. sensor';
            lines[2].textContent = number(86400 / interval) + ' × ' + number(trucks * sensors) + ' sensorer × ' + number(bytes) + ' B ≈ ' + size(payload);
        }
    };
})();
