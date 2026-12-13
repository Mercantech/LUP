// Stepped stories, optional exercises and single-choice checks.
(() => {
    'use strict';
    const stage = document.getElementById('stage');
    function answer(slide, choice) {
        const choices = [...slide.querySelectorAll('button[data-reply]')];
        const feedback = slide.querySelector('.cue p');
        choices.forEach(button => button.setAttribute('aria-pressed',String(choice === button)));
        feedback.textContent = choice ? choice.dataset.reply : feedback.dataset.prompt;
        slide.querySelector('.cue b').textContent = choice ? (choice.hasAttribute('data-correct') ? '✓' : '↻') : '?';
    }
    for (const slide of stage.querySelectorAll('.challenge')) {
        const prompt = slide.querySelector('.cue p');
        prompt.dataset.prompt = prompt.textContent;
        for (const button of slide.querySelectorAll('button[data-reply]')) {
            button.addEventListener('click', () => answer(slide, button));
        }
    }
    stage.addEventListener('keydown', event => {
        if (!event.target.closest('button,input[type="checkbox"]') || event.altKey || event.ctrlKey || event.metaKey) return;
        if (!['PageDown','PageUp','Escape','ArrowLeft','ArrowRight','ArrowDown','ArrowUp','Home','End'].includes(event.key)) return;
        event.preventDefault();
        event.stopPropagation();
        if (!event.repeat) window.dispatchEvent(new KeyboardEvent('keydown', {key:event.key}));
    });
    window.renderStep = context => {
        const {slide, step, animate} = context;
        for (const item of slide.querySelectorAll('[data-when]')) item.hidden = Number(item.dataset.when) !== step;
        for (const item of slide.querySelectorAll('[data-phase]')) item.classList.toggle('current', Number(item.dataset.phase) === step);
        if (slide.classList.contains('challenge')) answer(slide, step ? slide.querySelector('[data-correct]') : null);
        const lab = slide.querySelector('[data-workshop]');
        if (lab) window.renderWorkshop(context);
        if (!animate) return;
        for (const item of slide.querySelectorAll('.cue p:not([hidden]), .sheet:not([hidden]), .chapter-photo .line:not([hidden])')) {
            item.animate([{opacity:0.35,transform:'translateY(14px)'},{opacity:1,transform:'translateY(0)'}], {duration:360,easing:'ease-out'});
        }
        const stroke = slide.querySelector('.canvas:not([hidden]) .recent');
        if (stroke) stroke.animate([{strokeDasharray:'0 1400'},{strokeDasharray:'1400 0'}],{duration:880,easing:'ease-out'});
    };
})();
