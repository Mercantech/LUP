import { useState } from 'react';
import { agreementScale, Face } from '../../eval/Artwork';
import type { DraftQuestion } from '../lib/draftQuestions';
import { DEFAULT_LIKERT_4, DEFAULT_LIKERT_5, resizeScaleLabels, scaleValues } from '../lib/scale';
import { ResultIcon as Icon } from './ResultIcon';

type Props = {
  question: DraftQuestion;
  update: (patch: Partial<DraftQuestion>) => void;
  remove: (index: number) => void;
};

function AnswerList({question: q, update, remove}: Props) {
  const scale = q.type === 'SCALE';
  const field = scale ? 'matrixItems' : 'choiceOptions';
  const rows = q[field] ?? [];
  const name = scale ? 'Udsagn' : 'Svarmulighed';
  function add() {
    update({ [field]: [...rows, ''] });
    requestAnimationFrame(() => document.getElementById(q.key + '-answer-' + rows.length)?.focus());
  }
  return <div className="answer-list">
    <strong>{scale ? 'Udsagn' : 'Svarmuligheder'}</strong>
    {rows.map((row, i) => <div key={i}>
      <span>{scale ? i + 1 : <Icon name={q.type === 'MULTI_CHOICE' ? 'multi' : 'single'} />}</span>
      <textarea rows={1} id={q.key + '-answer-' + i} value={row} placeholder={name + ' ' + (i + 1)} aria-label={name + ' ' + (i + 1)}
        onKeyDown={e => {
          if (e.key !== 'Enter' || e.nativeEvent.isComposing) return;
          e.preventDefault();
          if (i < rows.length - 1) document.getElementById(q.key + '-answer-' + (i + 1))?.focus();
          else if (row.trim()) add();
        }}
        onChange={e => update({[field]: rows.map((s, j) => i === j ? e.target.value : s)})} />
      <button className="builder-tool" disabled={rows.length <= (scale ? 1 : 2)}
        aria-label={'Fjern ' + name.toLowerCase() + ' ' + (i + 1)} onClick={() => remove(i)}><Icon name="close" /></button>
    </div>)}
    <button className="builder-link" type="button" onClick={add}><Icon name="plus" />Tilføj {name.toLowerCase()}</button>
  </div>;
}

function RangeInput({label, value, min, max, apply}: {
  label: string; value: number; min: number; max: number; apply: (next: number) => void;
}) {
  const [draft, setDraft] = useState<string>();
  const valid = draft !== '' && Number.isSafeInteger(Number(draft)) && Number(draft) >= min && Number(draft) <= max;
  return <label>{label}
    <input type="number" value={draft ?? value} min={min} max={max} aria-invalid={draft != null && !valid}
      onChange={e => setDraft(e.target.value)}
      onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur(); }}
      onBlur={() => {
        if (valid && Number(draft) !== value) apply(Number(draft));
        setDraft(undefined);
      }} />
  </label>;
}

function ScaleSettings({question: q, update}: Pick<Props, 'question' | 'update'>) {
  const min = q.scaleMin ?? 1;
  const max = q.scaleMax ?? 4;
  const labels = resizeScaleLabels(q.scaleLabels, min, max);
  const moods = agreementScale(labels);
  const incomplete = labels.some(s => s.trim()) && labels.some(s => !s.trim());
  const numeric = labels.every(s => !s.trim());
  const preset = (n: 4 | 5) => update({ scaleMin: 1, scaleMax: n, scaleLabels: [...(n === 4 ? DEFAULT_LIKERT_4 : DEFAULT_LIKERT_5)] });
  function range(a: number, b: number) {
    update({scaleMin: a, scaleMax: b, scaleLabels: scaleValues(a, b).map(n => labels[n - min] ?? '')});
  }
  return <div className="scale-settings">
    <div className="builder-flex">
      <strong>Svarskala</strong>
      <div className="step-presets">
        {([4, 5] as const).map(n => <button key={n} aria-pressed={min === 1 && moods?.length === n}
          onClick={() => preset(n)}>{n} trin</button>)}
        <button aria-pressed={numeric && min === 1 && max === 10}
          onClick={() => update({scaleMin: 1, scaleMax: 10, scaleLabels: []})}>1–10</button>
      </div>
    </div>
    <div className="scale-sample">
      {labels.map((text, i) => <span key={i} data-mood={moods?.[i]}>
        {moods && <Face mood={moods[i]} />}{text || min + i}
      </span>)}
    </div>
    <details>
      <summary>Tilpas trin og tekster{incomplete && ' · Der mangler tekst på nogle trin'}</summary>
      <div className="builder-flex">
        <RangeInput label="Fra" min={Math.max(0, max - 100)} max={max - 1} value={min} apply={n => range(n, max)} />
        <RangeInput label="Til" min={min + 1} max={min + 100} value={max} apply={n => range(min, n)} />
        <button className="builder-link" onClick={() => update({scaleLabels: []})}>Brug kun tal</button>
      </div>
      <div className="scale-labels">
        {labels.map((s, i) => <label key={min + i}>{min + i}
          <input value={s} placeholder="Tekst til trin" aria-label={'Tekst til trin ' + (min + i)}
            onChange={e => update({scaleLabels: labels.map((old, j) => j === i ? e.target.value : old)})} />
        </label>)}
      </div>
    </details>
  </div>;
}

export function QuestionFields(props: Props) {
  const {question: q, update} = props;
  return <div className="question-fields">
    <label className="field">{q.type === 'SCALE' ? 'Overskrift' : 'Spørgsmål'}
      <textarea rows={1} className="prompt-input" value={q.text} onChange={e => update({text: e.target.value})}
        placeholder={q.type === 'SCALE' ? 'Fx Hvor enig er du?' : 'Skriv dit spørgsmål her'} />
    </label>
    {(q.type === 'SCALE' || q.type === 'SINGLE_CHOICE' || q.type === 'MULTI_CHOICE') && <AnswerList {...props} />}
    {q.type === 'SCALE' && <ScaleSettings {...props} />}
    {q.type === 'YES_NO' && <div className="binary-sample"><span>Ja</span><span>Nej</span></div>}
    {q.type === 'TEXT' && <div className="text-sample">Her kan eleven skrive med egne ord …</div>}
  </div>;
}
