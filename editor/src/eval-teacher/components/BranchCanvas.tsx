import { useEffect, useMemo, useRef, useState } from 'react';
import {
  ReactFlow, Background, Controls, MiniMap, MarkerType, Handle, Position, applyNodeChanges,
  type Edge, type Node, type NodeProps, type ReactFlowInstance,
} from '@xyflow/react';
import '@xyflow/react/dist/style.css';
import { choiceLabels, comparisons, type BranchItem } from '../lib/branchRules';
import type { DraftQuestion } from '../lib/draftQuestions';
import { questionTypeLabel } from '../lib/questionTypes';
import type { VisibilityCondition as Rule } from '../lib/visibility';
import { ResultIcon } from './ResultIcon';
import './branchCanvas.css';

type OpenDialog = (preset: { targetKey?: string; sourceKey?: string }) => void;
type GraphNode = Node<{
  item: BranchItem; column: number; receives: boolean; sends: boolean; open: OpenDialog;
}, 'branch'>;

const start = { x: 28, y: 22, zoom: 1 };

function BranchNode({ data: { item, receives, sends, open } }: NodeProps<GraphNode>) {
  const action = item.rules.length ? 'Redigér' : receives ? 'Vis hvis' : 'Forgren';
  return <div className={'br-node' + (item.question ? '' : ' br-section')}>
    {receives && <Handle position={Position.Left} type="target" title="Vis dette indhold" />}
    <div>
      <small>{item.number}{item.question && ' · ' + questionTypeLabel(item.question.type)}</small>
      {(receives || sends) && <button type="button" className="nodrag"
        aria-label={action + ' · ' + item.number + ' ' + item.title}
        onClick={() => open(receives ? { targetKey: item.key } : { sourceKey: item.key })}>
        <ResultIcon name={item.rules.length ? 'edit' : 'plus'} />{action}
      </button>}
    </div>
    <strong>{item.title}</strong>
    {sends && <Handle position={Position.Right} type="source" title="Træk til et senere spørgsmål eller afsnit">
      <ResultIcon name="arrow" />
    </Handle>}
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

// React Flow measures wrapped titles after render and again when the width
// changes. Keep manual placements while restacking each section independently.
function arrange(nodes: GraphNode[], moved = new Set<string>()) {
  const width = nodes.find(node => node.measured?.width)?.measured?.width ?? 320;
  const incoming = new Set(nodes.filter(node => node.data.item.rules.length).map(node => node.data.column));
  const offsets = [0];
  let y = 0;
  return nodes.map(node => {
    const { column, item } = node.data;
    if (!item.question) y = 0;
    offsets[column] ??= offsets[column - 1] + width + (incoming.has(column) ? 164 : 44);
    const position = { x: offsets[column], y };
    y += (node.measured?.height ?? 110) + 22;
    return moved.has(node.id) ? node : { ...node, position };
  });
}

function buildGraph(items: BranchItem[], open: OpenDialog) {
  const nodes: GraphNode[] = [];
  const edges: Edge[] = [];
  const sources = new Map<string, GraphNode>();
  let section = 0, right = -1;
  for (const item of items) {
    if (!item.question) section = right + 1;
    // A follow-up belongs to the right of every question it depends on.
    let column = section;
    for (const key of new Set(item.rules.map(rule => rule.sourceKey))) {
      const source = sources.get(key)?.data;
      if (!source?.item.question) continue;
      column = Math.max(column, source.column + 1);
      const rules = item.rules.filter(rule => rule.sourceKey === key);
      const label = rules.length > 1 ? rules.length + ' betingelser' : edgeLabel(rules[0], source.item.question);
      edges.push({
        id: source.item.index + '-' + item.index, source: key, target: item.key, label,
        ariaLabel: source.item.title + ' → ' + item.title + ' · ' + label,
        markerEnd: { type: MarkerType.ArrowClosed, color: 'var(--brand)' },
        labelBgBorderRadius: 6, labelBgPadding: [7, 5],
      });
    }
    const sends = !!item.question && item.index < items.length - 1;
    const node: GraphNode = {
      id: item.key, type: 'branch', position: { x: 0, y: 0 },
      ariaLabel: item.number + ' ' + item.title,
      data: { item, column, receives: sources.size > 0 || item.rules.length > 0, sends, open },
    };
    nodes.push(node);
    if (item.question) sources.set(item.key, node);
    right = Math.max(column, right);
  }
  return { nodes, edges };
}

export function BranchCanvas({ items, open, onBack }: { items: BranchItem[]; open: OpenDialog; onBack: () => void }) {
  const [full, setFull] = useState(false);
  const [overview, setOverview] = useState(false);
  const [warning, setWarning] = useState('');
  const graph = useMemo(() => buildGraph(items, open), [items, open]);
  const [nodes, setNodes] = useState(() => arrange(graph.nodes));
  const moved = useRef(new Set<string>());
  const flow = useRef<ReactFlowInstance<GraphNode> | null>(null);
  const sections = items.filter(item => !item.question);

  useEffect(() => {
    setNodes(previous => {
      const prior = new Map(previous.map(node => [node.id, node]));
      return arrange(graph.nodes.map(node => {
        const old = prior.get(node.id);
        return old ? { ...old, data: node.data, ariaLabel: node.ariaLabel } : node;
      }), moved.current);
    });
  }, [graph]);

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
      <button type="button" className="btn ghost" onClick={onBack}><ResultIcon name="back" />Tilbage</button>
      <select aria-label="Gå til afsnit" value="" onChange={event => {
        const node = flow.current?.getNode(event.target.value);
        if (node) void flow.current?.setViewport({ x: start.x - node.position.x, y: start.y - node.position.y, zoom: 1 });
      }}>
        <option value="" disabled>Gå til afsnit</option>
        {sections.map(item => <option key={item.key} value={item.key}>{item.number} · {item.title}</option>)}
      </select>
      <button type="button" className="btn ghost br-map" aria-pressed={overview} onClick={() => setOverview(!overview)}>Oversigtskort</button>
      <button type="button" className="btn ghost" onClick={() => {
        moved.current.clear();
        setNodes(current => arrange(current));
        void flow.current?.setViewport(start);
      }}>Nulstil placering</button>
      <button type="button" className="btn ghost" aria-pressed={full} onClick={() => setFull(!full)}>
        <ResultIcon name={full ? 'close' : 'overview'} />{full ? 'Luk fuld skærm' : 'Fuld skærm'}
      </button>
    </div>
    <p>Træk fra pilen på et spørgsmål til cirklen på et senere spørgsmål eller afsnit. Klik på en forbindelse for at redigere den.</p>
    {warning && <p className="br-warning" role="alert">{warning}</p>}
    <div className={'br-canvas' + (sections.length >= 4 && !graph.edges.length ? ' br-four' : '')}>
      <ReactFlow nodes={nodes} edges={graph.edges} nodeTypes={nodeTypes} defaultViewport={start} minZoom={0.1}
        onInit={instance => { flow.current = instance; }}
        onNodesChange={changes => {
          for (const change of changes) if (change.type === 'position' && change.position) moved.current.add(change.id);
          setNodes(current => {
            const next = applyNodeChanges(changes, current);
            return changes.some(change => change.type === 'dimensions') ? arrange(next, moved.current) : next;
          });
        }}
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
        deleteKeyCode={null}
        ariaLabelConfig={{
          'node.a11yDescription.default': 'Flyt med piletasterne.',
          'edge.a11yDescription.default': 'Redigér betingelserne på det spørgsmål eller afsnit, pilen peger på.',
          'controls.ariaLabel': 'Visning', 'controls.zoomIn.ariaLabel': 'Zoom ind',
          'controls.zoomOut.ariaLabel': 'Zoom ud', 'controls.fitView.ariaLabel': 'Vis hele grafen',
          'minimap.ariaLabel': 'Oversigtskort',
        }}>
        <Background color="var(--line)" gap={18} />
        <Controls orientation="horizontal" showInteractive={false} fitViewOptions={{ maxZoom: 1 }} />
        {overview && <MiniMap pannable zoomable nodeColor="var(--brand)" maskColor="color-mix(in srgb, var(--surface) 72%, transparent)" />}
      </ReactFlow>
    </div>
  </div>;
}
