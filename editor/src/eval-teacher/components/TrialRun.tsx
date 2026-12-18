import { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { Icon } from '../../eval/Artwork';
import { Question, promptFor } from '../../eval/Question';
import { answerLabel, isAnswered, setStepAnswer, stepsFor } from '../../eval/steps';
import { retainVisibleAnswers, visibleSections, type Answer, type Answers, type Evaluation } from '../../eval/survey';
import type { DraftSection } from '../lib/draftQuestions';
import '../trial.css';

// Keep unfinished options and matrix rows in place so their branch indexes
// still work while the teacher tries a draft. Only the preview gets placeholders.
function preview(sections: DraftSection[], title: string): Evaluation {
  return {
    id: 'trial', title: title.trim() || 'Evaluering uden titel', classLabel: '', code: '', open: true, status: 'OPEN',
    sections: sections.map((section, s) => ({
      id: section.key, stableKey: section.key, title: section.title.trim() || 'Afsnit ' + (s + 1),
      order: s, showWhen: section.showWhen,
      questions: section.questions.map((q, i) => {
        const min = q.scaleMin ?? 1, max = q.scaleMax ?? 5;
        const valid = Number.isSafeInteger(min) && Number.isSafeInteger(max) && max > min && max - min <= 100;
        const options = q.choiceOptions?.length ? q.choiceOptions : ['', ''];
        return {
          id: 'trial-' + s + '-' + i, sectionId: section.key, stableKey: q.stableKey || q.key, order: i,
          type: q.type, text: q.text.trim() || 'Spørgsmål uden tekst', required: q.required ?? true, showWhen: q.showWhen,
          scaleMin: valid ? min : 1, scaleMax: valid ? max : 5, scaleLabels: q.scaleLabels ?? [],
          matrixItems: (q.matrixItems ?? []).map((item, n) => item.trim() || 'Udsagn ' + (n + 1)),
          choiceOptions: q.type === 'YES_NO' ? ['Ja', 'Nej'] : options.map((item, n) => item.trim() || 'Svarmulighed ' + (n + 1)),
        };
      }),
    })),
  };
}

export function TrialRun({ sections, title }: { sections: DraftSection[]; title: string }) {
  const evaluation = useMemo(() => preview(sections, title), [sections, title]);
  // Use the pupil's row expansion for the full outline and the conditional path alike.
  const outline = useMemo(() => evaluation.sections.map(section => ({
    section,
    steps: stepsFor({ ...evaluation, sections: [{
      ...section, showWhen: null, questions: section.questions.map(q => ({ ...q, showWhen: null })),
    }] }, {}),
  })), [evaluation]);
  const [answers, setAnswers] = useState<Answers>({});
  const [current, setCurrent] = useState<string>();
  const steps = stepsFor(evaluation, answers);
  const visible = new Set(steps.map(s => s.key));
  const hidden = outline.reduce((n, group) => n + group.steps.length, 0) - steps.length;
  const done = current === 'done';
  const index = done ? steps.length : Math.max(0, steps.findIndex(s => s.key === current));
  const step = steps[index];
  const answered = step && isAnswered(step, answers);
  const tracker = useRef<HTMLDivElement>(null);
  const route = useRef<HTMLDivElement>(null);

  useLayoutEffect(() => {
    if (current === undefined) return;
    tracker.current?.focus({ preventScroll: true });
    tracker.current?.scrollIntoView({ block: 'nearest' });
    // Scroll a long outline independently of the question pane.
    const list = route.current;
    const active = list?.querySelector<HTMLElement>('[aria-current="step"]');
    if (!list || !active) return;
    const bottom = active.offsetTop + active.offsetHeight;
    if (active.offsetTop < list.scrollTop) list.scrollTop = active.offsetTop;
    if (bottom > list.scrollTop + list.clientHeight) list.scrollTop = bottom - list.clientHeight;
  }, [current]);

  function change(value: Answer) {
    const next = setStepAnswer(step, answers, value);
    setAnswers(retainVisibleAnswers(visibleSections(evaluation, next), next));
  }

  function restart() {
    setAnswers({});
    setCurrent('first');
    route.current?.scrollTo(0, 0);
  }

  return <section className="trial-run" aria-label="Afprøv evaluering">
    <div className="trial-sheet">
      <div className="trial-intro">
        <img src="/images/characters/lupp/reactions/feedback.webp" alt="" width="68" height="68" />
        <div>
          <h2>{evaluation.title}</h2>
          <p>Prøvesvar gemmes ikke.</p>
        </div>
        <button type="button" className="trial-restart" onClick={restart}><Icon name="undo" />Start forfra</button>
      </div>
      <div className="trial-tracker" ref={tracker} tabIndex={-1} role="group"
        aria-label={step ? step.section.title + '. ' + promptFor(step) : 'Afprøvning'}>
        {step && <>
          <div><strong>{step.section.title}</strong><span>Spørgsmål {index + 1} af {steps.length}</span></div>
          <div className="trial-meter"><span style={{ width: (index + 1) / steps.length * 100 + '%' }} /></div>
        </>}
      </div>
      {step
        ? <Question key={step.key} step={step} answers={answers} error="" onAnswer={change} />
        : <div className="trial-empty" role="status">
          {done ? <><h3>Afprøvningen er slut</h3><p>Du kan rette dine prøvesvar i oversigten eller starte forfra.</p></>
            : hidden ? <><h3>Alle spørgsmål er skjult</h3><p>Tjek betingelserne for det første spørgsmål.</p></>
            : <><h3>Ingen spørgsmål endnu</h3><p>Tilføj et spørgsmål for at afprøve evalueringen.</p></>}
        </div>}
      {steps.length > 0 && <div className="trial-controls">
        <button type="button" className="btn ghost trial-back" disabled={!index}
          onClick={() => setCurrent(steps[index - 1].key)}><Icon name="back" />Tilbage</button>
        {answered && step.question.required && <button type="button" className="trial-clear" onClick={() => change({})}>Ryd svar</button>}
        {step ? <button type="button" className="btn trial-next" onClick={() => setCurrent(steps[index + 1]?.key ?? 'done')}>
          {!answered ? 'Spring over' : index === steps.length - 1 ? 'Afslut' : 'Næste'}<Icon name="arrow" />
        </button> : <button type="button" className="btn" onClick={restart}>Prøv igen<Icon name="undo" /></button>}
      </div>}
    </div>

    <aside className="trial-route" aria-label="Spørgsmål i afprøvningen">
      <div className="trial-count">
        <h3>Elevens vej</h3>
        <span role="status">{steps.length} {steps.length === 1 ? 'synligt' : 'synlige'} · {hidden} {hidden === 1 ? 'skjult' : 'skjulte'}</span>
      </div>
      <div className="trial-list" ref={route}>
        {outline.map(({ section, steps: items }) => {
          const closed = !items.some(item => visible.has(item.key));
          return <div key={section.id} className="trial-section">
            <h4>{section.title}{closed && <span>{items.length ? 'Skjult' : 'Tomt'}</span>}</h4>
            {items.map(item => {
              const shown = visible.has(item.key);
              const label = answerLabel(item, answers);
              return <button type="button" className="trial-jump" key={item.key}
                aria-current={step?.key === item.key ? 'step' : undefined}
                disabled={!shown} onClick={() => setCurrent(item.key)}>
                <span className="trial-point">{label && <Icon name="tick" />}</span>
                <span>{promptFor(item)}{label && <small>{label}</small>}</span>
                {!shown && !closed && <small>Skjult</small>}
              </button>;
            })}
          </div>;
        })}
      </div>
    </aside>
  </section>;
}
