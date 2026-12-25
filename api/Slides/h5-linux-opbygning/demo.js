(() => {
    'use strict';
    const stage = document.querySelector('#stage');
    const one = (selector, root = stage) => root.querySelector(selector);
    const all = (selector, root = stage) => [...root.querySelectorAll(selector)];
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const samples = [4.1, 4.4, 8.2, 8.6, 4.7, 4.6].map((temperature, index) => ({
        event_id: 'm-' + (101 + index), temperature, time: '08:0' + index,
        frame: temperature.toFixed(1) + '\\n'
    }));
    const firstHigh = samples.findIndex(item => item.temperature > 8);
    const format = item => item.temperature.toFixed(1).replace('.', ',') + ' °C';
    const platformStart = { cpu: 'x86', os: 'debian', usb: 'no' };
    const changes = [{}, { cpu: 'arm' }, { os: 'pi' }, { usb: 'yes' }];
    const platforms = [platformStart];
    const state = { sample: 2, chart: null, guess: null, fault: 'denied', test: null, classroom: false };
    let current, moving;

    function choose(root, attr, value) {
        for (const button of all('[data-' + attr + ']', root)) {
            button.setAttribute('aria-pressed', button.dataset[attr] === String(value));
        }
    }

    // Final geometry lives in CSS. The shared player can finish any transition immediately.
    function move(node, x, y = 0) {
        const transform = 'translate(' + x + 'px, ' + y + 'px)';
        const before = node.style.transform;
        node.style.transform = transform;
        if (moving && before && before !== transform) {
            node.animate([{ transform: before }, { transform }], { duration: 620, easing: 'cubic-bezier(.35,0,.2,1)' });
        }
    }

    function focusRow(nodes, index) {
        nodes.forEach((node, i) => node.classList.toggle('active', index === i));
    }

    function follow(id, step, label) {
        const lane = one(id);
        const stops = all('div', lane);
        const parcel = one('b', lane);
        parcel.textContent = label;
        focusRow(stops, step);
        move(parcel, stops[step].offsetLeft + (stops[step].offsetWidth - parcel.offsetWidth) / 2);
    }

    samples.forEach((item, index) => {
        const button = document.createElement('button');
        button.dataset.pick = index;
        button.innerHTML = '<strong>' + format(item) + '</strong><i></i><span>' + item.time + ' UTC</span><small>' + item.event_id + '</small>';
        button.style.setProperty('--reading', item.temperature * 32 + 'px');
        one('.bars').append(button);
        const option = document.createElement('button');
        option.dataset.sample = index;
        option.textContent = item.event_id;
        one('.samples').append(option);
    });

    function drawChart(slide, step) {
        choose(slide, 'pick', state.chart);
        const selected = samples[state.chart];
        const high = samples.filter(item => item.temperature > 8);
        for (const [i, button] of all('.bars button').entries()) {
            button.classList.toggle('above', !!step && high.includes(samples[i]));
        }
        const result = state.chart === null ? '' : state.chart === firstHigh ? 'Rigtigt. ' : 'Se efter den første, ikke den højeste. ';
        one('#chart-answer').textContent = step
            ? result + high.length + ' målinger er over grænsen. Første gang er ' + high[0].event_id + ' kl. ' + high[0].time + ' UTC.'
            : selected ? 'Dit bud er ' + selected.event_id + ' med ' + format(selected) + '.' : 'Klik på en søjle. Dit valg følger med til læsesporet.';
    }

    function drawTrace(slide, step, sample) {
        choose(slide, 'guess', state.guess);
        choose(slide, 'sample', state.sample);
        const feedback = !state.guess ? '' : state.guess === 'driver' ? 'Rigtigt. ' : 'Dit bud er i brugerrummet. ';
        const trace = [
            [0, '', '', 'Vælg et lag, og tryk frem. Vi følger en linje på fire bytes fra ' + sample.event_id + ' kl. ' + sample.time + ' UTC.'],
            [0, 'Start', 'python3 reader.py /dev/ttyACM0', 'Bash fortolker linjen og starter Python. Herefter kører scriptet i Python-processen.'],
            [1, 'fd = 3', 'os.open(sys.argv[1], os.O_RDONLY) → 3', 'På denne maskine lykkes åbningen. Processen får filnummer 3, som peger på den åbne port. Nummeret kan variere.'],
            [1, '4 bytes?', 'raw = os.read(fd, 4)', 'Scriptet beder om op til fire bytes fra filnummer 3. Bash er ikke med i læsekaldet.'],
            [2, 'read', 'libc · read(3, buf, 4)', 'I vores CPython på Linux går kaldet gennem standardbibliotekets os-modul til C-biblioteket libc.'],
            [3, 'fd = 3', 'syscall · read(3, buf, 4)', 'Systemkaldet går ind i kernen. Den slår 3 op og sender læsningen til den serielle port i TTY-laget. Her er køen tom.'],
            [4, 'USB', 'cdc_acm · RX pending', feedback + 'USB-driveren står for kontakten med Arduino. Modtagelsen er allerede i gang. Et read-kald udløser ikke en ny temperaturmåling.'],
            [5, sample.frame, 'Arduino → USB · "' + sample.frame + '"', 'Arduino har aflæst TC-07. Kortet sender tallet som tekst efterfulgt af et linjeskift.'],
            [4, sample.frame, 'cdc_acm → TTY · "' + sample.frame + '"', 'Driveren afleverer de modtagne bytes til TTY-laget i kernen. Nu kan det ventende læsekald fortsætte.'],
            [3, '4 bytes', 'read(3, "' + sample.frame + '", 4) = 4', 'Kernen kopierer de fire bytes til processens buffer og returnerer antallet. Linjeskiftet tæller én byte.'],
            [2, '4 bytes', 'libc → CPython · 4', 'Biblioteket giver CPython antallet af læste bytes. CPython kan nu aflevere netop disse bytes til scriptet.'],
            [1, format(sample), 'raw = b"' + sample.frame + '"', 'Python får et bytes-objekt. Når vi omdanner indholdet til et tal, får vi ' + format(sample) + '. Prøv en anden måling.']
        ];
        const [row, label, , explanation] = trace[step];
        const packet = one('.packet');
        packet.textContent = label;
        packet.hidden = !step;
        move(packet, 0, row * 68);
        focusRow(all('.stack div'), step ? row : -1);
        const log = one('.log');
        log.replaceChildren();
        trace.slice(1).forEach(([, , code], index) => {
            const line = document.createElement('li');
            if (index < step) {
                line.dataset.syntax = index === trace.length - 2 ? 'python' : ['shell', 'python', 'python'][index] || 'text';
                line.dataset.syntaxTheme = index === step - 1 ? 'light' : 'dark';
                line.textContent = code;
            } else line.textContent = '· · ·';
            log.append(line);
        });
        focusRow(all('li', log), step - 1);
        one('#trace-answer').textContent = explanation;
    }

    function drawPlatform(slide, step) {
        while (platforms.length <= step) {
            platforms.push({ ...platforms.at(-1), ...changes[platforms.length] });
        }
        const config = platforms[step];
        for (const key of Object.keys(config)) choose(slide, key, config[key]);
        const arm = config.cpu === 'arm', pi = config.os === 'pi', attached = config.usb === 'yes';
        const supported = arm || !pi;
        const arch = arm ? 'arm64' : 'amd64';
        const facts = [
            ['Hardware', arm ? 'Raspberry Pi 4 · ARM64' : 'Server · x86-64'],
            ['System', pi ? 'Raspberry Pi OS Lite (64-bit)' : 'Debian 13'],
            ['Python-kode', 'reader.py · uændret tekst'],
            ['Krav til probe', arm ? 'ELF · AArch64' : 'ELF · x86-64'],
            ['Pakker', supported ? (pi ? 'Debian + Pi' : 'Debian') + ' · python3:' + arch : 'Intet matchende Pi-image'],
            ['Sensorport', !supported ? 'Systemet starter ikke' : attached ? '/dev/ttyACM0' : 'Ingen Arduino']
        ];
        const list = one('.spec');
        facts.forEach(([key, value], i) => {
            if (!list.children[i]) list.insertAdjacentHTML('beforeend', '<div><dt></dt><dd></dd></div>');
            const row = list.children[i], dd = one('dd', row);
            one('dt', row).textContent = key;
            if (moving && dd.textContent !== value) {
                row.animate([{ transform: 'translateX(26px)', background: '#ffda81' }, { transform: 'none', background: 'transparent' }], { duration: 570 });
            }
            dd.textContent = value;
        });
        one('#platform-answer').textContent = !supported
            ? 'Stop ved opstart. Det valgte Pi-image er bygget til ARM64. Vælg Debian på x86-64, eller skift til Pi’en.'
            : attached ? 'Med vores driver og portopsætning får Arduino en enhedsfil. Det kræver stadig læseadgang. USB virker også på serveren.'
            : pi ? 'Samme CPU og ELF-mål. Nu får du Pi-tilpassede pakker. Tilslut Arduino for at se porten.'
            : arm ? 'Debian findes til begge CPU’er. På Pi’en skal bl.a. Python være bygget til ARM64. Her antager vi en kompatibel bootopsætning.'
            : 'Serveren bruger Debian-pakker til amd64. Hvilke rækker bør ændre sig, hvis du kun skifter maskinen?';
    }

    const faults = {
        denied: {
            stop: 2, error: 'openat(AT_FDCWD, "/dev/ttyACM0", O_RDONLY)\n= -1 EACCES (Permission denied)',
            answer: 'Kernen afviser åbningen. Porten findes, men processen mangler gruppen dialout. Ret tjenestens adgang, genstart og prøv igen.'
        },
        missing: {
            stop: 1, error: 'openat(AT_FDCWD, "/dev/ttyACM0", O_RDONLY)\n= -1 ENOENT (No such file or directory)',
            answer: 'Stiopslaget fejler. Her er både port og Arduino væk. Tilslut kortet og tjek det aktuelle portnavn. ENOENT alene kan også skyldes en forkert sti.'
        },
        target: {
            stop: 0, error: 'execve("./probe", ["./probe"], envp)\n= -1 ENOEXEC (Exec format error)',
            answer: 'Kernen kan ikke starte denne x86-64-fil på ARM64 uden emulering. Brug en ARM64-udgave af probe. Programmet når aldrig at åbne porten.'
        }
    };

    function drawFault(slide, step) {
        const { fault, classroom } = state;
        const test = classroom && step > 0 ? 'denied' : state.test;
        const { stop, error, answer } = faults[fault];
        choose(slide, 'fault', fault);
        choose(slide, 'test', test);
        all('.failure-path span').forEach((node, i) => {
            node.classList.toggle('stop', i === stop);
            node.classList.toggle('passed', i < stop);
        });
        move(one('.failure-path i'), stop * 368);
        one('#last-call').textContent = error;
        const checks = {
            denied: '$ ls -l /dev/ttyACM0\n' + (fault === 'missing' ? 'ls: cannot access \'/dev/ttyACM0\': No such file or directory' :
                'crw-rw---- 1 root dialout 166, 0 Dec  1 08:00 /dev/ttyACM0') + '\n$ id -nG\n' + (fault === 'denied' ? 'logger' : 'logger dialout'),
            missing: '$ ls /dev/ttyACM0\n' + (fault === 'missing' ? 'ls: cannot access \'/dev/ttyACM0\': No such file or directory\n$ lsusb | grep Arduino\n' : '/dev/ttyACM0\n$ lsusb | grep Arduino\nBus 001 Device 004: ID 2341:0043 Arduino SA Uno R3'),
            target: '$ uname -m\naarch64\n$ file ./probe\n./probe: ELF 64-bit LSB executable, ' + (fault === 'target' ? 'x86-64' : 'ARM aarch64') + ', …'
        };
        const output = one('#diagnostic');
        output.replaceChildren();
        if (test) {
            for (const text of checks[test].split('\n')) {
                const line = document.createElement('span');
                if (text.startsWith('$')) {
                    line.dataset.syntax = 'shell';
                    line.dataset.syntaxTheme = 'dark';
                }
                line.textContent = text;
                output.append(line, '\n');
            }
        }
        const relevant = fault === test;
        const reveal = relevant && step === 2;
        one('[data-explain]').disabled = !relevant || reveal;
        one('#fault-answer').textContent = reveal ? answer
            : relevant ? step ? 'Sammenlign de to fund. Forklar stoppet med egne ord, og tryk frem for at se forklaringen.'
                : 'Hvad viser de to fund? Vælg Vis forklaring, når du har en hypotese.'
            : test ? 'Dette viser kun en del af billedet. Undersøg ' + ['om filens CPU-mål passer.', 'om Arduino stadig er tilsluttet.', 'hvem der må åbne porten.'][stop]
            : classroom ? 'Stem først i klassen. Tryk frem for at vælge Rettigheder og grupper i klasseeksemplet. Næste tryk viser forklaringen.'
            : step ? 'Læs navnet på det sidste kald og se, hvor forløbet standsede. Vælg en undersøgelse med knapperne eller tasterne 1, 2 og 3.'
            : 'Vælg en fejl og derefter en undersøgelse. Hvilket fund forventer du?';
    }

    // The small exercise accepts one positive one-digit reading with a decimal and LF.
    function runFrame() {
        const text = one('#frame').value.replace(/\\n/g, '\n');
        const bytes = new TextEncoder().encode(text).slice(0, 4);
        const number = new TextDecoder().decode(bytes.slice(0, 3));
        one('#run-output').textContent = bytes.length < 4 || bytes[3] !== 10
            ? 'ValueError: Incomplete frame'
            : /^\d\.\d$/.test(number) ? Number(number).toFixed(1) + ' C' : 'ValueError: Invalid frame';
    }

    function showSource(slide, index) {
        const links = all('a', slide);
        focusRow(links, index);
        all('img', slide).forEach((node, i) => node.hidden = i !== index);
        one('textarea', slide).value = links[index].href;
    }

    function render({ slide, step, animate }) {
        current = { slide, step };
        moving = animate && !reduced.matches;
        slide.getAnimations({ subtree: true }).forEach(animation => animation.cancel());
        for (const group of all('.steps', slide)) {
            [...group.children].forEach((node, i) => node.hidden = step !== i);
        }
        const sample = samples[state.sample];
        switch (slide.id) {
            case 'turen': drawChart(slide, step); break;
            case 'spor': drawTrace(slide, step, sample); break;
            case 'buffer': follow('#buffer-lane', step, sample.frame); break;
            case 'lag': move(one('.cross-section i'), 0, [0, 119, 238][step]); break;
            case 'sti':
                one('#command').textContent = ['python3 reader.py …', 'python3 reader.py sample.txt', 'python3 reader.py /dev/ttyACM0'][step];
                one('#read-output').textContent = step ? '8.2 C' : '';
                move(one('.fork i'), step ? 135 : 0, step * 130);
                focusRow(all('.fork div'), step - 1);
                break;
            case 'rute':
                follow('#route-lane', step, step ? sample.event_id : sample.frame);
                one('#route-answer').textContent = [
                    'Sensoren TC-07 giver ' + format(sample) + '. Arduino sender en linje via USB uden hændelses-id.',
                    'I vores løsning tilføjer gatewayen ' + sample.event_id + ', TR-07, T-42, TC-07 og tidspunktet ' + sample.time + ' UTC.',
                    'Gatewayen sender beskeden til RabbitMQ. Den ligger i en kø, indtil C#-servicen modtager den.',
                    'Servicen kontrollerer felterne og gemmer målingen. Den kvitterer først til køen efter en vellykket lagring.',
                    'PostgreSQL med TimescaleDB gemmer tidspunkt og værdi. Turen og sensoren gør det muligt at finde rækken igen.',
                    'Grafana henter målingerne fra databasen. På kurven er ' + sample.event_id + ' punktet kl. ' + sample.time + ' UTC med ' + format(sample) + '.'
                ][step];
                break;
            case 'distribution':
                all('.bundle div').forEach((node, i) => {
                    node.classList.toggle('packed', 2 - i <= step);
                    move(node, 2 - i <= step ? 0 : 90);
                });
                one('.bundle strong').hidden = step !== 3;
                break;
            case 'maskinkode':
                all('.transfer b').forEach((node, i) => move(node, step > i ? i ? 521 : 780 : 0));
                break;
            case 'platform': drawPlatform(slide, step); break;
            case 'beviser':
                all('.evidence pre').forEach((node, i) => {
                    node.classList.toggle('visible', i % 2 === 0 || step > i / 2);
                    node.classList.toggle('evidence-active', Math.floor(i / 2) === step - 1);
                });
                break;
            case 'bidrag': follow('#patch-lane', step, ['m-101', 'm-101 ✓', 'patch', '6 / 6'][step]); break;
            case 'fejl': drawFault(slide, step); break;
            case 'rettigheder':
                one('#groups').textContent = step === 3 ? 'logger dialout' : 'logger';
                move(one('.mode i'), [0, 1, 3, 2][step] * 200);
                break;
            case 'facit': focusRow(all('.answer-index li'), step - 1); break;
            case 'kilder': case 'systemkilder':
                if (!one('.active', slide)) showSource(slide, 0);
                break;
        }
    }

    function redraw(animate = false) {
        render({ ...current, animate });
        window.SlideSyntax.highlight(current.slide);
    }

    // Jump to the start via shared navigation when restarting an experiment.
    for (const button of all('[data-reset], [data-test]')) button.dataset.slideStep = '0';

    stage.addEventListener('click', event => {
        const { slide, step } = current;
        const link = event.target.closest('.sources a');
        if (link) {
            event.preventDefault();
            showSource(slide, all('a', slide).indexOf(link));
            one('textarea', slide).select();
            return;
        }
        const button = event.target.closest('button');
        if (!button) return;
        if (event.detail) button.blur();
        const d = button.dataset;
        if ('class' in d) {
            Object.assign(state, { fault: 'denied', test: null, classroom: true });
        } else if ('reset' in d) {
            switch (slide.id) {
                case 'turen': state.chart = null; state.sample = 2; break;
                case 'spor': state.guess = null; state.sample = 2; break;
                case 'platform': platforms.splice(0, platforms.length, platformStart); break;
                case 'fejl': Object.assign(state, { fault: 'denied', test: null, classroom: false }); break;
                case 'program': one('#frame').value = '8.2\\n'; one('#run-output').textContent = ''; break;
            }
        } else if (d.pick) {
            state.sample = state.chart = Number(d.pick);
        } else if (d.sample) {
            state.sample = Number(d.sample);
        } else if (d.guess) {
            state.guess = d.guess;
        } else if (d.cpu || d.os || d.usb) {
            const key = Object.keys(d)[0];
            platforms.length = step + 1;
            platforms[step] = { ...platforms[step], [key]: d[key] };
        } else if (d.fault) {
            Object.assign(state, { fault: d.fault, test: null, classroom: false });
            if (step) button.dataset.slideStep = '0';
            else delete button.dataset.slideStep;
        } else if (d.test) {
            Object.assign(state, { test: d.test, classroom: false });
        } else if (d.select) {
            const range = document.createRange();
            range.selectNodeContents(document.getElementById(d.select));
            const selection = window.getSelection();
            selection.removeAllRanges();
            selection.addRange(range);
            return;
        } else if ('run' in d) {
            runFrame();
        } else if ('collect' in d) {
            const box = one('.collection');
            const fields = all('.answers textarea, #results, .worksheet input');
            one('textarea', box).value = fields.map(field => field.parentElement.textContent.trim() + '\n' + field.value).join('\n\n');
            box.hidden = false;
            one('textarea', box).select();
        } else if ('close' in d) {
            one('.collection').hidden = true;
        } else if (d.answer) {
            choose(slide, 'answer', d.answer);
        } else return;
        if (!('slideStep' in d)) redraw(true);
    });

    stage.addEventListener('keydown', event => {
        if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
        if (event.target.closest('input, textarea, button, a')) {
            if (event.key === 'Escape') event.target.blur();
            if (event.target.id === 'frame' && event.key === 'Enter') runFrame();
            return;
        }
        if (current.slide.id === 'fejl' && /^[123]$/.test(event.key)) all('[data-test]')[Number(event.key) - 1].click();
    });
    window.renderStep = render;
})();
