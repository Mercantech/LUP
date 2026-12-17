import { useEffect, useState, type FormEvent } from 'react';
import { Link, errorText, useDraft, useWorkspace } from '../workspace';
import type { Template } from '../lib/api';

export default function NewEvaluation({preset}: {preset: string}) {
  const {api, drafts, router} = useWorkspace();
  const key = 'new/' + preset;
  const [form, setForm] = useDraft(key, {title: '', classLabel: '', code: '', templateId: preset});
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

  return <div className="stack new-evaluation">
    <Link href="" className="brand">Evalueringer</Link>
    <h1>Ny evaluering</h1>
    <form className="panel stack" onSubmit={submit}>
      <div className="topbar"><h2>Vælg udgangspunkt</h2><Link href="templates">Fælles skabeloner</Link></div>
      <div className="template-picker">
        <button type="button" className="template-option" aria-pressed={!form.templateId} onClick={() => choose('')}>
          <strong>Tom evaluering</strong>
          <span>Start med dine egne spørgsmål</span>
        </button>
        {templates?.map(t => <button type="button" className="template-option" key={t.id}
          aria-pressed={t.id === form.templateId} onClick={() => choose(t.id, t.name)}>
          <strong>{t.name}</strong>
          <span>{t.description || `${t.structure?.reduce((n, s) => n + (s.questions?.length || 0), 0)} spørgsmål`}</span>
        </button>)}
      </div>
      {!templates && !error && <p>Henter skabeloner…</p>}
      <label className="field">Titel
        <input required placeholder="Fx Midtvejsevaluering" value={form.title} onChange={(e) => setForm({...form, title: e.target.value})} />
      </label>
      <div className="field-pair">
        <label className="field">Hold
          <input required placeholder="Fx GF2" value={form.classLabel} onChange={(e) => setForm({...form, classLabel: e.target.value})} />
        </label>
        <label className="field">Egen kode (valgfri)
          <input placeholder="LUP kan vælge en kode" value={form.code} autoComplete="off" spellCheck={false}
            onChange={(e) => setForm({...form, code: e.target.value.toUpperCase().replace(/[^A-HJ-NP-Z2-9]/g, '')})}
            minLength={4} maxLength={12} />
          <small>4–12 tegn uden I, O, 0 og 1.</small>
        </label>
      </div>
      {error && <p role="alert" className="error">{error}</p>}
      <div className="topbar">
        <p>Du kan redigere kladden, før du åbner for svar.</p>
        <button type="submit" className="btn" disabled={busy || !form.title.trim() || !form.classLabel.trim()}>
          {busy ? 'Opretter…' : form.templateId ? 'Opret fra skabelon' : 'Opret evaluering'}
        </button>
      </div>
    </form>
  </div>;
}
