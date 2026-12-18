import { useEffect, useId, useRef, useState } from 'react';
import { Link } from '../workspace';
import type { SectionInput, Template } from '../lib/api';
import { ResultIcon as Icon } from './ResultIcon';
import { TemplateQuestions } from './TemplateQuestions';

function sectionsOf(template: Template) {
  return Array.isArray(template.structure) ? template.structure.filter(Boolean) : [];
}

function questionsOf(section: SectionInput) {
  return Array.isArray(section.questions) ? section.questions.filter(Boolean) : [];
}

export function templateSearchText(template: Template) {
  return [template.name, template.description, ...sectionsOf(template).flatMap(s => [
    s.title, ...questionsOf(s).flatMap(q => [q.text, ...(Array.isArray(q.matrixItems) ? q.matrixItems : [])]),
  ])].join(' ');
}

function UseTemplate({ template }: {template: Template}) {
  return <Link className="btn template-use" href={'evaluations/new?templateId=' + encodeURIComponent(template.id)}
    aria-label={'Brug skabelon ' + template.name}>Brug skabelon<Icon name="next" /></Link>;
}

function TemplatePreview({ template, close }: {template: Template; close: () => void}) {
  const title = useId();
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const node = dialog.current!;
    node.showModal();
    return () => node.close();
  }, []);

  return <dialog ref={dialog} className="template-preview" aria-labelledby={title} onClose={close}
    onClick={event => { if (event.target === event.currentTarget) dialog.current?.close(); }}>
    <header>
      <h2 id={title}>{template.name}</h2>
      <button className="btn ghost" aria-label="Luk forhåndsvisning" onClick={() => dialog.current?.close()}><Icon name="close" /></button>
    </header>
    <div className="preview-scroll" tabIndex={0} role="region" aria-label="Spørgsmål i skabelonen">
      {template.description && <p>{template.description}</p>}
      <TemplateQuestions template={template} />
    </div>
    <footer>
      <small>Du får din egen kopi, som du kan tilpasse.</small>
      <UseTemplate template={template} />
    </footer>
  </dialog>;
}

export function TemplateCard({template}: {template: Template}) {
  const [preview, setPreview] = useState(false);
  const sections = sectionsOf(template);
  const questions = sections.flatMap(questionsOf);
  const statements = questions.reduce((n, q) => n + (q.type === 'SCALE' ? q.matrixItems?.length ?? 0 : 0), 0);
  const cover = questions.length <= 3 ? 'idea' : questions.length <= 7 ? 'checkpoint' : 'sketch';
  return <li className="template-record">
    <div className={'template-cover ' + cover}>
      <div>
        <strong>{questions.length}</strong> spørgsmål
        <span>{sections.length} afsnit{statements > 0 && ' · ' + statements + '\u00a0udsagn'}</span>
      </div>
      <img src={'/images/characters/lupp/reactions/' + cover + '.webp'} loading="lazy" alt="" width="134" height="134" />
    </div>
    <div className="template-body">
      <h2>{template.name}</h2>
      {template.description && <p>{template.description}</p>}
      <div className="template-meta">
        <small>Opdateret {new Date(template.updatedAt).toLocaleDateString('da-DK', {day:'numeric', month:'short', year:'numeric'})}</small>
        <Link href={'templates/' + template.id} aria-label={'Redigér den fælles skabelon ' + template.name}><Icon name="edit" /> Redigér</Link>
      </div>
      <div className="template-actions">
        <button className="btn ghost" aria-haspopup="dialog" aria-label={'Se spørgsmål i ' + template.name}
          onClick={() => setPreview(true)}><Icon name="eye" />Se spørgsmål</button>
        <UseTemplate template={template} />
      </div>
    </div>
    {preview && <TemplatePreview template={template} close={() => setPreview(false)} />}
  </li>;
}
