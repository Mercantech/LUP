(() => {
    'use strict';
    const sales = [[40, 1.2], [60, 1.3], [80, 2], [100, 2.1], [120, 2.9]];
    const first = x => .70 + .015 * x;
    const best = x => .22 + .021 * x;
    const loss = b => .0272 + 800 * (b - .021) ** 2;
    const fmt = (n, decimals = 2) => n.toFixed(decimals).replace('.', ',');
    const mint = '#8bf0bb', gold = '#ffcf65', coral = '#ff937c', paper = '#fff9eb';
    const offset = document.querySelector('#offset');
    const slope = document.querySelector('#slope');

    // Tegn i scenens egne koordinater, så grafen også er skarp i fuldskærm.
    function chart(host, { xt, yt, xmin, xmax, ymin, ymax, xlabel, ylabel, xd = 0, yd = 1 }) {
        const X = x => 102 + 794 * (x - xmin) / (xmax - xmin);
        const Y = y => 450 - 350 * (y - ymin) / (ymax - ymin);
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        svg.setAttribute('viewBox', '0 0 960 540');
        svg.setAttribute('role', 'img');
        function add(tag, props, content) {
            const el = document.createElementNS(svg.namespaceURI, tag);
            for (const [k,v] of Object.entries(props)) el.setAttribute(k, v);
            if (content !== undefined) el.textContent = content;
            svg.append(el);
            return el;
        }
        const label = (x, y, text, fill = paper, anchor = 'middle', cls = '') =>
            add('text', { x, y, fill, 'text-anchor': anchor, class: cls }, text);
        const line = (x1, y1, x2, y2, stroke, width = 3, dash = '') =>
            add('line', { x1:X(x1), y1:Y(y1), x2:X(x2), y2:Y(y2), stroke, 'stroke-width':width, 'stroke-dasharray':dash });
        const dot = (x, y, fill = mint, r = 9) =>
            add('circle', {cx:X(x), cy:Y(y), r, fill, stroke:'#102e2a', 'stroke-width':3});
        const pointLabel = (x,y,text,dx,dy,color = paper) =>
            label(X(x)+dx,Y(y)+dy,text,color,dx < 0 ? 'end' : 'start','axis-title');
        const curve = (fn, from = xmin, to = xmax, stroke = gold, dash = '') => {
            const coords = Array.from({length:161}, (_,i) => {
                const x = from + (to - from) * i / 160;
                return X(x) + ',' + Y(fn(x));
            });
            add('polyline', {points:coords.join(' '), fill:'none', stroke, 'stroke-width':5, 'stroke-dasharray':dash});
        };
        function title(text) {
            label(102, 52, text, gold, 'start', 'annotation');
            svg.setAttribute('aria-label', text + '. ' + ylabel + ' efter ' + xlabel);
        }
        for (const x of xt) {
            line(x, ymin, x, ymax, '#355650', 1.6);
            label(X(x), 483, fmt(x, xd));
        }
        for (const y of yt) {
            line(xmin, y, xmax, y, '#355650', 1.6);
            label(86, Y(y)+9, fmt(y, yd), paper, 'end');
        }
        line(xmin, ymin, xmax, ymin, '#98b7ac', 2);
        line(xmin, ymin, xmin, ymax, '#98b7ac', 2);
        label(499, 524, xlabel, '#bbd7cb', 'middle', 'axis-title');
        label(102, 85, ylabel, '#bbd7cb', 'start', 'axis-title');
        host.replaceChildren(svg);
        return { line, dot, curve, title, pointLabel };
    }

    function drawPlot(slide, step) {
        const host = slide.querySelector('.plot');
        if (!host || host.hidden) return;
        const id = slide.id;
        if (id === 'tabsfunktion' || id === 'ned-ad-bakken') {
            const g = chart(host, {xmin:.009, xmax:.033, ymin:0, ymax:.15,
                xt:[.01,.015,.02,.025,.03], yt:[0,.04,.08,.12], xd:3, yd:2, xlabel:'Hældning b', ylabel:'MSE'});
            g.title(id === 'tabsfunktion' ? 'En hældning, ét tab' : 'Find vej mod bunden af kurven');
            g.curve(loss);
            if (id === 'ned-ad-bakken' && step) {
                // Tangenten har hældningen L′(0,010) = −17,6.
                const tangent = b => loss(.010) - 17.6 * (b - .010);
                g.line(.009,tangent(.009),.0156,tangent(.0156),paper,4);
                g.pointLabel(.0156,tangent(.0156),'L′(b) < 0',-14,35);
            }
            g.dot(.010, loss(.010));
            g.pointLabel(.010, loss(.010),'0,1240', 18, -6);
            if (step >= 2) {
                g.line(.021,0,.021,loss(.021),mint,3,'7 5');
                g.dot(.021,loss(.021));
                g.pointLabel(.021,loss(.021),'Minimum ved 0,021', 12, 27);
            }
            return;
        }
        if (id === 'laeringsrate') {
            const g = chart(host, {xmin:0, xmax:8, ymin:0, ymax:.4, xt:[0,1,2,3,4,5,6,7,8],
                yt:[0,.1,.2,.3,.4], xlabel:'Antal opdateringer', ylabel:'MSE'});
            g.title(step ? 'To læringsrater fra samme start' : 'Små skridt sænker fejlen');
            function series(factor, color) {
                const error = n => loss(.021 - .011 * factor ** n);
                for (let i=1;i<=8;i++) g.line(i-1,error(i-1),i,error(i),color,4);
                for (let i=0;i<=8;i++) g.dot(i,error(i),color);
            }
            series(.6, mint);
            g.pointLabel(5,.028,'η = 0,00025',0,-26,mint);
            if (step) {
                series(-1.08,coral);
                g.pointLabel(7,.318,'η = 0,0013',-14,-12,coral);
            }
            return;
        }

        const residuals = ['maal','diagnose'].includes(id);
        const outside = id === 'udenfor';
        const wide = id === 'linjen';
        const lab = id === 'proev-selv';
        const xmin = wide ? 0 : 30, xmax = outside ? 210 : 130;
        const ymin = residuals ? -.3 : (lab || wide) ? 0 : .5;
        const ymax = residuals ? .3 : outside ? 5 : lab ? 4.5 : 3.25;
        const g = chart(host, { xmin,xmax,ymin,ymax,
            xt:outside ? [40,80,120,160,200] : wide ? [0,20,40,60,80,100,120] : [40,60,80,100,120],
            yt:residuals ? [-.2,-.1,0,.1,.2] : outside ? [1,2,3,4,5] : lab ? [0,1,2,3,4] : wide ? [0,1,2,3] : [1,1.5,2,2.5,3],
            xlabel:'Areal i m²', ylabel:residuals ? 'Residual i mio. kr.' : 'Pris i mio. kr.' });
        if (residuals) {
            g.title('Salg minus bud fra den tilpassede linje');
            g.line(xmin,0,xmax,0,paper);
            for (const [x,y] of sales) {
                const e = y - best(x);
                const c = e > 0 ? mint : coral;
                g.line(x,0,x,e,c,6);
                g.dot(x,e,c,step && id === 'diagnose' && (x===40 || x===120) ? 15 : 10);
                g.pointLabel(x,e,(e>0?'+':'−')+fmt(Math.abs(e)),-5,e>0?-23:36,c);
            }
            return;
        }
        const guide = (x,y) => {
            g.line(xmin,y,x,y,paper,2.5,'9 8');
            g.line(x,ymin,x,y,paper,2.5,'9 8');
        };
        const errors = fn => {
            for (const [x,y] of sales) g.line(x,fn(x),x,y,coral,6);
        };
        switch (id) {
            case 'punkter':
                g.title('Fem salg i træningssættet');
                if (step) {
                    guide(60,1.3);
                    g.pointLabel(60,1.3,'60 m² · 1,30 mio.',16,35);
                }
                break;
            case 'baseline':
                g.title(step >= 2 ? 'Samme bud for alle fem boliger' : 'Vælg en fast pris');
                if (step >= 2) {
                    g.curve(()=>1.9);
                    errors(()=>1.9);
                    g.pointLabel(40,1.9,'1,90',-8,-18,gold);
                }
                break;
            case 'linjen':
                g.title('Forsøgslinje   ŷ = 0,70 + 0,015 · x');
                g.curve(first);
                if (step) {
                    g.dot(0,.70,gold,11);
                    g.pointLabel(0,.70,'a = 0,70',17,39,gold);
                }
                if (step===2) {
                    g.line(60,1.6,100,1.6,paper);
                    g.line(100,1.6,100,2.2,paper);
                    g.pointLabel(60,1.6,'+40 m²',44,40);
                    g.pointLabel(100,1.9,'+0,60',12,10);
                }
                break;
            case 'residual':
                g.title('Forsøgslinje   ŷ = 0,70 + 0,015 · x');
                g.curve(first);
                if (step) g.line(60,1.6,60,1.3,coral,7);
                g.dot(60,1.6,gold);
                g.pointLabel(60,1.6,'Bud 1,60',-12,-19,gold);
                if (step) g.pointLabel(60,1.3,'Salg 1,30',16,27);
                break;
            case 'proev-selv': {
                const a = +offset.value, b = +slope.value;
                const f = x => a + b*x;
                const mse = sales.reduce((s,[x,y])=>s+(y-f(x))**2,0)/sales.length;
                g.title('ŷ = ' + fmt(a) + ' + ' + fmt(b,3) + ' · x');
                g.curve(f);
                errors(f);
                offset.previousElementSibling.value = fmt(a);
                slope.previousElementSibling.value = fmt(b,3);
                const score = document.querySelector('#score');
                const hit = mse < .03 - 1e-10;
                score.textContent = 'MSE = ' + fmt(mse,5) + (hit ? '  ✓' : '');
                score.classList.toggle('hit',hit);
                document.querySelector('#current-bid').textContent =
                    'For 80 m² byder du ' + fmt(f(80)) + ' mio. kr.';
                break;
            }
            case 'centrum':
                g.title('Fælles gennemsnit for x og y');
                g.curve(best);
                if (step) {
                    guide(80,1.9);
                    g.dot(80,1.9,coral);
                    g.pointLabel(80,1.9,'(80, 1,90)',16,36,coral);
                }
                break;
            case 'indflydelse':
                g.title(step ? 'Fem salg i gult · fire salg i hvidt' : 'Linjen med alle fem salg');
                g.curve(best);
                if (step) {
                    g.curve(x=>.46+.017*x,xmin,xmax,paper,'12 8');
                    if (step===2) {
                        g.line(120,2.5,120,2.9,coral,6);
                        g.dot(120,2.5,paper);
                    }
                }
                break;
            case 'kurver': {
                const quad = x => {
                    const t=(x-80)/20;
                    return (2/35)*t*t + .42*t + 25/14;
                };
                // Lagranges interpolationspolynomium gennem præcis de fem salg.
                const poly = x => sales.reduce((sum,[xi,yi]) => sum +
                    sales.reduce((p,[xj]) => xi===xj ? p : p*(x-xj)/(xi-xj),yi),0);
                g.title(['Konstant · samme pris for alle','Andengrad · en blød kurve','Fjerdegrad · gennem alle salg'][step]);
                g.curve([()=>1.9,quad,poly][step],40,120);
                break;
            }
            case 'udenfor':
                g.title('Vi har kun salg fra 40 til 120 m²');
                g.curve(best,40,120);
                if (step) {
                    g.curve(best,120,200,gold,'12 9');
                    g.dot(200,best(200),gold);
                    g.pointLabel(200,best(200),'4,42 mio.',-15,-16,gold);
                }
                break;
            case 'prisbud':
            case 'test': {
                const reveal = step === 3 || id === 'test';
                g.title('Den tilpassede linje   ŷ = 0,22 + 0,021 · x');
                g.curve(best);
                g.line(90,ymin,90,reveal ? best(90):1.9,paper,2.5,'9 8');
                g.pointLabel(90,.65,'90 m²',13,0);
                if (reveal) {
                    g.line(xmin,best(90),90,best(90),paper,2.5,'9 8');
                    g.dot(90,best(90),gold,12);
                    g.pointLabel(90,best(90),'2,11 mio.',18,45,gold);
                }
                if (id==='test' && step) {
                    g.line(90,2.11,90,2.30,coral,6);
                    g.dot(90,2.30,coral,12);
                    g.pointLabel(90,2.30,'Salg 2,30',-18,-18,coral);
                }
                break;
            }
        }
        for (const [x,y] of sales)
            g.dot(x,y,id==='indflydelse' && x===120 ? coral : mint, id==='punkter' && step && x===60 ? 14 : 10);
    }

    const practice = document.querySelector('#proev-selv');
    for (const control of [offset,slope]) {
        control.addEventListener('input', () => drawPlot(practice));
        control.addEventListener('change', () => { if (!control.matches(':focus-visible')) control.blur(); });
    }
    document.querySelector('#reset').addEventListener('click', event => {
        offset.value = offset.defaultValue;
        slope.value = slope.defaultValue;
        drawPlot(practice);
        event.currentTarget.blur();
    });
    // Bevar piletaster til skyderen. En præsentationsklikker sender PageUp/PageDown.
    document.addEventListener('keydown', event => {
        if (!event.target.closest?.('#proev-selv,.exercise,#store-fejl')) return;
        if (event.altKey || event.ctrlKey || event.metaKey) return;
        if (event.key === 'Escape' && event.target.matches('input,button')) {
            event.target.blur();
            return;
        }
        if (event.key === 'PageDown' || event.key === 'PageUp') {
            event.preventDefault();
            event.stopPropagation();
            event.target.blur();
            window.dispatchEvent(new KeyboardEvent('keydown', { key:event.key, repeat:event.repeat }));
        }
    });
    const matrix = document.querySelector('.matrix');
    sales.forEach((_,i) => {
        const name = document.createElement('span');
        name.textContent = 'Runde ' + (i+1);
        matrix.append(name);
        for (const [j,letter] of [...'ABCDE'].entries()) {
            const cell = document.createElement('b');
            if (i===j) cell.className = 'out';
            cell.textContent = letter;
            matrix.append(cell);
        }
    });
    const sections = [...document.querySelectorAll('[data-slide]')];
    sections.forEach((section,i) => {
        const header = section.querySelector('header');
        if (header) {
            const number = document.createElement('span');
            number.textContent = String(i+1).padStart(2,'0') + ' / ' + sections.length;
            header.append(number);
        }
    });

    // Den fælles afspiller afslutter Web Animations ved frem eller tilbage.
    // Samme mekanisme lader klikkeren afslutte et klip uden at gå videre.
    let stopFilm;
    function playFilm(video) {
        video.hidden = false;
        video.currentTime = 0;
        const timeline = video.animate([{opacity:1},{opacity:1}], {
            duration: Number.isFinite(video.duration) ? video.duration*1000 + 500 : 15000
        });
        function stop() {
            if (stopFilm !== stop) return;
            stopFilm = null;
            timeline.onfinish = video.onended = video.onerror = null;
            timeline.cancel();
            video.pause();
            video.hidden = true;
        }
        stopFilm = stop;
        timeline.onfinish = video.onended = video.onerror = stop;
        video.play().catch(stop);
    }
    window.renderStep = ({slide,step,animate}) => {
        stopFilm?.();
        for (const el of slide.querySelectorAll('[data-at],[data-from]')) {
            const show = el.hasAttribute('data-at')
                ? el.dataset.at.split(' ').includes(String(step)) : step >= Number(el.dataset.from);
            el.hidden = !show;
            if (animate && show && step > 0 && !el.closest('.film') &&
                (Number(el.dataset.from) === step || el.hasAttribute('data-at'))) {
                el.animate([{opacity:0,transform:'translateY(7px)'},{opacity:1,transform:'none'}],
                    {duration:280,easing:'ease-out'});
            }
        }
        drawPlot(slide,step);
        const video = slide.querySelector('video');
        if (video && step === 1 && animate) playFilm(video);
    };
})();
