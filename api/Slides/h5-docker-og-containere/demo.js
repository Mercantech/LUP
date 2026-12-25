(() => {
  'use strict';
  const stage = document.getElementById('stage');
  const choices = new Map();
  const url = document.getElementById('url');
  url.value = document.querySelector('.sources a').href;

  stage.addEventListener('click', event => {
    const link = event.target.closest('.sources a');
    if (link) {
      // The offline and online sandbox both block new browsing contexts.
      event.preventDefault();
      url.value = link.href;
      url.focus();
      url.select();
    }
    const button = event.target.closest('button');
    if (!button) return;
    if (event.detail && document.activeElement === button) button.blur();
    const slide = button.closest('.choice');
    if (!slide) return;
    if (button.hasAttribute('data-answer')) {
      choices.set(slide.id, button.dataset.answer);
      markChoices(slide, 0);
    }
    if (button.hasAttribute('data-reset')) {
      choices.delete(slide.id);
      markChoices(slide, 0);
    }
  });

  function markChoices(slide, step) {
    for (const button of slide.querySelectorAll('[data-answer]')) {
      button.setAttribute('aria-pressed', choices.get(slide.id) === button.dataset.answer);
      button.disabled = step > 0;
      button.classList.toggle('correct', step > 0 && button.hasAttribute('data-correct'));
    }
  }

  // Commit the final geometry first. Animations never mutate application state.
  function demonstrate(slide, step, animate) {
    const get = selector => slide.querySelector(selector);
    const play = (element, frames, duration = 640) => {
      if (animate && step) element.animate(frames, { duration, easing:'ease-in-out' });
    };
    const travel = (selector, frames) => {
      const element = get(selector);
      const positions = frames.map(([x, y]) => ({transform:'translate(' + x + 'px, ' + y + 'px)'}));
      element.style.transform = positions.at(-1).transform;
      play(element, positions);
    };
    const along = (selector, stride) => travel(selector, [[stride * (step-1),0], [stride * step,0]]);
    switch (slide.id) {
      case 'turen':
        play(get('.focusPoint'), [{r:'62px'}, {r:'21px'}]);
        break;
      case 'ruten':
        along('.parcel', 230);
        break;
      case 'isolation':
        along('.runtime', 464);
        break;
      case 'lag':
        if (step) play(get(step === 3 ? '.writes b:last-child' : '.writes b:first-child'),
          [{transform:step === 2 ? 'translateY(-46px)' : 'translateY(88px) scale(.8)'}, {transform:'none'}]);
        break;
      case 'dockerfile':
        travel('.artifact .parcel', step === 2 ? [[0,0],[280,0]] : [[step > 1 ? 280 : 0,0]]);
        break;
      case 'platform':
        travel('.dot', !step ? [[300,160]] : [[300,160],[440,160],[440,step === 1 ? 81 : 239],[1050,step === 1 ? 81 : 239]]);
        break;
      case 'dns':
        travel('.parcel', [[[1030,0]],[[1030,0],[830,0]],[[45,0],[550,0],[1030,0]]][step]);
        break;
      case 'klar':
        travel('.parcel', [[[0,0]],[[0,0],[150,0]],[[150,0],[350,0]]][step]);
        break;
      case 'montering':
        travel('.parcel', step ? [[0,0],[0,90],[step === 1 ? -330 : 330,198]] : [[0,0]]);
        break;
      case 'facit-data':
        if (step === 1) play(get('pre[data-from]'), [{transform:'translateY(-145px)'},{transform:'none'}]);
        break;
    }
  }

  window.renderStep = ({slide, step, animate}) => {
    for (const el of slide.querySelectorAll('[data-at]')) el.hidden = Number(el.dataset.at) !== step;
    for (const el of slide.querySelectorAll('[data-from]')) el.toggleAttribute('hidden', Number(el.dataset.from) > step);
    for (const el of slide.querySelectorAll('[data-current]')) el.classList.toggle('active', Number(el.dataset.current) === step);
    if (slide.matches('.choice')) markChoices(slide, step);
    if (slide.matches('.lab')) window.renderColdChainLab(slide, step, animate);
    else demonstrate(slide, step, animate);
  };
  document.querySelectorAll('.choice [data-reset]').forEach(button => button.dataset.slideStep = '0');
})();
