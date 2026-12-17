import { useEffect, useLayoutEffect, useRef, useState, type FormEvent } from 'react';
import { Icon } from './Artwork';
import { Question, promptFor } from './Question';
import { answerLabel, isAnswered, setStepAnswer, stepsFor, validateStep, type Step } from './steps';
import { buildPayload, retainVisibleAnswers, visibleSections, type Answer, type Answers, type Evaluation } from './survey';
import { submitSurvey } from './requests';

function Review({ steps, answers, edit }: { steps: Step[]; answers: Answers; edit: (index: number) => void }) {
  return <div className="review">
    <h2>Dine svar</h2>
    <p>Vælg et spørgsmål for at rette dit svar.</p>
    <ol>
      {steps.map((step, index) => {
        const missing = !isAnswered(step, answers) && step.question.required;
        return <li key={step.key}>
          {step.section.id !== steps[index - 1]?.section.id && <h3>{step.section.title}</h3>}
          <button type="button" className="review-item" id={'review-' + index} onClick={() => edit(index)}>
            <span className="ordinal">{index + 1}</span>
            <span>
              {step.rowIndex != null && step.question.text !== promptFor(step) && <small>{step.question.text}</small>}
              {promptFor(step)}
              <strong className={missing ? 'missing' : ''}>{answerLabel(step, answers) || (missing ? 'Mangler svar' : 'Sprunget over')}</strong>
            </span>
            <Icon name="edit" />
          </button>
        </li>;
      })}
    </ol>
  </div>;
}

export function SurveyForm({ evaluation, onSent }: { evaluation: Evaluation; onSent: () => void }) {
  const [answers, setAnswers] = useState<Answers>({});
  const [index, setIndex] = useState(0);
  const [mode, setMode] = useState<'answer' | 'review' | 'edit'>('answer');
  const [direction, setDirection] = useState('forward');
  const [auto, setAuto] = useState(() => !window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [failure, setFailure] = useState('');
  const [sending, setSending] = useState(false);
  const sendingRef = useRef(false);
  const timer = useRef<number | undefined>(undefined);
  const heading = useRef<HTMLDivElement>(null);
  const beforeEdit = useRef<Answers | null>(null);
  const review = mode === 'review';
  const editing = mode === 'edit';
  const steps = stepsFor(evaluation, answers);
  const step = steps[index];
  const last = index === steps.length - 1;
  const dirty = Object.keys(answers).length > 0;
  const completed = steps.filter(s => isAnswered(s, answers)).length;
  const automatic = !editing && !last && step && ['SCALE', 'YES_NO', 'SINGLE_CHOICE'].includes(step.question.type);

  useEffect(() => {
    if (!dirty) return;
    function warn(event: BeforeUnloadEvent) {
      event.preventDefault();
      event.returnValue = true;
    }
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  function cancelAdvance() {
    window.clearTimeout(timer.current);
    timer.current = undefined;
    setPending(false);
  }

  // A tap on another option, the privacy dialog, a tab change or a keyboard
  // command should always take precedence over a delayed transition.
  useEffect(() => {
    document.addEventListener('pointerdown', cancelAdvance, true);
    document.addEventListener('keydown', cancelAdvance, true);
    document.addEventListener('visibilitychange', cancelAdvance);
    return () => {
      document.removeEventListener('pointerdown', cancelAdvance, true);
      document.removeEventListener('keydown', cancelAdvance, true);
      document.removeEventListener('visibilitychange', cancelAdvance);
      window.clearTimeout(timer.current);
    };
  }, []);

  useLayoutEffect(() => {
    if (mode === 'review' && beforeEdit.current) {
      beforeEdit.current = null;
      const item = document.getElementById('review-' + index);
      item?.focus({ preventScroll: true });
      item?.scrollIntoView({ block: 'center' });
      return;
    }
    heading.current?.focus({ preventScroll: true });
    window.scrollTo(0, 0);
  }, [mode, index]);

  function navigate(target: number, nextMode: typeof mode = 'answer') {
    cancelAdvance();
    if (nextMode === 'edit') beforeEdit.current = answers;
    setError('');
    setFailure('');
    setDirection(nextMode === 'edit' || (nextMode !== 'review' && (review || target < index)) ? 'backward' : 'forward');
    setMode(nextMode);
    setIndex(target);
  }

  function change(value: Answer, pointer = false) {
    cancelAdvance();
    const next = setStepAnswer(step, answers, value);
    const visible = retainVisibleAnswers(visibleSections(evaluation, next), next);
    setAnswers(visible);
    setError('');
    setFailure('');
    // Re-evaluate the branch before advancing. A choice can reveal a new
    // question or make this the final step. Never auto-send a response.
    if (pointer && automatic && auto && isAnswered(step, visible) && index + 1 < stepsFor(evaluation, visible).length) {
      setPending(true);
      timer.current = window.setTimeout(() => navigate(index + 1), 520);
    }
  }

  function showError(position: number, message: string) {
    if (review) navigate(position, 'edit');
    setError(message);
    requestAnimationFrame(() => {
      const field = document.getElementById(steps[position].key);
      field?.querySelector<HTMLElement>('input, textarea')?.focus({ preventScroll: true });
      field?.scrollIntoView({ block: 'center' });
    });
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    cancelAdvance();
    if (sendingRef.current) return;
    if (!review) {
      const problem = validateStep(step, answers);
      if (problem) return showError(index, problem);
      return last || editing ? navigate(index, 'review') : navigate(index + 1);
    }
    const missing = steps.findIndex(s => s.question.required && !isAnswered(s, answers));
    if (missing !== -1) return showError(missing, validateStep(steps[missing], answers));

    const data = buildPayload(evaluation, answers);
    if (!data.answers.length) {
      setFailure('Besvar mindst ét spørgsmål, før du sender.');
      return;
    }
    setFailure('');
    sendingRef.current = true;
    setSending(true);
    try {
      await submitSurvey(evaluation.code, data);
      onSent();
    } catch (reason) {
      setFailure(reason instanceof Error ? reason.message : 'Kunne ikke sende dit svar.');
      sendingRef.current = false;
      setSending(false);
    }
  }

  if (!step) return (
    <main className="waiting">
      <h1>Ingen spørgsmål endnu</h1>
      <p>Spørg din underviser, om evalueringen er klar.</p>
      <a className="secondary" href="/eval">Brug en anden kode</a>
    </main>
  );

  const optional = !step.question.required && !isAnswered(step, answers);
  const mascot = review ? 'checkpoint' : step.question.type === 'TEXT' ? 'listening' : 'feedback';
  const counter = review ? completed + ' af ' + steps.length + ' besvaret' : 'Spørgsmål ' + (index + 1) + ' af ' + steps.length;
  const nextLabel = editing ? 'Til oversigten' : last ? 'Gennemse svar' : optional ? 'Spring over' : 'Næste';

  return (
    <main className={'survey ' + (review ? 'reviewing' : '')}>
      <div className="survey-heading">
        <h1>{evaluation.title}</h1>
        {evaluation.classLabel && <span className="class-name">{evaluation.classLabel}</span>}
      </div>
      <div className="booklet">
        <form className="page" onSubmit={submit} noValidate autoComplete="off">
          <div className="mascot" key={mascot} aria-hidden="true">
            <img width="132" height="132" alt="" src={'/images/characters/lupp/reactions/' + mascot + '.webp'} />
          </div>
          <div className="tracker" ref={heading} tabIndex={-1} role="group"
            aria-label={review ? 'Gennemse dine svar' : counter + '. ' + step.section.title + '. ' + promptFor(step)}>
            <div className="step-info">
              <span className="chapter"><Icon name={review ? 'list' : 'book'} />{review ? 'Overblik' : step.section.title}</span>
              <span className="counter">{counter}</span>
            </div>
            <div className="meter" role="progressbar" aria-label="Din fremgang" aria-valuetext={counter}
              aria-valuenow={review ? completed : index + 1} aria-valuemax={steps.length}>
              <span style={{ transform: 'scaleX(' + (review ? completed : index + 1) / steps.length + ')' }} />
            </div>
          </div>

          <fieldset disabled={sending} className={'frame ' + direction} key={review ? 'review' : step.key}>
            {review
              ? <Review steps={steps} answers={answers} edit={position => navigate(position, 'edit')} />
              : <Question step={step} answers={answers} error={error} onAnswer={change} />}
          </fieldset>

          <div className="navigation">
            {failure && <p className="error" role="alert">{failure}</p>}
            <div className="actions">
              {editing
                ? <button className="plain" type="button" onClick={() => {
                    if (beforeEdit.current) setAnswers(beforeEdit.current);
                    navigate(index, 'review');
                  }}><Icon name="undo" />Fortryd</button>
                : index > 0 || review
                  ? <button className="plain" type="button" disabled={sending} onClick={() => navigate(review ? steps.length - 1 : index - 1)}>
                      <Icon name="back" />Tilbage
                    </button>
                  : <a className="plain" href="/eval"><Icon name="change" />Skift kode</a>}
              {automatic && !review && <label className="auto">
                <input type="checkbox" checked={auto} onChange={event => {
                  cancelAdvance();
                  setAuto(event.target.checked);
                }} />
                <span aria-hidden="true" />Gå automatisk videre
              </label>}
              <button key={review ? 'send' : 'advance'} type="submit"
                className={'primary' + (pending ? ' advancing' : '')} disabled={sending}>
                {review ? (sending ? 'Sender…' : 'Send svar') : nextLabel}
                <Icon name={review ? 'send' : 'arrow'} />
              </button>
            </div>
          </div>
        </form>
      </div>
    </main>
  );
}
