import { useMemo, useState, type CSSProperties } from 'react';
import { agreementScale, Face } from '../../eval/Artwork';
import { useDraft } from '../workspace';
import { distributionFor, percent, scaleSteps, sectionRows, type ScaleRow } from '../lib/resultData';
import { formatAverage, score } from '../lib/insights';
import { ResultIcon } from './ResultIcon';

export function segmentColor(index: number, size: number, moods?: number[]) {
  return moods ? 'var(--mood-' + moods[index] + ')' :
    'var(--tone-' + Math.round(index * 4 / Math.max(1, size - 1)) + ')';
}

export function Bars({ items, total }: { items: { label: string; count: number; color?: string }[]; total: number }) {
  return <div className="results-bars">
    {items.map(({ label, count, color }, i) => <div key={i} className="r-bar">
      <span>{label}</span>
      <span className="r-track" aria-hidden="true">
        <span style={{ width: (total ? 100 * count / total : 0) + '%', backgroundColor: color }} />
      </span>
      <b>{count}</b><span>{percent(count, total)}</span>
    </div>)}
  </div>;
}

export function ScaleBars({ row }: { row: Pick<ScaleRow, 'scaleMin' | 'scaleMax' | 'scaleLabels' | 'distribution' | 'answerCount'> }) {
  const values = scaleSteps(row);
  const moods = agreementScale(values.map(v => v.label));
  return <Bars total={row.answerCount} items={values.map(({ value, label }, i) => ({
    label: label === String(value) ? label : value + ' · ' + label,
    count: row.distribution[value] || 0,
    color: segmentColor(i, values.length, moods),
  }))} />;
}

function Donut({ data, active, select, hover }: {
  data: { label: string; count: number; color: string; mood?: number }[];
  active: number | null;
  select: (i: number) => void;
  hover: (i: number | null) => void;
}) {
  const total = data.reduce((n, d) => n + d.count, 0);
  const first = data.map((_, i) => data.slice(0, i).reduce((n, d) => n + d.count, 0));
  const current = active == null ? null : data[active];
  return <div className="r-ring" style={{ '--face': current?.color } as CSSProperties}>
    <svg viewBox="0 0 160 160" aria-hidden="true" onPointerLeave={() => hover(null)}>
      {data.map(({ count, color }, i) => {
        if (!count) return null;
        const portion = count / total * 100;
        // A small proportional gap keeps tiny categories visible.
        const gap = count === total ? 0 : Math.min(.55, portion / 5);
        return <circle key={i} cx="80" cy="80" r="63" transform="rotate(-90 80 80)" fill="none" stroke={color}
          strokeWidth={active === i ? 26 : 20} pathLength="100" strokeDasharray={(portion - gap) + ' 100'}
          strokeDashoffset={-(first[i] / total * 100 + gap / 2)} className={current && active !== i ? 'r-muted' : ''}
          onPointerEnter={event => { if (event.pointerType === 'mouse') hover(i); }}
          onClick={() => select(i)} />;
      })}
    </svg>
    <div aria-hidden="true">
      {current?.mood != null && <Face mood={current.mood} />}
      <strong>{current ? percent(current.count, total) : total}</strong>
      <span>{current ? current.count + ' af ' + total : total === 1 ? 'vurdering' : 'vurderinger'}</span>
    </div>
  </div>;
}

type Sort = 'order' | 'high' | 'low';
export function RatingOverview({ id, rows }: { id: string; rows: ScaleRow[] }) {
  const [section, setSection] = useDraft('scope/' + id, '');
  const [compareSections, setCompareSections] = useDraft('compareSections/' + id, true);
  const [sort, setSort] = useDraft<Sort>('sort/' + id, 'low');
  const [expanded, setExpanded] = useDraft<string | null>('expanded/' + id, null);
  const [all, setAll] = useDraft('all/' + id, false);
  const [selected, setSelected] = useState<number | null>(null);
  const [hovered, setHovered] = useState<number | null>(null);
  const sections = new Map(rows.filter(r => r.sectionId).map(r => [r.sectionId, r.sectionTitle]));
  const canCompare = useMemo(() => sections.size > 1 && !rows.some(r => !r.sectionId) &&
    distributionFor(rows).same, [rows, sections.size]);
  const scope = sections.has(section) ? section : '';
  const grouped = canCompare && compareSections && !scope;
  const shown = useMemo(() => scope ? rows.filter(r => r.sectionId === scope) :
    grouped ? sectionRows(rows) : rows, [rows, scope, grouped]);
  const chart = useMemo(() => distributionFor(shown), [shown]);
  const moods = agreementScale(chart.labels);
  const data = chart.labels.map((label, i) => ({
    label, count: chart.totals[i], color: segmentColor(i, chart.labels.length, moods), mood: moods?.[i],
  }));
  const highlight = selected ?? hovered;
  const active = highlight != null && data[highlight] ? highlight : null;
  function changeScope(next: string, compare = !next) {
    setSection(next);
    setCompareSections(compare);
    setSelected(null);
    setHovered(null);
    setAll(false);
    setExpanded(null);
  }
  const select = (i: number) => { setHovered(null); setSelected(selected === i ? null : i); };
  const sorted = useMemo(() => sort === 'order' ? shown : [...shown].sort((a, b) =>
    (sort === 'high' ? -1 : 1) * (score(a) - score(b))), [sort, shown]);
  const label = chart.same ? shown[0].scaleMin + '–' + shown[0].scaleMax : 'Flere skalaer';
  return <section className="r-ratings results-card" aria-label="Vurderinger" onKeyDown={e => {
    if (e.key === 'Escape') { setSelected(null); setHovered(null); }
  }}>
    <div className="r-tools">
      <h2>Vurderinger <small>{label}</small></h2>
      <div>
        {sections.size > 1 && <select aria-label="Afsnit i vurderinger" value={grouped ? 'all' : scope || 'items'}
          onChange={event => {
            const next = event.target.value;
            changeScope(next === 'all' || next === 'items' ? '' : next, next === 'all');
          }}>
          {canCompare && <option value="all">Sammenlign afsnit</option>}
          <option value="items">Alle udsagn</option>
          {[...sections].map(([key, title]) => <option key={key} value={key}>{title}</option>)}
        </select>}
        <select aria-label="Sortér udsagn" value={sort} onChange={e => setSort(e.target.value as Sort)}>
          <option value="low">Lavest først</option>
          <option value="high">Højest først</option>
          <option value="order">Spørgerækkefølge</option>
        </select>
      </div>
    </div>
    <div className="r-charts">
      <div>
        <div className="r-composition">
          <Donut data={data} active={active} hover={setHovered} select={select} />
          <div className="r-legend" role="group" aria-label="Fremhæv en svarmulighed">
            {data.map(({ label, count, color, mood }, i) =>
              <button type="button" key={i} aria-pressed={selected === i} className={active === i ? 'is-lit' : ''}
                style={{ '--face': color } as CSSProperties} onClick={() => select(i)} onPointerEnter={e => { if (e.pointerType === 'mouse') setHovered(i); }}
                onPointerLeave={() => setHovered(null)}>
                <span className="r-dot" style={{ backgroundColor: color }} />
                {mood != null && <Face mood={mood} />}
                <span className="r-legend-label">{label}</span>
                <span>{count}</span><b>{percent(count, chart.total)}</b>
              </button>)}
          </div>
        </div>
      </div>
      <div className="r-ranking">
        {scope && <button type="button" className="r-more" onClick={() => changeScope('')}>
          ← {canCompare ? 'Sammenlign afsnit' : 'Alle udsagn'}
        </button>}
        <div className="r-columns">
          <span>{active != null ? <b className="r-pick">{data[active].label}</b> :
            shown.length + (grouped ? ' afsnit' : ' udsagn')}</span>
          <span title="Antal vurderinger">{active == null ? 'Antal' : 'Andel'}</span>
          <span title="Gennemsnit pr. udsagn">Gns.</span>
        </div>
        {(all ? sorted : sorted.slice(0, 5)).map(row => {
          const counts = chart.parts.get(row.key)!;
          const open = expanded === row.key;
          return <div className="r-line" key={row.key}>
            <button type="button" className="r-statement" aria-expanded={grouped ? undefined : open}
              onClick={() => grouped ? changeScope(row.sectionId) : setExpanded(open ? null : row.key)}>
              <span className="r-prompt">
                {!grouped && !scope && sections.size > 1 && <small>{row.sectionTitle}</small>}
                {row.rowText}
              </span>
              <span className="r-count">{active == null ? row.answerCount : percent(counts[active], row.answerCount)}</span>
              <strong>{formatAverage(row.average)}{!chart.same && <small>{row.scaleMin}–{row.scaleMax}</small>}</strong>
              <ResultIcon name={grouped ? 'next' : 'down'} />
              <span className="r-stack" aria-hidden="true">
                {counts.map((count, i) => count > 0 && <span key={i}
                  title={data[i].label + ' · ' + count + ' af ' + row.answerCount + ' (' + percent(count, row.answerCount) + ')'}
                  className={active != null && active !== i ? 'r-muted' : ''}
                  style={{ width: count * 100 / row.answerCount + '%', backgroundColor: data[i].color }} />)}
              </span>
            </button>
            {open && !grouped && <div className="r-breakdown">
              <small>{row.questionText !== row.rowText && row.questionText + ' · '}{row.answerCount} svar</small>
              <ScaleBars row={row} />
            </div>}
          </div>;
        })}
        {shown.length > 5 && <button type="button" className="r-more" onClick={() => setAll(!all)}>
          {all ? 'Vis færre' : 'Vis alle ' + sorted.length + (grouped ? ' afsnit' : ' udsagn')}<ResultIcon name="down" />
        </button>}
      </div>
    </div>
  </section>;
}
