import { agreementScale } from '../../eval/Artwork';
import { formatAverage } from '../lib/insights';
import { percent, scaleSteps, type SummaryQuestion } from '../lib/resultData';
import { ScaleBars, segmentColor } from './RatingOverview';
import { ResultIcon } from './ResultIcon';

// Keep a shared centre line for comparison. An odd scale splits the
// middle category equally between the two halves, including on mobile.
export function DivergingScaleChart({ question: q }: { question: SummaryQuestion }) {
  const scale = { scaleMin: q.scaleMin ?? 1, scaleMax: q.scaleMax ?? 4, scaleLabels: q.scaleLabels };
  const values = scaleSteps(scale);
  const mid = (scale.scaleMin + scale.scaleMax) / 2;
  const moods = agreementScale(values.map(v => v.label));
  const rows = q.rows?.length ? q.rows : [{ ...q, index: 0 }];
  const steps = values.map((value, i) => ({ ...value, color: segmentColor(i, values.length, moods) }));
  return <div className="r-compare">
    {steps.length <= 11 && <div className="r-key">
      {steps.map(s => <span key={s.value}><i className="r-dot" style={{ backgroundColor: s.color }} />{s.label}</span>)}
    </div>}
    {rows.map(row => {
      const distribution = row.distribution ?? {};
      return <details key={row.index} open={rows.length === 1}>
        <summary>
          <span>{row.text === q.text ? 'Fordeling' : row.text}
            <small>{row.answerCount} svar{row.average != null && ' · Gns. ' + formatAverage({ average: row.average, scaleMax: scale.scaleMax }) + '/10'}</small>
          </span>
          <span className="r-axis" aria-hidden="true">
            {[-1, 1].map(side => <span key={side}>{steps.filter(s => (s.value - mid) * side >= 0).map(s => {
              const count = distribution[s.value] ?? 0;
              if (!count) return null;
              return <i key={s.value} title={s.label + ' · ' + count + ' svar (' + percent(count, row.answerCount) + ')'}
                style={{ backgroundColor: s.color, width: count * (s.value === mid ? 50 : 100) / row.answerCount + '%' }} />;
            })}</span>)}
          </span>
          <ResultIcon name="down" />
        </summary>
        <ScaleBars row={{ ...scale, distribution, answerCount: row.answerCount }} />
      </details>;
    })}
  </div>;
}
