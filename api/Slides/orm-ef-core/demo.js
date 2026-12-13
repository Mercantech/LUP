(() => {
    'use strict';
    // Vare-id, navn og antal fra Bilbos øveprojekt. Afled alle viste lagre af de samme køb.
    const products = [[1, 'Brombær', 5], [2, 'Hindbær', 0], [3, 'Jordbær', 2]];
    const purchases = [[42, 1, 2], [43, 3, 1], [44, 1, 1]];
    const columns = ['Id', 'Name', 'Stock'];
    const projected = products.filter(row => row[2] >= 2).map(row => row.slice(1));
    const remaining = products.map(([id, name, stock]) => [
        id, name, stock - purchases.reduce((sum, [, jamId, qty]) => sum + (jamId === id ? qty : 0), 0)
    ]);
    const results = purchases.map(([id, jamId, qty]) => [id, products.find(row => row[0] === jamId)[1], qty]);

    function sheet(name, step) {
        const jams = {title: 'PostgreSQL · Jams', columns, rows: products};
        const list = {title: 'Resultat', columns: ['Name', 'Stock'], rows: projected};
        switch (name) {
            case 'mapping':
                return {...jams, marks: step > 1 ? [0] : [], emphasis: [[],[],[0],[1,2],[0]][step]};
            case 'relation':
                return {...jams, marks: step ? [0] : [], emphasis: step ? [0] : []};
            case 'linq':
                if (step === 3) return {...list, title: 'Forventet resultat', marks: [0,1]};
                return {...jams, title: 'Sådan læser vi udtrykket',
                    rows: step === 2 ? products.filter(row => row[2] >= 2) : products,
                    marks: step === 1 ? [0,2] : [], emphasis: [[],[2],[0]][step]};
            case 'result': return {...list, title: 'Ét SELECT · to rækker', marks: [0,1]};
            case 'materialize': return {...list, marks: step ? [step-1] : []};
            case 'tracking':
                return {
                    title: 'Efter ændringsregistrering',
                    columns: ['Entitet', 'Oprindeligt lager', 'Aktuelt lager', 'Tilstand'],
                    rows: [
                        ['Jam 1', step === 3 ? 3 : 5, step ? 3 : 5, step === 1 || step === 2 ? 'Modified' : 'Unchanged'],
                        ['Order 42', '–', '–', ['Ikke oprettet','Ikke oprettet','Added','Unchanged'][step]]
                    ], marks: [[],[0],[1],[0,1]][step]
                };
            case 'version':
                return {
                    title: 'V1 og V2 er forkortede versionsnumre',
                    columns: ['Forsøg', 'Læst lager', 'Ønsket lager', 'Resultat i PostgreSQL'],
                    rows: [
                        ['Ordre 42', '5 · V1', '3', step ? 'Gemt · 3 glas · V2' : '?'],
                        ['Ordre 99', '5 · V1', '4', step === 2 ? 'Konflikt · stadig V2' : '?']
                    ], marks: step ? [step-1] : []
                };
            case 'orders':
                return {title: 'Orders · Ida', columns: ['Id','JamId','Quantity'], rows: purchases,
                    marks: step ? [0,2] : [], emphasis: step ? [1] : []};
            case 'stock':
                return {...jams, title: 'Jams · efter tre køb', rows: remaining,
                    marks: step ? [0] : [], emphasis: step === 1 ? [0] : step ? [2] : []};
            case 'joined':
                return {title: 'Ét SELECT · tre ordrer', columns: ['Id','Name','Quantity'],
                    rows: results, marks: [0,1,2]};
        }
    }

    document.querySelectorAll('[data-slide]').forEach((slide, i) => {
        const header = slide.querySelector('header');
        if (header) header.dataset.page = 'EF Core   /   ' + String(i+1).padStart(2, '0');
    });

    window.renderStep = ({slide, step, animate}) => {
        // data-at erstatter tekst. data-from bevarer pladsen i et diagram eller kodeuddrag.
        for (const el of slide.querySelectorAll('[data-at], [data-from], [data-lit]')) {
            const {at, from, lit} = el.dataset;
            if (lit) {
                el.classList.toggle('lit', lit.split(' ').includes(String(step)));
                continue;
            }
            if (at) el.hidden = !at.split(' ').includes(String(step));
            else if (el.parentElement.closest('pre, .route, .relation, .calls, .scopes, .transfer')) {
                el.style.visibility = step < Number(from) ? 'hidden' : 'visible';
            } else el.hidden = step < Number(from);
            if (!animate || step === 0 || el.hidden || (from && step !== Number(from))) continue;
            const wire = el.matches('i, .pointer');
            const number = el.matches('.counting strong, .two-books strong');
            el.animate([
                {opacity:0, transform:wire ? 'scaleX(0)' : number ? 'translateY(-28px) scale(.8)' : 'translateY(12px)'},
                {opacity:1, transform:'none'}
            ], {duration: wire || number ? 610 : 430, easing:'cubic-bezier(.15,.65,.3,1)'});
        }
        for (const host of slide.querySelectorAll('[data-table]')) {
            const table = sheet(host.dataset.table, step);
            SlideTable.draw(host, {...table, animateRows:table.marks, animate:animate && step > 0});
        }
    };
})();
