import { useId, useRef, useState } from 'react';
import { ruleProblem, sameRule, scaleSteps, selectRow, type BranchItem } from '../lib/branchRules';
import { questionTypeLabel } from '../lib/questionTypes';
import { formatScaleAnswer } from '../lib/scale';
import { evaluateCondition, type VisibilityCondition as Rule } from '../lib/visibility';
import { AnswerFields } from './AnswerFields';
import { ResultIcon } from './ResultIcon';
import { describe } from './TemplateQuestions';
import './branchRoute.css';

export type RouteDraft = { rule: Rule; targetKey?: string };
type PickerProps = { items: BranchItem[]; choose: (item: BranchItem) => void };

function Item({ item, hint }: { item: BranchItem; hint?: string }) {
  const q = item.question;
  const rows = q?.type === 'SCALE' ? q.matrixItems?.filter(text => text.trim()) : undefined;
  return <span className="br-content">
    <span className="br-meta">
      <b>{item.number}</b>{q ? questionTypeLabel(q.type) : 'Hele afsnittet'}
      {!!rows?.length && rows.length > 1 && ' · ' + rows.length + ' udsagn'}
    </span>
    <strong>{item.title}</strong>
    {hint ? <small>{hint}</small>
      : rows?.length === 1 && rows[0].trim() !== item.title && <small>{rows[0]}</small>}
  </span>;
}

function Choices({ items, choose, after }: PickerProps & { after?: BranchItem }) {
  const [query, setQuery] = useState('');
  const term = query.trim().toLocaleLowerCase('da');
  const groups: { section: BranchItem; choices: BranchItem[] }[] = [];
  for (const item of items) {
    if (!item.question) groups.push({ section: item, choices: [] });
    const group = groups.at(-1)!;
    // A section can be a destination, but only a question can supply an answer.
    if (after ? item.index <= after.index : !item.question || item.index === items.length - 1) continue;
    const search = [group.section.title, item.number, item.title, ...(item.question?.matrixItems ?? [])];
    if (!term || search.some(label => label.toLocaleLowerCase('da').includes(term))) group.choices.push(item);
  }
  const visible = groups.filter(group => group.choices.length);
  const placeholder = after ? 'Søg efter spørgsmål eller afsnit' : 'Søg efter spørgsmål, afsnit eller udsagn';
  return <div className="br-choices">
    <label className="br-find">
      <ResultIcon name="search" />
      <input type="search" value={query} onChange={e => setQuery(e.target.value)}
        placeholder={placeholder} aria-label={placeholder} />
    </label>
    <div className="br-groups" key={term}>
      {!visible.length && <p role="status">Ingen resultater. Prøv et andet søgeord.</p>}
      {visible.map(({ section, choices }) => <div key={section.key} className="br-group">
        <h3><span>{section.number}</span>{section.title}</h3>
        <div>
          {choices.map(item => <button key={item.key} type="button" onClick={() => choose(item)}
            className={(after ? 'br-choose-target' : 'br-choose-source') + (item.question ? '' : ' br-whole')}>
            <span>
              <Item item={item} hint={item.question?.matrixItems?.find(row => row.trim() && row !== item.title &&
                (!term || row.toLocaleLowerCase('da').includes(term)))} />
              {after && item.rules.length > 0 && <small>Har allerede en betingelse</small>}
            </span>
            <ResultIcon name={after ? 'plus' : 'arrow'} />
          </button>)}
        </div>
      </div>)}
    </div>
  </div>;
}

function Step({ n, label }: { n: number; label: string }) {
  return <div className="br-step"><span>{n}</span>{label}</div>;
}

export function StartPicker(props: PickerProps) {
  return <div className="br-start">
    <div className="br-steps">
      <Step n={1} label="Vælg spørgsmål" /><ResultIcon name="arrow" />
      <Step n={2} label="Angiv svar" /><ResultIcon name="arrow" />
      <Step n={3} label="Vælg, hvad eleven ser" />
    </div>
    <p>Start med det spørgsmål, hvor elevens svar skal styre, hvad der vises senere.</p>
    <Choices {...props} />
  </div>;
}

function Statements({ rows, rule, update }: { rows: string[]; rule: Rule; update: (next: Rule) => void }) {
  const name = useId();
  const selected = rule.op.startsWith('scaleAnyRow') ? -1 : rule.matrixItemIndex;
  return <fieldset className="br-statements">
    <legend>Vælg udsagn</legend>
    {['Mindst ét af udsagnene', ...rows].map((row, i) => <label key={i}>
      <input type="radio" name={name} checked={selected === i - 1} value={i - 1}
        onChange={() => update(selectRow(rule, i - 1))} />
      {row.trim() || 'Udsagn ' + i}
    </label>)}
  </fieldset>;
}

function AnswerPreview({ source, rule }: { source: BranchItem; rule: Rule }) {
  const question = source.question!;
  if (rule.op.startsWith('scale')) {
    const matches = scaleSteps(question).filter(value => evaluateCondition(rule, new Map([
      [question.key, { scaleValue: value, scaleByRow: { [rule.matrixItemIndex ?? 0]: value } }],
    ])));
    if (matches.length <= 6) return <div className="br-reading" aria-live="polite">
      <strong>{matches.length === 1 ? 'Dette svar' : 'Et af disse svar'}</strong>
      <ul>{matches.map(value => <li key={value}><ResultIcon name="check" />
        {formatScaleAnswer(value, question.scaleMin, question.scaleLabels)}
      </li>)}</ul>
    </div>;
  }
  return <p className="br-reading" aria-live="polite">Når {describe(rule, question)}</p>;
}

export function BranchRoute({ items, source, draft, update, restart, add }: {
  items: BranchItem[]; source: BranchItem; draft: RouteDraft; update: (next: RouteDraft) => void;
  restart: () => void; add: (target: BranchItem) => void;
}) {
  const { rule } = draft;
  const rows = source.question?.matrixItems ?? [];
  const changeAnswer = (next: Rule) => update({ ...draft, rule: next });
  const target = items.find(item => item.key === draft.targetKey && item.index > source.index);
  const problem = ruleProblem(rule, source);
  const duplicate = target?.rules.some(existing => sameRule(existing, rule));
  const destination = useRef<HTMLDivElement>(null);

  function choose(item?: BranchItem) {
    update({ rule, targetKey: item?.key });
    requestAnimationFrame(() => {
      const area = destination.current;
      area?.focus({ preventScroll: true });
      area?.scrollIntoView({ block: 'nearest' });
    });
  }

  return <div className="br-route">
    <div className="br-origin br-box">
      <Step n={1} label="Spørgsmål" />
      <Item item={source} />
      {rows.length > 1 && rule.op.startsWith('scale') && <Statements rows={rows} rule={rule} update={changeAnswer} />}
      <button type="button" className="builder-link" onClick={restart}>
        <ResultIcon name="back" />Skift spørgsmål
      </button>
    </div>
    <div className="br-connector" aria-hidden="true"><ResultIcon name="arrow" /></div>
    <div className="br-logic">
      <div className="br-when br-box">
        <Step n={2} label={rule.op === 'empty' || rule.op === 'answered' ? 'Hvis spørgsmålet' : 'Hvis svaret er'} />
        <div className="br-rule">
          <AnswerFields question={source.question!} rule={rule} update={changeAnswer} inlineRows />
        </div>
        {problem ? <p role="alert" className="br-warning">{problem}</p>
          : <AnswerPreview source={source} rule={rule} />}
      </div>
      <div className="br-otherwise">
        <p><strong>Ellers</strong> {target?.rules.length
          ? 'afgør de andre betingelser, om eleven ser indholdet.'
          : 'springer eleven det valgte indhold over.'}</p>
      </div>
    </div>
    <div className="br-connector" aria-hidden="true"><ResultIcon name="arrow" /></div>
    <div className="br-then br-box" ref={destination} tabIndex={-1}>
      <Step n={3} label="Vis eleven" />
      {target ? <>
        <Item item={target} />
        <button type="button" className="builder-link" onClick={() => choose()}>
          <ResultIcon name="edit" />Skift valg
        </button>
        {duplicate ? <p role="alert" className="br-warning">Betingelsen findes allerede.</p>
          : target.rules.length > 0 && <p>Dette bliver et alternativ. Én af betingelserne skal være opfyldt.</p>}
        <button type="button" className="btn" disabled={!!problem || duplicate} onClick={() => add(target)}>
          <ResultIcon name="check" />Tilføj forgrening
        </button>
      </> : <>
        <p>Vælg et senere spørgsmål eller et helt afsnit.</p>
        <Choices items={items} after={source} choose={choose} />
      </>}
    </div>
  </div>;
}

export function SavedRoutes({ items, edit }: { items: BranchItem[]; edit: (key: string) => void }) {
  const sources = new Map(items.map(item => [item.key, item]));
  return <div className="br-saved">
    {items.filter(item => item.rules.length).map(target => <div className="br-path" key={target.key}>
      <div className="br-alternatives">
        {target.rules.map((rule, index) => {
          const source = sources.get(rule.sourceKey);
          return <div className="br-if" key={index}>
            {index > 0 && <span className="br-or">eller</span>}
            <div className="br-box">
              {source ? <Item item={source} /> : <p className="br-warning">Spørgsmålet mangler.</p>}
            </div>
            <div className="br-connector" aria-hidden="true"><ResultIcon name="arrow" /></div>
            <div className="br-box br-when">
              <strong>Hvis</strong>
              <p>{describe(rule, source?.question)}</p>
            </div>
          </div>;
        })}
      </div>
      <div className="br-connector" aria-hidden="true"><ResultIcon name="arrow" /></div>
      <div className="br-then br-box">
        <div className="br-row">
          <strong>Vis så</strong>
          <button type="button" className="builder-link" aria-label={'Redigér betingelser for ' + target.title}
            onClick={() => edit(target.key)}><ResultIcon name="edit" />Redigér</button>
        </div>
        <Item item={target} />
      </div>
    </div>)}
  </div>;
}
