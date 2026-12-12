(() => {
    'use strict';
    const slides = [...document.querySelectorAll('[data-slide]')];
    const jar = document.querySelector('.item img');
    for (const [i, slide] of slides.entries()) {
        if (slide.matches('.cover, .chapter')) continue;
        const folio = document.createElement('span');
        folio.className = 'folio';
        folio.textContent = 'Bilbos Bod   /   ' + String(i + 1).padStart(2, '0');
        slide.append(folio);
    }

    // Hver hylde beskriver antallet efter hvert klik. De fem pladser bliver stående.
    function inventory(host, step, animate) {
        const counts = host.dataset.stock.split(' ').map(Number);
        const count = counts[step];
        const shelf = document.createElement('div');
        shelf.className = 'shelf';
        const label = document.createElement('p');
        label.textContent = count + ' glas på lager';
        for (let i = 0; i < counts[0]; i++) {
            const item = jar.cloneNode();
            item.alt = '';
            item.className = i >= count ? 'jar gone' : 'jar';
            shelf.append(item);
            if (animate && i >= count && i < counts[step-1]) {
                item.animate([
                    { opacity: 1, transform: 'translateY(0)', filter: 'none' },
                    { opacity: 0, transform: 'translateY(-65px)', filter: 'none', offset: .78 },
                    { opacity: .13, transform: 'translateY(0)' }
                ], {duration: 520, delay: (i-count)*80, fill: 'backwards', easing: 'ease-out'});
            }
        }
        host.replaceChildren(label, shelf);
    }

    // Facit vises først efter underviserens klik. Rækkernes placering bevares.
    const tables = {
        'http-metoder': {
            title: 'HTTP-regler for udvalgte metoder',
            columns: ['Metode', 'Hvad beder klienten om?', 'Safe?', 'Idempotent?'],
            rows: [
                ['GET, HEAD, OPTIONS', 'Læs data eller metadata', 'Ja', 'Ja'],
                ['PUT', 'Erstat med ønsket tilstand', 'Nej', 'Ja'],
                ['DELETE', 'Fjern ressourcen', 'Nej', 'Ja'],
                ['POST', 'Behandl fx en ny ordre', 'Nej', 'Ingen garanti'],
                ['PATCH', 'Udfør en delvis ændring', 'Nej', 'Ingen garanti']
            ],
            reveal: [1,2,2,3,3], fixed: 2, host: '.methods'
        },
        'h1-proeve': {
            title: 'Én kunde · Vare 1',
            columns: ['Kald', 'Svar', 'Ordrer i alt', 'Lager'],
            rows: [
                ['POST /orders · A × 3', '409 Conflict', 1, 3],
                ['GET /orders/42', '200 OK', 1, 3],
                ['POST /orders · B × 2', '201 Created', 2, 1]
            ],
            reveal: [1,2,3], fixed: 1, host: '.ledger'
        },
        'unik-noegle': {
            title: 'Forsøg på at indsætte en ordre',
            columns: ['Kunde', 'Nøgle', 'Resultat'],
            rows: [['Ida', 'A', 'Gemt'], ['Ida', 'A', 'Dublet'], ['Noa', 'A', 'Gemt']],
            reveal: [0,1,2], fixed: 2, host: '.owners'
        },
        retry: {
            title: 'Bilbos ordre-API',
            columns: ['Appen oplever', 'Hvad gør klienten?'],
            rows: [
                ['Timeout', 'Send samme data og nøgle igen efter en pause.'],
                ['503 Service Unavailable', 'Ved Retry-After: 5 venter den mindst 5 sekunder.'],
                ['400 Bad Request', 'Ret ugyldigt input, fx et antal på nul.'],
                ['409 Conflict', 'Tjek nøglens indhold og lageret før næste valg.']
            ],
            reveal: [1,1,2,2], fixed: 1, host: '.retry'
        }
    };

    window.renderStep = ({slide, step, animate}) => {
        for (const el of slide.querySelectorAll('[data-at], [data-from]')) {
            const from = Number(el.dataset.from);
            const at = el.dataset.at?.split(' ').map(Number);
            if (at) el.hidden = !at.includes(step);
            else if (el.parentElement.closest('pre, .race, .trace')) el.style.visibility = step < from ? 'hidden' : 'visible';
            else el.hidden = step < from;
            if (!animate || step === 0 || !(at ? at.includes(step) : from === step)) continue;
            const arrow = el.classList.contains('flight');
            el.animate([
                {opacity: 0, transform: arrow ? 'scaleX(.1)' : 'translateY(14px)'},
                {opacity: 1, transform: 'none'}
            ], {duration: arrow ? 600 : 390, easing: 'ease-out'});
        }
        const shelf = slide.querySelector('.inventory');
        if (shelf) inventory(shelf, step, animate);
        const sheet = tables[slide.id];
        if (sheet) {
            const {host,title,columns,rows,reveal,fixed} = sheet;
            const marks = reveal.flatMap((s, i) => s === step && step ? [i] : []);
            SlideTable.draw(slide.querySelector(host), {
                title, columns, marks, animate, animateRows: marks,
                rows: rows.map((row,i) => row.map((v,j) => step >= reveal[i] || j < fixed ? v : '?'))
            });
        }
        slide.querySelectorAll('.lab li').forEach((el, i) => el.classList.toggle('current', i === step));
    };
})();
