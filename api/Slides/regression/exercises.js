// Opgaverne bruger kun DOM'en i den åbne præsentation. Svar forlader aldrig siden.
(() => {
    'use strict';
    const tasks = {
        'regn-gennemsnit': {
            answer: 1.25,
            tip: 'Læg de to priser sammen, og del med to. Svaret skal ligge mellem 1,20 og 1,30 mio. kr.',
            solution: '1,20 + 1,30 = 2,50. Del med to, så får du 1,25 mio. kr. Det er midt mellem de to priser.',
            mistakes: [
                [2.5, 'Du har fundet summen. Del den med antallet af boliger for at få gennemsnittet.'],
                [1.9, 'Det er snittet for alle fem salg. Her skal du kun bruge boligerne på 40 og 60 m².'],
                [1250000, 'Dit beløb er rigtigt i kroner. Del med en million for at skrive det i mio. kr.']
            ]
        },
        'regn-bud': {
            answer: 1900000,
            tip: 'Gang først tillægget pr. m² med 80. Læg derefter startbeløbet til én gang.',
            solution: '80 · 15.000 = 1.200.000. Læg de 700.000 til, så får du 1.900.000 kr.',
            mistakes: [
                [1200000, 'Det er tillægget for alle 80 m². Du mangler at lægge startbeløbet til.'],
                [1.9, 'Beløbet passer i millioner. Gang med en million, så svaret står i kroner.'],
                [2000000, 'Det er salgsprisen. Beregn i stedet, hvad forsøgslinjen byder for de 80 m².']
            ]
        },
        'regn-mse': {
            answer: .056,
            tip: 'Tallene på tavlen er allerede kvadreret. Del summen med de fem salg. Behold tre decimaler.',
            solution: '0,28 ÷ 5 = 0,056 (mio. kr.)². MSE er gennemsnittet af de fem kvadrerede fejl.',
            mistakes: [
                [.28, 'Du har fundet summen af kvadraterne. Der er fem salg. Hvad får du, når du deler summen med fem?'],
                [0, 'Fejl med modsat fortegn kan ophæve hinanden. Læg kvadraterne sammen, før du deler med fem.'],
                [.06, 'Du har rundet af til to decimaler. Prøv igen med tre decimaler.'],
                [.2, 'Det er gennemsnittet af afstandene. Brug de kvadrerede fejl på tavlen for at finde MSE.'],
                [.0272, 'Det er den tilpassede linjes MSE. Her skal du regne med forsøgslinjens sum på 0,28.']
            ]
        },
        'regn-fejl': {
            answer: -.22,
            tip: 'Træk buddet fra salgsprisen. Vi bød for højt, så salgsprisen minus buddet skal være negativ.',
            solution: '2,10 − 2,32 = −0,22 mio. kr. Minustegnet fortæller, at modellen bød 220.000 kr. for højt.',
            mistakes: [
                [.22, 'Afstanden er rigtig. Buddet er højere end salgsprisen. Hvilket fortegn giver salg minus bud?'],
                [-220000, 'Det passer i kroner. Behold minustegnet, og skriv beløbet i millioner.'],
                [4.42, 'Du har lagt priserne sammen. Træk i stedet buddet fra den faktiske pris.']
            ]
        },
        'regn-mae': {
            answer: 140000,
            tip: 'Se bort fra begge fortegn, læg de to afstande sammen, og del med to.',
            solution: '(180.000 + 100.000) ÷ 2 = 140.000 kr. Det er den gennemsnitlige afstand for de to boliger.',
            mistakes: [
                [280000, 'Du har lagt afstandene rigtigt sammen. Hvor mange salg skal du dele med?'],
                [-40000, 'Det er gennemsnittet med fortegn. Ved MAE tæller begge afstande som positive tal.'],
                [40000, 'Fjern minustegnet, før du lægger sammen. Begge afstande skal tælle med.'],
                [.14, 'Det passer i mio. kr. Skriv beløbet i hele kroner.'],
                [160000, 'Du har fundet MAE for alle fem salg. Brug kun de to på tavlen denne gang.']
            ]
        },
        'regn-validering': {
            answer: 8601,
            tip: 'Start med kurvens RMSE. Træk linjens mindre RMSE fra for at finde forskellen i kroner.',
            solution: '312.911 − 304.310 = 8.601 kr. Linjen klarer sig bedst her. Fem salg er for få til at love det samme næste gang.',
            mistakes: [
                [-8601, 'Du har fundet afstanden, men byttet om på tallene. Vi spørger, hvor meget lavere linjens RMSE er.'],
                [304310, 'Det er linjens RMSE. Hvor mange kroner er der op til kurvens RMSE?'],
                [312911, 'Det er kurvens RMSE. Du mangler at trække linjens RMSE fra.']
            ]
        }
    };

    // Dansk decimalkomma eller punktum. Ved kronebeløb er 8.601 en tusindtalsgruppe.
    function readNumber(raw, unit) {
        let s = raw.trim().replace(/\u2212/g, '-').replace(/[\u00a0\u202f]/g, ' ');
        if (unit === 'kr.') s = s.replace(/\s*kr\.?$/i, '');
        if (unit === 'mio. kr.') s = s.replace(/\s*mio\.?(?:\s*kr\.?)?$/i, '');
        if (unit === '(mio. kr.)²') s = s.replace(/\s*\(mio\.? kr\.?\)²$/i, '');
        if (/^[+-]?\d{1,3}( \d{3})+([,.]\d+)?$/.test(s)) s = s.replaceAll(' ', '');
        const grouped = /^[+-]?[1-9]\d{0,2}(\.\d{3})+(,\d+)?$/.test(s);
        if (grouped && (unit === 'kr.' || s.includes(',') || s.indexOf('.') !== s.lastIndexOf('.')))
            s = s.replaceAll('.', '');
        if (!/^[+-]?(?:\d+(?:[,.]\d+)?|[,.]\d+)$/.test(s)) return null;
        return Number(s.replace(',', '.'));
    }

    const template = document.getElementById('answer-box');
    for (const slide of document.querySelectorAll('.exercise')) {
        const task = tasks[slide.id];
        const host = slide.querySelector('.worksheet');
        host.append(template.content.cloneNode(true));
        const input = host.querySelector('input');
        const feedback = host.querySelector('.feedback');
        const help = host.querySelector('.help-answer');
        const unit = slide.dataset.unit;
        host.querySelector('.unit').textContent = unit;
        feedback.id = slide.id + '-feedback';
        input.setAttribute('aria-describedby', feedback.id);

        function show(result, title, explanation) {
            feedback.dataset.result = result;
            const heading = document.createElement('b');
            heading.textContent = title;
            feedback.replaceChildren(heading, document.createTextNode(explanation));
            input.setAttribute('aria-invalid', String(result === 'incorrect' || result === 'invalid'));
            help.textContent = result === 'hint' ? 'Vis løsning' : 'Få et tip';
        }
        function clear() {
            feedback.removeAttribute('data-result');
            feedback.textContent = 'Skriv dit svar, og tryk Enter eller vælg Tjek svar. Du kan prøve flere gange.';
            input.removeAttribute('aria-invalid');
            help.textContent = 'Få et tip';
        }
        function check() {
            const n = readNumber(input.value, unit);
            if (n === null) {
                show('invalid', 'Skriv et tal', 'Skriv kun dit resultat. Du kan bruge komma eller punktum som decimaltegn.');
            } else if (n === task.answer) {
                show('correct', 'Helt rigtigt!', task.solution);
            } else {
                const mistake = task.mistakes.find(([value]) => value === n);
                const direction = n < task.answer ? 'Dit tal er for lille.' : 'Dit tal er for stort.';
                show('incorrect', 'Prøv igen', mistake?.[1] ?? (direction + ' ' + task.tip));
            }
        }
        input.addEventListener('input', () => { if (feedback.dataset.result) clear(); });
        input.addEventListener('keydown', event => {
            if (event.key === 'Enter' && !event.isComposing) {
                event.preventDefault();
                check();
            }
        });
        host.querySelector('.check-answer').addEventListener('click', check);
        help.addEventListener('click', () => {
            if (feedback.dataset.result === 'hint') show('solution', 'Sådan regner du', task.solution);
            else show('hint', 'Et tip fra Kamæleonen', task.tip);
        });
        host.querySelector('.reset-answer').addEventListener('click', () => {
            input.value = '';
            clear();
            input.focus();
        });
        if (task.answer < 0) {
            // Nogle mobilers decimaltastatur mangler et minus.
            const sign = document.createElement('button');
            sign.type = 'button';
            sign.className = 'sign';
            sign.textContent = '±';
            sign.setAttribute('aria-label', 'Skift fortegn');
            sign.addEventListener('click', () => {
                const value = input.value.trim();
                input.value = /^[-−]/.test(value) ? value.slice(1) : '-' + value.replace(/^\+/, '');
                clear();
                input.focus();
            });
            host.querySelector('.entry').after(sign);
        }
        clear();
    }

    const panel = document.getElementById('store-fejl');
    const slider = panel.querySelector('#share');
    const kroner = n => Math.round(n).toLocaleString('da-DK') + ' kr.';
    function distribute() {
        const a = Number(slider.value), b = Number(slider.max) - a;
        const mse = ((a / 1e6) ** 2 + (b / 1e6) ** 2) / 2;
        const values = [kroner((a + b) / 2), mse.toFixed(4).replace('.', ',') + ' (mio. kr.)²',
            kroner(Math.sqrt(mse) * 1e6)];
        slider.setAttribute('aria-valuetext', kroner(a));
        panel.querySelector('.share div').style.width = a / Number(slider.max) * 100 + '%';
        panel.querySelectorAll('.values span').forEach((el, i) => { el.textContent = kroner(i ? b : a); });
        panel.querySelectorAll('.measures strong').forEach((el, i) => { el.textContent = values[i]; });
    }
    slider.addEventListener('input', distribute);
    for (const button of panel.querySelectorAll('[data-share]')) {
        button.addEventListener('click', () => {
            slider.value = button.dataset.share;
            distribute();
        });
    }
    distribute();
})();
