import { useEffect, useMemo, useState } from 'react';
import { BranchingFlowEditor } from '../components/BranchingFlowEditor';
import { EvalAiChat } from '../components/EvalAiChat';
import { ShareQr } from '../components/ShareQr';
import { TrialRun } from '../components/TrialRun';
import { ResultIcon as Icon } from '../components/ResultIcon';
import { conditionsFromShowWhen } from '../lib/visibility';
import { targets, validateBuilder } from '../lib/builderRules';
import { StructureEditor, focusItem, locate, type Position } from '../components/StructureEditor';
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
  const [position, select] = useDraft<Position>(key + '/position', {});
  const [details, setDetails] = useState(isNew);
  const [share, setShare] = useState(false);
  const baseline = useMemo(() => saved ? toDraft(saved) : initial, [saved, initial]);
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
  const form = pending || baseline;
  const dirtyStructure = form.changed && !locked;
  const shareUrl = evaluationShareUrl(evaluation?.code);
  const title = form.title.trim();
  const detail = form.detail.trim();
  const showChat = !locked && !template && chat && tab === 'content';
  const showBranching = !locked && tab === 'branching';
  const total = form.sections.reduce((sum, section) => sum + section.questions.length, 0);
  const branches = targets(form.sections).reduce((sum, item) => sum + conditionsFromShowWhen(item.showWhen).length, 0);
  function checkedSections(sections: DraftSection[]) {
    const problem = validateBuilder(sections);
    if (problem) {
      setTab('content');
      select(locate(sections, problem.key));
      focusItem(problem.key);
      throw new Error(problem.message);
    }
    return draftsToSectionInputs(sections);
  }

  function edit(changes: Partial<Draft>) {
    setPending({...form, ...changes});
    setError('');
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
    if (!title || (!template && !detail)) {
      setDetails(true);
      requestAnimationFrame(() => document.getElementById(title ? 'form-detail' : 'form-title')?.focus());
      throw new Error(template ? 'Giv skabelonen et navn.' : 'Udfyld titel og hold.');
    }
    if (template) {
      const data = {name: title, description: detail, sections: checkedSections(form.sections)};
      const item = isNew ? await api.createTemplate(data) : await api.updateTemplate(id, data);
      setPending(null);
      if (isNew) {
        drafts.delete(key + '/position');
        drafts.delete(key + '/tab');
        return router.push('templates/' + item.id);
      }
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
    if (opening && !total) throw new Error('Tilføj et spørgsmål, før du åbner for svar.');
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
    <div className="builder-flex builder-top">
      <Link href={template ? 'templates' : ''} className="builder-link"><Icon name="back" />{template ? 'Fælles skabeloner' : 'Mine evalueringer'}</Link>
      {evaluation ? <div>
        <button className="builder-link" aria-expanded={share} onClick={() => setShare(!share)}><Icon name="qr" />Del med elever</button>
        <Link className="builder-link" href={key + '/results'}><Icon name="chart" />Se resultater ({count})</Link>
      </div> : !isNew && <Link className="builder-link" href={'evaluations/new?templateId=' + id}><Icon name="sheets" />Brug skabelon</Link>}
    </div>

    <header className="builder-head">
      <img src={'/images/characters/lupp/reactions/' + (template ? 'mini-gdd' : 'sketch') + '.webp'} width="78" height="78" alt="" />
      <div>
        <div className="heading-text">
          <h1>{isNew ? 'Ny skabelon' : title || (template ? 'Skabelon' : 'Evaluering')}</h1>
          {!isNew && <button className="builder-tool" aria-expanded={details} onClick={() => setDetails(!details)}
            title="Redigér detaljer" aria-label="Redigér detaljer"><Icon name="edit" /></button>}
        </div>
        <div className="builder-meta">
          {evaluation && <Status status={evaluation.status} />}
          <span>{template ? 'Fælles skabelon' : detail}</span>
          <span>{form.sections.length} afsnit</span><span>{total} spørgsmål</span>
        </div>
      </div>
      {evaluation && <button className="btn ghost change-status" disabled={busy} onClick={() => perform(changeStatus)}>
        {evaluation.status === 'OPEN' ? 'Luk for svar' : pending ? 'Gem og åbn for svar' : 'Åbn for svar'}
      </button>}
    </header>

    {details && <fieldset className="panel builder-details" disabled={busy}>
      <label className="field">{template ? 'Skabelonnavn' : 'Titel'}
        <input id="form-title" required value={form.title} placeholder="Fx Midtvejsevaluering" onChange={e => edit({title:e.target.value})} />
      </label>
      <label className="field">{template ? 'Beskrivelse (valgfri)' : 'Hold'}
        <input id="form-detail" required={!template} value={form.detail} placeholder={template ? 'Fx Korte projektforløb' : 'Fx GF2'}
          onChange={e => edit({detail:e.target.value})} />
      </label>
    </fieldset>}

    {share && evaluation && <div className="panel builder-share">
      <ShareQr code={evaluation.code} url={shareUrl} size={160} showDownload />
      <div>
        <p>Indtast koden på <a href="/eval" target="_blank" rel="noopener">lup.dk/eval</a></p>
        <strong>{evaluation.code}</strong>
        <a href={shareUrl} target="_blank" rel="noopener">{shareUrl}</a>
        {evaluation.status !== 'OPEN' && <small>Der er lukket for svar.</small>}
      </div>
      <div>
        <Link className="btn ghost" href={key + '/present'}><Icon name="qr" />Vis QR-kode</Link>
        <button type="button" className="btn ghost" onClick={() => perform(async () => {
          try { await navigator.clipboard.writeText(shareUrl); }
          catch { throw new Error('Markér elevlinket, og kopiér det manuelt.'); }
          setSuccess('Linket er kopieret.');
        })}><Icon name="link" />Kopiér link</button>
      </div>
    </div>}

    <div className="editor-actions">
      <div className="builder-flex">
        <div className="editor-tabs" role="group" aria-label="Editorvisning">
          <button aria-pressed={!showBranching && tab !== 'trial'} onClick={() => setTab('content')}><Icon name="list" />Spørgsmål</button>
          {!locked && <button aria-pressed={showBranching} onClick={() => setTab('branching')}><Icon name="branch" />Forgreninger{branches > 0 && <span>{branches}</span>}</button>}
          <button aria-pressed={tab === 'trial'} onClick={() => setTab('trial')}><Icon name="eye" />Afprøv</button>
        </div>
        <div className="builder-save">
          {evaluation && !locked && <button className="builder-link" aria-pressed={showChat} onClick={() => {
            setTab('content'); setChat(!showChat);
          }}><Icon name="spark" />{showChat ? 'Skjul AI' : 'AI-assistent'}</button>}
          {pending && !success && <small>Ikke gemt</small>}
          <button className="btn" type="button" disabled={busy} onClick={() => perform(save)}>
            <Icon name="save" />{busy ? 'Arbejder…' : template ? 'Gem skabelon' : locked ? 'Gem detaljer' : 'Gem evaluering'}
          </button>
        </div>
      </div>
      {error && <p className="error" role="alert">{error}<button className="builder-tool" aria-label="Luk fejlbesked" onClick={() => setError('')}><Icon name="close" /></button></p>}
      {success && <p className="success" role="status">{success}</p>}
    </div>
    {locked && <p className="info">
      {count ? 'Der er modtaget svar.' : 'Evalueringen er lukket.'} Spørgsmålene er låst.
      {form.changed ? ' Gem din ændrede kladde som en skabelon for at beholde den.' : ' Du kan genbruge dem i en ny evaluering ved at gemme en skabelon.'}
    </p>}
    <fieldset className={showChat ? 'eval-builder-layout' : ''} disabled={busy}>
      {tab === 'trial' ? <TrialRun sections={form.sections} title={title} />
        : showBranching ? <BranchingFlowEditor sections={form.sections} onChange={changeSections} />
        : <StructureEditor sections={form.sections} onChange={changeSections} position={position} select={select}
            locked={locked} warn={text => {setError(text); setSuccess('');}} />}
      {showChat && <EvalAiChat evaluationId={id} sections={form.sections} onApplyProposal={changeSections} onClose={() => setChat(false)} />}
    </fieldset>
    {evaluation && <details className="panel copy-template">
      <summary>Gem som skabelon</summary>
      <div className="stack">
        <p>Spørgsmål og forgreninger deles med andre undervisere. Besvarelser følger aldrig med.</p>
        <div className="field-pair">
          <label className="field">Skabelonnavn
            <input placeholder={form.title} value={copy.name} onChange={e => setCopy({...copy, name:e.target.value})} />
          </label>
          <label className="field">Beskrivelse (valgfri)
            <input value={copy.description} onChange={e => setCopy({...copy, description:e.target.value})} />
          </label>
        </div>
        <button className="btn secondary" disabled={busy} onClick={() => perform(saveTemplate)}>Gem fælles skabelon</button>
      </div>
    </details>}
    {!isNew && <div className="teacher-row">
      <button className="builder-link remove" disabled={busy} onClick={() => perform(remove)}>
        <Icon name="trash" />{template ? 'Slet skabelon' : 'Slet evaluering'}
      </button>
    </div>}
  </div>;
}
