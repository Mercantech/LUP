(() => {
    'use strict';

    const feature = 'feature/loan-limit';
    const walkthrough = ['create', 'commit', 'switch', 'commit', 'merge'];
    const experiments = new Map();
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');

    function initial() {
        return {
            main: 'B', branch: null, active: 'main', limit: null, docs: null, merged: false,
            command: 'git status -sb',
            note: 'Opret en gren til lånegrænsen. Giver det i sig selv et nyt commit?'
        };
    }

    // Only the two tracked files can change, once each, on separate branches.
    function advance(previous, action) {
        const s = { ...previous };
        const onMain = s.active === 'main';
        if (action === 'create') {
            s.command = 'git switch -c ' + feature;
            s.active = feature;
            s.branch = s.main;
            s.note = 'Begge navne peger på B. HEAD følger nu den nye gren. Ret lånegrænsen, og se, hvilket navn der flytter sig.';
        } else if (action === 'switch') {
            s.active = onMain ? feature : 'main';
            s.command = 'git switch ' + s.active;
            if (s.merged) {
                s.note = onMain && s.docs
                    ? 'Den nye vejledning findes kun på main. Ved en fletning er det målgrenen, der flytter sig.'
                    : 'Fletningen er færdig. Følg pilene fra den aktive gren. Hvilke commits kan du nå?';
            } else if (onMain) {
                s.note = s.limit
                    ? 'Du er tilbage ved grænsen på tre lån. Skift til main for at flette ændringen ind der.'
                    : 'Grenen starter stadig ved B. Ret lånegrænsen her, og sammenlign derefter filerne med dem på main.';
            } else {
                s.note = !s.limit
                    ? 'Grenen med lånegrænsen mangler endnu sin ændring. Du kan rette vejledningen på main først eller skifte tilbage.'
                    : s.docs
                        ? 'Hver gren har sin egen ændring. Hvilke to commits skal være forældre til et nyt commit på main?'
                        : 'På main er grænsen stadig to lån. Flet nu, eller ret først vejledningen på main. Hvad betyder det for grafen?';
            }
        } else if (action === 'commit') {
            const id = s.limit || s.docs ? 'D' : 'C';
            if (onMain) {
                s.command = 'git commit -am "Update setup guide"';
                s.main = s.docs = id;
                s.note = s.limit
                    ? 'Begge grene har fået et commit siden B. Filerne er forskellige. Kan Git samle dem uden et nyt commit?'
                    : 'Nu har main sin egen ændring. Skift til den anden gren, og tjek, om vejledningen fulgte med.';
            } else {
                s.command = 'git commit -am "Allow three loans"';
                s.branch = s.limit = id;
                s.note = 'Lånegrænsen er tre på den nye gren. Skift til main. Hvad vil der stå i LoanPolicy.cs, når du har skiftet?';
            }
        } else if (action === 'merge') {
            s.command = 'git merge --ff --no-edit ' + feature;
            s.merged = true;
            s.main = s.docs ? 'E' : s.branch;
            s.note = s.docs
                ? 'E har to forældre. Git samlede begge ændringer i et nyt merge-commit. Nulstil, og prøv uden at ændre vejledningen.'
                : 'Fast-forward. Git flyttede main frem til ' + s.main + ' uden et nyt commit. Fortryd fletningen, ret vejledningen, og prøv igen.';
        }
        return s;
    }

    // Branch names point to commits. Only child commits point to their parents.
    function graph(s) {
        const split = !!s.limit;
        const onMain = s.active === 'main';
        const tips = { A: [88, 125], B: [290, 125] };
        if (s.limit) tips[s.limit] = [495, 233];
        if (s.docs) tips[s.docs] = [495, 125];
        if (s.main === 'E') tips.E = [701, 125];
        const refs = {
            main: [tips[s.main][0], 38],
            feature: [tips[s.branch || 'B'][0], 316]
        };
        // After a fast-forward the two labels share the same commit.
        if (!split || (s.merged && !s.docs)) {
            for (const point of Object.values(tips)) point[1] = 177;
        }
        const edges = [['B', 'A']];
        if (s.limit) edges.push([s.limit, 'B']);
        if (s.docs) edges.push([s.docs, 'B']);
        if (tips.E) edges.push(['E', s.docs], ['E', s.limit]);
        const parents = edges.map(([child, parent]) => {
            const [x, y] = tips[child], [px, py] = tips[parent];
            const angle = Math.atan2(py - y, px - x);
            const end = Math.hypot(py - y, px - x) - 47;
            return `<g transform="translate(${x} ${y}) rotate(${angle * 180 / Math.PI})">
                <path d="M37 0 H${end} M${end - 14} -10 L${end} 0 l-14 10" fill="none" stroke="#abd3ca" stroke-width="6" stroke-linecap="round" stroke-linejoin="round"/>
            </g>`;
        });
        function label(name, id, point, active, width, color) {
            const [x, y] = point;
            const y2 = tips[id][1];
            return `<path d="M${x} ${y} V${y2}" stroke="${color}" stroke-width="5"/>
                <g transform="translate(${x} ${y})">
                    <rect x="${-width / 2}" y="-28" width="${width}" height="56" rx="8" fill="${color}"/>
                    <text font-family="Consolas, monospace" fill="#112f35" y="9">${name}</text>
                    ${active ? `<text fill="#ffcf52" x="${width / 2 + 77}" y="9">← HEAD</text>` : ''}
                </g>`;
        }
        const nodes = Object.entries(tips).map(([id, [x, y]]) => {
            const active = id === (onMain ? s.main : s.branch);
            return `<g transform="translate(${x} ${y})">
                <circle r="34" fill="${active ? '#ffcf52' : '#faf7ed'}"/>
                <text y="12" font-size="35" fill="#112f35">${id}</text></g>`;
        });
        const description = ['HEAD → ' + s.active, 'main → ' + s.main];
        if (s.branch) description.push(feature + ' → ' + s.branch);
        for (const [child, parent] of edges) description.push(child + ' har forælder ' + parent);
        return `<svg role="img" aria-label="${description.join('. ')}" width="930" height="354" viewBox="0 0 930 354">
            <g font-family="Arial, sans-serif" font-weight="bold" font-size="28" text-anchor="middle">
            ${parents.join('')}
            ${label('main', s.main, refs.main, onMain, 115, '#72ddc4')}
            ${s.branch ? label(feature, s.branch, refs.feature, !onMain, 340, '#ff9972') : ''}
            ${nodes.join('')}
            ${!s.docs && !s.limit ? `<g font-size="27" text-anchor="start">
                <text x="533" y="146" fill="#faf7ed">Læs fra højre mod venstre.</text>
                <text x="533" y="187" fill="#abd3ca">Pilen går fra B tilbage</text>
                <text x="533" y="222" fill="#abd3ca">til forælderen A.</text>
            </g>` : ''}
            </g></svg>`;
    }

    const layout = `
        <div class="br-board">
            <div class="br-graph"></div>
            <div class="br-files">
                <div>Arbejdsmappe</div>
                <div><code data-syntax="text">LoanPolicy.cs</code><strong></strong></div>
                <div><code data-syntax="text">README.md</code><strong></strong></div>
            </div>
            <div class="br-command" data-syntax-theme="dark">
                <span aria-hidden="true">$</span><code data-syntax="shell"></code>
                <span>Simulation · Én rettelse pr. gren</span>
            </div>
        </div>
        <div class="br-actions">
            <button type="button" data-branch-action="create">Opret gren</button>
            <button type="button" data-branch-action="switch"></button>
            <button type="button" data-branch-action="commit"></button>
            <button type="button" data-branch-action="merge">Flet i main</button>
            <button type="button" data-branch-action="undo">Fortryd</button>
            <button type="button" data-branch-action="reset">Nulstil</button>
        </div>
        <div class="br-note" role="status"></div>`;

    function draw(host, history, animate) {
        const s = history.at(-1);
        const onMain = s.active === 'main';
        const graphHost = host.querySelector('.br-graph');
        graphHost.innerHTML = graph(s);
        const [policy, docs] = host.querySelectorAll('.br-files strong');
        policy.textContent = s.limit && (!onMain || s.merged) ? '3 lån pr. elev' : '2 lån pr. elev';
        docs.textContent = s.docs && onMain ? 'Ny vejledning' : 'Oprindelig tekst';
        const command = host.querySelector('.br-command');
        command.querySelector('code').textContent = s.command;
        window.SlideSyntax.highlight(command);
        host.querySelector('.br-note').textContent = s.note;

        const control = key => host.querySelector('[data-branch-action="' + key + '"]');
        control('create').disabled = !!s.branch;
        control('switch').disabled = !s.branch;
        control('switch').textContent = 'Skift til ' + (onMain ? feature : 'main');
        control('commit').disabled = !s.branch || s.merged || !!(onMain ? s.docs : s.limit);
        control('commit').textContent = (onMain ? 'Ret README' : 'Ret grænsen') + ' + commit';
        control('merge').disabled = !onMain || !s.limit || s.merged;
        control('undo').disabled = control('reset').disabled = history.length === 1;
        if (animate && !reduced.matches) {
            command.querySelector('code').animate(
                [{ transform: 'translateX(-12px)', opacity: .35 }, { transform: 'none', opacity: 1 }],
                { duration: 250, easing: 'ease-out' });
        }
    }

    window.renderWorkshop = ({ slide, step, animate }) => {
        const host = slide.querySelector('.workbench');
        if (!experiments.has(step)) {
            const history = [initial()];
            for (const action of walkthrough.slice(0, step)) history.push(advance(history.at(-1), action));
            experiments.set(step, history);
        }
        if (!host.firstElementChild) {
            host.innerHTML = layout;
            host.addEventListener('click', event => {
                const button = event.target.closest('[data-branch-action]');
                if (!button || button.disabled) return;
                const history = experiments.get(Number(slide.dataset.step));
                const action = button.dataset.branchAction;
                if (action === 'reset') history.length = 1;
                else if (action === 'undo') history.pop();
                else history.push(advance(history.at(-1), action));
                draw(host, history, true);
            });
        }
        draw(host, experiments.get(step), animate);
    };
})();
