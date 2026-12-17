(() => {
    'use strict';

    const image = [
        '0001000',
        '0111110',
        '0110110',
        '0111110',
        '0001000',
        '0101010',
        '0011100'
    ].map(row => Array.from(row, Number));
    // Cross-correlation with a fixed vertical edge filter, stride 1, no padding.
    const weights = [-1, 0, 1, -1, 0, 1, -1, 0, 1];
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const format = number => String(number).replace('-', '−');
    const signed = number => (number > 0 ? '+' : '') + format(number);
    const clamp = index => Math.max(1, Math.min(5, index));

    function build(lab) {
        let row = 2, col = 1, step = 0;
        const cells = image.flatMap((line, y) => line.map((value, x) =>
            `<button type="button" class="px-bit" data-bit="${value}" tabindex="-1"
                aria-label="Række ${y + 1}, kolonne ${x + 1}. Værdi ${value}">${value}</button>`
        ));
        const grid = (kind, title, numbers) => `
            <div class="px-part">
                <div class="px-heading">${title}</div>
                <div class="px-matrix px-${kind}">${numbers.map(value =>
                    `<div>${value}</div>`).join('')}</div>
            </div>`;
        lab.innerHTML = `
            <div class="px-picture">
                <div class="px-heading">Billedets pixels</div>
                <div class="px-field" role="group" aria-label="Klik på blomsten eller brug piletasterne">
                    ${cells.join('')}<div class="px-frame"></div>
                </div>
                <div class="px-prompt">Klik på en pixel</div>
            </div>
            <div class="px-arrow" aria-hidden="true">→</div>
            <div class="px-equation">
                ${grid('patch', 'Udsnit', weights.map(() => ''))}
                <div class="px-sign"><span aria-hidden="true">×</span><div class="px-pair">Gang parvis</div></div>
                ${grid('filter', 'Kantfilter', weights.map(signed))}
                <div class="px-sign" aria-hidden="true">=</div>
                ${grid('products', 'Produkter', weights.map(() => '?'))}
                <div class="px-reading" role="status" aria-atomic="true"></div>
            </div>`;

        const field = lab.querySelector('.px-field');
        const frame = field.querySelector('.px-frame');
        const pixels = Array.from(field.querySelectorAll('button'));
        const patch = lab.querySelector('.px-patch').children;
        const filter = lab.querySelector('.px-filter').children;
        const products = lab.querySelector('.px-products').children;
        const reading = lab.querySelector('.px-reading');

        function draw(nextStep, animate, moved = false) {
            for (const effect of lab.getAnimations({ subtree: true })) effect.cancel();
            step = nextStep;
            const motion = animate && !reduced.matches;
            const oldX = frame.offsetLeft, oldY = frame.offsetTop;
            const start = (row - 1) * 7 + col - 1;
            const corner = pixels[start];
            frame.style.left = corner.offsetLeft + 'px';
            frame.style.top = corner.offsetTop + 'px';
            pixels.forEach((button, index) => {
                const selected = index === row * 7 + col;
                button.tabIndex = selected ? 0 : -1;
                button.setAttribute('aria-pressed', String(selected));
            });
            if (motion && moved) {
                frame.animate([
                    { transform: `translate(${oldX - frame.offsetLeft}px, ${oldY - frame.offsetTop}px)` },
                    { transform: 'translate(0, 0)' }
                ], { duration: 230, easing: 'ease-out' });
            }

            const sums = [0, 0, 0];
            const scale = motion ? lab.getBoundingClientRect().width / lab.offsetWidth : 1;
            weights.forEach((weight, i) => {
                const y = Math.floor(i / 3), x = i % 3;
                const bit = image[row + y - 1][col + x - 1];
                sums[x] += bit * weight;
                patch[i].textContent = String(bit);
                patch[i].dataset.bit = String(bit);
                products[i].textContent = step === 0 ? '?' : signed(bit * weight);
                products[i].dataset.sign = step === 0 ? 'unknown' : String(bit * weight);
                if (!motion) return;
                if (step === 0 || moved) {
                    const from = pixels[start + 7 * y + x].getBoundingClientRect();
                    const to = patch[i].getBoundingClientRect();
                    patch[i].animate([
                        { transform: `translate(${(from.x - to.x) / scale}px, ${(from.y - to.y) / scale}px) scale(${from.width / to.width})` },
                        { transform: 'none' }
                    ], { duration: moved ? 280 : 580, easing: 'ease-in-out' });
                }
                if (step === 1 || (step === 2 && moved)) {
                    const delay = moved ? 230 + y * 60 : i * 120;
                    for (const tile of [patch[i], filter[i]]) {
                        tile.animate([{}, { boxShadow: 'inset 0 0 0 7px #ffd36b', scale: '1.08' }, {}],
                            { delay, duration: 300 });
                    }
                    products[i].animate([{ opacity: 0, transform: 'translateX(-22px)' }, { opacity: 1, transform: 'none' }],
                        { delay: delay + 70, duration: 200, fill: 'backwards' });
                }
                if (step === 2 && !moved) {
                    products[i].animate([{}, { background: '#ffd36b', color: '#123e35' }, {}],
                        { delay: x * 220, duration: 410 });
                }
            });
            const total = sums[0] + sums[1] + sums[2];
            if (step < 2) {
                reading.textContent = step === 0
                    ? 'Filteret trækker venstre kolonne fra den højre.'
                    : 'Læg de ni produkter sammen. Hvilket tal får du?';
            } else {
                const direction = total > 0 ? 'Flest 1-taller til højre' : total < 0
                    ? 'Flest 1-taller til venstre' : 'Lige mange 1-taller på begge sider';
                reading.innerHTML = `<div class="px-sum">${sums.map(format).join(' + ')} = <strong>${signed(total)}</strong></div>
                    <div>${direction}</div>`;
                if (motion) reading.animate([{ opacity: 0, transform: 'translateY(-16px)' }, { opacity: 1, transform: 'none' }],
                    { duration: 270, delay: moved ? 535 : 680, fill: 'backwards' });
            }
        }

        function select(y, x, focus) {
            row = clamp(y);
            col = clamp(x);
            draw(step, true, true);
            if (focus) pixels[row * 7 + col].focus({ preventScroll: true });
        }
        field.addEventListener('click', event => {
            const index = pixels.indexOf(event.target);
            if (index < 0) return;
            if (event.detail > 0) event.target.blur();
            select(Math.floor(index / 7), index % 7, event.detail === 0);
        });
        field.addEventListener('keydown', event => {
            const directions = { ArrowLeft: [0, -1], ArrowRight: [0, 1], ArrowUp: [-1, 0], ArrowDown: [1, 0] };
            if (!Object.hasOwn(directions, event.key)) return;
            event.preventDefault();
            event.stopPropagation();
            const [dy, dx] = directions[event.key];
            select(row + dy, col + dx, true);
        });
        return draw;
    }

    let draw;
    window.drawPixels = ({ slide, step, animate }) => {
        if (slide.id !== 'pixel') return;
        draw ??= build(slide.querySelector('#pixel-lab'));
        draw(step, animate);
    };
})();
