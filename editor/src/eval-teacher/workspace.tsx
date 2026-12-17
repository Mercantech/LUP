import { createContext, useContext, useEffect, useState, type ComponentProps } from 'react';
import { type Bridge, createApi, type EvaluationStatus } from './lib/api';

const normalize = (path: string) => path.replace(/^\/+/, '').replace(/^dashboard$/, '');
export function createWorkspace(bridge: Bridge) {
  return {
    api: createApi(bridge),
    router: { push: (path: string) => bridge.invokeMethodAsync('Navigate', normalize(path)) },
    drafts: new Map<string, unknown>(),
  };
}
export type Workspace = ReturnType<typeof createWorkspace>;
export const WorkspaceContext = createContext<Workspace | null>(null);
export function useWorkspace() {
  const workspace = useContext(WorkspaceContext);
  if (!workspace) throw new Error('Evaluering mangler adgang til LUP.');
  return workspace;
}

// Drafts live only while this Blazor component is mounted. Browser navigation
// between an editor, its preview and the overview can safely reuse them.
export function useDraft<T>(key: string, initial: T) {
  const { drafts } = useWorkspace();
  const [value, setValue] = useState<T>(() => drafts.has(key) ? drafts.get(key) as T : initial);
  useEffect(() => { drafts.set(key, value); }, [drafts, key, value]);
  return [value, setValue] as const;
}

export function Link({ href, ...props }: Omit<ComponentProps<'a'>, 'href'> & {href: string}) {
  const { router } = useWorkspace();
  const path = normalize(href);
  return <a {...props} href={'/teacher/eval' + (path ? '/' + path : '')} onClick={(event) => {
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || props.target) return;
    event.preventDefault();
    void router.push(path);
  }} />;
}

export const statuses = { OPEN: 'Åben', DRAFT: 'Kladde', CLOSED: 'Lukket' };
export function Status({status}: {status: EvaluationStatus}) {
  return <span className={'badge ' + status.toLowerCase()}>{statuses[status]}</span>;
}

export function errorText(error: unknown) {
  return error instanceof Error ? error.message : 'Noget gik galt. Prøv igen.';
}

export function Loading({error}: {error?: string}) {
  return error
    ? <div className="panel stack"><p role="alert" className="error">{error}</p><Link href="">Tilbage til oversigten</Link></div>
    : <p role="status">Henter…</p>;
}
