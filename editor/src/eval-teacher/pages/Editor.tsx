import { useEffect, useState } from 'react';
import { BranchingFlowEditor } from '../components/BranchingFlowEditor';
import { EvalAiChat } from '../components/EvalAiChat';
import { ShareQr } from '../components/ShareQr';
import { StructureEditor } from '../components/StructureEditor';
import type { Evaluation, Template } from '../lib/api';
import { type DraftSection, draftsToSectionInputs, mapApiQuestionToDraft, mapApiSectionToDraft, mapStructureToDraft } from '../lib/draftQuestions';
import { evaluationShareUrl } from '../lib/shareUrl';
import { errorText, Link, Loading, Status, useDraft, useWorkspace } from '../workspace';

type Draft = { title: string; detail: string; sections: DraftSection[]; changed: boolean };

function toDraft(item?: Evaluation | Template): Draft {
  if (!item || 'name' in item) return {
    title: item?.name || '', detail: item?.description || '',
    sections: mapStructureToDraft(item?.structure), changed: !item,
  };
  const sections = item.sections?.length ? item.sections.map(mapApiSectionToDraft) : mapStructureToDraft([]);
  if (!item.sections?.length) sections[0].questions = (item.questions || []).map(mapApiQuestionToDraft);
  return {title: item.title, detail: item.classLabel, sections, changed: false};
}

function checkedSections(sections: DraftSection[]) {
  if (sections.some(s => !s.title.trim())) throw new Error('Alle sektioner skal have et navn.');
  const payload = draftsToSectionInputs(sections);
  const questions = payload.flatMap(s => s.questions);
  if (!questions.length) throw new Error('Tilføj mindst ét spørgsmål.');
  if (questions.some(q => !q.text)) throw new Error('Skriv en tekst til hvert spørgsmål.');
  if (questions.some(q => q.type === 'SCALE' && !q.matrixItems?.length)) throw new Error('Tilføj et udsagn til hvert skalaspørgsmål.');
  if (questions.some(q => (q.type === 'SINGLE_CHOICE' || q.type === 'MULTI_CHOICE') && (q.choiceOptions?.length || 0) < 2)) {
    throw new Error('Valgspørgsmål skal have mindst to svarmuligheder.');
  }
  return payload;
}

export default function Editor({id, template = false}: {id: string; template?: boolean}) {
  const {api, drafts, router} = useWorkspace();
  const isNew = template && id === 'new';
  const base = template ? 'templates' : 'evaluations';
  const key = base + '/' + id;
  const [saved, setSaved] = useState<Evaluation | Template>();
  const [initial] = useState(() => toDraft());
  const [pending, setPending] = useDraft<Draft | null>(key, null);
  const [tab, setTab] = useDraft(key + '/tab', 'content');
  const [chat, setChat] = useDraft(key + '/chat', false);
  const [copy, setCopy] = useDraft(key + '/copy', {name:'', description:''});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');
  const evaluation = saved && 'status' in saved ? saved : undefined;
  const count = evaluation?._count?.responses ?? 0;
  const locked = count > 0 || evaluation?.status === 'CLOSED';

  useEffect(() => {
    if (isNew) return;
    (template ? api.getTemplate(id) : api.getEvaluation(id))
      .then(setSaved).catch(err => setError(errorText(err)));
  }, [api, id, isNew, template]);

  // A response may arrive as the teacher edits an open evaluation. Only
  // refresh the count and status. Never reset an active draft in this poll.
  useEffect(() => {
    if (evaluation?.status !== 'OPEN' || busy) return;
    let active = true;
    const timer = window.setInterval(async () => {
      if (document.hidden) return;
      try {
        const updated = await api.getEvaluation(id);
        if (active) setSaved(previous => previous && 'status' in previous
          ? {...previous, status: updated.status, _count: updated._count} : previous);
      } catch (err) {
        if (active) setError(errorText(err));
      }
    }, 5000);
    return () => {active = false; window.clearInterval(timer);};
  }, [api, id, evaluation?.status, busy]);

  if (!saved && !isNew) return <Loading error={error} />;
  const form = pending || (saved ? toDraft(saved) : initial);
  const dirtyStructure = form.changed && !locked;
  const shareUrl = evaluationShareUrl(evaluation?.code);
  const title = form.title.trim();
  const detail = form.detail.trim();
  const showChat = !locked && !template && chat;
  const showBranching = !locked && tab === 'branching';

  function edit(changes: Partial<Draft>) {
    setPending({...form, ...changes});
    setSuccess('');
  }
  function changeSections(sections: DraftSection[]) {
    edit({sections, changed: true});
  }
  async function perform(action: () => Promise<void>) {
    if (busy) return;
    setBusy(true);
    setError('');
    setSuccess('');
    try { await action(); }
    catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  }
  async function save() {
    if (!title || (!template && !detail)) throw new Error(template ? 'Giv skabelonen et navn.' : 'Udfyld titel og hold.');
    if (template) {
      const data = {name: title, description: detail, sections: checkedSections(form.sections)};
      const item = isNew ? await api.createTemplate(data) : await api.updateTemplate(id, data);
      setPending(null);
      if (isNew) return router.push('templates/' + item.id);
      setSaved(item);
      setSuccess('Skabelonen er gemt.');
    } else if (evaluation) {
      if (dirtyStructure) await api.upsertStructure(id, checkedSections(form.sections));
      if (evaluation.title !== title || evaluation.classLabel !== detail) await api.updateEvaluation(id, {title, classLabel: detail});
      setSaved(await api.getEvaluation(id));
      if (!(locked && form.changed)) setPending(null);
      setSuccess(locked ? 'Detaljerne er gemt.' : 'Evalueringen er gemt.');
    }
  }
  async function changeStatus() {
    if (!evaluation) return;
    const opening = evaluation.status !== 'OPEN';
    if (opening && pending) await save();
    await api.updateStatus(id, opening ? 'OPEN' : 'CLOSED');
    setSaved(await api.getEvaluation(id));
    setSuccess(opening ? 'Eleverne kan nu svare.' : 'Evalueringen er lukket for svar.');
  }
  async function saveTemplate() {
    const data = {name: copy.name.trim() || title, description: copy.description.trim()};
    if (!data.name) throw new Error('Giv skabelonen et navn.');
    const item = form.changed
      ? await api.createTemplate({...data, sections: checkedSections(form.sections)})
      : await api.createTemplateFromEvaluation(id, data);
    setCopy({name: '', description: ''});
    setSuccess('Gemt i fælles skabeloner som “' + item.name + '”.');
  }
  async function remove() {
    const message = template
      ? 'Slet den fælles skabelon “' + title + '” for alle undervisere?'
      : 'Slet “' + title + '” og alle ' + count + ' svar permanent?';
    if (!window.confirm(message)) return;
    if (template) await api.deleteTemplate(id);
    else await api.deleteEvaluation(id);
    drafts.delete(key);
    await router.push(template ? 'templates' : '');
  }

  return <div className="stack editor-space">
    <div className="topbar">
      <Link href={template ? 'templates' : ''} className="brand">{template ? 'Fælles skabeloner' : 'Evalueringer'}</Link>
      {evaluation ? <div className="teacher-row">
        <Link className="btn ghost" href={key + '/present'}>Vis QR-kode</Link>
        <Link className="btn secondary" href={key + '/results'}>Se resultater ({count})</Link>
      </div> : !isNew && <Link className="btn secondary" href={'evaluations/new?templateId=' + id}>Brug skabelon</Link>}
    </div>

    <header className="topbar">
      <h1>{evaluation?.title || (saved && 'name' in saved ? saved.name : 'Ny skabelon')}</h1>
      {evaluation && <Status status={evaluation.status} />}
    </header>

    {evaluation && <div className="panel share-layout">
      <ShareQr code={evaluation.code} url={shareUrl} size={160} showDownload />
      <div className="share-main">
        <p>Indtast koden på <a href="/eval" target="_blank" rel="noopener">lup.dk/eval</a></p>
        <strong className="code-box">{evaluation.code}</strong>
        <div className="teacher-row">
          <a href={shareUrl} target="_blank" rel="noopener">{shareUrl}</a>
          <button type="button" className="btn ghost" onClick={() => perform(async () => {
            await navigator.clipboard.writeText(shareUrl);
            setSuccess('Linket er kopieret.');
          })}>Kopiér link</button>
        </div>
      </div>
      <div className="share-actions">
        <strong aria-live="polite">{count} svar</strong>
        <button type="button" className="btn secondary" disabled={busy} onClick={() => perform(changeStatus)}>
          {evaluation.status === 'OPEN' ? 'Luk for svar' : pending ? 'Gem og åbn for svar' : 'Åbn for svar'}
        </button>
      </div>
    </div>}

    <div className="editor-actions stack">
      <div className="topbar">
        <div className="teacher-row">
          {!locked && <div className="tabs">
            <button aria-pressed={!showBranching} onClick={() => setTab('content')}>Indhold</button>
            <button aria-pressed={showBranching} onClick={() => setTab('branching')}>Forgreninger</button>
          </div>}
          {evaluation && !locked && <button className="btn ghost" aria-pressed={chat} onClick={() => setChat(!chat)}>
            {chat ? 'Skjul AI' : 'AI-assistent'}
          </button>}
        </div>
        <div className="teacher-row">
          {pending && !success && <small>Ikke gemt</small>}
          <button className="btn" type="button" disabled={busy} onClick={() => perform(save)}>
            {busy ? 'Arbejder…' : template ? 'Gem skabelon' : locked ? 'Gem detaljer' : 'Gem evaluering'}
          </button>
        </div>
      </div>
      {error && <p className="error" role="alert">{error}</p>}
      {success && <p className="success" role="status">{success}</p>}
    </div>

    <fieldset disabled={busy} className="field-pair">
      <label className="field">{template ? 'Skabelonnavn' : 'Titel'}
        <input required value={form.title} onChange={(e) => edit({title: e.target.value})} />
      </label>
      <label className="field">{template ? 'Beskrivelse (valgfri)' : 'Hold'}
        <input required={!template} value={form.detail} onChange={(e) => edit({detail: e.target.value})} />
      </label>
    </fieldset>

    {evaluation && <details className="panel copy-template">
      <summary>Gem som skabelon</summary>
      <div className="stack">
        <p>Spørgsmål og forgreninger deles med andre undervisere. Besvarelser følger aldrig med.</p>
        <div className="field-pair">
          <label className="field">Skabelonnavn
            <input placeholder={form.title} value={copy.name} onChange={(e) => setCopy({...copy, name:e.target.value})} />
          </label>
          <label className="field">Beskrivelse (valgfri)
            <input value={copy.description} onChange={(e) => setCopy({...copy, description:e.target.value})} />
          </label>
        </div>
        <button className="btn secondary" disabled={busy} onClick={() => perform(saveTemplate)}>Gem fælles skabelon</button>
      </div>
    </details>}

    {locked && <p className="info">
      {count ? 'Der er modtaget svar.' : 'Evalueringen er lukket.'} Spørgsmålene er låst.
      {form.changed ? ' Gem din ændrede kladde som en skabelon for at beholde den.' : ' Du kan genbruge dem i en ny evaluering ved at gemme en skabelon.'}
    </p>}
    <div className={showChat ? 'eval-builder-layout' : ''}>
      <fieldset className={locked ? 'locked' : ''} disabled={busy || locked}>
        {showBranching ? <BranchingFlowEditor sections={form.sections} onChange={changeSections} />
          : <StructureEditor sections={form.sections} onChange={changeSections} />}
      </fieldset>
      {showChat && <EvalAiChat evaluationId={id} sections={form.sections} onApplyProposal={changeSections} onClose={() => setChat(false)} />}
    </div>
    {!isNew && <div className="teacher-row">
      <button className="btn danger" disabled={busy} onClick={() => perform(remove)}>
        {template ? 'Slet skabelon' : 'Slet evaluering'}
      </button>
    </div>}
  </div>;
}
