import type { DraftQuestion, DraftSection } from './draftQuestions';
import { scaleValues } from './scale';
import {
  conditionsFromShowWhen, showWhenFromConditions, type VisibilityCondition as Rule, type VisibilityOp,
} from './visibility';

export type BranchItem = {
  key: string;
  index: number;
  number: string;
  title: string;
  rules: Rule[];
  question?: DraftQuestion;
};

// Preserve the service's order: a section precedes its own questions.
export function branchItems(sections: DraftSection[]) {
  const items: BranchItem[] = [];
  sections.forEach((section, i) => {
    items.push({
      key: section.key, index: items.length, number: 'Afsnit ' + (i + 1),
      title: section.title.trim() || 'Uden titel', rules: conditionsFromShowWhen(section.showWhen),
    });
    section.questions.forEach((question, j) => items.push({
      key: question.key, index: items.length, number: (i + 1) + '.' + (j + 1), question,
      title: question.text.trim() || 'Spørgsmål uden titel', rules: conditionsFromShowWhen(question.showWhen),
    }));
  });
  return items;
}

export function setRules(sections: DraftSection[], targetKey: string, rules: Rule[]) {
  const showWhen = showWhenFromConditions(rules);
  return sections.map(section => {
    if (section.key === targetKey) return { ...section, showWhen };
    if (!section.questions.some(q => q.key === targetKey)) return section;
    return { ...section, questions: section.questions.map(q => q.key === targetKey ? { ...q, showWhen } : q) };
  });
}

export function choiceLabels(q: DraftQuestion) {
  return q.type === 'YES_NO' ? ['Ja', 'Nej'] : q.choiceOptions ?? [];
}

export function scaleSteps(q: DraftQuestion) {
  const min = q.scaleMin ?? 1, max = q.scaleMax ?? 5;
  return Number.isSafeInteger(min) && Number.isSafeInteger(max) && min >= 0 && max > min && max - min <= 100
    ? scaleValues(min, max) : [];
}

export const comparisons = [
  ['scaleLt', 'scaleAnyRowLt', 'Under'],
  ['scaleLte', 'scaleAnyRowLte', 'Højst'],
  ['scaleEq', null, 'Præcis'],
  ['scaleGte', 'scaleAnyRowGte', 'Mindst'],
  ['scaleGt', 'scaleAnyRowGt', 'Over'],
] as const;

export function suggestedRule(q: DraftQuestion): Rule {
  const sourceKey = q.key;
  if (q.type === 'TEXT') return { sourceKey, op: 'answered' };
  if (q.type === 'SCALE') {
    const steps = scaleSteps(q);
    const op = (q.matrixItems?.length ?? 0) > 1 ? 'scaleAnyRowLte' : 'scaleLte';
    return { sourceKey, op, scaleValue: steps[Math.floor((steps.length - 1) / 2)] };
  }
  return { sourceKey, op: q.type === 'MULTI_CHOICE' ? 'choiceIncludesAny' : 'choiceEquals', choiceIndexes: [0] };
}

// Operators apply to either one specific statement or any statement. There
// is no "any equals" operator, so offer exact matches only for a single row.
export function selectRow(rule: Rule, index: number): Rule {
  const pair = comparisons.find(([one, any]) => rule.op === one || rule.op === any);
  if (index < 0) {
    return { sourceKey: rule.sourceKey, op: pair?.[1] ?? 'scaleAnyRowLte', scaleValue: rule.scaleValue };
  }
  return { ...rule, op: pair?.[0] ?? 'scaleLte', matrixItemIndex: index };
}

export function changeOperator(q: DraftQuestion, rule: Rule, op: VisibilityOp): Rule {
  const sourceKey = q.key;
  if (op === 'answered' || op === 'empty') return { sourceKey, op };
  const initial = suggestedRule(q);
  if (op.startsWith('choice')) {
    const indexes = rule.choiceIndexes ?? initial.choiceIndexes ?? [];
    return { sourceKey, op, choiceIndexes: op === 'choiceEquals' ? indexes.slice(0, 1) : indexes };
  }
  return {
    sourceKey, op, scaleValue: rule.scaleValue ?? initial.scaleValue,
    matrixItemIndex: op.startsWith('scaleAnyRow') ? undefined : rule.matrixItemIndex,
  };
}

export function ruleProblem(rule: Rule, source?: BranchItem): string {
  const q = source?.question;
  if (!q) return 'Vælg et tidligere spørgsmål.';
  if (rule.op === 'empty' || rule.op === 'answered') return '';
  if (q.type === 'SCALE' && rule.op.startsWith('scale')) {
    const rows = q.matrixItems ?? [];
    if (!rule.op.startsWith('scaleAnyRow') && (rule.matrixItemIndex != null
      ? !rows[rule.matrixItemIndex]?.trim() : rows.length > 1)) return 'Vælg det udsagn, som eleven skal vurdere.';
    const values = scaleSteps(q);
    if (!values.length) return 'Ret skalaen på spørgsmålet først.';
    if (rule.scaleValue == null || !values.includes(rule.scaleValue)) return 'Vælg et trin på skalaen.';
    if ((rule.op.endsWith('Lt') && rule.scaleValue === values[0]) ||
        (rule.op.endsWith('Gt') && rule.scaleValue === values.at(-1))) return 'Intet svar opfylder betingelsen. Vælg et andet trin.';
    return '';
  }
  if (rule.op.startsWith('choice') && q.type !== 'TEXT' && q.type !== 'SCALE') {
    const options = choiceLabels(q);
    if (!options.some(option => option.trim())) return 'Skriv først svarmulighederne på spørgsmålet.';
    if (!rule.choiceIndexes?.length || rule.choiceIndexes.some(i => !options[i]?.trim())) return 'Vælg et svar.';
    return '';
  }
  return 'Spørgsmålstypen er ændret. Vælg en ny betingelse.';
}

export function sameRule(a: Rule, b: Rule) {
  if (a.sourceKey !== b.sourceKey || a.op !== b.op) return false;
  if (a.op.startsWith('choice')) {
    if (a.op === 'choiceEquals') return a.choiceIndexes?.[0] === b.choiceIndexes?.[0];
    const indexes = new Set(a.choiceIndexes);
    return indexes.size === b.choiceIndexes?.length && b.choiceIndexes.every(i => indexes.has(i));
  }
  if (a.op.startsWith('scale')) return a.scaleValue === b.scaleValue &&
    (a.op.startsWith('scaleAnyRow') || a.matrixItemIndex === b.matrixItemIndex);
  return true;
}
