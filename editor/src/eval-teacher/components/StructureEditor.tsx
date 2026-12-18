import { useRef, useState, useEffect } from 'react';
import { BranchDialog } from './BranchingFlowEditor';
import { describe } from './TemplateQuestions';
import { QuestionFields } from './QuestionFields';
import { ResultIcon as Icon } from './ResultIcon';
import type { QuestionType } from '../lib/api';
import { createDraftQuestion, type DraftQuestion, type DraftSection } from '../lib/draftQuestions';
import { questionTypeLabel } from '../lib/questionTypes';
import { conditionsFromShowWhen, type ShowWhen } from '../lib/visibility';
import { invalidOrder, removeAnswer } from '../lib/builderRules';

const types = {
  SCALE: ['scale', 'Vurdér et eller flere udsagn'],
  YES_NO: ['binary', 'Et hurtigt ja eller nej'],
  SINGLE_CHOICE: ['single', 'Vælg ét svar fra en liste'],
  MULTI_CHOICE: ['multi', 'Vælg flere svar fra en liste'],
  TEXT: ['text', 'Svar med egne ord'],
} as const;

export type Position = {section?: string; question?: string};
export function locate(sections: DraftSection[], key: string): Position {
  const section = sections.find(s => s.key === key || s.questions.some(q => q.key === key));
  return {section: section?.key, question: section?.key === key ? '' : key};
}

export function focusItem(key: string) {
  requestAnimationFrame(() => {
    const node = document.getElementById('builder-' + key);
    if (!node) return;
    const input = node.querySelector<HTMLInputElement | HTMLTextAreaElement>('.prompt-input, .section-name');
    input?.focus({preventScroll:true});
    node.scrollIntoView({block: 'nearest'});
    if (input && input.getBoundingClientRect().top < 150) node.scrollIntoView({block: 'start'});
  });
}

function TypePicker({choose}: {choose: (type: QuestionType) => void}) {
  return <div className="type-picker">
    {(Object.keys(types) as QuestionType[]).map(t => <button key={t} data-type={t} onClick={() => choose(t)}>
      <span className="type-symbol"><Icon name={types[t][0]} /></span>
      <span><strong>{questionTypeLabel(t)}</strong><small>{types[t][1]}</small></span>
      <Icon name="plus" />
    </button>)}
  </div>;
}

function PickDialog({follow, choose, dismiss}: {follow: boolean; choose: (t: QuestionType) => void; dismiss: () => void}) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const el = ref.current!;
    el.showModal();
    return () => el.close();
  }, []);
  return <dialog ref={ref} className="builder-dialog" aria-labelledby="pick-title" onCancel={dismiss}>
    <div className="builder-flex"><h2 id="pick-title">{follow ? 'Tilføj opfølgende spørgsmål' : 'Tilføj spørgsmål'}</h2>
      <button className="builder-tool" aria-label="Luk" onClick={dismiss}><Icon name="close" /></button>
    </div>
    <TypePicker choose={choose} />
  </dialog>;
}

type Props = {
  sections: DraftSection[];
  onChange: (sections: DraftSection[]) => void;
  position: Position;
  select: (position: Position) => void;
  locked: boolean;
  warn: (text: string) => void;
};

type BranchRequest = {sourceKey?: string; targetKey?: string; staged?: DraftSection[]};

export function StructureEditor({sections, onChange, position, select, locked, warn}: Props) {
  const [dialog, setDialog] = useState<BranchRequest>();
  const [picker, setPicker] = useState<{follow?: DraftQuestion}>();
  const selected = sections.find(s => s.key === position.section) ?? sections[0];
  const index = sections.indexOf(selected);
  const items = selected.questions;
  const open = position.question === '' ? undefined : items.find(q => q.key === position.question) ?? items[0];
  const questions = sections.flatMap(s => s.questions);
  const hasPrevious = sections.slice(0, index).some(s => s.questions.length);

  function patch(changes: Partial<DraftSection>) {
    return sections.map(s => s === selected ? {...s, ...changes} : s);
  }

  function goTo(section: DraftSection, editName = false) {
    select({section: section.key});
    requestAnimationFrame(() => {
      const node = document.getElementById('builder-' + section.key);
      node?.scrollIntoView({block: 'start'});
      if (editName) node?.querySelector<HTMLInputElement>('.section-name')?.select();
    });
  }

  function addSection() {
    const section = {key: crypto.randomUUID(), title: 'Afsnit ' + (sections.length + 1), questions: []};
    onChange([...sections, section]);
    goTo(section, true);
  }

  function remove(q?: DraftQuestion) {
    const next = q ? patch({questions: items.filter(item => item !== q)}) : sections.filter(s => s !== selected);
    if (invalidOrder(next)) {
      warn('En forgrening afhænger af det, du vil slette. Ret først betingelsen under Forgreninger.');
      return;
    }
    const label = q ? q.text.trim() || 'spørgsmålet' : selected.title + ' og alle spørgsmål i afsnittet';
    if ((q?.text.trim() || !q && items.length) && !window.confirm('Slet “' + label + '”?')) return;
    onChange(next);
    if (!q) goTo(next[Math.min(index, next.length - 1)]);
    else if (q === open) select({section: selected.key, question: next[index].questions[Math.min(items.indexOf(q), items.length - 2)]?.key});
  }

  function move(q: DraftQuestion, direction: number) {
    const next = [...items];
    const i = items.indexOf(q);
    next.splice(i, 1);
    next.splice(i + direction, 0, q);
    const changed = patch({questions: next});
    if (invalidOrder(changed)) return warn('Et opfølgende spørgsmål skal stå efter det svar, som det afhænger af.');
    onChange(changed);
    focusItem(q.key);
  }

  function insert(type: QuestionType, after?: DraftQuestion, duplicate = false) {
    setPicker(undefined);
    const fresh = createDraftQuestion(type);
    const q = duplicate && after ? {...after, key: fresh.key, stableKey: fresh.key} : fresh;
    const next = [...items];
    next.splice(after ? items.indexOf(after) + 1 : items.length, 0, q);
    const staged = patch({questions: next});
    if (after && !duplicate) {
      setDialog({sourceKey: after.key, targetKey: q.key, staged});
      return;
    }
    onChange(staged);
    select({section: selected.key, question: q.key});
    focusItem(q.key);
  }

  function condition(key: string, value?: ShowWhen | null) {
    const rules = conditionsFromShowWhen(value);
    if (!rules.length) return null;
    const line = rules.map(c => describe(c, questions.find(q => q.key === c.sourceKey))).join(' eller ');
    return <button className="builder-condition" disabled={locked} onClick={() => setDialog({targetKey: key})}>
      <Icon name="branch" /><span>Vises kun, når {line}.</span>{!locked && <Icon name="edit" />}
    </button>;
  }

  function follow(q: DraftQuestion) {
    if (!q.text.trim() || q.choiceOptions?.some(s => !s.trim()) || q.matrixItems?.some(s => !s.trim())) {
      warn('Udfyld spørgsmålet og dets svarmuligheder, før du tilføjer en opfølgning.');
      focusItem(q.key);
      return;
    }
    setPicker({follow:q});
  }

  return <div className="builder-grid">
    <aside className="builder-sidebar">
      {!locked && <div className="panel builder-palette">
        <h2>Tilføj spørgsmål</h2>
        <TypePicker choose={t => insert(t)} />
      </div>}
      <nav className="panel section-nav" aria-label="Afsnit">
        <div className="builder-flex"><h2>Afsnit</h2>
          {!locked && <button className="builder-link" onClick={addSection}><Icon name="plus" />Nyt afsnit</button>}
        </div>
        <div>{sections.map((s, i) => <button key={s.key} aria-current={s === selected ? 'step' : undefined}
          onClick={() => goTo(s)}>
          <span>{i + 1}</span><strong>{s.title || 'Uden navn'}</strong>
          {s.showWhen && <Icon name="branch" />}<small>{s.questions.length}</small>
        </button>)}</div>
      </nav>
      <div className="mobile-tools">
        <select aria-label="Skift afsnit" value={selected.key} onChange={e => goTo(sections.find(s => s.key === e.target.value)!)}>
          {sections.map((s, i) => <option key={s.key} value={s.key}>{i + 1}. {s.title || 'Uden navn'}</option>)}
        </select>
        {!locked && <button className="btn ghost" onClick={() => setPicker({})}><Icon name="plus" />Tilføj spørgsmål</button>}
      </div>
    </aside>
    <div className="section-work">
      <div className="section-heading panel" id={'builder-' + selected.key}>
        <div className="builder-flex">
          <label htmlFor="active-section">Afsnit {index + 1} af {sections.length}{!locked && <Icon name="edit" />}</label>
          {!locked && <div>
            {hasPrevious && !selected.showWhen && <button className="builder-link" onClick={() => setDialog({targetKey: selected.key})}><Icon name="branch" />Vis afsnit hvis…</button>}
            {sections.length > 1 && <button className="builder-tool remove" title="Slet afsnit" aria-label="Slet afsnit" onClick={() => remove()}><Icon name="trash" /></button>}
          </div>}
        </div>
        <input id="active-section" aria-label="Afsnitsnavn" placeholder="Giv afsnittet et navn" className="section-name"
          readOnly={locked} value={selected.title} onChange={e => onChange(patch({title:e.target.value}))} />
        {condition(selected.key, selected.showWhen)}
      </div>
      {!items.length && !locked && <div className="panel builder-empty">
        <img src="/images/characters/lupp/reactions/idea.webp" alt="" width="90" height="90" />
        <h2>Hvad vil du spørge om?</h2>
        <p>Vælg en spørgsmålstype. Du kan tilføje en opfølgning, når du har skrevet spørgsmålet.</p>
        <TypePicker choose={t => insert(t)} />
      </div>}
      {items.map((q, i) => {
        const expanded = open === q;
        const earlier = hasPrevious || i > 0;
        const number = (index + 1) + '.' + (i + 1);
        function update(changes: Partial<DraftQuestion>) {
          onChange(patch({questions: items.map(item => item === q ? {...q, ...changes} : item)}));
        }
        return <article className={'panel builder-question' + (expanded ? ' expanded' : '')} data-type={q.type}
          id={'builder-' + q.key} key={q.key}>
          <div className="question-heading">
            <button type="button" className="question-toggle" aria-expanded={expanded}
              onClick={() => select({section:selected.key, question: expanded ? '' : q.key})}>
              <span className="type-symbol"><Icon name={types[q.type][0]} /></span>
              <span><small>{number} · {questionTypeLabel(q.type)}{!expanded && !q.required && ' · Valgfrit'}</small>
                {!expanded && <strong>{q.text || 'Skriv spørgsmålet'}</strong>}
              </span><Icon name="down" />
            </button>
            {expanded && !locked && <div className="question-tools">
              <button className="builder-tool" disabled={!i} aria-label="Flyt op" title="Flyt op" onClick={() => move(q, -1)}><Icon name="up" /></button>
              <button className="builder-tool" disabled={i === items.length - 1} aria-label="Flyt ned" title="Flyt ned" onClick={() => move(q, 1)}><Icon name="lower" /></button>
              <button className="builder-tool" aria-label="Duplikér spørgsmål" title="Duplikér spørgsmål" onClick={() => insert(q.type, q, true)}><Icon name="sheets" /></button>
              <button className="builder-tool remove" aria-label="Slet spørgsmål" title="Slet spørgsmål" onClick={() => remove(q)}><Icon name="trash" /></button>
            </div>}
          </div>
          {condition(q.key, q.showWhen)}
          {expanded && <>
            <fieldset disabled={locked}>
              <QuestionFields question={q} update={update} remove={n => {
                try { onChange(removeAnswer(sections, q, n)); }
                catch (e) { if (e instanceof Error) warn(e.message); }
              }} />
            </fieldset>
            {!locked && <footer className="builder-flex question-footer">
              <label><input type="checkbox" checked={q.required ?? true} onChange={e => update({required:e.target.checked})} />Obligatorisk</label>
              <div>
                {earlier && !q.showWhen && <button className="builder-link" onClick={() => setDialog({targetKey:q.key})}><Icon name="branch" />Vis kun hvis…</button>}
                <button className="builder-link follow-up" onClick={() => follow(q)}><Icon name="branch" />Tilføj opfølgning</button>
              </div>
            </footer>}
          </>}
        </article>;
      })}
      <div className="builder-flex section-end">
        {!locked && !!items.length && <button className="btn ghost" onClick={() => setPicker({})}><Icon name="plus" />Tilføj spørgsmål</button>}
        {index + 1 < sections.length
          ? <><button className="builder-link" onClick={() => goTo(sections[index + 1])}>Næste afsnit<Icon name="arrow" /></button>
              {!locked && <button className="builder-link mobile-add-section" onClick={addSection}><Icon name="plus" />Nyt afsnit</button>}</>
          : !locked && <button className="builder-link" onClick={addSection}><Icon name="plus" />Nyt afsnit</button>}
      </div>
    </div>
    {picker && !locked && <PickDialog follow={!!picker.follow} dismiss={() => setPicker(undefined)} choose={type => insert(type, picker.follow)} />}
    {dialog && !locked && <BranchDialog sourceKey={dialog.sourceKey} targetKey={dialog.targetKey} sections={dialog.staged ?? sections}
      onClose={() => setDialog(undefined)} onChange={next => {
        onChange(next);
        if (dialog.staged && dialog.targetKey) {
          select(locate(next, dialog.targetKey));
          focusItem(dialog.targetKey);
        }
      }} />}
  </div>;
}
