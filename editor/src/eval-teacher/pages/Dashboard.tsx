import { useState, useEffect } from 'react';
import { Link, Loading, Status, statuses, errorText, useDraft, useWorkspace } from '../workspace';
import type { Evaluation, Template } from '../lib/api';

function shortDate(value: string) {
  return new Date(value).toLocaleDateString('da-DK', {day:'numeric', month:'short', year:'numeric'});
}

export default function Dashboard({templates = false}: {templates?: boolean}) {
  const {api} = useWorkspace();
  const [items, setItems] = useState<(Evaluation | Template)[]>();
  const [error, setError] = useState('');
  const [query, setQuery] = useDraft(templates ? 'templates/query' : 'query', '');
  const [status, setStatus] = useDraft('status', '');

  useEffect(() => {
    (templates ? api.listTemplates() : api.listEvaluations())
      .then(setItems).catch((err) => setError(errorText(err)));
  }, [api, templates]);

  const filter = query.trim().toLocaleLowerCase('da-DK');
  const shown = items?.filter(item => {
    if ('status' in item && status && status !== item.status) return false;
    const search = 'name' in item
      ? [item.name, item.description]
      : [item.title, item.classLabel, item.code];
    return search.join(' ').toLocaleLowerCase('da-DK').includes(filter);
  });

  return <div className="stack overview">
    <header className="topbar">
      <div className="headline">
        <img src="/images/characters/lupp/reactions/feedback.webp" alt="" width="78" height="78" />
        <div>
          <h1>{templates ? 'Skabeloner' : 'Evalueringer'}</h1>
          <p>{templates ? 'Del spørgsmål og forgreninger med dine kolleger.' : 'Eleverne svarer anonymt på lup.dk/eval uden login.'}</p>
        </div>
      </div>
      <Link className="btn" href={templates ? '/templates/new' : '/evaluations/new'}>
        <span aria-hidden="true">＋</span> {templates ? 'Ny skabelon' : 'Ny evaluering'}
      </Link>
    </header>
    <div className="topbar overview-tools">
      <nav className="tabs" aria-label="Evalueringer">
        <Link href="" aria-current={!templates ? 'page' : undefined}>Mine evalueringer</Link>
        <Link href="/templates" aria-current={templates ? 'page' : undefined}>Fælles skabeloner</Link>
      </nav>
      <div className="teacher-row teacher-filters">
        <input aria-label="Søg" type="search" value={query} onChange={(e) => setQuery(e.target.value)}
          placeholder={templates ? 'Søg i skabeloner' : 'Titel, hold eller kode'} />
        {!templates && <select aria-label="Status" value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">Alle statusser</option>
          {Object.entries(statuses).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
        </select>}
      </div>
    </div>
    {!shown ? <Loading error={error} /> : shown.length === 0 ?
      <div className="panel empty">
        <h2>{items?.length ? 'Ingen søgeresultater' : templates ? 'Ingen fælles skabeloner endnu' : 'Du har ingen evalueringer endnu'}</h2>
        {items?.length ? <button className="btn ghost" onClick={() => {setQuery(''); setStatus('');}}>Ryd filtre</button>
          : !templates && <Link href="templates">Vælg en skabelon</Link>}
      </div>
      : <ul className="records">
        {shown.map(item => 'name' in item ?
          <li key={item.id}>
            <div className="record-title">
              <Link href={'templates/' + item.id}>{item.name}</Link>
              {item.description && <p>{item.description}</p>}
              <small>{item.structure?.reduce((n, s) => n + (s.questions?.length || 0), 0)} spørgsmål · Opdateret {shortDate(item.updatedAt)}</small>
            </div>
            <div className="teacher-row">
              <Link className="btn ghost" href={'templates/' + item.id}>Redigér</Link>
              <Link className="btn secondary" href={'evaluations/new?templateId=' + encodeURIComponent(item.id)}>Brug skabelon</Link>
            </div>
          </li>
          : <li key={item.id} className="eval-record">
            <div className="record-title">
              <Link href={'evaluations/' + item.id}>{item.title}</Link>
              <small>{item.classLabel} · {shortDate(item.createdAt)} · {item._count?.questions ?? 0} spørgsmål</small>
            </div>
            <Status status={item.status} />
            <Link className="record-code" title="Vis QR-kode" href={'evaluations/' + item.id + '/present'}>{item.code}</Link>
            <Link className="record-results" href={'evaluations/' + item.id + '/results'}>
              <strong>{item._count?.responses ?? 0} svar</strong> Resultater <span aria-hidden="true">→</span>
            </Link>
            <Link className="btn ghost" href={'evaluations/' + item.id}>Administrér</Link>
          </li>
        )}
      </ul>}
  </div>;
}
