import { useEffect, useMemo, useRef, useState, type CSSProperties, type ReactNode } from 'react';
import { agreementScale, Face } from '../../eval/Artwork';
import { ResultIcon } from '../components/ResultIcon';
import { segmentColor } from '../components/RatingOverview';
import type { Evaluation, SummaryResult } from '../lib/api';
import { formatAverage, score, summarizeScales } from '../lib/insights';
import { distributionFor, percent, scaleRows, scaleSteps, sectionRows, type ScaleRow } from '../lib/resultData';
import { errorText, Link, useWorkspace } from '../workspace';
import '../slideshow.css';

type Results = { summary: SummaryResult; evaluation: Evaluation };
type Slide = {
  kind: 'title' | 'pulse' | 'highlights' | 'sections' | 'scale' | 'choices' | 'quotes' | 'end';
  title: string;
  body: ReactNode;
};
type Item = { label: string; count: number; color?: string; mood?: number };

function palette(labels: string[]) {
  const moods = agreementScale(labels);
  return labels.map((label, i) => ({ label, color: segmentColor(i, labels.length, moods), mood: moods?.[i] }));
}

function Key({ item }: { item: Omit<Item, 'count'> }) {
  return <span className="deck-key" style={{ '--face': item.color } as CSSProperties}>
    {item.mood != null ? <Face mood={item.mood} /> : item.color && <i />}
    {item.label}
  </span>;
}

// All quantities are visible at projection distance, without a hover target.
// Choices count respondents, even when each one selected multiple options.
function Chart({ items, total }: { items: Item[]; total: number }) {
  const histogram = items.length > 6;
  const peak = Math.max(1, ...items.map(item => item.count));
  return <div className={'slideshow-bars' + (histogram ? ' deck-numeric' : '')}>
    {items.map((item, index) => <div className="slideshow-bar" key={index}>
      <Key item={item} />
      <span className="deck-track" aria-hidden="true">
        <i style={{ '--share': (100 * item.count / total) + '%', '--height': (100 * item.count / peak) + '%',
          backgroundColor: histogram ? undefined : item.color } as CSSProperties} />
      </span>
      <b>{item.count}</b><span>{percent(item.count, total)}</span>
    </div>)}
  </div>;
}

function Composition({ rows }: { rows: ScaleRow[] }) {
  const chart = distributionFor(rows);
  const items = palette(chart.labels).map((option, i) => ({ ...option, count: chart.totals[i] }));
  let offset = 0;
  const stops = items.map(({ count, color }) => {
    const start = offset;
    offset += count;
    return color + ' ' + (start / chart.total * 100) + '% ' + (offset / chart.total * 100) + '%';
  });
  return <div className="deck-composition">
    <div className="deck-donut" style={{ backgroundImage: 'conic-gradient(' + stops.join(',') + ')' }}>
      <div><strong>{chart.total}</strong>{chart.total === 1 ? 'vurdering' : 'vurderinger'}</div>
    </div>
    <div className="deck-legend">{items.map((item, i) =>
      <div key={i}><Key item={item} /><b>{item.count}</b><strong>{percent(item.count, chart.total)}</strong></div>)}
    </div>
  </div>;
}

function Pulse({ rows }: { rows: ScaleRow[] }) {
  const { overall, above, below, total } = summarizeScales(rows);
  const agrees = rows.every(row => agreementScale(scaleSteps(row).map(step => step.label)));
  const moods = agrees ? [0, 2, 4] : undefined;
  const items = [
    { label: agrees ? 'Enig eller meget enig' : 'Over midten', count: above, color: segmentColor(2, 3, moods) },
    { label: agrees ? 'Hverken eller' : 'På midten', count: total - above - below, color: segmentColor(1, 3, moods) },
    { label: agrees ? 'Uenig eller meget uenig' : 'Under midten', count: below, color: segmentColor(0, 3, moods) },
  ];
  return <>
    <p className="slideshow-kicker">{rows.length} udsagn · {total} {total === 1 ? 'vurdering' : 'vurderinger'}</p>
    <h1>Samlet vurdering</h1>
    <div className="slideshow-pulse-grid">
      <div className="deck-mean">
        Gennemsnit pr. udsagn
        <strong className="slideshow-big-number">{overall}</strong>
        <span className="slideshow-big-label">ud af 10</span>
      </div>
      <Chart total={total} items={items.filter((_, i) => i !== 1 || rows.some(r => (r.scaleMax - r.scaleMin) % 2 === 0))} />
    </div>
  </>;
}

function Ranking({ title, rows }: { title: string; rows: ScaleRow[] }) {
  const chart = distributionFor(rows);
  const colors = palette(chart.labels);
  return <>
    <h1>{title}</h1>
    <div className="deck-rank-legend">
      {colors.map((item, i) => <Key item={item} key={i} />)}
    </div>
    <ol className="slideshow-rank">
      {rows.map(row => <li key={row.key}>
        <div>
          <p>{row.sectionTitle === row.rowText ? '' : row.sectionTitle + ' · '}{row.answerCount} {row.answerCount === 1 ? 'vurdering' : 'vurderinger'}</p>
          <strong>{row.rowText}</strong>
        </div>
        <span className="results-avg">{formatAverage(row)}<small>/10</small></span>
        <div className="deck-stack" role="img" aria-label={chart.parts.get(row.key)?.map((count, i) =>
          colors[i].label + ' ' + count).join(', ')}>
          {chart.parts.get(row.key)?.map((count, i) =>
            <i key={i} style={{ width: (100 * count / row.answerCount) + '%', backgroundColor: colors[i].color }} />)}
        </div>
      </li>)}
    </ol>
  </>;
}

function pages<T>(items: T[], size: number) {
  return Array.from({ length: Math.ceil(items.length / size) }, (_, i) => ({
    items: items.slice(i * size, (i + 1) * size),
    suffix: items.length > size ? ' · ' + (i + 1) + '/' + Math.ceil(items.length / size) : '',
  }));
}

function buildSlides({ summary, evaluation }: Results, showTexts: boolean) {
  const rows = scaleRows(summary.questions, evaluation.sections);
  const section = new Map(evaluation.sections?.flatMap(s => s.questions.map(q => [q.id, s.title] as const)));
  const texts = summary.questions.reduce((n, q) => n + (q.texts?.length ?? 0), 0);
  const slides: Slide[] = [{
    kind: 'title', title: 'Overblik', body: <div className="deck-cover">
      <div>
        <img src="/images/characters/lupp/reactions/thinking.webp" alt="" width="128" height="128" />
        <p className="slideshow-kicker">Anonyme svar{summary.classLabel && ' · ' + summary.classLabel}</p>
        <h1 className="slideshow-title">{summary.title}</h1>
        <div className="deck-totals">
          <div><strong>{summary.totalResponses}</strong>{summary.totalResponses === 1 ? 'besvarelse' : 'besvarelser'}</div>
          {rows.length ? <div><strong>{rows.length}</strong>udsagn</div> :
            <div><strong>{summary.questions.length}</strong>spørgsmål</div>}
          {texts > 0 && <div><strong>{texts}</strong>tekstsvar</div>}
        </div>
      </div>
      {rows.length > 0 && <Composition rows={rows} />}
    </div>,
  }];

  if (rows.length) {
    slides.push({ kind: 'pulse', title: 'Samlet vurdering', body: <Pulse rows={rows} /> });
    const sorted = [...rows].sort((a, b) => score(b) - score(a));
    const rankings = rows.length > 3 && score(sorted[0]) !== score(sorted.at(-1)!) ? [
      ['Højeste gennemsnit', sorted.slice(0, 3)],
      ['Laveste gennemsnit', sorted.slice(-3).reverse()],
    ] as const : [['Alle udsagn', sorted]] as const;
    for (const [title, items] of rankings) {
      for (const page of pages(items, 3)) {
        slides.push({ kind: 'highlights', title: title + page.suffix, body: <Ranking title={title + page.suffix} rows={page.items} /> });
      }
    }
    const grouped = sectionRows(rows);
    if (grouped.length > 1 && grouped.every(row => row.sectionId) && distributionFor(rows).same) {
      for (const page of pages(grouped, 3)) {
        const title = 'Sammenlign afsnit' + page.suffix;
        slides.push({ kind: 'sections', title, body: <Ranking title={title} rows={page.items} /> });
      }
    }
    for (const row of rows) {
      const steps = scaleSteps(row);
      const options = palette(steps.map(step => step.label)).map((item, i) => ({
        ...item, count: row.distribution[steps[i].value] ?? 0,
        label: item.label === String(steps[i].value) ? item.label : steps[i].value + ' · ' + item.label,
      }));
      const numeric = options.length <= 11 && options.every(option => /^\d{1,2}$/.test(option.label));
      for (const page of pages(options, numeric ? 11 : 6)) {
        slides.push({ kind: 'scale', title: row.rowText + page.suffix, body: <>
          <p className="slideshow-kicker">{row.sectionTitle}{page.suffix}</p>
          <h1>{row.rowText}</h1>
          {row.questionText !== row.rowText && <p className="deck-question">{row.questionText}</p>}
          <div className="slideshow-avg-row">
            <strong>Gns. {formatAverage(row)}/10</strong>
            <span>{row.answerCount} svar · Svarskala {row.scaleMin}–{row.scaleMax}</span>
          </div>
          <Chart items={page.items} total={row.answerCount} />
        </> });
      }
    }
  }

  for (const q of summary.questions) {
    if (!q.answerCount) continue;
    const topic = section.get(q.questionId);
    for (const page of pages(q.options ?? [], 6)) {
      slides.push({ kind: 'choices', title: q.text + page.suffix, body: <>
        <p className="slideshow-kicker">{topic || 'Valg'}{page.suffix}</p>
        <h1>{q.text}</h1>
        <p className="deck-question">{q.answerCount} svar{q.type === 'MULTI_CHOICE' && ' · Flere valg muligt'}</p>
        <Chart items={page.items} total={q.answerCount} />
      </> });
    }
  }
  // Append private text last and only with consent. Enabling or hiding it
  // leaves every chart in the same position in the deck.
  if (showTexts) {
    for (const q of summary.questions) {
      if (q.type !== 'TEXT') continue;
      for (const page of pages(q.texts ?? [], 3)) {
        slides.push({ kind: 'quotes', title: q.text + page.suffix, body: <>
          <p className="slideshow-kicker">{section.get(q.questionId) || 'Tekstsvar'}{page.suffix}</p>
          <h1>{q.text}</h1>
          <div className="slideshow-quotes">{page.items.map((text, i) => <blockquote key={i}>{text}</blockquote>)}</div>
        </> });
      }
    }
  }
  slides.push({ kind: 'end', title: 'Afslutning', body: <div className="deck-outro">
    <img src="/images/characters/lupp/reactions/thank-you.webp" alt="" width="180" height="180" />
    <h1>Tak for jeres svar!</h1>
    <p>{summary.title} · {summary.totalResponses} svar</p>
  </div> });
  return slides;
}


export default function ResultsSlideshowPage({ id }: { id: string }) {
  const { api, router } = useWorkspace();
  const [results, setResults] = useState<Results>();
  const [error, setError] = useState('');
  const [index, setIndex] = useState(0);
  const [showTexts, setShowTexts] = useState(false);
  const [expanded, setExpanded] = useState(false);
  const shell = useRef<HTMLDivElement>(null);
  const stage = useRef<HTMLDivElement>(null);
  const back = '/evaluations/' + id + '/results';

  useEffect(() => {
    let current = true;
    Promise.all([api.summary(id), api.getEvaluation(id)])
      .then(([summary, evaluation]) => { if (current) setResults({ summary, evaluation }); })
      .catch(reason => { if (current) setError(errorText(reason)); });
    return () => { current = false; };
  }, [id, api]);

  const slides = useMemo(() => results?.summary.totalResponses ? buildSlides(results, showTexts) : [], [results, showTexts]);
  const slide = slides[index];
  const count = slides.length;
  const go = (n: number) => setIndex(Math.max(0, Math.min(n, count - 1)));

  async function toggleFullscreen() {
    if (expanded) {
      if (document.fullscreenElement === shell.current) await document.exitFullscreen();
      setExpanded(false);
    } else {
      if (document.fullscreenEnabled) {
        try {
          await shell.current?.requestFullscreen();
          return;
        } catch { /* Use an expanded view when native fullscreen is unavailable. */ }
      }
      setExpanded(true);
    }
  }

  useEffect(() => {
    function sync() { setExpanded(document.fullscreenElement === shell.current); }
    document.addEventListener('fullscreenchange', sync);
    return () => document.removeEventListener('fullscreenchange', sync);
  }, []);

  useEffect(() => {
    stage.current?.scrollTo(0, 0);
  }, [index]);

  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      if (e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey) return;
      const target = e.target instanceof Element ? e.target : null;
      if (target?.closest('input:not([type=checkbox]), textarea, select, [contenteditable]')) return;
      if (e.key === 'Escape') {
        if (expanded) {
          if (document.fullscreenElement === shell.current) void document.exitFullscreen();
          else setExpanded(false);
        } else void router.push(back);
        return;
      }
      if (!count || (e.key === ' ' && target?.closest('button, input, a'))) return;
      if (['ArrowRight', ' ', 'PageDown'].includes(e.key)) setIndex(i => Math.min(count - 1, i + 1));
      else if (['ArrowLeft', 'PageUp'].includes(e.key)) setIndex(i => Math.max(0, i - 1));
      else if (e.key === 'Home') setIndex(0);
      else if (e.key === 'End') setIndex(count - 1);
      else return;
      e.preventDefault();
    }
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [back, count, router, expanded]);

  if (!slide) return <div className="slideshow-shell">
    <div className="panel stack">
      {error ? <p className="error" role="alert">{error}</p> : results ? <>
        <h1>Ingen svar endnu</h1>
        <p>Du kan fremlægge resultaterne, når der er kommet svar.</p>
      </> : <p role="status">Henter resultater…</p>}
      <Link href={back}>Tilbage til resultater</Link>
    </div>
  </div>;

  const hasTexts = results?.summary.questions.some(q => q.texts?.length);
  return <div ref={shell} className={'slideshow-shell' + (expanded ? ' is-expanded' : '')}>
    <div className="slideshow-chrome">
      <div className="deck-selector">
        <img src="/images/branding/pixel-lup.svg" width="36" height="36" alt="LUP" />
        <select value={index} aria-label="Vælg dias" onChange={event => {
          go(Number(event.target.value));
          stage.current?.focus({ preventScroll: true });
        }}>
          {slides.map(({ title }, i) => <option key={i} value={i}>{i + 1} / {count} · {title}</option>)}
        </select>
        {hasTexts && <label title="Tekstsvar kan indeholde navne og personlige oplysninger.">
          <input type="checkbox" checked={showTexts} onChange={event => {
            if (showTexts && (slide.kind === 'quotes' || slide.kind === 'end')) {
              go(slides.findIndex(s => s.kind === 'quotes'));
            }
            setShowTexts(event.target.checked);
          }} />Vis tekstsvar
        </label>}
      </div>
      <div className="deck-actions">
        <button type="button" className="btn ghost" onClick={toggleFullscreen}
          aria-label={expanded ? 'Afslut fuldskærm' : 'Fuldskærm'} title={expanded ? 'Afslut fuldskærm' : 'Fuldskærm'}>
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
            <path d={expanded ? 'M9 3v6H3m12-6v6h6M3 15h6v6m6 0v-6h6' : 'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6'} />
          </svg>
          <span>{expanded ? 'Afslut fuldskærm' : 'Fuldskærm'}</span>
        </button>
        <button type="button" className="btn ghost" onClick={() => go(index - 1)} disabled={!index}>
          <ResultIcon name="next" />Forrige
        </button>
        <button type="button" className="btn" onClick={() => go(index + 1)} disabled={index === count - 1}>
          Næste<ResultIcon name="next" />
        </button>
        <Link href={back} className="btn ghost" aria-label="Luk" title="Luk">
          <ResultIcon name="close" /><span>Luk</span>
        </Link>
      </div>
    </div>
    <div className="slideshow-progress" aria-hidden="true"><div style={{ width: (100 * (index + 1) / count) + '%' }} /></div>
    <div className="slideshow-stage" ref={stage} tabIndex={0} role="region" aria-label="Fremlæggelse"
      onClick={event => {
        if (!window.getSelection()?.isCollapsed) return;
        const rect = event.currentTarget.getBoundingClientRect();
        go(index + (event.clientX - rect.left < rect.width * .35 ? -1 : 1));
      }}>
      <div key={index} className="slideshow-slide" data-kind={slide.kind}>{slide.body}</div>
    </div>
    <div className="deck-caption">
      <span aria-live="polite" aria-atomic="true">Dias {index + 1} af {count}<span className="r-hidden"> · {slide.title}</span></span>
      <span>Piletaster · Mellemrum · Klik til venstre eller højre · Esc</span>
    </div>
  </div>;
}
