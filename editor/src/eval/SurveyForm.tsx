import { useEffect, useRef, useState, type FormEvent } from 'react';
import {
  buildPayload, labelForScaleValue, retainVisibleAnswers, scaleValues, validateSection, visibleSections,
  type Answer, type Answers, type Evaluation, type Question, type ValidationError,
} from './survey';
import { submitSurvey } from './requests';

type FieldProps = {
  question: Question;
  answer: Answer;
  onChange: (value: Answer) => void;
  error?: ValidationError;
};

function Scale({ question: q, answer, onChange, error }: FieldProps) {
  const min = q.scaleMin ?? 1;
  const values = scaleValues(min, q.scaleMax ?? 5);
  const matrix = q.matrixItems.length > 0;
  const rows = matrix ? q.matrixItems : [q.text];
  const labelled = q.scaleLabels.some(label => label?.trim());

  return rows.map((row, i) => {
    const value = matrix ? answer.scaleByRow?.[i] : answer.scaleValue;
    const invalid = !!error && (error.rowIndex ?? 0) === i;
    const name = `${q.id}-${i}`;
    return (
      <fieldset key={i} className="scale" id={name} aria-invalid={invalid}
        aria-describedby={invalid ? 'validation' : undefined}>
        <legend className={matrix ? '' : 'sr-only'}>{row}</legend>
        {invalid && <p id="validation" className="error" role="alert">{error.message}</p>}
        <div className={labelled ? 'ratings labelled' : 'ratings'}>
          {values.map(n => (
            <label key={n}>
              <input type="radio" name={name} checked={value === n} required={q.required}
                onChange={() => onChange(matrix ? { scaleByRow: { ...answer.scaleByRow, [i]: n } } : { scaleValue: n })} />
              <span>{labelForScaleValue(n, min, q.scaleLabels) ?? n}</span>
            </label>
          ))}
        </div>
      </fieldset>
    );
  });
}

function Field(props: FieldProps) {
  const { question: q, answer, onChange, error } = props;
  const choices = answer.choiceIndexes ?? [];
  const multiple = q.type === 'MULTI_CHOICE';
  const resettable = !q.required && (answer.scaleValue != null || answer.scaleByRow || (!multiple && choices.length > 0));

  return (
    <fieldset id={q.id} className="question" aria-invalid={!!error} aria-describedby={error ? 'validation' : undefined}>
      <legend>{q.text}{!q.required && <span className="optional"> (valgfrit)</span>}</legend>
      {q.type === 'SCALE' ? <Scale {...props} /> : q.type === 'TEXT' ? (
        <textarea value={answer.textValue ?? ''} required={q.required} aria-label={q.text} rows={4}
          placeholder="Skriv dit svar her" onChange={event => onChange({ textValue: event.target.value })} />
      ) : (
        <>
          {multiple && <p className="hint">Du kan vælge flere svar.</p>}
          <div className={q.type === 'YES_NO' ? 'options binary' : 'options'}>
            {q.choiceOptions.map((option, i) => (
              <label key={i}>
                <input type={multiple ? 'checkbox' : 'radio'} name={q.id} checked={choices.includes(i)}
                  required={q.required && !multiple} onChange={event => {
                    const indexes = !multiple ? [i] : event.target.checked ? [...choices, i] : choices.filter(n => n !== i);
                    onChange({ choiceIndexes: indexes });
                  }} />
                <span>{option}</span>
              </label>
            ))}
          </div>
        </>
      )}
      {resettable && <button className="reset" type="button" onClick={() => onChange({})}>Ryd valg</button>}
      {error && q.type !== 'SCALE' && <p id="validation" className="error" role="alert">{error.message}</p>}
    </fieldset>
  );
}

export function SurveyForm({ evaluation, onSent }: { evaluation: Evaluation; onSent: () => void }) {
  const [answers, setAnswers] = useState<Answers>({});
  const [cursor, setCursor] = useState(0);
  const [error, setError] = useState<ValidationError | null>(null);
  const [failure, setFailure] = useState('');
  const [sending, setSending] = useState(false);
  const heading = useRef<HTMLHeadingElement>(null);
  const sections = visibleSections(evaluation, answers);
  const section = sections[cursor];
  const isLast = cursor === sections.length - 1;
  const dirty = Object.keys(answers).length > 0;

  useEffect(() => {
    if (!dirty) return;
    function warn(event: BeforeUnloadEvent) {
      event.preventDefault();
      event.returnValue = true;
    }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  function change(questionId: string, value: Answer) {
    const next = { ...answers, [questionId]: value };
    setAnswers(retainVisibleAnswers(visibleSections(evaluation, next), next));
    if (error?.questionId === questionId) setError(null);
    setFailure('');
  }

  function goTo(index: number) {
    setError(null);
    setFailure('');
    setCursor(index);
    requestAnimationFrame(() => {
      heading.current?.focus({ preventScroll: true });
      window.scrollTo(0, 0);
    });
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (sending) return;
    const invalid = validateSection(section, answers);
    if (invalid) {
      setError(invalid);
      const id = invalid.rowIndex == null ? invalid.questionId : `${invalid.questionId}-${invalid.rowIndex}`;
      const field = document.getElementById(id);
      field?.querySelector<HTMLElement>('input, textarea')?.focus({ preventScroll: true });
      requestAnimationFrame(() => field?.scrollIntoView({ block: 'center' }));
      return;
    }
    if (!isLast) return goTo(cursor + 1);

    const data = buildPayload(evaluation, answers);
    if (!data.answers.length) {
      setFailure('Besvar mindst ét spørgsmål, før du sender.');
      return;
    }
    setFailure('');
    setSending(true);
    try {
      await submitSurvey(evaluation.code, data);
      onSent();
    } catch (reason) {
      setFailure(reason instanceof Error ? reason.message : 'Kunne ikke sende dit svar.');
      setSending(false);
    }
  }

  if (!section) return (
    <main className="waiting">
      <h1>Ingen spørgsmål endnu</h1>
      <p>Spørg din underviser, om evalueringen er klar.</p>
      <a className="secondary" href="/eval">Brug en anden kode</a>
    </main>
  );

  return (
    <main className="survey">
      <div className="survey-heading">
        <h1>{evaluation.title}</h1>
        <p>{evaluation.classLabel}</p>
      </div>
      <div className="progress">
        <span>Del {cursor + 1} af {sections.length}</span>
        <progress value={cursor + 1} max={sections.length} aria-label="Din fremgang" />
      </div>
      <form onSubmit={submit} noValidate autoComplete="off">
        <h2 tabIndex={-1} ref={heading}>{section.title}</h2>
        <fieldset disabled={sending}>
          {section.questions.map(q => (
            <Field key={q.id} question={q} answer={answers[q.id] ?? {}}
              onChange={value => change(q.id, value)} error={error?.questionId === q.id ? error : undefined} />
          ))}
        </fieldset>
        {failure && <p className="error" role="alert">{failure}</p>}
        <div className="actions">
          {cursor > 0
            ? <button className="secondary" type="button" disabled={sending} onClick={() => goTo(cursor - 1)}>Tilbage</button>
            : <a className="secondary" href="/eval">Skift kode</a>}
          <button type="submit" className="primary" disabled={sending}>
            {sending ? 'Sender…' : isLast ? 'Send svar' : 'Næste'}
          </button>
        </div>
      </form>
    </main>
  );
}
