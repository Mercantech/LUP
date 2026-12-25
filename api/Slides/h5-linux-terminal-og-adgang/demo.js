(() => {
    'use strict';
    window.coldLog = Object.freeze(document.getElementById('source-lines').textContent.trim().split('\n'));
    const stage = document.getElementById('stage');
    const labs = { shell: window.shellLab, access: window.accessLab, apt: window.aptLab };

    // The destination is always the underlying style. Finishing an animation cannot change the lesson state.
    function move(node, path, step, animate, duration = 700) {
        const pose = n => {
            const [x, y = 0, opacity = 1] = path[Math.min(n, path.length - 1)];
            return { transform: 'translate(' + x + 'px, ' + y + 'px)', opacity };
        };
        const end = pose(step);
        Object.assign(node.style, end);
        if (animate && step && step < path.length) {
            const start = pose(step - 1);
            if (start.transform !== end.transform || start.opacity !== end.opacity) {
                node.animate([start, end], { duration, easing: 'cubic-bezier(.22,.62,.22,1)' });
            }
        }
    }

    function vote(slide, step) {
        const choices = slide.querySelector('.choices');
        const { answer, selected } = choices.dataset;
        const buttons = choices.querySelectorAll('button');
        buttons.forEach(button => {
            const id = button.dataset.pick;
            button.setAttribute('aria-pressed', String(id === selected));
            button.classList.toggle('right', !!step && id === answer);
            button.classList.toggle('wrong', !!step && id === selected && id !== answer);
            button.disabled = !!step;
        });
        const explanation = slide.querySelector('[data-reasons]');
        const reasons = explanation.dataset.reasons.split('|');
        const miss = selected !== undefined && selected !== answer;
        slide.querySelector('.reveal strong').textContent = (miss ? 'Se nærmere på ' : selected ? 'Rigtigt · ' : 'Svar ') + 'ABC'[answer];
        explanation.textContent = (miss ? reasons[selected] + ' ' : '') + reasons[answer];
    }

    for (const quiz of stage.querySelectorAll('.quiz')) {
        const choices = quiz.querySelector('.choices');
        choices.addEventListener('click', event => {
            const button = event.target.closest('button');
            if (button && !button.disabled) {
                choices.dataset.selected = button.dataset.pick;
                vote(quiz, 0);
            }
        });
        const reset = quiz.querySelector('.retry');
        reset.dataset.slideStep = '0';
        reset.addEventListener('click', () => { delete choices.dataset.selected; });
    }

    // Let a presenter resume with the clicker after a pointer selection.
    stage.addEventListener('click', event => {
        if (event.detail > 0) event.target.closest('button')?.blur();
    });
    stage.addEventListener('keydown', event => {
        if (event.key === 'Escape' && event.target.matches('select,button,input[type="checkbox"]')) {
            event.target.blur();
        }
    });

    for (const link of stage.querySelectorAll('.refs a')) {
        link.addEventListener('click', event => {
            // The authenticated player and the offline player both disallow popups.
            if (window !== parent) event.preventDefault();
            const field = link.closest('[data-slide]').querySelector('input');
            field.value = link.href;
            field.select();
        });
    }

    function updateEvidence(slide) {
        const shell = window.shellEvidence();
        const access = window.accessEvidence();
        const flags = [shell.manual, shell.pipe, access.allowed, access.denied, access.minimal, window.aptEvidence()];
        slide.querySelectorAll('[data-proof-index]').forEach((row, i) => {
            row.classList.toggle('done', flags[i]);
            row.firstElementChild.textContent = flags[i] ? '✓' : '–';
        });
    }

    window.renderStep = context => {
        const { slide, step, animate } = context;
        const one = selector => slide.querySelector(selector);
        const each = (selector, action) => slide.querySelectorAll(selector).forEach(action);
        const place = (selector, path) => move(one(selector), path, step, animate);
        each('[data-at]', node => { node.hidden = Number(node.dataset.at) !== step; });
        each('[data-from]', node => { node.hidden = Number(node.dataset.from) > step; });
        if (slide.classList.contains('simulation')) {
            one('[data-mode-label]').textContent = step ? 'Gennemgang ' + step + ' / 4' : 'Fri simulation';
            labs[slide.id](context);
            return;
        }
        if (slide.classList.contains('quiz')) vote(slide, step);
        switch (slide.id) {
            case 'signalet':
                each('[data-station]', (node, i) => node.classList.toggle('reached', i <= step));
                place('.packet', Array.from({ length: 6 }, (_, i) => [i * 246]));
                break;
            case 'loggen':
                each('[data-reading]', (row, i) => row.classList.toggle('hot', i >= 2 && i < step + 2));
                each('.bar', (bar, i) => {
                    bar.classList.toggle('hot', i >= 2 && i < step + 2);
                    if (animate && step && i === step + 1) {
                        bar.animate([{ transform: 'scaleY(0)' }, { transform: 'scaleY(1)' }], 550);
                    }
                });
                break;
            case 'ssh':
                place('.cursor-tag', [[0], [385], [770], [0]]);
                one('.hosts article:last-of-type pre').hidden = step !== 2;
                break;
            case 'stier':
                place('.branch i', [[377, 89], [526, 209], [526, 209], [377, 209]]);
                one('.tree-cmd p').textContent = ['/home/ops', '/var/log/coldchain', '/var/log/coldchain', '/var/log'][step];
                break;
            case 'manual':
                if (animate && step === 1) one('.manual mark').animate([{ backgroundSize: '0% 100%' }, { backgroundSize: '100% 100%' }], 460);
                break;
            case 'pipe':
                each('[data-row]', (row, i) => {
                    const hot = i === 2 || i === 3;
                    const y = i * 36;
                    const target = 55 + (i - 2) * 50;
                    move(row, [[0, y], [hot ? 376 : 0, hot ? target : y, hot ? 1 : .25],
                        [hot ? 752 : 0, hot ? target : y, hot ? 1 : .25],
                        [hot ? 1128 : 0, hot ? 80 : y, hot ? 0 : .25]], step, animate);
                });
                place('.sum', [[0, 0, 0], [0, 0, 0], [-376, 0, 0], [0, 0]]);
                break;
            case 'klasser':
                place('.mode-strip em', [[0, 0, 0], [0], [314], [628]]);
                break;
            case 'soegning':
                each('.key', (node, i) => {
                    const result = ['???', '+-?', '-+-', '-++'][step][i];
                    node.dataset.state = result;
                    node.querySelector('strong').textContent = { '+': 'Ja', '-': 'Nej', '?': 'Ikke testet' }[result];
                });
                place('.gate i', [[0], [490], [980], [1120, 0]]);
                break;
            case 'grupper':
                place('.members > div:first-child b', [[0, -60, 0], [0]]);
                place('.members > div:last-child b', [[-758, 0, 0], [-758, 0, 0], [0]]);
                break;
            case 'pakker':
                place('.versions strong', [[0, -106, 0], [0]]);
                break;
            case 'beviser':
                updateEvidence(slide);
                break;
            default:
                if (animate && step && slide.classList.contains('solve')) {
                    one('[data-from="' + step + '"] > b').animate([{ transform: 'translateY(-56px)' }, { transform: 'none' }], 310);
                }
        }
    };
})();
