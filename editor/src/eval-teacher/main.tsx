import { createRoot, type Root } from 'react-dom/client';
import type { Bridge } from './lib/api';
import { createWorkspace, WorkspaceContext, type Workspace, Loading } from './workspace';
import Dashboard from './pages/Dashboard';
import Editor from './pages/Editor';
import NewEvaluation from './pages/NewEvaluation';
import Present from './pages/Present';
import Results from './pages/Results';
import Slideshow from './pages/Slideshow';
import './style.css';
import './display.css';
import './results.css';
import './overview.css';
import './builder.css';

function Page({path}: {path: string}) {
  const [route, query] = path.split('?');
  const segments = route.replace(/\/+$/, '').split('/');
  const [section, id, action, subaction] = segments;
  if (!section) return <Dashboard />;
  if (section === 'templates' && segments.length === 1) return <Dashboard templates />;
  if (id && /^[a-zA-Z0-9_-]+$/.test(id)) {
    if (section === 'templates' && segments.length === 2) return <Editor id={id} template />;
    if (section === 'evaluations') {
      if (segments.length === 2) return id === 'new'
        ? <NewEvaluation preset={new URLSearchParams(query).get('templateId') || ''} />
        : <Editor id={id} />;
      if (action === 'present' && segments.length === 3) return <Present id={id} />;
      if (action === 'results' && segments.length === 3) return <Results id={id} />;
      if (action === 'results' && subaction === 'slideshow' && segments.length === 4) return <Slideshow id={id} />;
    }
  }
  return <Loading error="Siden findes ikke." />;
}

type Instance = {observer: MutationObserver; root: Root; workspace: Workspace; path?: string};
const instances = new WeakMap<HTMLElement, Instance>();

export function mount(element: HTMLElement, bridge: Bridge, path: string) {
  if (instances.has(element)) unmount(element);
  // Blazor may remove the host before disposing its JS interop reference.
  const observer = new MutationObserver(() => {
    if (!element.isConnected) unmount(element);
  });
  for (let node = element.parentElement; node; node = node.parentElement) {
    observer.observe(node, { childList: true });
  }
  instances.set(element, { observer, root: createRoot(element), workspace: createWorkspace(bridge) });
  navigate(element, path);
}

export function navigate(element: HTMLElement, path: string) {
  const instance = instances.get(element);
  if (!instance || instance.path === path) return;
  const previous = instance.path;
  instance.path = path;
  instance.root.render(
    <WorkspaceContext.Provider value={instance.workspace}>
      <div className="eval-teacher" lang="da">
        <div className="teacher-content">
          <Page key={path} path={path} />
        </div>
      </div>
    </WorkspaceContext.Provider>,
  );
  if (previous !== undefined) element.scrollIntoView({ block: 'start' });
}

export function unmount(element: HTMLElement) {
  const instance = instances.get(element);
  instance?.observer.disconnect();
  instance?.root.unmount();
  instance?.workspace.drafts.clear();
  instances.delete(element);
}
