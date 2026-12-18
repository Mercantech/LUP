import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from 'react';
import {
  ReactFlow, Background, Controls, MiniMap, MarkerType, Handle, Position, useNodesState,
  type Edge, type Node, type NodeProps, type ReactFlowInstance,
} from '@xyflow/react';
import '@xyflow/react/dist/style.css';
import type { DraftQuestion, DraftSection } from '../lib/draftQuestions';
import {
  branchItems, changeOperator, choiceLabels, comparisons, ruleProblem, sameRule, scaleSteps, selectRow,
  setRules, suggestedRule, type BranchItem,
} from '../lib/branchRules';
import { questionTypeLabel } from '../lib/questionTypes';
import { formatScaleAnswer } from '../lib/scale';
import type { VisibilityCondition as Rule, VisibilityOp } from '../lib/visibility';
import { ResultIcon } from './ResultIcon';
import { describe } from './TemplateQuestions';
import './branching.css';

type Props = {
  sections: DraftSection[];
  onChange: (sections: DraftSection[]) => void;
};
type Preset = { targetKey?: string; sourceKey?: string };

function AnswerFields({ question, rule, update }: {
  question: DraftQuestion; rule: Rule; update: (rule: Rule) => void;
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
    {isRating && (matrix.length > 1 || (rule.matrixItemIndex ?? 0) > 0) && <label>Udsagn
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

type GraphNode = Node<{ item: BranchItem; receives: boolean; sends: boolean; open: OpenDialog }, 'branch'>;

function BranchNode({ data: { item, receives, sends, open } }: NodeProps<GraphNode>) {
  const heading = item.question ? item.number + ' · ' + questionTypeLabel(item.question.type) : item.number;
  return <div className={'br-node' + (item.question ? '' : ' br-section')}>
    {receives && <Handle position={Position.Left} type="target" title="Vis dette indhold" />}
    <div>
      <small>{heading}</small>
      <strong title={item.title}>{item.title}</strong>
    </div>
    {(receives || sends) && <button type="button" className="nodrag br-icon"
      aria-label={(item.rules.length ? 'Redigér betingelser for ' : 'Ny forgrening for ') + item.title}
      onClick={() => open(receives ? { targetKey: item.key } : { sourceKey: item.key })}>
      <ResultIcon name={item.rules.length ? 'edit' : 'plus'} />
    </button>}
    {sends && <Handle position={Position.Right} type="source" title="Træk herfra til næste spørgsmål eller afsnit" />}
  </div>;
}

const nodeTypes = { branch: BranchNode };

function edgeLabel(rule: Rule, q: DraftQuestion) {
  if (rule.op === 'answered') return 'Besvaret';
  if (rule.op === 'empty') return 'Ubesvaret';
  if (rule.op.startsWith('choice')) {
    if ((rule.choiceIndexes?.length ?? 0) > 1) return rule.op === 'choiceIncludesAll' ? 'Alle valgte' : 'Ét af flere';
    const name = choiceLabels(q)[rule.choiceIndexes?.[0] ?? -1] || 'Vælg svar';
    return name.length > 16 ? name.slice(0, 15) + '…' : name;
  }
  const op = comparisons.find(([one, any]) => rule.op === one || rule.op === any);
  return op ? op[2] + ' ' + rule.scaleValue : 'Betingelse';
}

function buildGraph(items: BranchItem[], open: OpenDialog) {
  const nodes: GraphNode[] = [];
  const edges: Edge[] = [];
  const sources = new Map<string, BranchItem>();
  const columns = new Map<string, number>();
  let section = 0, right = -1, y = 0;
  for (const item of items) {
    if (!item.question) { section = right + 1; y = 0; }
    // Keep a section's ordinary questions together. Place follow-ups one
    // column to the right of their sources so arrows never run backwards.
    let column = section;
    for (const key of new Set(item.rules.map(rule => rule.sourceKey))) {
      const source = sources.get(key);
      if (!source?.question) continue;
      column = Math.max(column, columns.get(key)! + 1);
      const rules = item.rules.filter(rule => rule.sourceKey === key);
      const label = rules.length > 1 ? rules.length + ' betingelser' : edgeLabel(rules[0], source.question);
      edges.push({
        id: source.index + '-' + item.index, source: source.key, target: item.key, label,
        ariaLabel: source.title + ' → ' + item.title + ' · ' + label,
        markerEnd: { type: MarkerType.ArrowClosed, color: 'var(--brand)' },
        labelBgBorderRadius: 6, labelBgPadding: [7, 5],
      });
    }
    const sends = !!item.question && item.index < items.length - 1;
    nodes.push({
      id: item.key, type: 'branch', position: { x: column * 390, y },
      ariaLabel: item.number + ' ' + item.title,
      data: { item, receives: sources.size > 0 || item.rules.length > 0, sends, open },
    });
    columns.set(item.key, column);
    if (item.question) sources.set(item.key, item);
    right = Math.max(column, right);
    y += 112;
  }
  return { nodes, edges };
}

function BranchGraph({ items, open }: { items: BranchItem[]; open: OpenDialog }) {
  const [full, setFull] = useState(false);
  const [overview, setOverview] = useState(false);
  const [warning, setWarning] = useState('');
  const graph = useMemo(() => buildGraph(items, open), [items, open]);
  const [nodes, setNodes, onNodesChange] = useNodesState(graph.nodes);
  const moved = useRef(new Set<string>());
  const flow = useRef<ReactFlowInstance<GraphNode> | null>(null);
  useEffect(() => {
    setNodes(previous => graph.nodes.map(node => {
      const old = moved.current.has(node.id) && previous.find(other => other.id === node.id);
      return old ? { ...node, position: old.position } : node;
    }));
  }, [graph, setNodes]);

  useEffect(() => {
    if (!full) return;
    function close(e: KeyboardEvent) {
      if (e.key === 'Escape' && !document.querySelector('dialog[open]')) setFull(false);
    }
    const overflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    window.addEventListener('keydown', close);
    return () => {
      window.removeEventListener('keydown', close);
      document.body.style.overflow = overflow;
    };
  }, [full]);

  return <div className={'br-graph' + (full ? ' br-full' : '')}>
    <div className="br-row">
      <p>Træk fra højre prik på et spørgsmål til venstre prik på et senere spørgsmål eller afsnit. Vælg en pil for at rette betingelserne.</p>
      <button type="button" className="btn ghost br-map" aria-pressed={overview} onClick={() => setOverview(!overview)}>Oversigtskort</button>
      <button type="button" className="btn ghost" onClick={() => {
        moved.current.clear();
        setNodes(graph.nodes);
        requestAnimationFrame(() => { void flow.current?.fitView({ maxZoom: 1 }); });
      }}>Nulstil placering</button>
      <button type="button" className="btn ghost" aria-pressed={full} onClick={() => setFull(!full)}>
        <ResultIcon name={full ? 'close' : 'overview'} />{full ? 'Luk fuld skærm' : 'Fuld skærm'}
      </button>
    </div>
    {warning && <p className="br-warning" role="alert">{warning}</p>}
    <div className="br-canvas">
      <ReactFlow nodes={nodes} edges={graph.edges} nodeTypes={nodeTypes} onNodesChange={onNodesChange}
        onInit={instance => { flow.current = instance; }} onNodeDragStop={(_, node) => moved.current.add(node.id)}
        onEdgeClick={(_, edge) => open({ targetKey: edge.target })}
        onConnectStart={() => setWarning('')} onPaneClick={() => setWarning('')}
        onConnect={({ source, target }) => {
          const start = items.find(item => item.key === source);
          const end = items.find(item => item.key === target);
          if (!start?.question || !end || start.index >= end.index) {
            setWarning('Vælg et spørgsmål eller afsnit, der kommer senere i evalueringen.');
            return;
          }
          open({ sourceKey: source, targetKey: target });
        }}
        deleteKeyCode={null} fitView fitViewOptions={{ maxZoom: 1 }} minZoom={0.1}
        ariaLabelConfig={{
          'node.a11yDescription.default': 'Flyt med piletasterne.',
          'edge.a11yDescription.default': 'Redigér betingelserne på det spørgsmål eller afsnit, pilen peger på.',
          'controls.ariaLabel': 'Visning', 'controls.zoomIn.ariaLabel': 'Zoom ind',
          'controls.zoomOut.ariaLabel': 'Zoom ud', 'controls.fitView.ariaLabel': 'Vis hele grafen',
          'minimap.ariaLabel': 'Oversigtskort',
        }}>
        <Background color="var(--line)" gap={18} />
        <Controls showInteractive={false} fitViewOptions={{ maxZoom: 1 }} />
        {overview && <MiniMap pannable zoomable nodeColor="var(--brand)" maskColor="color-mix(in srgb, var(--surface) 72%, transparent)" />}
      </ReactFlow>
    </div>
  </div>;
}

export function BranchingFlowEditor({ sections, onChange }: Props) {
  const [graph, setGraph] = useState(false);
  const [modal, open] = useState<Preset | null>(null);
  const items = useMemo(() => branchItems(sections), [sections]);
  const available = items.some(item => item.question && item.index < items.length - 1);
  const count = items.reduce((total, item) => total + item.rules.length, 0);

  return <div className="branch-editor">
    <div className="br-row br-tools">
      <h2>{count === 1 ? '1 betingelse' : count + ' betingelser'}</h2>
      <div className="br-switch" role="group" aria-label="Vis forgreninger som">
        <button type="button" aria-pressed={!graph} onClick={() => setGraph(false)}><ResultIcon name="list" />Liste</button>
        <button type="button" aria-pressed={graph} onClick={() => setGraph(true)}><ResultIcon name="branch" />Graf</button>
      </div>
      <button type="button" className="btn" onClick={() => open({})} disabled={!available}>
        <ResultIcon name="plus" />Ny forgrening
      </button>
    </div>
    {!available && <p>Tilføj et spørgsmål og derefter et spørgsmål eller afsnit, du vil vise på baggrund af svaret.</p>}
    {graph ? <BranchGraph items={items} open={open} /> : <BranchList items={items} open={open} />}
    {modal && <BranchDialog {...modal} sections={sections} onChange={onChange} onClose={() => open(null)} />}
  </div>;
}
