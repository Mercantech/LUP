(() => {
    'use strict';
    const folder = '/var/log/coldchain';
    const file = folder + '/readings.log';
    const gateway = 'ops@edge-07';
    const route = ['ssh ' + gateway, 'cd ' + folder, 'man grep', 'grep -n HOT readings.log | wc -l'];
    const help = [
        'ssh ops@edge-07   exit   whoami   hostname   id   pwd',
        'cd [DIR]   ls [-ld] [PATH]   cat FILE   man COMMAND',
        'grep [-inF] TEXT [FILE]   wc -l [FILE]   clear',
        'Pipe: cat FILE | grep TEXT | wc -l'
    ].join('\n');
    const manuals = new Map([
        ['grep', 'GREP(1)   grep [OPTIONS] PATTERN [FILE]\n' +
            '  -n, --line-number   Prefix matches with line numbers from 1.\n' +
            '  -i, --ignore-case   Ignore case distinctions.\n' +
            '  -F, --fixed-strings Match literal text.'],
        ['wc', 'WC(1)   wc [OPTION] [FILE]\n  -l, --lines   Print the number of newline characters.'],
        ['ls', 'LS(1)   ls [OPTION] [PATH]\n  -l   Use a long listing format.\n  -d   List directories themselves.'],
        ['cat', 'CAT(1)   cat FILE   Copy file contents to standard output.'],
        ['ssh', 'SSH(1)   ssh [user@]hostname   Log in to a remote host.']
    ]);

    const parentOf = path => path.slice(0, path.lastIndexOf('/')) || '/';
    const basename = path => path.slice(path.lastIndexOf('/') + 1) || '/';
    const home = state => state.remote ? '/home/ops' : '/home/student';
    const paths = state => ['/', '/home', home(state), ...(state.remote ? ['/var', '/var/log', folder, file] : [])];
    const login = state => state.remote ? gateway : 'student@laptop';
    const prompt = state => login(state) + ':' + state.cwd + '$';
    const states = new Map();
    window.shellEvidence = () => ({ manual: !!states.get(0)?.manual, pipe: !!states.get(0)?.pipe });

    function fail(message, hint) {
        throw Object.assign(new Error(message), { hint });
    }

    // Parse literal words and pipes only. Never pass input to a shell or a regular expression.
    function parse(line) {
        const commands = [[]];
        let quote = '', token = '';
        function flush() {
            if (token) commands.at(-1).push(token);
            token = '';
        }
        for (const c of line) {
            if (quote) {
                if (c === quote) quote = '';
                else token += c;
            } else if (c === '"' || c === "'") quote = c;
            else if (c === '|') {
                flush();
                commands.push([]);
            } else if (/\s/.test(c)) flush();
            else if (';&<>\\'.includes(c)) fail('Unsupported operator', 'Her kan du forbinde kommandoer med en lodret streg.');
            else token += c;
        }
        if (quote) fail('Unclosed quote', 'Afslut teksten med samme type anførselstegn.');
        flush();
        if (commands.some(args => !args.length)) fail('Incomplete pipeline', 'Der skal stå en kommando på begge sider af hver pipe.');
        return commands;
    }

    function resolve(state, name) {
        if (name === '~' || name.startsWith('~/')) name = home(state) + name.slice(1);
        let path = name.startsWith('/') ? '/' : state.cwd;
        for (const part of name.split('/')) {
            if (path === file) fail(name + ': Not a directory', 'Loggen er en fil. Læs den med cat.');
            if (!part || part === '.') continue;
            path = part === '..' ? parentOf(path) : (path === '/' ? '/' : path + '/') + part;
            if (!paths(state).includes(path)) fail(name + ': No such file or directory', state.remote
                ? 'Se i træet, hvor du står. Brug en absolut sti, eller skift mappe med cd.'
                : 'Du er på din bærbare. Loggen ligger på edge-07. Forbind med ssh ops@edge-07.');
        }
        return path;
    }

    function list(state, args) {
        const flags = args.filter(arg => arg.startsWith('-')).join('');
        const names = args.filter(arg => !arg.startsWith('-'));
        if (/[^ld-]/.test(flags) || names.length > 1) fail('Usage: ls [-ld] [PATH]', 'Prøv ls -l for indhold eller ls -ld for selve mappen.');
        const path = resolve(state, names[0] ?? '.');
        const entries = flags.includes('d') || path === file ? [path] : paths(state).filter(p => p !== '/' && parentOf(p) === path);
        return entries.map(p => {
            const name = p === path ? names[0] ?? '.' : basename(p);
            if (!flags.includes('l')) return name;
            const mode = p === file ? '-rw-r-----' : p === folder ? 'drwx------' : 'drwxr-xr-x';
            const user = basename(home(state));
            const owner = p === file || p === folder ? 'ops coldchain' : p === home(state) ? user + ' ' + user : 'root root';
            return [mode, owner, name].join('  ');
        }).join('\n');
    }

    function pipeline(state, commands) {
        let lines, matched;
        const stages = [];
        for (const [command, ...args] of commands) {
            if (command === 'wc') {
                if (args[0] !== '-l' || args.length > 2 || stages.length !== commands.length - 1) {
                    fail('Usage: wc -l [FILE]', 'Slut med wc -l for at tælle linjeskift.');
                }
                args.shift();
            } else if (command !== 'cat' && command !== 'grep') {
                fail(command + ': unsupported pipeline stage', 'Her kan du forbinde cat, grep og wc -l.');
            }
            let flags = '', pattern;
            if (command === 'grep') {
                while (args[0]?.startsWith('-')) {
                    const option = args.shift();
                    if (option === '--') break;
                    const flag = new Map([['--line-number', 'n'], ['--ignore-case', 'i'], ['--fixed-strings', 'F']]).get(option) ?? option.slice(1);
                    if (!/^[inF]+$/.test(flag)) fail('grep: invalid option ' + option, 'Slå de understøttede valg op med man grep.');
                    flags += flag;
                }
                pattern = args.shift();
                if (!pattern) fail('Usage: grep [OPTIONS] PATTERN [FILE]', 'Angiv den tekst, der skal findes.');
                if (!flags.includes('F') && /[.*^$[\\]/.test(pattern)) {
                    fail('Only literal searches are supported', 'Brug grep -F for at søge efter tegn som punktum som almindelig tekst.');
                }
            }
            if (args.length > 1 || (args.length && lines)) fail('Expected one input', 'Brug kun én fil som start på en pipe. Næste kommando får sit input gennem røret.');
            if (!lines) {
                if (!args.length) fail('Missing file', 'Angiv en fil til den første kommando.');
                if (resolve(state, args[0]) !== file) fail(args[0] + ': Is a directory', 'Vælg en fil i mappen.');
                lines = window.coldLog;
            }
            if (command === 'wc') {
                stages.push('wc -l');
                lines = [String(lines.length) + (args.length ? ' ' + args[0] : '')];
            } else if (command === 'grep') {
                const fold = text => flags.includes('i') ? text.toLowerCase() : text;
                lines = lines.flatMap((line, i) => fold(line).includes(fold(pattern)) ? [(flags.includes('n') ? (i + 1) + ':' : '') + line] : []);
                matched = lines;
                stages.push('grep');
            } else stages.push('cat');
        }
        if (matched) {
            const ids = matched.map(row => row.split(' ')[1]);
            const counted = stages.at(-1) === 'wc -l';
            state.flow = { ids, counted, piped: stages.length > 1 };
            if (counted && ids.join(' ') === 'm-103 m-104') state.pipe = true;
        }
        return lines.join('\n');
    }

    function execute(state, line) {
        const commands = parse(line);
        const [command, ...args] = commands[0];
        if (commands.length > 1 || ['cat', 'grep', 'wc'].includes(command)) return pipeline(state, commands);
        if (command === 'ls') return list(state, args);
        const [arg] = args;
        if (command === 'id' && arg === '-nG' && args.length === 1) return state.remote ? 'ops coldchain' : 'student';
        if (args.length > (['cd', 'man', 'ssh'].includes(command) ? 1 : 0)) fail(command + ': unexpected arguments', 'Prøv help for at se formerne i simulationen.');
        switch (command) {
            case 'help': return help;
            case 'clear': state.entries = []; return;
            case 'pwd': return state.cwd;
            case 'whoami': return basename(home(state));
            case 'hostname': return state.remote ? 'edge-07' : 'laptop';
            case 'id': return state.remote ? 'uid=1000(ops) gid=1000(ops) groups=1000(ops),1001(coldchain)' : 'uid=1000(student) gid=1000(student) groups=1000(student)';
            case 'ssh':
                if (state.remote) fail('Already connected', 'Denne simulation har én gateway. Luk forbindelsen med exit.');
                if (arg !== gateway) fail('SSH destination unavailable', 'Brug ssh ops@edge-07. Kun den konto har SSH-adgang i simulationen.');
                state.local = state.cwd;
                state.remote = true;
                state.cwd = home(state);
                return 'Connected to edge-07.';
            case 'exit':
                if (!state.remote) fail('No SSH session', 'Du er allerede på din bærbare.');
                state.remote = false;
                state.cwd = state.local;
                return 'Connection to edge-07 closed.';
            case 'cd': {
                const path = resolve(state, arg ?? home(state));
                if (path === file) fail(path + ': Not a directory', 'Skift til mappen, der indeholder filen.');
                state.cwd = path;
                return;
            }
            case 'man':
                if (!manuals.has(arg)) fail('No manual entry for ' + (arg ?? 'unknown'), 'Her er korte manualer til grep, wc, ls, cat og ssh.');
                if (arg === 'grep') state.manual = true;
                return manuals.get(arg);
            default: fail(command + ': command not found', 'Skriv help for at se de kommandoer, simulationen understøtter.');
        }
    }

    function run(state, line) {
        state.flow = state.hint = null;
        const entry = { prompt: prompt(state), line };
        state.history.push(line);
        if (state.history.length > 40) state.history.shift();
        state.cursor = state.history.length;
        state.entries.push(entry);
        if (state.entries.length > 40) state.entries.shift();
        try {
            entry.output = execute(state, line);
        } catch (error) {
            if (!error.hint) throw error;
            entry.output = error.message;
            entry.error = true;
            state.hint = error.hint;
        }
    }

    function preset(step) {
        const state = { cwd: '/home/student', entries: [], history: [], cursor: 0, draft: '', input: '' };
        for (const line of route.slice(0, step)) run(state, line);
        return state;
    }

    const template = `
        <div class="shell-terminal" data-syntax-theme="dark">
            <div class="shell-top"><b></b><label>Dit bud på antal træf <select aria-label="Forventet antal træf">
                <option value="">?</option>${Array.from({ length: 7 }, (_, i) => '<option>' + i + '</option>').join('')}
            </select></label><button type="button" data-help><code data-syntax="shell">help</code></button>
                <button type="button" data-reset>Nulstil</button></div>
            <div class="shell-log" role="log" tabindex="0" aria-label="Terminalens historik"></div>
            <div class="shell-line"><code data-syntax="text"></code>
                <input type="text" maxlength="160" spellcheck="false" autocapitalize="off" autocomplete="off"
                    aria-label="Skriv en kommando" placeholder="Skriv en kommando">
                <button type="button" data-run>Kør ↵</button>
            </div>
        </div>
        <div class="shell-tree"><div>Filtræ <code data-syntax="text"></code></div><div class="shell-paths"></div>
            <p>↑ ↓ Historik &nbsp; · &nbsp; Esc til klikkeren</p>
        </div>
        <div class="shell-feedback" role="status"></div>`;

    function drawTree(host, state, previous, animate) {
        const tree = host.querySelector('.shell-paths');
        host.querySelector('.shell-tree code').textContent = state.remote ? 'edge-07' : 'laptop';
        const nodes = paths(state);
        tree.replaceChildren();
        const positions = new Map();
        for (const path of nodes) {
            const row = document.createElement('div');
            const left = path.split('/').filter(Boolean).length * 34;
            positions.set(path, { x: left, y: nodes.indexOf(path) * 50 });
            row.style.marginLeft = left + 'px';
            row.innerHTML = '<code data-syntax="text"></code>';
            row.firstChild.textContent = basename(path);
            if (path === state.cwd) row.setAttribute('aria-current', 'location');
            if (path === file) row.className = 'shell-file';
            tree.append(row);
        }
        const marker = document.createElement('i');
        const {x, y} = positions.get(state.cwd);
        marker.style.left = x + 'px';
        marker.style.top = y + 'px';
        tree.append(marker);
        if (!animate || previous === state.cwd) return;
        const ancestors = path => nodes.filter(p => p === '/' || p === path || path.startsWith(p + '/'));
        const from = ancestors(previous ?? '/');
        const to = ancestors(state.cwd);
        const shared = from.filter(p => to.includes(p)).length;
        const trail = [...from.slice(shared).reverse(), ...to.slice(shared - 1)];
        marker.animate(trail.map(p => {
            const pos = positions.get(p);
            return { transform: 'translate(' + (pos.x - x) + 'px, ' + (pos.y - y) + 'px)' };
        }), { duration: Math.min(1150, trail.length * 220), easing: 'ease-in-out' });
    }

    function feedback(host, state, animate) {
        const panel = host.querySelector('.shell-feedback');
        panel.classList.toggle('shell-error', !!state.hint);
        if (state.flow) {
            const { ids, counted, piped } = state.flow;
            panel.innerHTML = '<code data-syntax="shell">grep</code><span>→</span><code class="shell-events" data-syntax="text"></code>' +
                '<span>→</span>' + (counted ? '<code data-syntax="shell">wc -l</code><span>→</span><strong></strong>' : '<b>Terminalen</b>') + '<p></p>';
            const events = panel.querySelector('.shell-events');
            events.textContent = ids.join('  ') || '∅';
            if (counted) panel.querySelector('strong').textContent = ids.length;
            panel.querySelector('p').textContent = !ids.length ? 'Ingen linjer passer. Tjek store og små bogstaver, eller prøv grep -i.'
                : counted ? 'Røret sender hele linjerne til wc. Her vises kun deres id’er. Terminalen får antallet af linjeskift.'
                : piped ? 'Røret fører tekst til grep. De valgte linjer ender i terminalen.' : 'Hvad sker der med disse linjer, hvis du sender dem videre i en pipe?';
            if (counted && state.guess) {
                const verdict = state.guess === String(ids.length) ? 'Rigtigt. ' : 'Du gættede på ' + state.guess + '. ';
                panel.querySelector('p').prepend(verdict);
            }
            if (animate && ids.length) {
                events.animate([{transform:'translateX(-125px) scale(.7)'}, {transform:'none'}], {duration:750, easing:'ease-out'});
                if (counted) panel.querySelector('strong').animate([{transform:'translateX(-140px) scale(.5)'}, {transform:'none'}],
                    {delay:680, fill:'backwards', duration:480, easing:'ease-out'});
            }
            return;
        }
        panel.innerHTML = '<b></b><p></p>';
        panel.querySelector('b').textContent = state.hint ? 'Tjek kommandoen' : !state.remote ? 'Forbind til gatewayen' :
            state.cwd !== folder ? 'Find logmappen' : !state.manual ? 'Find en option' : 'Filtrér loggen';
        panel.querySelector('p').textContent = state.hint || (!state.remote ? 'Skriv ssh ops@edge-07. Se, hvad der sker med brugernavnet, maskinen og mappen.'
            : state.cwd !== folder ? 'Brug cd til at følge stien /var/log/coldchain i træet. Med pwd kan du kontrollere din placering.'
            : !state.manual ? 'Skriv man grep. Hvilken option viser de oprindelige linjenumre? Manualen er forkortet.'
            : 'Find linjerne med HOT i readings.log. Send dem til wc -l med en pipe. Hvad forventer du at få tilbage?');
    }

    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    let active;
    function draw(host, state, step, animate, previous) {
        const log = host.querySelector('.shell-log');
        host.querySelector('.shell-top b').textContent = step ? 'Eksempel ' + step + ' af 4' : 'Dit forsøg';
        host.querySelector('.shell-line code').textContent = prompt(state);
        host.querySelector('input').value = state.input;
        host.querySelector('select').value = state.guess || '';
        log.replaceChildren();
        for (const item of state.entries) {
            const row = document.createElement('div');
            row.innerHTML = '<code data-syntax="text"></code> <code data-syntax="shell"></code>';
            row.firstChild.textContent = item.prompt;
            row.lastChild.textContent = item.line;
            if (item.output) {
                const block = document.createElement('pre');
                block.dataset.syntax = 'text';
                block.textContent = item.output;
                if (item.error) block.className = 'shell-error';
                row.append(block);
            }
            log.append(row);
        }
        drawTree(host, state, previous, animate);
        feedback(host, state, animate);
        window.SlideSyntax.highlight(host);
        log.scrollTop = state.scroll ?? log.scrollHeight;
    }

    function bind(host) {
        host.innerHTML = template;
        const input = host.querySelector('input');
        const log = host.querySelector('.shell-log');
        function submit(line) {
            if (!line.trim()) return;
            const state = states.get(active);
            const previous = state.cwd;
            run(state, line.trim());
            state.input = state.draft = '';
            state.scroll = null;
            draw(host, state, active, !reduced.matches, previous);
        }
        host.querySelector('select').onchange = event => {
            const state = states.get(active);
            state.guess = event.target.value;
            if (state.flow) {
                state.flow = null;
                feedback(host, state, false);
            }
        };
        host.querySelector('[data-help]').onclick = () => {
            const draft = input.value;
            submit('help');
            input.value = draft;
            input.focus();
        };
        host.querySelector('[data-run]').onclick = () => { submit(input.value); input.focus(); };
        host.querySelector('[data-reset]').onclick = () => {
            states.set(active, preset(0));
            draw(host, states.get(active), active, false);
        };
        input.addEventListener('keydown', event => {
            if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
            if (event.key === 'Enter') {
                event.preventDefault();
                submit(input.value);
            } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
                event.preventDefault();
                const state = states.get(active);
                if (state.cursor === state.history.length) state.draft = input.value;
                state.cursor = Math.max(0, Math.min(state.history.length, state.cursor + (event.key === 'ArrowUp' ? -1 : 1)));
                input.value = state.history[state.cursor] ?? state.draft;
                input.setSelectionRange(input.value.length, input.value.length);
            } else if (event.key === 'Escape') input.blur();
        });
        log.addEventListener('keydown', event => {
            if (['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageUp', 'PageDown', ' '].includes(event.key)) event.stopPropagation();
        });
    }

    window.shellLab = ({slide, step, animate}) => {
        const host = slide.querySelector('.lab');
        if (!host.firstElementChild) bind(host);
        const previous = states.get(active);
        if (previous) {
            previous.input = host.querySelector('input').value;
            previous.scroll = host.querySelector('.shell-log').scrollTop;
        }
        if (!states.has(step)) states.set(step, preset(step));
        active = step;
        draw(host, states.get(step), step, animate && !reduced.matches, previous?.cwd);
    };
})();
