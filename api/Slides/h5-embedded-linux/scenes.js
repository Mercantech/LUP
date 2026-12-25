// Every slide can be opened directly, including via the offline player.
(() => {
    'use strict';
    const readings = [4.1, 4.4, 8.2, 8.6, 4.7, 4.6].map((temp, i) => ({
        id: 'm-' + (101 + i), time: '08:0' + i, temp,
        raw: 'm-' + (101 + i) + ',TC-07,2026-01-15T08:0' + i + ':00Z,' + temp
    }));
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const button = (root, selector) => root.querySelector(selector);
    const finish = root => root.getAnimations({ subtree: true }).forEach(a => a.finish());
    function move(node, from, to, duration = 640, delay = 0) {
        node.animate([from, to], { duration, delay, fill: 'backwards', easing: 'cubic-bezier(.36,0,.15,1)' });
    }
    function installation(slide) {
        const fields = [...slide.querySelectorAll('input,select')];
        const run = button(slide, '[data-run]');
        const meter = button(slide, '.meter div');
        const chip = button(slide, '.boot-chip');
        const log = button(slide, '.screen');
        const feedback = button(slide, '.feedback');
        const labels = ['Skriv til testmedie', 'Start Pi', 'Forbind med SSH', 'Bekræft match og kontrollér', 'Prøv igen'];
        function render(step, animate) {
            const { os, arch, disk, login, ssh } = Object.fromEntries(fields.map(el => [el.name, el.value]));
            let error;
            if (disk !== 'test') error = [1, 'disk', 'WRITE BLOCKED', 'Stop. Systemdisken indeholder dine filer. Vælg kun det mærkede undervisningskort TEST-07.'];
            else if (!/^[a-z][a-z0-9_-]*$/.test(login) || login === 'root')
                error = [1, 'login', 'Invalid lab account', 'Vælg en personlig bruger, fx student. Start med et lille bogstav. Brug kun små bogstaver, tal, _ eller -. Undgå root.'];
            else if (arch === 'x86') error = [2, 'arch', 'No compatible ARM image', 'Pc-imaget kan ikke starte på Pi 4. Vælg ARM64. Imager filtrerer normalt efter enhedsmodel.'];
            else if (arch === 'armhf') error = [2, 'arch', 'Boot OK / userspace: 32 bit', 'Pi 4 kan køre 32 bit, men øvelsen kræver 64 bit. Vælg ARM64, og skriv kortet igen.'];
            else if (os !== 'lite') error = [2, 'os', 'Graphical desktop loaded', 'Systemet starter, men skrivebordet er overflødigt i bilen. Vælg Lite for at opfylde kravet.'];
            else if (ssh === 'off') error = [3, 'ssh', 'Connection refused', 'Pi’en er startet, men SSH er slået fra. Kontrollér tjenesten lokalt, eller aktivér SSH i Imager og gentag.'];
            else if (ssh !== 'key') error = [3, 'ssh', 'Public key login unavailable', 'Kun kodeord er valgt. Tilføj din offentlige nøgle, og afprøv nøglelogin fra din computer.'];
            const blocked = error && step >= error[0];
            const stage = blocked ? error[0] : step;
            const lines = [
                'TEST-07 / Pi 4 / edge-07',
                'Image written  ·  Verification OK',
                'Boot OK  ·  ARM64  ·  Ethernet up',
                'ssh ' + login + '@edge-07.local\nED25519 SHA256:ab37…kr2D',
                '$ whoami && hostname && getconf LONG_BIT\n' + login + '  /  edge-07  /  64'
            ];
            log.textContent = lines.slice(Math.max(0, stage - 2), stage + (blocked ? 0 : 1)).concat(blocked ? [error[2]] : []).join('\n');
            const hints = ['Vælg konfiguration. Hvad vil du kontrollere før første skrivning?',
                'Imager har kontrolleret skrivningen. Skub kortet ud, og sæt det i en slukket Pi.',
                'Pi’en har startet Linux. Kan vi logge ind uden en lokal skærm?',
                'Pi-konsol: ED25519 SHA256:ab37…kr2D. Sammenlign før accept. Aftryk er forkortet i simulationen.',
                'Verificeret fjernsession. Bruger, værtsnavn og 64 bit stemmer. Prøv nu x86-64 eller deaktiveret SSH.'];
            feedback.textContent = blocked ? error[3] : hints[stage];
            feedback.classList.toggle('error', !!blocked);
            fields.forEach(el => el.setAttribute('aria-invalid', String(!!blocked && error[1] === el.name)));
            run.textContent = blocked ? 'Ret valget og gentag' : labels[step];
            run.disabled = !!blocked;
            const filled = stage && !(blocked && stage === 1);
            meter.style.width = filled ? '100%' : '0%';
            const x = Math.max(0, stage - 1) * 100;
            chip.style.left = x / 4 + '%';
            chip.textContent = blocked ? '!' : ['OS', 'SD', 'Pi', 'SSH', '✓'][stage];
            chip.classList.toggle('failed', !!blocked);
            if (animate && !blocked) {
                if (stage === 1) move(meter, { width: '0%' }, { width: '100%' }, 1050);
                if (stage > 1) move(chip, { left: (x - 100) / 4 + '%' }, { left: x / 4 + '%' });
            }
        }
        return { render, reset() { fields.forEach(el => {
            if (el.tagName === 'SELECT') el.selectedIndex = 0;
            else el.value = el.defaultValue;
        }); } };
    }

    function parse(raw) {
        const parts = raw.split(',');
        const [id, sensor, time, value] = parts;
        if (parts.length !== 4) return { error: 'Forventede fire felter' };
        if (!/^m-\d{3}$/.test(id)) return { error: 'Ugyldigt id' };
        if (sensor !== 'TC-07') return { error: 'TC-07 mangler' };
        if (!/^2026-01-15T08:0[0-5]:00Z$/.test(time)) return { error: 'Uden for turen' };
        if (!/^-?\d+(\.\d+)?$/.test(value)) return { error: 'Temperatur er ikke et tal' };
        if (+value < -40 || +value > 85) return { error: 'Uden for måleområdet' };
        return { id, temp: +value };
    }

    function parser(slide, restart) {
        let fault = 'bad';
        const records = button(slide, '.records');
        const feedback = button(slide, '.feedback');
        const modes = slide.querySelectorAll('[data-fault]');
        records.innerHTML = readings.map(({ id }) =>
            '<label><input aria-label="Videresend ' + id + '" type="checkbox"><code data-syntax="text"></code>' +
            '<span class="parse-step"></span><span class="outcome"></span></label>').join('');
        const rows = [...records.children];
        modes.forEach(b => b.addEventListener('click', () => { fault = b.dataset.fault; restart(); }));
        function render(step, animate) {
            modes.forEach(b => b.setAttribute('aria-pressed', b.dataset.fault === fault));
            let valid = 0, missed = 0, unsafe = 0, selected = 0;
            rows.forEach((row, i) => {
                let raw = readings[i].raw;
                if (fault === 'bad' && i === 2) raw = raw.replace('8.2', '8.?');
                if (fault === 'missing' && i === 3) raw = raw.replace('TC-07', '');
                const [check, line, split, result] = row.children;
                line.textContent = raw;
                const event = parse(raw);
                const ok = !event.error;
                if (ok) valid++;
                if (check.checked) selected++;
                if (ok && !check.checked) missed++;
                if (!ok && check.checked) unsafe++;
                split.textContent = !step ? '—' : step === 1 ? raw.split(',').length + ' felter' : ok ? 'Gyldig' : 'Afvist';
                result.textContent = step < 2 ? '·' : event.error || event.id + '   ' + event.temp.toLocaleString('da-DK') + ' °C' +
                    (event.temp > 8 ? '  · alarm' : '') + (step === 3 ? '  → kø' : '');
                row.className = step < 2 ? '' : ok ? 'valid' : 'invalid';
                if (step >= 2 && ok !== check.checked) row.classList.add('mismatch');
                if (animate && step) {
                    const el = step === 1 ? split : result;
                    const x = step === 1 ? -370 : step === 2 ? -240 : -85;
                    if (step < 3 || ok) move(el, { translate: x + 'px 0' }, { translate: '0 0' }, 480, i * 70);
                }
            });
            const verdict = !unsafe && !missed ? 'Dit valg stemmer.' : 'Forkert valgt: ' + unsafe + '. Mangler i dit valg: ' + missed + '.';
            feedback.textContent = [
                'Du har valgt ' + selected + ' af 6. Hvilke værdier skal videre, også når de udløser en alarm?',
                'Fire felter er kun første kontrol. Vælg nu de linjer, der opfylder alle regler.',
                verdict + ' Se årsagen i rækken. En høj måling er stadig gyldig inden for sensorens område.',
                verdict + ' Gatewayen gemmer ' + valid + ' af 6 i SQLite. Kun gyldige hændelser kan forlade køen.'
            ][step];
            button(slide, '[data-run]').textContent = ['Opdel felter', 'Tjek mit valg', 'Gem gyldige', 'Prøv igen'][step];
        }
        return { render, reset() {
            fault = 'bad';
            rows.forEach(row => row.firstElementChild.checked = false);
        }};
    }

    const scenario = ['start', 'batch', 'retry', 'restart', 'finish', 'connect', 'replay'];
    const initial = () => ({
        online: true, count: 0, attempts: 0, retries: 0, confirms: 0, duplicates: 0,
        ram: { queue: [], received: [] }, disk: { queue: [], received: [] }, action: 'start'
    });
    function update(previous, action) {
        const s = structuredClone(previous);
        s.action = action;
        const lanes = [s.ram, s.disk];
        function read() {
            if (s.count < readings.length) {
                lanes.forEach(lane => lane.queue.push(readings[s.count].id));
                s.count++;
            }
        }
        function send() {
            if (!s.disk.queue.length) return;
            if (!s.online) {
                s.attempts++;
                s.retries++;
                return;
            }
            s.attempts += s.disk.queue.length;
            s.confirms += s.disk.queue.length;
            s.retries = 0;
            for (const lane of lanes) {
                for (const id of lane.queue) {
                    if (!lane.received.includes(id)) lane.received.push(id);
                    else if (lane === s.disk) s.duplicates++;
                }
                lane.queue = [];
            }
        }
        switch (action) {
            case 'cut': s.online = false; break;
            case 'read': read(); send(); break;
            case 'batch':
                s.online = false;
                while (s.count < 4) read();
                send(); break;
            case 'finish': while (s.count < 6) read(); send(); break;
            case 'restart':
                s.lost = s.ram.queue.length;
                s.ram.queue = [];
                s.retries = 0;
                break;
            case 'connect': s.online = true; send(); break;
            case 'retry': send(); break;
            case 'replay':
                if (!s.online || !s.disk.received.length) break;
                s.replayed = s.disk.received.includes('m-103') ? 'm-103' : s.disk.received[0];
                lanes.forEach(lane => {
                    if (lane.received.includes(s.replayed)) lane.queue.push(s.replayed);
                });
                send(); break;
        }
        return s;
    }

    function tunnel(slide) {
        const history = [initial()];
        let current = 0;
        const prediction = button(slide, '[name=prediction]');
        const feedback = button(slide, '.feedback');
        const controls = slide.querySelectorAll('[data-op]');
        function draw(animate) {
            finish(slide);
            const s = history[current];
            const { action, online, disk, count } = s;
            const wait = Math.min(30, 2 ** (s.retries - 1));
            slide.dataset.online = online;
            const caption = {
                start: 'Gæt først. Følg klikkeren, eller afbryd selv nettet og læs én måling ad gangen.',
                cut: 'USB virker stadig. Læs flere målinger. Hvad sker der, hvis vi nu mister strømmen?',
                batch: 'Fire målinger venter begge steder. Prøv at sende igen, mens bilen er i tunnelen.',
                read: online ? 'Målingen er gemt og kvitteret. Afbryd nettet for at se køen vokse.' : 'Linjen ligger lokalt. Læs flere, prøv igen eller genstart.',
                retry: 'Ingen bekræftelse. Behold samme id. Næste forsøg om ' + wait + ' s i eksemplet. Tiden er komprimeret.',
                restart: (prediction.value ? (prediction.value === '0' ? 'Rigtigt. ' : 'RAM er nu tom. ') : '') +
                    'Genstart kostede RAM ' + s.lost + ' målinger. SQLite genåbnede med ' + disk.queue.length + ' i kø.',
                finish: online ? 'Alle målinger er læst. Sammenlign de to resultater.' : 'Alle seks er læst. Hvor mange når frem ad hver vej?',
                connect: 'Nettet er tilbage. Modtaget én gang pr. id: RAM ' + s.ram.received.length + ', SQLite ' + disk.received.length +
                    '. Prøv at genafsende en allerede gemt måling.',
                replay: 'Genafsendt ' + s.replayed + '. Ny bekræftelse, men id’et findes allerede. Stadig ' + disk.received.length + ' unikke målinger via SQLite.'
            };
            feedback.textContent = caption[action];
            button(slide, '.network-state').textContent = online ? 'Net tilsluttet' : 'Net afbrudt';
            button(slide, '.attempts').textContent = 'Sendeforsøg  ' + s.attempts;
            button(slide, '.confirms').textContent = 'Bekræftelser  ' + s.confirms;
            button(slide, '.duplicates').textContent = 'Dubletter  ' + s.duplicates;
            button(slide, '.track-label').textContent = 'Læst ' + count + '/6  ·  Tællere for SQLite  ·  Bekræftelse og database er samlet i denne simulation.';
            const disabled = { cut: !online, read: count === 6, retry: online || !disk.queue.length,
                restart: false, connect: online, replay: !online || !disk.received.length };
            controls.forEach(b => b.disabled = disabled[b.dataset.op]);
            const next = button(slide, '[data-run]');
            next.textContent = ['Afbryd og læs fire', 'Nyt forsøg', 'Genstart gateway', 'Læs resten', 'Tilslut igen', 'Genafsend', 'Prøv igen'][current];
            const chips = ids => '<strong>' + ids.length + '</strong>' + ids.map(id => '<span>' + id + '</span>').join('');
            for (const row of slide.querySelectorAll('.lane')) {
                const key = row.dataset.store, lane = s[key];
                const old = [...row.querySelectorAll('.slots span')].map(el => el.textContent);
                row.innerHTML = '<b>' + (key === 'ram' ? 'RAM' : 'SQLite') + '</b><div class="slots">' + chips(lane.queue) +
                    '</div><div class="bridge">' + (online ? '→' : '×') + '</div><div class="slots">' + chips(lane.received) + '</div>';
                if (!animate) continue;
                let delay = 0;
                for (const chip of row.querySelectorAll('.slots span')) {
                    const sent = chip.parentNode === row.lastElementChild;
                    const id = chip.textContent;
                    const replay = action === 'replay' && id === s.replayed;
                    if (!replay && old.includes(id) && !(sent && action === 'connect')) continue;
                    move(chip, { translate: (sent ? -600 : -90) + 'px 0' }, { translate: '0 0' }, 580, delay);
                    delay += 85;
                }
                if (action === 'retry' && lane.queue.length) {
                    row.querySelector('.slots span').animate([{ translate: '0' }, { translate: '180px' }, { translate: '0' }], { duration: 720 });
                }
                if (action === 'restart') {
                    const counter = row.querySelector('strong');
                    move(counter, { scale: 1.65 }, { scale: 1 });
                }
            }
            if (animate && (action === 'connect' || action === 'replay' || action === 'read' && online))
                move(button(slide, '.confirms'), { translate: '245px 0' }, { translate: '0 0' }, 480, 430);
        }
        controls.forEach(control => control.addEventListener('click', () => {
            history.length = current + 1;
            history[current] = update(history[current], control.dataset.op);
            draw(!reduced.matches);
        }));
        return {
            render(step, animate) {
                current = step;
                while (history.length <= step) history.push(update(history.at(-1), scenario[history.length]));
                draw(animate);
            },
            reset() {
                prediction.selectedIndex = 0;
                history.splice(0, history.length, initial());
            }
        };
    }

    const scenes = new WeakMap();
    function createScene(slide) {
        let current = 0;
        const reset = button(slide, '[data-reset]');
        const next = button(slide, '[data-run]');
        const stepControl = document.createElement('button');
        stepControl.hidden = true;
        slide.append(stepControl);
        let local = false;
        function visit(step) {
            finish(slide);
            local = true;
            stepControl.dataset.slideStep = String(step);
            stepControl.click();
            local = false;
            model.render(step, step > 0 && !reduced.matches);
        }
        const restart = () => visit(0);
        const model = slide.id === 'installation' ? installation(slide) :
            slide.id === 'linjer' ? parser(slide, restart) : tunnel(slide);
        reset.addEventListener('click', () => { model.reset(); restart(); });
        slide.addEventListener('input', e => {
            if (e.target.closest('.settings')) restart();
            else if (e.target.matches('input[type=checkbox]')) model.render(current, false);
        });
        // Let the player update its counter before starting a local animation.
        next.addEventListener('click', () => {
            if (current === Number(slide.dataset.steps)) { reset.click(); return; }
            visit(current + 1);
        });
        return (step, animate) => {
            current = step;
            if (!local) model.render(step, animate);
        };
    }
    window.ColdChain = { readings, move, scene(slide, step, animate) {
        if (!scenes.has(slide)) scenes.set(slide, createScene(slide));
        scenes.get(slide)(step, animate);
    }};
})();
