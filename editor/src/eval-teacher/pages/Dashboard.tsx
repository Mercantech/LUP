import { useEffect, useRef, useState } from 'react';
import { Link, Status, errorText, useDraft, useWorkspace } from '../workspace';
import type { Evaluation, Template } from '../lib/api';
import { evaluationShareUrl } from '../lib/shareUrl';
import { ResultIcon as Icon } from '../components/ResultIcon';
import { TemplateCard, templateSearchText } from '../components/TemplateCard';

const filters = [['', 'Alle'], ['OPEN', 'Åbne'], ['DRAFT', 'Kladder'], ['CLOSED', 'Lukkede']] as const;
const byTitle = new Intl.Collator('da-DK', { numeric: true, sensitivity: 'base' });
const shortDate = new Intl.DateTimeFormat('da-DK', { day: 'numeric', month: 'short', year: 'numeric' });

function ShareCode({ item }: {item: Evaluation}) {
  const [copy, setCopy] = useState<'idle' | 'done' | 'manual'>('idle');
  const url = evaluationShareUrl(item.code);
  useEffect(() => {
    if (copy !== 'done') return;
    const timer = window.setTimeout(() => setCopy('idle'), 2200);
    return () => window.clearTimeout(timer);
  }, [copy]);

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(url);
      setCopy('done');
    } catch {
      setCopy('manual');
    }
  }

  return <div className="record-share">
    <Link className={'record-code' + (item.code.length > 8 ? ' long-code' : '')} title="Vis QR-kode" aria-label={'Vis QR-kode for ' + item.code}
      href={'evaluations/' + item.id + '/present'}><Icon name="qr" />{item.code}</Link>
    <button type="button" className="record-copy" title="Kopiér elevlink" aria-label={'Kopiér elevlink til ' + item.title}
      onClick={copyLink}><Icon name={copy === 'done' ? 'check' : 'link'} /></button>
    <span role="status">{copy === 'done' && (item.status === 'OPEN' ? 'Link kopieret' : 'Link kopieret · Lukket for svar')}</span>
    {copy === 'manual' && <label>Markér og kopiér elevlinket
      <input type="text" readOnly value={url} onFocus={e => e.currentTarget.select()} />
    </label>}
  </div>;
}

function EvaluationRow({ item }: {item: Evaluation}) {
  const path = 'evaluations/' + item.id;
  const label = item.classLabel?.trim() ?? '';
  return <li className="eval-record">
    <div className="record-title">
      <span className={'class-stamp ' + item.status.toLowerCase()}>{label.length <= 4 && label ? label : <Icon name="responses" />}</span>
      <div>
        <Link href={path}>{item.title}</Link>
        <small>{label.length > 4 && label + ' · '}{item._count?.questions ?? 0} spørgsmål · <time dateTime={item.createdAt}>{shortDate.format(new Date(item.createdAt))}</time></small>
      </div>
    </div>
    <Status status={item.status} />
    <ShareCode item={item} />
    <Link className="record-results" href={path + '/results'} aria-label={'Resultater for ' + item.title + ', ' + (item._count?.responses ?? 0) + ' svar'}>
      <Icon name="chart" /><span><strong>{item._count?.responses ?? 0} svar</strong> Resultater</span>
    </Link>
    <Link className="btn ghost record-edit" href={path} aria-label={'Administrér ' + item.title}>
      <Icon name="edit" />Administrér
    </Link>
  </li>;
}

export default function Dashboard({templates = false}: {templates?: boolean}) {
  const {api} = useWorkspace();
  const [items, setItems] = useState<Evaluation[] | Template[]>();
  const [error, setError] = useState('');
  const [attempt, setAttempt] = useState(0);
  const [query, setQuery] = useDraft(templates ? 'templates/query' : 'query', '');
  const [status, setStatus] = useDraft('status', '');
  const [sort, setSort] = useDraft(templates ? 'templates/sort' : 'sort', templates ? 'title' : 'updated');
  const search = useRef<HTMLInputElement>(null);

  useEffect(() => {
    let current = true;
    (templates ? api.listTemplates() : api.listEvaluations())
      .then(data => { if (current) setItems(data); })
      .catch(err => { if (current) setError(errorText(err)); });
    return () => { current = false; };
  }, [api, templates, attempt]);

  const filter = query.trim().toLocaleLowerCase('da-DK');
  const matches = items?.filter(item => {
    if (!filter) return true;
    const text = 'name' in item ? templateSearchText(item) : [item.title, item.classLabel, item.code].join(' ');
    return text.toLocaleLowerCase('da-DK').includes(filter);
  });
  const shown = matches?.filter(item => !status || !('status' in item) || item.status === status);
  shown?.sort((a, b) => {
    if (sort === 'updated') return Date.parse(b.updatedAt) - Date.parse(a.updatedAt);
    if (sort === 'answers' && 'status' in a && 'status' in b) return (b._count?.responses ?? 0) - (a._count?.responses ?? 0);
    return byTitle.compare('name' in a ? a.name : a.title, 'name' in b ? b.name : b.title);
  });
  const answers = shown?.reduce((sum, item) => sum + ('status' in item ? item._count?.responses ?? 0 : 0), 0);
  const empty = !items?.length;
  const placeholder = templates ? 'Navn eller spørgsmål' : 'Titel, hold eller kode';

  return <div className="stack overview">
    <header className="library-head">
      <img src={'/images/characters/lupp/reactions/' + (templates ? 'mini-gdd' : 'feedback') + '.webp'} alt="" width="90" height="90" />
      <div>
        <h1>{templates ? 'Skabeloner' : 'Evalueringer'}</h1>
        <p>{templates ? 'Brug en fælles skabelon som udgangspunkt for din egen evaluering.' : 'Eleverne svarer anonymt på lup.dk/eval uden login.'}</p>
      </div>
      <Link className="btn" href={templates ? 'templates/new' : 'evaluations/new'}>
        <Icon name="plus" />{templates ? 'Ny skabelon' : 'Ny evaluering'}
      </Link>
    </header>
    <div className="library-tools">
      <nav className="library-tabs" aria-label="Evalueringer">
        <Link href="" aria-current={!templates ? 'page' : undefined}><Icon name="responses" />Mine evalueringer</Link>
        <Link href="templates" aria-current={templates ? 'page' : undefined}><Icon name="sheets" />Fælles skabeloner</Link>
      </nav>
      <div className="library-search">
        <Icon name="search" />
        <input ref={search} aria-label={'Søg på ' + placeholder.toLocaleLowerCase('da-DK')} placeholder={placeholder} type="search" value={query} onChange={e => setQuery(e.target.value)} />
        {query && <button aria-label="Ryd søgning" onClick={() => {setQuery(''); search.current?.focus();}}><Icon name="close" /></button>}
      </div>
      <label className="library-sort" title="Sortér efter">
        <Icon name="sort" />
        <select aria-label="Sortér efter" value={sort} onChange={e => setSort(e.target.value)}>
          <option value="updated">Senest ændret</option>
          <option value="title">Titel A–Å</option>
          {!templates && <option value="answers">Flest svar</option>}
        </select>
        <Icon name="down" />
      </label>
    </div>
    {error ? <div className="library-empty panel">
      <p role="alert">{error}</p>
      <button className="btn ghost" onClick={() => {setError(''); setAttempt(n => n + 1);}}><Icon name="refresh" />Prøv igen</button>
    </div> : !shown ? <p role="status">{templates ? 'Henter skabeloner…' : 'Henter evalueringer…'}</p> :
      <div className={templates ? 'template-library' : 'evaluation-library panel'}>
        {!templates && !empty && <div className="library-totals">
          <div className="status-filters" role="group" aria-label="Filtrér efter status">
            {filters.map(([key, text]) => <button key={key} aria-pressed={status === key} onClick={() => setStatus(key)}>
              {text} <span>{matches?.filter(item => !key || ('status' in item && item.status === key)).length}</span>
            </button>)}
          </div>
          <span><Icon name="text" />{answers} svar i alt</span>
        </div>}
        <span className="r-hidden" role="status">{shown.length} {templates ? 'skabeloner' : 'evalueringer'} vist</span>
        {!shown.length ? <div className={'library-empty' + (templates ? ' panel' : '')}>
          <img alt="" src={'/images/characters/lupp/reactions/' + (empty ? 'idea' : 'thinking') + '.webp'} width="108" height="108" />
          <h2>{!empty ? 'Ingen match' : templates ? 'Ingen fælles skabeloner endnu' : 'Du har ingen evalueringer endnu'}</h2>
          {!empty ? <>
            <p>Prøv et andet søgeord{!templates && ' eller vælg en anden status'}.</p>
            <button className="btn ghost" onClick={() => {setQuery(''); if (!templates) setStatus(''); search.current?.focus();}}>Ryd filtre</button>
          </> : templates ? <p>Vælg Ny skabelon for at dele spørgsmål med dine kolleger.</p> :
            <Link className="btn ghost" href="templates">Vælg en skabelon</Link>}
        </div> : <ul className="records">
          {shown.map(item => 'name' in item ? <TemplateCard key={item.id} template={item} /> : <EvaluationRow key={item.id} item={item} />)}
        </ul>}
      </div>}
  </div>;
}
