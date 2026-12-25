(() => {
    'use strict';
    const service = 'sensor-agent';
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const states = new Map();
    const roles = ['Ejer', 'Gruppe', 'Andre'];
    const bits = ['r', 'w', 'x'];
    const mask = index => 1 << (8 - index);
    const modeText = mode => mode.toString(8).padStart(4, '0');
    const labels = { dir: 'coldchain/', file: 'readings.log' };
    const code = text => '<code data-syntax="text">' + text + '</code>';

    // Traditional Unix permissions: no ACLs, capabilities or privileged users.
    function inspect(state) {
        const role = state.user === 'ops' ? 0 : state.active.has(state.user) ? 1 : 2;
        const path = ['/', 'var/', 'log/', labels.dir, labels.file];
        const nodes = path.map((name, i) => {
            const mode = [0o755, 0o755, 0o755, state.dir, state.file][i];
            const selected = i < 3 ? 2 : role;
            const required = i === 4 ? 0 : 2;
            return {
                name, mode, role: roles[selected], bit: bits[required],
                allowed: Boolean(mode & mask(selected * 3 + required))
            };
        });
        const stop = nodes.findIndex(node => !node.allowed);
        return { nodes, stop, allowed: stop < 0 };
    }

    function test(state) {
        state.result = inspect(state);
        state.checked[state.user] = state.result.allowed;
    }

    function preset(step) {
        const configured = new Set(['ops']);
        const active = new Set(configured);
        if (step >= 1) configured.add(service);
        if (step >= 2) active.add(service);
        const state = {
            configured, active, user: service, dir: step >= 3 ? 0o710 : 0o700,
            file: 0o640, checked: {}
        };
        if (step) test(state);
        if (step === 4) {
            state.user = 'guest';
            test(state);
        }
        return state;
    }

    function evidence(state) {
        const minimal = state.dir === 0o710 && state.file === 0o640 &&
            [state.active, state.configured].every(group =>
                group.has(service) && group.has('ops') && !group.has('guest'));
        return {
            allowed: state.checked[service] === true,
            denied: state.checked.guest === false,
            minimal
        };
    }
    window.accessEvidence = () => evidence(states.get(0) || preset(0));

    function warning(state) {
        if ((state.dir | state.file) & 0o007) return 'For bredt. Andre får ekstra rettigheder. Fjern de valgte bit under Andre.';
        if (state.configured.has('guest') || state.active.has('guest')) {
            return 'For bredt. Fjern guest fra gruppen, og forny gæstens session.';
        }
        if (state.dir & 0o020) return 'Med w og x kan gruppen slette eller omdøbe filen. Undgå w på mappen.';
        if (state.dir & 0o040) return 'Gruppen kan liste navne med r. Tjenesten kender allerede filnavnet.';
        if (state.file & 0o020) return 'Med w kan gruppen ændre målingerne. Der kræves kun læsning af filen.';
        if (state.file & 0o010) return 'Filen er en log. Gruppen skal ikke kunne køre den som et program.';
        if ((state.dir & 0o700) !== 0o700 || (state.file & 0o700) !== 0o600 || !state.configured.has('ops')) {
            return 'Bevar ejerens oprindelige rettigheder og gruppemedlemskab.';
        }
        return '';
    }

    function explain(state) {
        const { allowed, denied, minimal } = evidence(state);
        if (allowed && denied && minimal) return 'Begge prøver bestået. Tjenesten kan læse den kendte sti. Gæsten stoppes ved mappen.';
        if (!state.result) return 'Gæt, og test den valgte bruger. Kontrollér både sensor-agent og guest med samme opsætning.';
        const { stop, nodes } = state.result;
        const stale = state.active.has(state.user) !== state.configured.has(state.user);
        if (stale && state.user !== 'ops') return 'Processen bruger stadig den gamle gruppeliste. Vælg Ny session, og test igen.';
        if (stop < 0) {
            if (state.user === 'guest') return 'Gæsten kan også læse loggen. Kontrollér medlemskab og rettigheder for Andre.';
            if (allowed && denied) return 'Begge prøver passer, men kontrollér stadig, at du kun har givet den nødvendige adgang.';
            return 'Alle mapper gav søgeadgang, og filen gav læseadgang. Prøv nu med gæsten.';
        }
        if (stop === 4) return 'Stien er åben, men filen mangler r i den valgte klasse. Kun én klasse gælder pr. led.';
        if (state.user === service && !state.active.has(service)) {
            return 'Processen er uden for coldchain og bruger Andre. Her mangler x på mappen.';
        }
        const readable = nodes[4].allowed ? 'Filen har r for brugeren, men vi når den aldrig.' : 'Filens rettigheder bliver derfor ikke testet.';
        return 'Der mangler x på ' + nodes[stop].name + '. ' + readable;
    }

    function permissionRow(key) {
        const groups = roles.map((role, i) => '<div class="ac-bits">' + bits.map((bit, j) => {
            const value = mask(i * 3 + j).toString(8);
            return `<button data-bit="${key}-${value}" aria-label="${labels[key]} · ${role} · ${bit}">${code(bit)}</button>`;
        }).join('') + '</div>').join('');
        return `<div class="ac-name">${code(labels[key])}<small data-mode="${key}"></small></div>${groups}`;
    }

    const template = `
        <div class="ac-user">
            <div class="ac-row"><strong>Kør som</strong><button data-reset>Nulstil</button></div>
            <div class="ac-users">${[service, 'guest', 'ops'].map(user =>
                `<button data-user="${user}">${code(user)}</button>`).join('')}</div>
            <label><input type="checkbox" data-membership>Medlem af ${code('coldchain')}</label>
            <div class="ac-row"><span>Proces <b data-active></b></span><button data-session>Ny session</button></div>
            <p data-sync></p>
        </div>
        <div class="ac-modes">
            <div class="ac-grid">
                <strong>Rettigheder</strong><b>Ejer · ops</b><b>Gruppe · coldchain</b><b>Andre</b>
                ${permissionRow('dir')}${permissionRow('file')}
            </div>
            <p data-warning></p>
        </div>
        <div class="ac-path" data-syntax-theme="dark">
            <div class="ac-track"><i></i></div><div class="ac-marker"></div>
            ${Array.from({ length: 5 }, () => '<div class="ac-node"><code data-syntax="text"></code><small></small><b></b></div>').join('')}
        </div>
        <div class="ac-test">
            <div class="ac-row"><b>Dit bud</b><button data-guess="allow">Kan læse</button><button data-guess="deny">Afvises</button></div>
            <button class="primary" data-check>Test adgang →</button>
        </div>
        <div class="ac-outcome" role="status">
            <div><strong data-status></strong><p data-reason></p></div>
            <div class="ac-checks"><span data-proof="sensor-agent"></span><span data-proof="guest"></span></div>
        </div>`;

    function trace(host, snapshot, reveal, animate) {
        const { stop, nodes, allowed } = snapshot;
        const end = reveal ? (allowed ? 4 : stop) : 0;
        const track = host.querySelector('.ac-track i');
        const marker = host.querySelector('.ac-marker');
        marker.style.left = (10 + 20 * end) + '%';
        marker.dataset.failed = String(reveal && !allowed);
        track.style.transform = 'scaleX(' + end / 4 + ')';
        const duration = end * 245;
        if (animate && end) {
            marker.animate([{left: '10%'}, {left: marker.style.left}], {duration});
            track.animate([{transform: 'scaleX(0)'}, {transform: track.style.transform}], {duration});
        }
        host.querySelectorAll('.ac-node').forEach((el, i) => {
            const node = nodes[i];
            const reached = reveal && i <= end;
            el.dataset.result = reached ? (node.allowed ? 'pass' : 'fail') : '';
            el.querySelector('code').textContent = node.name;
            el.querySelector('small').textContent = (i < 3 ? 'root:root' : 'ops:coldchain') + ' · ' + modeText(node.mode);
            const badge = el.querySelector('b');
            badge.textContent = reached
                ? node.role + ' · ' + node.bit + (node.allowed ? ' ✓' : ' mangler')
                : reveal ? 'Ikke nået' : 'Kræver ' + node.bit;
            if (animate && reached && i > 0) {
                badge.animate([{transform: 'scale(0)'}, {transform: 'scale(1)'}],
                    {duration: 125, delay: i * 245 - 60, fill: 'backwards'});
            }
        });
    }

    function draw(host, state, animate) {
        const find = selector => host.querySelector(selector);
        for (const animation of host.getAnimations({subtree: true})) animation.cancel();
        const { user, configured, active, guess, result } = state;
        const member = active.has(user);
        const stale = member !== configured.has(user);
        find('[data-membership]').checked = configured.has(user);
        find('[data-active]').textContent = member ? 'Medlem' : 'Udenfor';
        find('[data-sync]').textContent = stale ? 'Ændringen venter på en ny session.' : 'Gruppelisten er ajour i denne proces.';
        find('[data-sync]').classList.toggle('ac-warn', stale);
        for (const button of host.querySelectorAll('[data-user]')) button.setAttribute('aria-pressed', String(button.dataset.user === user));
        for (const button of host.querySelectorAll('[data-guess]')) button.setAttribute('aria-pressed', String(button.dataset.guess === guess));
        for (const button of host.querySelectorAll('[data-bit]')) {
            const [key, bit] = button.dataset.bit.split('-');
            button.setAttribute('aria-pressed', String(Boolean(state[key] & parseInt(bit, 8))));
        }
        for (const label of host.querySelectorAll('[data-mode]')) {
            const key = label.dataset.mode;
            const text = Array.from({length: 9}, (_, i) => state[key] & mask(i) ? bits[i % 3] : '-').join('');
            label.textContent = (key === 'dir' ? 'd' : '-') + text + ' · ' + modeText(state[key]);
        }
        const note = warning(state);
        find('[data-warning]').textContent = note || 'Klik på et bit for at slå det til eller fra. De mørke felter er valgt.';
        find('[data-warning]').classList.toggle('ac-warn', Boolean(note));
        trace(host, result || inspect(state), Boolean(result), animate);
        const status = find('[data-status]');
        status.textContent = result ? (result.allowed ? 'Read allowed' : 'Permission denied') : 'Kan processen læse loggen?';
        status.classList.toggle('ac-warn', Boolean(result && !result.allowed));
        if (result && guess) status.textContent += (guess === 'allow') === result.allowed ? ' · Rigtigt gættet' : ' · Prøv igen';
        find('[data-reason]').textContent = explain(state);
        for (const badge of host.querySelectorAll('[data-proof]')) {
            const name = badge.dataset.proof;
            const tested = Object.hasOwn(state.checked, name);
            const passed = tested && state.checked[name] === (name === service);
            badge.textContent = (tested ? passed ? '✓ ' : '✗ ' : '· ') + name;
            badge.classList.toggle('ac-warn', tested && !passed);
            badge.classList.toggle('ac-pass', passed);
        }
    }

    function act(state, control) {
        if (control.hasAttribute('data-check')) {
            test(state);
            return;
        }
        state.result = null;
        state.guess = control.dataset.guess;
        if (control.dataset.guess) return;
        if (control.dataset.user) {
            state.user = control.dataset.user;
            return;
        }
        if (control.dataset.bit) {
            const [key, bit] = control.dataset.bit.split('-');
            state[key] ^= parseInt(bit, 8);
        } else if (control.hasAttribute('data-membership')) {
            if (control.checked) state.configured.add(state.user);
            else state.configured.delete(state.user);
        } else if (control.hasAttribute('data-session')) {
            if (state.configured.has(state.user) === state.active.has(state.user)) return;
            if (state.configured.has(state.user)) state.active.add(state.user);
            else state.active.delete(state.user);
        }
        state.checked = {};
    }

    window.accessLab = ({slide, step, animate}) => {
        const host = slide.querySelector('.lab');
        if (!states.has(step)) states.set(step, preset(step));
        if (!host.firstElementChild) {
            host.innerHTML = template;
            host.addEventListener('click', event => {
                const control = event.target.closest('button,input');
                if (!control) return;
                const key = Number(slide.dataset.step);
                if (control.hasAttribute('data-reset')) states.set(key, preset(0));
                else act(states.get(key), control);
                draw(host, states.get(key), !reduced.matches);
            });
        }
        draw(host, states.get(step), animate && !reduced.matches);
    };
})();
