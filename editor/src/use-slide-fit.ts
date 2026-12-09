import { useLayoutEffect, useRef } from 'react';

/** Size the rendered blocks inside the space left by the presentation controls. */
export function useSlideFit() {
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const body = ref.current;
    const page = body?.parentElement;
    if (!body || !page) return;
    let frame = 0;
    function fit() {
      if (!body || !page || !page.clientHeight) return;
      const style = getComputedStyle(page);
      const height = page.clientHeight - parseFloat(style.paddingTop) - parseFloat(style.paddingBottom);
      let low = 18;
      let high = Math.max(low, Math.min(120, Math.floor(body.clientWidth / 8)));
      while (low < high) {
        const size = Math.ceil((low + high) / 2);
        body.style.setProperty('--slide-font-size', size + 'px');
        if (body.scrollHeight <= height && body.scrollWidth <= body.clientWidth + 1) low = size;
        else high = size - 1;
      }
      body.style.setProperty('--slide-font-size', low + 'px');
    }
    const schedule = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(fit);
    };
    const resize = new ResizeObserver(schedule);
    resize.observe(page);
    resize.observe(body);
    body.addEventListener('load', schedule, true);
    document.fonts.addEventListener('loadingdone', schedule);
    fit();
    return () => {
      resize.disconnect();
      cancelAnimationFrame(frame);
      body.removeEventListener('load', schedule, true);
      document.fonts.removeEventListener('loadingdone', schedule);
    };
  }, []);
  return ref;
}
