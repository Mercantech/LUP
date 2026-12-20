import { useId } from 'react';
import { changeOperator, choiceLabels, comparisons, scaleSteps, selectRow } from '../lib/branchRules';
import type { DraftQuestion } from '../lib/draftQuestions';
import { formatScaleAnswer } from '../lib/scale';
import type { VisibilityCondition as Rule, VisibilityOp } from '../lib/visibility';

export function AnswerFields({ question, rule, update, inlineRows }: {
  question: DraftQuestion; rule: Rule; update: (rule: Rule) => void; inlineRows?: boolean;
}) {
  const name = useId();
  const choice = ['YES_NO', 'SINGLE_CHOICE', 'MULTI_CHOICE'].includes(question.type);
  const multiple = question.type === 'MULTI_CHOICE';
  const scale = question.type === 'SCALE';
  const matrix = question.matrixItems ?? [];
  const anyRow = rule.op.startsWith('scaleAnyRow') || (!rule.op.startsWith('scale') && matrix.length > 1);
  const options = choiceLabels(question);
  const indexes = rule.choiceIndexes ?? [];
  const exact = rule.op === 'choiceEquals';
  const isRating = scale && rule.op.startsWith('scale');
  const isChoice = choice && rule.op.startsWith('choice');
  return <>
    {isRating && !inlineRows && (matrix.length > 1 || (rule.matrixItemIndex ?? 0) > 0) && <label>Udsagn
      <select value={anyRow ? -1 : rule.matrixItemIndex ?? ''} onChange={e => update(selectRow(rule, Number(e.target.value)))}>
        <option value="" disabled>Vælg udsagn</option>
        <option value={-1}>Mindst ét af udsagnene</option>
        {matrix.map((label, i) => <option value={i} key={i}>{label.trim() || 'Udsagn ' + (i + 1)}</option>)}
      </select>
    </label>}
    <div className="br-pair">
      <label>{isRating ? 'Vurdering' : 'Betingelse'}
        <select value={rule.op} onChange={e => update(changeOperator(question, rule, e.target.value as VisibilityOp))}>
          {choice && <>
            <option value="choiceEquals">{multiple ? 'Kun dette svar' : 'Er lig med'}</option>
            {(!multiple || rule.op === 'choiceIn') && <option value="choiceIn">Et af disse svar</option>}
            {(multiple || rule.op === 'choiceIncludesAny') && <option value="choiceIncludesAny">Mindst ét af disse svar</option>}
            {(multiple || rule.op === 'choiceIncludesAll') && <option value="choiceIncludesAll">Alle disse svar</option>}
          </>}
          {scale && comparisons.map(([one, any, text]) => {
            const op = anyRow ? any : one;
            return op && <option key={op} value={op}>{text}</option>;
          })}
          <option value="answered">Er besvaret</option>
          <option value="empty">Er ubesvaret</option>
        </select>
      </label>
      {isRating && <label>Skalatrin
        <select value={rule.scaleValue ?? ''} onChange={e => update({ ...rule, scaleValue: Number(e.target.value) })}>
          <option value="" disabled>Vælg trin</option>
          {scaleSteps(question).map(value => <option key={value} value={value}>
            {formatScaleAnswer(value, question.scaleMin, question.scaleLabels)}
          </option>)}
        </select>
      </label>}
      {isChoice && exact && <label>Svar
        <select value={indexes[0] ?? ''} onChange={e => update({ ...rule, choiceIndexes: [Number(e.target.value)] })}>
          <option value="" disabled>Vælg svar</option>
          {options.map((text, i) => <option key={i} value={i}>{text.trim() || 'Valg ' + (i + 1)}</option>)}
        </select>
      </label>}
    </div>
    {isChoice && !exact && <fieldset className="br-options">
      <legend>Vælg svar</legend>
      {options.map((option, i) => <label key={i}>
        <input type="checkbox" name={name} checked={indexes.includes(i)} onChange={e => {
          const valid = indexes.filter(index => options[index]?.trim());
          const choiceIndexes = e.target.checked ? [...valid, i] : valid.filter(index => index !== i);
          update({ ...rule, choiceIndexes });
        }} />{option.trim() || 'Valg ' + (i + 1)}
      </label>)}
    </fieldset>}
    {rule.op === 'empty' && <small>Gælder også, hvis spørgsmålet var skjult for eleven.</small>}
  </>;
}
