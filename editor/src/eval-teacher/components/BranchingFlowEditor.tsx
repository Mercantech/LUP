import { useId, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { branchItems, ruleProblem, sameRule, setRules, suggestedRule, type BranchItem } from '../lib/branchRules';
import type { DraftSection } from '../lib/draftQuestions';
import type { VisibilityCondition as Rule } from '../lib/visibility';
import { AnswerFields } from './AnswerFields';
import { BranchCanvas } from './BranchCanvas';
import { BranchRoute, SavedRoutes, StartPicker, type RouteDraft } from './BranchRoute';
import { ResultIcon } from './ResultIcon';
import { describe } from './TemplateQuestions';
import './branching.css';

type Props = {
  sections: DraftSection[];
  onChange: (sections: DraftSection[]) => void;
};
type Preset = { targetKey?: string; sourceKey?: string };

function ItemName({ item, followUp }: { item: BranchItem; followUp?: boolean }) {
  const title = followUp && item.question && !item.question.text.trim() ? 'Nyt opfølgende spørgsmål' : item.title;
  return <strong className="br-name"><span>{item.number}</span>{title}</strong>;
}

export function BranchDialog({ sections, onChange, onClose, targetKey, sourceKey }: Props & Preset & { onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  const title = useId();
  const items = branchItems(sections);
  const [chosen, setChosen] = useState(targetKey ?? '');
  const target = items.find(item => item.key === chosen);
  const sources = items.filter(item => item.question && item.index < (target?.index ?? items.length - 1));
  const sourceFor = (rule: Rule) => sources.find(item => item.key === rule.sourceKey);
  const adding = !targetKey || !!sourceKey;
  // A new connection must never overwrite other conditions on the destination.
  const kept = adding && target ? target.rules : [];
  const [rules, setDraft] = useState<Rule[]>(() => {
    if (!adding && target?.rules.length) return target.rules;
    const source = sourceKey ? sources.find(item => item.key === sourceKey) : targetKey ? sources.at(-1) : sources[0];
    return source?.question ? [suggestedRule(source.question)] : [];
  });
  const targets = items.filter(item => rules.every(rule => item.index > (sourceFor(rule)?.index ?? Infinity)));
  const problems = rules.map((rule, i) => ruleProblem(rule, sourceFor(rule)) ||
    ([...kept, ...rules.slice(0, i)].some(other => sameRule(rule, other)) ? 'Betingelsen findes allerede.' : ''));
  const editing = !adding && !!target?.rules.length;
  const canSave = target && targets.includes(target) && (rules.length || editing) && !problems.some(Boolean);

  useLayoutEffect(() => {
    const element = dialog.current!;
    const oldOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    element.showModal();
    return () => {
      element.close();
      document.body.style.overflow = oldOverflow;
    };
  }, []);

  function add() {
    const next = sources.find(item => !rules.some(rule => rule.sourceKey === item.key)) ?? sources[0];
    if (!next?.question) return;
    setDraft([...rules, suggestedRule(next.question)]);
    requestAnimationFrame(() => dialog.current?.querySelector<HTMLSelectElement>('.br-rule:has(+ .br-add) select.br-question')?.focus());
  }

  return <dialog ref={dialog} className="branch-dialog" aria-labelledby={title}
    onCancel={e => { e.preventDefault(); onClose(); }}>
    <header>
      <span className="br-sign"><ResultIcon name="branch" /></span>
      <h2 id={title}>{editing ? 'Redigér betingelser' : 'Ny forgrening'}</h2>
      <button type="button" className="br-icon" aria-label="Luk" onClick={onClose}><ResultIcon name="close" /></button>
    </header>
    <div className="br-scroll">
      {targetKey && target && <div className="br-destination">
        <small>{target.question ? 'Vis spørgsmålet' : 'Vis hele afsnittet'}</small>
        <ItemName item={target} followUp={!!sourceKey} />
      </div>}
      {kept.length > 0 && <div className="br-kept">
        <strong>Gælder allerede</strong>
        {kept.map((rule, i) => <p key={i}>Når {describe(rule, sourceFor(rule)?.question)}</p>)}
        <small>Den nye betingelse bliver et alternativ.</small>
      </div>}
      {rules.map((rule, i) => {
        const source = sourceFor(rule);
        const fixed = !!sourceKey && i === 0;
        const update = (next: Rule) => setDraft(rules.map((existing, j) => i === j ? next : existing));
        return <div key={i} className="br-rule">
          <div className="br-row">
            <strong>{i ? 'Eller når' : 'Når'}</strong>
            {!fixed && (editing || rules.length > 1) && <button type="button" className="br-remove"
              aria-label={'Fjern betingelse ' + (i + 1)} onClick={() => setDraft(rules.filter((_, j) => i !== j))}>
              <ResultIcon name="trash" /> Fjern
            </button>}
          </div>
          {fixed && source ? <ItemName item={source} /> : <label>Spørgsmål
            <select className="br-question" value={source?.key ?? ''} onChange={e => {
              const question = sources.find(item => item.key === e.target.value)?.question;
              if (question) update(suggestedRule(question));
            }}>
              <option value="" disabled>Vælg spørgsmål</option>
              {sources.map(item => <option key={item.key} value={item.key}>{item.number} · {item.title}</option>)}
            </select>
          </label>}
          {source?.question && <AnswerFields question={source.question} rule={rule} update={update} />}
          {problems[i] ? <p className="br-warning" role="alert">{problems[i]}</p> :
            <p className="br-preview"><ResultIcon name="check" />Når {describe(rule, source?.question)}</p>}
        </div>;
      })}
      {!rules.length && <p className="br-preview">{editing
        ? 'Alle betingelser er fjernet. Gem for at vise indholdet uden disse betingelser.'
        : sourceKey ? 'Tilføj et spørgsmål eller afsnit efter dette spørgsmål først.'
          : 'Der skal stå et spørgsmål før det indhold, du vil vise.'}</p>}
      {sources.length > 0 && (rules.length > 0 || editing) && <button type="button" className="br-add" onClick={add}>
        <ResultIcon name="plus" />{rules.length ? 'Tilføj alternativ' : 'Tilføj betingelse'}
      </button>}
      {!targetKey && rules.length > 0 && <label className="br-destination">Vis derefter
        <select value={chosen} onChange={e => setChosen(e.target.value)}>
          <option value="">Vælg et senere spørgsmål eller afsnit</option>
          {targets.map(item => <option value={item.key} key={item.key}>{item.number} · {item.title}</option>)}
        </select>
      </label>}
      {rules.length > 1 && <small>Eleven ser indholdet, når mindst én af betingelserne er opfyldt.</small>}
    </div>
    <footer>
      <button type="button" className="btn ghost" onClick={onClose}>Annuller</button>
      <button type="button" className="btn" disabled={!canSave} onClick={() => {
        if (!canSave || !target) return;
        onChange(setRules(sections, target.key, [...kept, ...rules]));
        onClose();
      }}><ResultIcon name="check" />Gem betingelser</button>
    </footer>
  </dialog>;
}

type OpenDialog = (preset: Preset) => void;

function BranchList({ items, open }: { items: BranchItem[]; open: OpenDialog }) {
  const sources = new Map(items.map(item => [item.key, item.question]));
  const targets = items.filter(item => item.rules.length);
  if (!targets.length) return <div className="br-empty">
    <span className="br-sign"><ResultIcon name="branch" /></span>
    <h3>Alle elever ser de samme spørgsmål</h3>
    <p>Med en forgrening kan du fx spørge “Hvad var svært?” til de elever, der svarer “Nej” til “Var opgaven tydelig?”</p>
  </div>;
  return <ul className="br-list">
    {targets.map(target => <li key={target.key}>
      <div>
        <small>Når</small>
        {target.rules.map((rule, i) => <p key={i}>
          {i > 0 && <span>eller</span>}{describe(rule, sources.get(rule.sourceKey))}
        </p>)}
      </div>
      <ResultIcon name="arrow" />
      <div>
        <small>{target.question ? 'Vis spørgsmål' : 'Vis hele afsnittet'}</small>
        <ItemName item={target} />
      </div>
      <button type="button" className="btn ghost" onClick={() => open({ targetKey: target.key })}
        aria-label={'Redigér betingelser for ' + target.title}><ResultIcon name="edit" />Redigér</button>
    </li>)}
  </ul>;
}

export function BranchingFlowEditor({ sections, onChange }: Props) {
  const [view, setView] = useState<'list' | 'graph' | 'canvas'>('graph');
  const [modal, open] = useState<Preset | null>(null);
  const [creating, setCreating] = useState(false);
  const [draft, setDraft] = useState<RouteDraft>();
  const area = useRef<HTMLDivElement>(null);
  const items = useMemo(() => branchItems(sections), [sections]);
  const available = items.some(item => item.question && item.index < items.length - 1);
  const count = items.reduce((total, item) => total + item.rules.length, 0);
  const building = view === 'graph' && (!count || creating);
  const source = items.find(item => item.key === draft?.rule.sourceKey);

  function showGraph(start: boolean, question?: BranchItem) {
    setView('graph');
    setCreating(start);
    setDraft(question?.question ? { rule: suggestedRule(question.question) } : undefined);
    // Keep the new step in view when the teacher picked a question far down the page.
    requestAnimationFrame(() => {
      const heading = area.current?.querySelector('h2');
      heading?.focus({ preventScroll: true });
      area.current?.scrollIntoView({ block: 'start' });
    });
  }

  return <div className="branch-editor" ref={area}>
    <div className="br-row br-tools">
      <h2 tabIndex={-1}>{view === 'canvas' ? 'Hele grafen' : building && available
        ? 'Ny forgrening' : count === 1 ? '1 betingelse' : count + ' betingelser'}</h2>
      <div className="br-switch" role="group" aria-label="Vis forgreninger som">
        <button type="button" aria-pressed={view === 'list'} onClick={() => setView('list')}><ResultIcon name="list" />Liste</button>
        <button type="button" aria-pressed={view !== 'list'} onClick={() => setView('graph')}><ResultIcon name="branch" />Graf</button>
      </div>
      {view === 'graph' && !draft && <button type="button" className="btn ghost" onClick={() => setView('canvas')}>
        <ResultIcon name="overview" />Hele grafen
      </button>}
      {building && (count > 0 || draft) && <button type="button" className="btn ghost" onClick={() => showGraph(false)}>
        Annuller
      </button>}
      {!building && view !== 'canvas' && <button type="button" className="btn" disabled={!available}
        onClick={() => creating ? setView('graph') : showGraph(true)}>
        <ResultIcon name={creating ? 'arrow' : 'plus'} />{creating ? 'Fortsæt forgrening' : 'Ny forgrening'}
      </button>}
    </div>
    {!available && <p>Tilføj et spørgsmål og derefter et spørgsmål eller afsnit, du vil vise på baggrund af svaret.</p>}
    {view === 'list' && <BranchList items={items} open={open} />}
    {view === 'canvas' && <BranchCanvas items={items} open={open} onBack={() => setView('graph')} />}
    {view === 'graph' && !building && <SavedRoutes items={items} edit={targetKey => open({ targetKey })} />}
    {building && available && (draft && source?.question
      ? <BranchRoute items={items} source={source} draft={draft} update={setDraft} restart={() => showGraph(true)}
          add={target => {
            onChange(setRules(sections, target.key, [...target.rules, draft.rule]));
            showGraph(false);
          }} />
      : <StartPicker items={items} choose={item => showGraph(true, item)} />)}
    {modal && <BranchDialog {...modal} sections={sections} onChange={onChange} onClose={() => open(null)} />}
  </div>;
}
