import { useRef } from 'react';
import { agreementScale, Face, Icon } from './Artwork';
import { labelForScaleValue, scaleValues, type Answer, type Answers } from './survey';
import { isAnswered, type Step } from './steps';

export function promptFor({ question, rowIndex }: Step) {
  return rowIndex == null ? question.text : question.matrixItems[rowIndex];
}

type Props = {
  step: Step;
  answers: Answers;
  error: string;
  onAnswer: (value: Answer, pointer?: boolean) => void;
};

function mark() {
  return <span aria-hidden="true" className="choice-mark"><Icon name="tick" /></span>;
}

export function Question({ step, answers, error, onAnswer }: Props) {
  const { question: q, rowIndex } = step;
  const answer = answers[q.id];
  const prompt = promptFor(step);
  const multiple = q.type === 'MULTI_CHOICE';
  const resettable = !q.required && isAnswered(step, answers) && !multiple && q.type !== 'TEXT';
  const scale = rowIndex == null ? answer?.scaleValue : answer?.scaleByRow?.[rowIndex];
  const choices = answer?.choiceIndexes ?? [];
  const min = q.scaleMin ?? 1;
  const values = q.type === 'SCALE' ? scaleValues(min, q.scaleMax ?? 5) : [];
  const labels = values.map(value => labelForScaleValue(value, min, q.scaleLabels) ?? String(value));
  const moods = agreementScale(labels);
  const numeric = labels.every((label, index) => label === String(values[index]));
  const pointer = useRef(false);

  return <fieldset id={step.key} aria-invalid={!!error} aria-describedby={error ? 'validation' : undefined}
    className="question" onPointerDownCapture={() => pointer.current = true}
    onKeyDownCapture={() => pointer.current = false}>
    <legend><span className="question-copy">
      {rowIndex != null && q.text !== prompt && <span className="context">{q.text}</span>}
      <span className={prompt.length > 95 ? 'prompt long' : 'prompt'}>{prompt}</span>
    </span></legend>
    {(!q.required || multiple) && <p className="hint">
      {!q.required && <span>Valgfrit</span>}
      {multiple && <span>Du kan vælge flere svar.</span>}
    </p>}
    {q.type === 'TEXT' ? (
      <textarea value={answer?.textValue ?? ''} required={q.required} aria-label={q.text} rows={4}
        placeholder="Skriv dit svar her…" onChange={event => onAnswer({ textValue: event.target.value })} />
    ) : q.type === 'SCALE' ? (
      <div className={'ratings ' + (moods ? 'faces' : numeric ? 'numeric' : 'labelled')}>
        {values.map((n, i) => <label key={n} className="choice" data-mood={moods?.[i]}>
          <input type="radio" name={step.key} checked={scale === n} required={q.required}
            onChange={() => onAnswer({ scaleValue: n }, pointer.current)} />
          {moods && <Face mood={moods[i]} />}
          <span className="choice-label">{labels[i]}</span>
          {mark()}
        </label>)}
      </div>
    ) : (
      <div className={q.type === 'YES_NO' ? 'options binary' : 'options'}>
        {q.choiceOptions.map((option, i) => <label className="choice" key={i}>
          <input type={multiple ? 'checkbox' : 'radio'} name={q.id} checked={choices.includes(i)}
            required={q.required && !multiple} onChange={event => {
              const indexes = !multiple ? [i] : event.target.checked ? [...choices, i] : choices.filter(n => n !== i);
              onAnswer({ choiceIndexes: indexes }, pointer.current);
            }} />
          {mark()}
          <span className="choice-label">{option}</span>
        </label>)}
      </div>
    )}
    {resettable && <button className="reset" type="button" onClick={() => onAnswer({})}>
      <Icon name="undo" /> Ryd valg
    </button>}
    {error && <p id="validation" className="error" role="alert">{error}</p>}
  </fieldset>;
}
