(() => {
  const timeline = document.querySelector('.timeline');
  const detail = document.querySelector('.detail');
  const checks = Array.from({ length: 60 }, (_, minute) => {
    const failed = minute >= 24 && minute < 27;
    const time = '10.' + String(minute).padStart(2, '0');
    const bar = document.createElement('span');
    bar.className = failed ? 'failed' : 'passed';
    bar.title = time + ' · HTTP ' + (failed ? 503 : 200);
    timeline.append(bar);

    if (minute >= 23 && minute <= 27) {
      const reading = document.createElement('div');
      reading.className = bar.className;
      const code = document.createElement('strong');
      code.textContent = failed ? '503' : '200';
      reading.append(time, code);
      detail.append(reading);
    }
    return bar;
  });
  timeline.setAttribute('aria-label', 'Ét tjek i minuttet fra kl. 10 til 11. ' +
    checks.filter(bar => bar.matches('.failed')).map(bar => bar.title).join(', ') +
    '. Alle øvrige tjek gav HTTP 200.');

  const images = document.querySelectorAll('aside img');
  const cues = document.querySelectorAll('.cue');
  window.renderStep = ({ step, animate }) => {
    for (const group of [images, cues]) {
      group.forEach((element, index) => { element.hidden = index !== step; });
    }
    // Hold den originale time synlig, også når vi zoomer ind på to nabotjek.
    checks.forEach((bar, minute) => {
      const focused = step === 1 ? minute >= 23 && minute <= 27 :
        step >= 4 ? minute === 40 || minute === 41 : true;
      bar.classList.toggle('dim', !focused);
    });
    if (!animate) return;
    cues[step].animate([{ opacity: 0, transform: 'translateY(17px)' }, { opacity: 1, transform: 'none' }], 400);
    images[step].animate([{ opacity: 0.2, transform: 'scale(.94)' }, { opacity: 1, transform: 'none' }],
      { duration: 480, easing: 'ease-out' });
    if (step === 1 || step === 5) {
      const focus = step === 1 ? detail : document.querySelector('.gap');
      focus.animate([{ clipPath: 'inset(0 100% 0 0)' }, { clipPath: 'inset(0)' }],
        { duration: 630, easing: 'ease-out' });
    }
  };
})();
