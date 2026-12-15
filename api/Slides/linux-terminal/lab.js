(() => {
    'use strict';

    const home = '/home/knud';
    const igloo = home + '/igloo';
    const readings = igloo + '/temperature.csv';
    const files = new Map([
        ['/', null],
        ['/etc', null],
        ['/etc/hostname', 'icebox'],
        ['/home', null],
        [home, null],
        [home + '/.config', null],
        [igloo, null],
        [igloo + '/service.log', '09:14:00Z start\n09:14:01Z saved'],
        [readings, '2026-01-08T09:13:00Z,21\n2026-01-08T09:14:00Z,99\n2026-01-08T09:15:00Z,22'],
        [home + '/notes', null],
        [home + '/notes/Night shift.txt', 'Check the sensor at 09:14 UTC.'],
        ['/root', null],
        ['/var', null],
        ['/var/log', null]
    ]);
    const isDirectory = path => files.get(path) === null;
    const parentOf = path => path.slice(0, path.lastIndexOf('/')) || '/';
    const nameOf = path => path.slice(path.lastIndexOf('/') + 1) || '/';
    const children = path => [...files.keys()].filter(p => p !== '/' && parentOf(p) === path);

    function fail(message, hint) {
        throw Object.assign(new Error(message), { hint });
    }

    // Only interpret words from a small subset of Bash. No subprocesses or script evaluation.
    function words(line) {
        const args = [];
        let quote = '', token = '', started = false;
        for (let i = 0; i < line.length; i++) {
            const c = line[i];
            if (!quote && /\s/.test(c)) {
                if (started) args.push(token);
                started = false;
                token = '';
                continue;
            }
            if (c === quote) quote = '';
            else if (!quote && (c === '"' || c === "'")) quote = c;
            else if (c === '\\' && quote !== "'") {
                if (++i === line.length) fail('Incomplete escape', 'Efter en omvendt skråstreg skal der stå et tegn.');
                if (quote && !/["$\\]/.test(line[i])) token += '\\';
                token += line[i];
            } else if (!started && c === '~' && /^(?:\/|\s|$)/.test(line.slice(i + 1))) token = home;
            else if (quote !== "'" && /^\$HOME\b/.test(line.slice(i))) {
                token += home;
                i += 4;
            } else if (!quote && /[;&|<>]/.test(c)) {
                fail('One command at a time', 'Kør én kommando ad gangen i øvelsen.');
            } else token += c;
            started = true;
        }
        if (quote) fail('Unclosed quote', 'Brug samme anførselstegn på begge sider af filnavnet.');
        if (started) args.push(token);
        return args;
    }

    function resolve(cwd, path, command) {
        const error = (reason, hint) => fail(command + ': ' + path + ': ' + reason, hint);
        const missing = () => error('No such file or directory', 'Tjek din placering, store og små bogstaver og mellemrum i navnet.');
        if (!path) missing();
        let target = path.startsWith('/') ? '/' : cwd;
        for (const part of path.split('/')) {
            if (!isDirectory(target)) error('Not a directory', 'Du kan kun gå ind i mapper. Du kan læse en fil med <code data-syntax="shell">cat</code>.');
            if (part === '' || part === '.') continue;
            target = part === '..' ? parentOf(target) : (target === '/' ? '/' : target + '/') + part;
            if (!files.has(target)) missing();
            if (target === '/root') error('Permission denied', 'Knud har ingen adgang til den mappe. Find hans egen hjemmemappe i træet.');
        }
        return target;
    }

    function list(cwd, args) {
        const flags = args.filter(arg => arg.startsWith('-')).join('');
        const paths = args.filter(arg => !arg.startsWith('-'));
        const invalid = flags.match(/[^aFl-]/);
        if (invalid) fail('ls: invalid option -- ' + invalid[0], 'Du kan kombinere valgene a, l og F i øvelsen.');
        if (paths.length > 1) fail('Expected one path', 'Undersøg én sti ad gangen. Sæt anførselstegn om navne med mellemrum.');
        const path = resolve(cwd, paths[0] ?? '.', 'ls');
        const entries = isDirectory(path) ? children(path).map(p => [p, nameOf(p)]) : [[path, paths[0]]];
        if (isDirectory(path) && flags.includes('a')) entries.unshift([path, '.'], [parentOf(path), '..']);
        return entries.filter(([, name]) => !isDirectory(path) || flags.includes('a') || !name.startsWith('.')).map(([p, name]) => {
            const dir = isDirectory(p);
            let label = name.includes(' ') ? "'" + name + "'" : name;
            if (dir && flags.includes('F')) label += '/';
            if (!flags.includes('l')) return label;
            const mode = p === '/root' ? 'drwx------' : dir ? 'drwxr-xr-x' : p === readings ? '-rw-------' : '-rw-r--r--';
            const links = dir ? 2 + children(p).filter(isDirectory).length : 1;
            const owner = p.startsWith(home) ? 'knud' : 'root';
            const size = dir ? 4096 : files.get(p).length + 1;
            return [mode, links, owner, owner, String(size).padStart(4), 'Jan  8  2026', label].join(' ');
        }).join(flags.includes('l') ? '\n' : '  ');
    }

    function readFile(state, name) {
        const file = resolve(state.cwd, name, 'cat');
        if (isDirectory(file)) fail('cat: ' + name + ': Is a directory', 'Det er en mappe. Brug <code data-syntax="shell">ls</code> til at se filerne i den.');
        if (state.progress === 1 && file === readings) state.progress = state.cwd === home ? 3 : 2;
        return files.get(file);
    }

    function execute(state, line, write) {
        const [command, ...args] = words(line);
        const { cwd } = state;
        if (command === 'ls') return write(list(cwd, args));
        if ((['whoami', 'pwd', 'help'].includes(command) && args.length) || (command === 'cd' && args.length > 1)) {
            fail(command + ': too many arguments', 'Prøv én sti ad gangen. Sæt anførselstegn om hele navnet, hvis det har mellemrum.');
        }
        switch (command) {
            case 'whoami': return write('knud');
            case 'pwd': return write(cwd);
            case 'help': return write('pwd   whoami   ls [-laF] [path]   cd [path]   cat file...   clear');
            case 'cd': {
                const back = args[0] === '-';
                if (back && !state.previous) fail('cd: OLDPWD not set', 'Du skal først skifte mappe for at kunne hoppe tilbage.');
                const path = back ? state.previous : args[0] ?? home;
                const target = resolve(cwd, path, 'cd');
                if (!isDirectory(target)) fail('cd: ' + path + ': Not a directory', 'Det er en fil. Du kan læse den med <code data-syntax="shell">cat</code>.');
                state.previous = cwd;
                state.cwd = target;
                if (state.progress === 0 && target === igloo) state.progress = 1;
                if (state.progress === 2 && target === home) state.progress = 3;
                if (back) write(target);
                return;
            }
            case 'cat': {
                if (!args.length) fail('Expected a file name', 'Skriv også navnet på den fil, du vil læse.');
                // Bash splits unquoted words. Each name is a separate attempt, even after an error.
                for (const name of args) {
                    try {
                        write(readFile(state, name));
                    } catch (error) {
                        if (!error.hint) throw error;
                        write(error.message, args.length > 1 && files.has(cwd + '/' + args.join(' '))
                            ? 'Hvert ord blev et filnavn. Sæt anførselstegn om hele navnet, så det forbliver ét argument.'
                            : error.hint);
                    }
                }
                return;
            }
            default: fail(command + ': command not found', 'Skriv <code data-syntax="shell">help</code> for at se, hvilke kommandoer du kan prøve her.');
        }
    }

    // The static template and tree use only fixed exercise data. User input is always text.
    function tree(path) {
        const nodes = children(path);
        const next = nodes.length ? '<ul>' + nodes.map(tree).join('') + '</ul>' : '';
        const type = isDirectory(path) ? 'folder' : 'file';
        return '<li><div data-path="' + path + '" class="' + type + '"><code data-syntax="text">' +
            nameOf(path) + '</code></div>' + next + '</li>';
    }

    const template = `
        <div class="shell" data-syntax-theme="dark">
            <div class="shell-bar">
                <code data-syntax="text">knud@icebox</code>
                <code data-cwd data-syntax="text"></code>
                <button type="button" data-reset>Nulstil</button>
            </div>
            <div data-history role="log" tabindex="0" aria-label="Terminalens historik"></div>
            <div class="command-line">
                <b aria-hidden="true">$</b>
                <input type="text" data-syntax="text" maxlength="128" spellcheck="false" autocapitalize="off"
                    autocomplete="off" autocorrect="off" aria-label="Skriv en kommando" placeholder="Skriv en kommando">
                <button type="button" data-run>Kør ↵</button>
            </div>
            <div class="shortcuts" role="group" aria-label="Kør en kommando">
                ${['pwd', 'ls -F', 'ls -la', 'cd ..', 'cd igloo'].map(command =>
                    '<button type="button" data-command="' + command + '"><code data-syntax="shell">' + command + '</code></button>').join('')}
            </div>
        </div>
        <div class="tree">
            <h3>Knuds filtræ</h3>
            <ul>${tree('/')}</ul>
        </div>
        <div data-progress role="status">
            <b></b>
            <div><h3></h3><p></p></div>
        </div>`;

    const goals = [
        ['Gå ind i mappen <code data-syntax="text">igloo</code>', 'Skriv en kommando, eller vælg en genvej. Følg din placering i træet.'],
        ['Læs filen <code data-syntax="text">temperature.csv</code>', 'Hvilken af de tre målinger skiller sig ud? Find også tidspunktet.'],
        ['Gå tilbage til Knuds hjemmemappe', 'Måleren viste 99 °C kl. 09.14 UTC. Kan du finde hjem i ét hop?'],
        ['Du fandt målingen og kom hjem!', 'Prøv selv at finde og læse beskeden fra nattevagten i mappen <code data-syntax="text">notes</code>.']
    ];

    window.renderWorkshop = ({ slide }) => {
        if (slide.id !== 'terminal') return;
        const lab = slide.querySelector('[data-workshop]');
        if (lab.childElementCount) return;
        lab.innerHTML = template;
        const input = lab.querySelector('input');
        const log = lab.querySelector('[data-history]');
        const status = lab.querySelector('[data-progress]');
        const shortcut = lab.querySelector('[data-command]:last-child');
        const history = [];
        let state, cursor, draft;

        function update(hint) {
            const { cwd, progress } = state;
            lab.querySelector('[data-cwd]').textContent = cwd;
            lab.querySelector('[aria-current]')?.removeAttribute('aria-current');
            lab.querySelector('[data-path="' + cwd + '"]').setAttribute('aria-current', 'location');
            const command = progress <= 1 && cwd === home ? 'cd igloo'
                : progress === 1 && cwd === igloo ? 'cat temperature.csv' : 'cd ~';
            shortcut.dataset.command = command;
            shortcut.firstElementChild.textContent = command;
            window.SlideSyntax.highlight(shortcut);
            status.dataset.progress = progress;
            status.querySelector('b').textContent = progress + '/3';
            status.querySelector('h3').innerHTML = goals[progress][0];
            status.querySelector('p').innerHTML = hint || goals[progress][1];
            window.SlideSyntax.highlight(status);
        }

        function run(line) {
            if (!line.trim()) return;
            if (line.trim() === 'clear') {
                log.replaceChildren();
                update();
                return;
            }
            const entry = document.createElement('div');
            entry.innerHTML = '<div><b aria-hidden="true">$ </b><code data-syntax="shell"></code></div>';
            entry.querySelector('code').textContent = line;
            const output = document.createElement('pre');
            output.dataset.syntax = 'text';
            let hint;
            function write(text, message) {
                if (!text) return;
                if (output.childElementCount) output.append('\n');
                const row = document.createElement('span');
                row.textContent = text;
                if (message) {
                    row.className = 'error';
                    hint = message;
                }
                output.append(row);
            }
            try {
                execute(state, line, write);
            } catch (error) {
                if (!error.hint) throw error;
                write(error.message, error.hint);
            }
            if (output.textContent) entry.append(output);
            window.SlideSyntax.highlight(entry);
            log.append(entry);
            if (log.childElementCount > 50) log.firstElementChild.remove();
            log.scrollTop = log.scrollHeight;
            update(hint);
        }

        function reset() {
            state = { cwd: home, progress: 0 };
            input.value = draft = '';
            cursor = history.length = 0;
            log.replaceChildren();
            run('pwd');
            run('ls -F');
        }

        function submit(command) {
            if (command.trim()) {
                history.push(command);
                if (history.length > 50) history.shift();
                run(command);
            }
            cursor = history.length;
        }

        lab.querySelector('[data-reset]').addEventListener('click', reset);
        lab.querySelector('[data-run]').addEventListener('click', () => {
            submit(input.value);
            input.value = '';
            input.focus();
        });
        for (const button of lab.querySelectorAll('[data-command]')) {
            button.addEventListener('click', () => submit(button.dataset.command));
        }
        input.addEventListener('keydown', event => {
            if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
            if (event.key === 'Enter') {
                event.preventDefault();
                submit(input.value);
                input.value = '';
            } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
                event.preventDefault();
                if (cursor === history.length) draft = input.value;
                cursor = Math.max(0, Math.min(history.length, cursor + (event.key === 'ArrowUp' ? -1 : 1)));
                input.value = history[cursor] ?? draft;
                input.setSelectionRange(input.value.length, input.value.length);
            } else if (event.key === 'Escape') input.blur();
        });
        log.addEventListener('keydown', event => {
            if (['ArrowDown', 'ArrowUp', 'Home', 'End', 'PageUp', 'PageDown', ' '].includes(event.key)) event.stopPropagation();
        });
        reset();
    };
})();
