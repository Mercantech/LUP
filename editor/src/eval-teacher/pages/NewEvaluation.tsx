import { useEffect, useState, type FormEvent } from 'react';
import { Link, errorText, useDraft, useWorkspace } from '../workspace';
import { ResultIcon as Icon } from '../components/ResultIcon';
import { TemplateQuestions } from '../components/TemplateQuestions';
import { templateSearchText } from '../components/TemplateCard';
import type { Template } from '../lib/api';

export default function NewEvaluation({preset}: {preset: string}) {
  const {api, drafts, router} = useWorkspace();
  const key = 'new/' + preset;
  const [form, setForm] = useDraft(key, {title: '', classLabel: '', code: '', templateId: preset});
  const [query, setQuery] = useState('');
  const [templates, setTemplates] = useState<Template[]>();
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api.listTemplates().then((items) => {
      setTemplates(items);
      if (preset) {
        setForm(current => {
          const selected = items.find(t => t.id === current.templateId);
          return selected && !current.title ? {...current, title: selected.name} : current;
        });
      }
    }).catch(err => setError(errorText(err)));
  }, [api, preset, setForm]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setError('');
    setBusy(true);
    try {
      const evaluation = await api.createEvaluation({
        title: form.title.trim(), classLabel: form.classLabel.trim(),
        templateId: form.templateId || undefined, code: form.code || undefined,
      });
      drafts.delete(key);
      await router.push('evaluations/' + evaluation.id);
    } catch (err) {
      setError(errorText(err));
      setBusy(false);
    }
  }

  function choose(templateId: string, name = '') {
    const autoTitle = !form.title.trim() || templates?.some(t => t.name === form.title);
    setForm({...form, templateId, title: autoTitle ? name : form.title});
  }

  const chosen = templates?.find(t => t.id === form.templateId);
  const missing = !!form.templateId && !chosen;
  const filtered = templates?.filter(t => templateSearchText(t).toLocaleLowerCase('da-DK').includes(query.trim().toLocaleLowerCase('da-DK')));
  return <div className="stack new-evaluation">
    <Link href="" className="builder-link"><Icon name="back" />Mine evalueringer</Link>
    <header className="builder-head">
      <img src="/images/characters/lupp/reactions/idea.webp" alt="" width="78" height="78" />
      <div>
        <h1>Ny evaluering</h1>
        <p>Start med dine egne spørgsmål, eller tilpas en fælles skabelon til dit hold.</p>
      </div>
    </header>
    <form className="creation-grid" onSubmit={submit}>
      <section className="panel creation-options">
        <div className="builder-flex"><h2>Vælg udgangspunkt</h2><Link href="templates">Fælles skabeloner</Link></div>
        {(templates?.length ?? 0) > 4 && <input aria-label="Søg i skabeloner" type="search" placeholder="Søg i skabeloner og spørgsmål"
          value={query} onChange={e => setQuery(e.target.value)} />}
        <div className="template-picker">
          <button type="button" className="template-option" aria-pressed={!form.templateId} onClick={() => choose('')}>
            <span className="type-symbol"><Icon name="plus" /></span>
            <span><strong>Tom evaluering</strong>Byg selv fra bunden</span><Icon name="check" />
          </button>
          {filtered?.map(t => <button type="button" className="template-option" key={t.id}
            aria-pressed={t.id === form.templateId} onClick={() => choose(t.id, t.name)}>
            <span className="type-symbol"><Icon name="sheets" /></span>
            <span><strong>{t.name}</strong>{t.structure?.length ?? 0} afsnit · {t.structure?.reduce((n, s) => n + (s.questions?.length ?? 0), 0) ?? 0} spørgsmål</span>
            <Icon name="check" />
          </button>)}
          {!!query && !filtered?.length && <p>Ingen skabeloner matcher søgningen.</p>}
        </div>
        {!templates && !error && <p>Henter skabeloner…</p>}
      </section>
      <section className="panel stack creation-details">
        <h2>Din kladde</h2>
        {chosen && <details className="chosen-preview" key={chosen.id}>
          <summary>Se spørgsmål fra “{chosen.name}”</summary>
          {chosen.description && <p>{chosen.description}</p>}
          <TemplateQuestions template={chosen} />
        </details>}
        {missing && templates && <p role="alert" className="error">Skabelonen er ikke tilgængelig. Vælg et nyt udgangspunkt.</p>}
        <label className="field">Titel
          <input required placeholder="Fx Midtvejsevaluering" value={form.title} onChange={e => setForm({...form, title: e.target.value})} />
        </label>
        <div className="field-pair">
          <label className="field">Hold
            <input required placeholder="Fx GF2" value={form.classLabel} onChange={e => setForm({...form, classLabel: e.target.value})} />
          </label>
          <label className="field">Egen kode (valgfri)
            <input placeholder="Automatisk" value={form.code} autoComplete="off" spellCheck={false}
              onChange={e => setForm({...form, code: e.target.value.toUpperCase().replace(/[^A-HJ-NP-Z2-9]/g, '')})}
              minLength={4} maxLength={12} />
            <small>4–12 tegn uden I, O, 0 og 1.</small>
          </label>
        </div>
        {error && <p role="alert" className="error">{error}</p>}
        <button type="submit" className="btn" disabled={busy || missing || !form.title.trim() || !form.classLabel.trim()}>
          {busy ? 'Opretter…' : form.templateId ? 'Opret fra skabelon' : 'Opret evaluering'}<Icon name="arrow" />
        </button>
        <small>Eleverne kan først svare, når du åbner evalueringen.</small>
      </section>
    </form>
  </div>;
}
