import type { ReactNode } from 'react';
import type { QuestionInput, Template } from '../lib/api';
import { questionTypeLabel } from '../lib/questionTypes';
import { formatScaleAnswer, scaleValues } from '../lib/scale';
import { conditionsFromShowWhen, normalizeShowWhen, type ShowWhen, type VisibilityCondition } from '../lib/visibility';

function ordered<T extends { order?: number }>(items: T[]) {
  if (!Array.isArray(items)) return [];
  return items.map((item, index) => ({ item, index }))
    .filter(({ item }) => item && typeof item === 'object')
    .sort((a, b) => (a.item.order ?? a.index) - (b.item.order ?? b.index));
}

function choices(q: QuestionInput) {
  if (q.type === 'YES_NO') return ['Ja', 'Nej'];
  return Array.isArray(q.choiceOptions) ? q.choiceOptions : [];
}

const comparisons: Partial<Record<VisibilityCondition['op'], string>> = {
  scaleEq: 'præcis', scaleLt: 'under', scaleLte: 'højst', scaleGt: 'over', scaleGte: 'mindst',
  scaleAnyRowLt: 'under', scaleAnyRowLte: 'højst', scaleAnyRowGt: 'over', scaleAnyRowGte: 'mindst',
};

export function describe(condition: VisibilityCondition, source?: QuestionInput) {
  if (!source) return 'en betingelse fra et ukendt spørgsmål er opfyldt';
  const { op, choiceIndexes, matrixItemIndex, scaleValue } = condition;
  const title = `“${source.text.trim() || 'Spørgsmål uden titel'}”`;
  if (op === 'answered') return `${title} er besvaret`;
  if (op === 'empty') return `${title} er ubesvaret`;
  if (op.startsWith('choice') && Array.isArray(choiceIndexes) && choiceIndexes.length) {
    const options = choices(source);
    const selected = choiceIndexes.map(i => `“${options[i]?.trim() || 'Valg ' + (i + 1)}”`);
    if (op === 'choiceEquals') return source.type === 'MULTI_CHOICE'
      ? `eleven kun vælger ${selected[0]} i ${title}`
      : `svaret på ${title} er ${selected[0]}`;
    const all = op === 'choiceIncludesAll';
    const names = new Intl.ListFormat('da-DK', { type: all ? 'conjunction' : 'disjunction' }).format(selected);
    return `${names} er valgt i ${title}`;
  }
  if (comparisons[op] && scaleValue != null) {
    const row = matrixItemIndex != null ? source.matrixItems?.[matrixItemIndex] : null;
    const subject = op.startsWith('scaleAnyRow') ? `mindst ét udsagn i ${title}` : row ? `“${row}”` : title;
    const value = formatScaleAnswer(scaleValue, source.scaleMin, source.scaleLabels);
    return `eleven vurderer ${subject} til ${comparisons[op]} ${value}`;
  }
  return `betingelsen for ${title} er opfyldt`;
}

function QuestionPreview({ question, children }: { question: QuestionInput; children: ReactNode }) {
  const scale = question.type === 'SCALE';
  const min = question.scaleMin ?? 1;
  const max = question.scaleMax ?? 5;
  const rows = scale && Array.isArray(question.matrixItems) ? question.matrixItems : [];
  const validRange = Number.isSafeInteger(min) && Number.isSafeInteger(max) && min >= 0 && max > min && max - min <= 100;
  const options = scale && validRange
    ? scaleValues(min, max).map(value => formatScaleAnswer(value, min, question.scaleLabels))
    : choices(question);
  return <>
    <strong>{question.text}</strong>
    <small>{questionTypeLabel(question.type)}{scale && ` ${min}–${max}`} · {question.required === false ? 'Valgfrit' : 'Obligatorisk'}</small>
    {children}
    {rows.length > 0 && !(rows.length === 1 && rows[0] === question.text) &&
      <ul className="template-rows" aria-label="Udsagn">{rows.map((row, i) => <li key={i}>{row}</li>)}</ul>}
    {options.length > 0 && <ul className="template-options" aria-label={scale ? 'Skalatrin' : 'Svarmuligheder'}>
      {options.map((option, i) => <li key={i}>{option}</li>)}
    </ul>}
  </>;
}

export function TemplateQuestions({ template }: { template: Template }) {
  const sections = ordered(template.structure).map(({ item, index }) => ({
    section: item, index, questions: ordered(item.questions),
  }));
  const sources = new Map<string, QuestionInput>();
  for (const { questions, index } of sections) {
    for (const { item, index: qIndex } of questions) {
      sources.set(item.stableKey?.trim() || `q-${index}-${qIndex}`, item);
    }
  }
  function condition(rule?: ShowWhen | null) {
    const conditions = conditionsFromShowWhen(normalizeShowWhen(rule));
    if (!conditions.length) return null;
    const reasons = conditions.map(c => describe(c, sources.get(c.sourceKey)));
    return <p className="template-condition">Vises kun, når {reasons.join(' eller ')}.</p>;
  }

  return <div className="template-questions">
    {!sections.length && <p>Skabelonen indeholder ingen spørgsmål.</p>}
    {sections.map(({ section, index, questions }, i) => <section key={index}>
      <h3>{i + 1}. {section.title}</h3>
      {condition(section.showWhen)}
      {questions.length === 0 ? <p>Ingen spørgsmål i dette afsnit.</p> : <ol>
        {questions.map(({ item, index: qIndex }) => <li key={qIndex}>
          <QuestionPreview question={item}>{condition(item.showWhen)}</QuestionPreview>
        </li>)}
      </ol>}
    </section>)}
  </div>;
}
