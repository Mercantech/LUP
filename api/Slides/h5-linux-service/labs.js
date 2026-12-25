(() => {
    'use strict';
    const process = () => ({ event: 'reboot', guess: '' });
    const boot = () => ({ command: 'start', before: { active:false, enabled:false, pid:728 }, guess:'', future:'' });
    const fault = () => ({ problem:'cwd', tool:'', line:'', warning:'' });
    const factories = { process, boot, fault };
    const states = { process:process(), boot:boot(), fault:fault() };
    const controls = (field, values, current) => Object.entries(values).map(([id,label]) =>
        '<button data-choice="' + field + '" value="' + id + '" aria-pressed="' + (current === id) + '">' + label + '</button>').join('');
    const button = (action, label) => '<button data-action="' + action + '">' + label + '</button>';
    const feedback = (message, action = '', label = '') =>
        '<div class="feedback"><div aria-live="polite">' + message + '</div>' +
        (action ? button(action, label) : '') + button('reset', 'Nulstil') + '</div>';
    const code = (line, syntax = 'text') => '<pre data-syntax="' + syntax + '" data-syntax-theme="dark">' + line + '</pre>';
    const compare = (guess, answer) => !guess ? '' : guess === answer ? '<b>Rigtigt.</b> ' : '<b class="miss">Prøv igen.</b> ';

    function timeline({event, guess}, step) {
        const reboot = event === 'reboot';
        const stop = event === 'stop';
        const signal = reboot ? 'Lukker ned' : stop ? 'SIGINT' : 'SIGHUP';
        const serviceSignal = reboot || stop ? 'SIGTERM' : 'Intet signal';
        const next = stop ? 'none' : reboot ? 'new' : 'same';
        const assumption = {
            reboot: 'Begge maskiner lukker normalt ned. Kun systemservicen er sat til at starte ved boot. Ingen logger ind igen.',
            stop: 'Du trykker Ctrl+C i terminalen og bruger systemctl stop på den anden maskine. Begge signaler håndteres.',
            ssh: 'SSH med terminal. Interaktiv Bash får SIGHUP og sender det til jobbet. Ingen tmux, nohup eller egen SIGHUP-handler.'
        };
        function lane(service) {
            const pid = service ? 728 : 412;
            const alive = !step || (service && !stop && (!reboot || step === 2));
            const now = alive ? 'PID ' + (reboot && step ? 735 : pid) : 'Ingen proces';
            const signalText = service ? serviceSignal : signal;
            const output = !step ? 'm-101   4.1 C' : !alive ?
                (stop || (service && reboot) ? 'stopped' : '—') : step === 1 ? 'm-101   4.1 C' : reboot ? 'm-101   4.1 C' : 'm-102   4.4 C';
            return '<div class="lane ' + (alive ? 'alive' : '') + '"><div><b>' +
                (service ? 'Systemservice' : 'SSH · forgrund') + '</b><small>PID ' + pid + ' · m-101</small></div>' +
                '<i class="path"><span>' + (step ? signalText : 'Før hændelsen') + '</span></i>' +
                '<strong class="process-id">' + now + '</strong><div class="stream"><small>' +
                (service ? 'Journal' : 'Terminal') + '</small>' + code(output) + '</div></div>';
        }
        const reason = {
            reboot: 'Boot starter en ny serviceproces. CSV-filen afspilles fra m-101 igen. Terminaljobbet er væk.',
            ssh: 'Kun terminaljobbet får SIGHUP. Systemservicen fortsætter med samme PID og næste måling.',
            stop: 'Begge afslutter med status 0. Et bevidst stop starter ingen ny proces, selv med Restart=on-failure.'
        };
        return '<div class="row">' + controls('event', {ssh:'Luk SSH',stop:'Stop programmet',reboot:'Genstart maskinerne'},event) + '</div>' +
            '<p class="assumption">' + assumption[event] + '</p>' + lane(false) + lane(true) +
            '<div class="row forecast">Næste servicemåling?' +
            controls('guess', {same:'Samme PID',new:'Ny PID',none:'Ingen måling'},guess) + '</div>' +
            feedback([ 'Vælg en hændelse og gæt. Klassen kan også svare højt før →.',
                'Se signalerne på de to maskiner. Hvad bliver næste linje i journalen?',
                compare(guess,next) + reason[event]][step], step < 2 ? 'next' : '', step ? 'Se målingen' : 'Udløs hændelse');
    }

    function applyCommand(before, command) {
        const enabled = before.enabled || command === 'enable' || command === 'now';
        const active = command === 'reboot' ? enabled : before.active || command === 'start' || command === 'now';
        const spawned = active && (!before.active || command === 'reboot');
        return { enabled, active, pid: before.pid + Number(spawned) };
    }
    function serviceLab(state, step) {
        const {command, before, guess, future} = state;
        const after = applyCommand(before,command);
        const reboot = command === 'reboot' || step >= 2;
        const current = step === 0 ? before : step < 3 ? after : applyCommand(after,'reboot');
        const result = command === 'enable' ? 'enable opretter boot-forbindelsen. Den aktuelle proces ændres ikke.' :
            command === 'start' ? 'start sikrer drift nu. Boot-indstillingen er uændret.' :
            command === 'now' ? 'enable --now sikrer både boot-forbindelsen og drift nu.' :
            'Genstart af maskinen nulstiller processerne. Kun boot-forbindelsen kan starte agenten her.';
        const prompt = step === 2 ? 'Gæt igen. Er agenten aktiv efter næste boot?' : 'Gæt begge felter efter handlingen.';
        const options = { '00':'inactive · disabled', '01':'inactive · enabled', '10':'active · disabled', '11':'active · enabled' };
        const truth = Number(current.active) + '' + Number(current.enabled);
        const outcome = current.active ? 'Boot når multi-user.target og trækker agenten med. Den får en ny proces.' :
            'Boot når multi-user.target uden et link til agenten. Ingen proces starter.';
        const path = reboot ? ['Boot','systemd','multi-user.target','sensor-agent'] : ['systemctl','systemd','sensor-agent'];
        const reached = step === 0 || step === 2 ? 0 : path.length - 1 - Number(reboot && !current.active);
        const fields = [['Aktuel tilstand',current.active,'active','inactive',current.active ? 'PID ' + current.pid : 'Ingen proces'],
            ['Konfigureret til boot',current.enabled,'enabled','disabled',current.enabled ? 'Link i multi-user.target.wants' : 'Intet boot-link']];
        return '<div class="row">' + controls('command',{start:'start',enable:'enable',now:'enable --now',reboot:'Genstart maskinen'},command) +
            '<small>En gyldig unit · ingen andre starter den</small></div>' +
            '<div class="meters">' + fields.map(([name,on,yes,no,sub])=>'<div class="' + (on ? 'on' : '') + '"><span>' + name +
                '</span><strong>' + (on ? yes : no) + '</strong><small>' + sub + '</small></div>').join('') + '</div>' +
            '<div class="bootpath" style="--reach:' + reached / (path.length - 1) + '"><i></i>' +
            path.map((name,i)=>'<span class="' + (i <= reached ? 'arrived' : '') + '">' + name + '</span>').join('') + '</div>' +
            (step === 0 || step === 2 ? '<div class="predict"><b>' + prompt + '</b><div class="row">' +
                controls(step === 0 ? 'guess' : 'future',options,step === 0 ? guess : future) + '</div></div>' :
                '<div class="predict">' + code(step === 3 || command === 'reboot' ? 'sudo systemctl reboot' :
                    'sudo systemctl ' + (command === 'now' ? 'enable --now' : command) + ' sensor-agent','shell') +
                button('continue','Fortsæt fra denne tilstand') + '</div>') +
            feedback([ 'Vælg handling og bud. Ved fælles gennemgang kan I svare højt før →.',compare(guess,truth) + result,
                'Maskinen er stadig tændt. Hvad sker der med processen og linket, når du starter forfra?',
                compare(future,truth) + outcome][step], step < 3 ? 'next' : '', ['Udfør','Gæt næste boot','Kør boot'][step]);
    }

    const detective = document.getElementById('detective').cloneNode();
    detective.removeAttribute('id');
    detective.hidden = false;
    const faults = {
        cwd: {
            title:'WorkingDirectory', line:'7', wrong:'WorkingDirectory=/opt/sensor-agnet',
            status:'200/CHDIR', log:'Failed at step CHDIR: No such file or directory',
            cause:'Linje 7. systemd kan ikke gå ind i /opt/sensor-agnet. Python starter aldrig.',
            fix:'Ret mappen til /opt/sensor-agent.'
        },
        exec: {
            title:'ExecStart', line:'9', wrong:'ExecStart=/usr/bin/pyton3 -u /opt/sensor-agent/agent.py',
            status:'203/EXEC', log:'Failed to execute /usr/bin/pyton3: No such file or directory',
            cause:'Linje 9. Fortolkeren pyton3 findes ikke. Fejlen ligger før scriptets første linje.',
            fix:'Ret den første sti i ExecStart til /usr/bin/python3.'
        },
        read: {
            title:'Læseadgang', line:'file', wrong:'-rw------- root sensor readings.csv',
            status:'1/FAILURE', log:"PermissionError: [Errno 13] Permission denied: 'readings.csv'",
            cause:'Filen har 0600. Brugeren sensor (linje 6) kan ikke læse SOURCE (linje 8). Python kører og afslutter med 1.',
            fix:'Giv gruppen sensor læseret med chmod 0640 på readings.csv.'
        }
    };
    const source = document.querySelector('.unit').textContent.split('\n');
    function troubleshoot({problem,tool,line,warning}, step) {
        const f = faults[problem];
        const permission = problem === 'read';
        const fixed = step >= 2;
        const running = step === 4;
        const values = { '6':source[5], '7':source[6], '8':source[7], '9':source[8], file:'-rw-r----- root sensor readings.csv' };
        if (!fixed) values[f.line] = f.wrong;
        const view = tool || (step ? 'journal' : '');
        const evidence = {
            status:code('systemctl status sensor-agent','shell') + code(running ? 'Active: active (running)\nMain PID: 735 (python3)' :
                'Active: failed (Result: exit-code)\ncode=exited, status=' + f.status),
            journal:code('journalctl -b -u sensor-agent','shell') + code(running ? 'm-101 2026-01-08T08:00:00Z 4.1 C' : f.log),
            config:code('systemctl cat sensor-agent\nls -l /opt/sensor-agent/readings.csv','shell') +
                '<p>Se linjerne fra disken til venstre. Sammenlign bruger, kilde og adgang.</p>',
            '':'<div class="hint">' + detective.outerHTML + '<p>Knud får ingen målinger. Vælg et værktøj, og markér den linje til venstre, der forklarer fejlen.</p></div>'
        };
        const steps = ['Find fejlen', 'Ret linjen', 'daemon-reload', 'restart'];
        const result = [
            'Ét mislykket forsøg. Automatiske genforsøg er slået fra i simulationen.',
            (line ? compare(line,f.line) : '') + f.cause,
            f.fix + (permission ? ' Unit-filen er uændret.' : ' systemd har stadig den gamle unit.'),
            permission ? 'Genindlæsning er overflødig her. Start processen igen for at åbne filen.' : 'Ny unit indlæst. Den fejlede proces er stadig væk. Hvad mangler du?',
            'PID 735 skriver m-101. Kontrollér både den nye PID og den første måling i journalen.'
        ];
        return '<div class="row">Indsæt fejl' + controls('problem',Object.fromEntries(Object.entries(faults).map(([id,f])=>[id,f.title])),problem) +
            '<small>Simulation · forkortede loglinjer</small></div>' +
            '<div class="diagnose"><div class="config"><b>Unit og filrettigheder på disk</b>' +
            Object.entries(values).map(([id,text])=>'<button data-choice="line" value="' + id + '" aria-pressed="' +
                (step ? f.line === id : line === id) + '" class="' + (step && f.line === id ? fixed ? 'correct' : 'incorrect' : '') +
                '"><span>' + (id === 'file' ? 'Fil' : id) + '</span><code data-syntax="text">' + text + '</code></button>').join('') +
            '</div><div class="tools"><div class="row">' + controls('tool',{status:'systemctl status',journal:'journalctl',config:'Konfiguration'},view) +
            '</div>' + evidence[view] + '</div></div>' +
            '<div class="versions"><span>Disk · <b>' + (fixed ? 'rettet' : 'fejl') + '</b></span><span>Indlæst unit · <b>' +
            (permission ? 'uændret' : step >= 3 ? 'rettet' : 'fejl') + '</b></span><span>Proces · <b>' +
            (running ? 'PID 735' : 'afsluttet') + '</b></span>' + (step === 2 ? button('restart','restart nu') : '') + '</div>' +
            feedback(warning || result[step], !running ? 'next' : '',steps[step]);
    }

    const renderers = { process:timeline, boot:serviceLab, fault:troubleshoot };
    window.animateServiceLab = (host,step) => {
        if (!step || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
        const play = (selector, frames, duration = 550) => {
            for (const el of host.querySelectorAll(selector)) {
                el.animate(frames,{duration,easing:'ease-out'});
            }
        };
        play('.path span', [{transform:'translateX(-84px)'},{transform:'none'}]);
        play('.lane:not(.alive) .process-id', [{transform:'scale(1.14)',background:'#ffb797'},{transform:'none'}]);
        play('.alive .process-id', [{transform:'translateX(-95px)'},{transform:'none'}]);
        play('.stream pre', [{transform:'translateY(38px)'},{transform:'none'}]);
        play('.bootpath i', [{transform:'scaleX(0)'},{transform:'scaleX(1)'}], 950);
        play('.meters strong', [{transform:'translateY(12px)'},{transform:'none'}]);
        play('.incorrect,.correct', [{transform:'translateX(26px)'},{transform:'none'}]);
        play('.versions span:nth-child(' + (step - 1) + ') b', [{transform:'translateX(-65px)'},{transform:'none'}]);
    };

    function interact(event) {
        const button = event.target.closest('button');
        if (!button) return;
        const host = event.currentTarget;
        const slide = host.closest('section');
        const kind = host.dataset.lab;
        const state = states[kind];
        const step = Number(slide.dataset.step);
        const {action,choice} = button.dataset;
        const go = n => window.goToLabStep(slide,n);
        if (action === 'reset') {
            states[kind] = factories[kind]();
            return go(0);
        }
        if (action === 'continue') {
            const next = applyCommand(state.before,state.command);
            states.boot = { ...boot(), before:step === 3 ? applyCommand(next,'reboot') : next, command:'reboot' };
            return go(0);
        }
        if (action === 'next') {
            if (kind === 'fault') state.warning = '';
            return go(step+1);
        }
        if (action === 'restart') {
            if (state.problem === 'read') return go(4);
            state.warning = 'Samme fejl igen. restart bruger den gamle unit. Indlæs rettelsen med daemon-reload først.';
        }
        if (['command','event','problem'].includes(choice)) {
            states[kind] = { ...factories[kind](), [choice]:button.value };
            if (kind === 'boot') states.boot.before = state.before;
            return go(0);
        }
        if (choice === 'line' && step) return;
        if (choice) state[choice] = button.value;
        if (kind === 'process' && choice === 'guess' && step) return go(0);
        const keyboard = !event.detail;
        window.drawServiceLab(slide,step,false);
        window.SlideSyntax.highlight(host);
        if (keyboard) host.querySelector('button[aria-pressed="true"][data-choice="' + choice + '"]')?.focus();
    }
    window.drawServiceLab = (slide,step,animate) => {
        const host = slide.querySelector('.lab');
        const kind = host.dataset.lab;
        if (!host.firstChild) host.addEventListener('click',interact);
        host.innerHTML = renderers[kind](states[kind],step);
        if (animate) window.animateServiceLab(host,step);
    };
})();
