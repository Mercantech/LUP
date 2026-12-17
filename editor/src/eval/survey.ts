// Public survey contract and rules adapted from Mercantech/Evaluering (71746e9),
// apps/web/src/lib/{api,visibility,scale}.ts and app/s/[code]/page.tsx.
// PublicService already normalizes showWhen, question options and display order.
export type Question = {
  id: string;
  type: 'SCALE' | 'TEXT' | 'SINGLE_CHOICE' | 'MULTI_CHOICE' | 'YES_NO';
  text: string;
  scaleMin: number | null;
  scaleMax: number | null;
  scaleLabels: string[];
  matrixItems: string[];
  choiceOptions: string[];
  order: number;
  required: boolean;
  sectionId?: string;
  stableKey?: string;
  showWhen?: ShowWhen | null;
};

export type Section = {
  id: string;
  title: string;
  order: number;
  stableKey?: string;
  showWhen?: ShowWhen | null;
  questions: Question[];
};

type EvaluationInfo = { id: string; title: string; classLabel: string; code: string };
export type Evaluation = EvaluationInfo & {
  open: true;
  status: 'OPEN';
  sections: Section[];
  questions?: Question[];
};
export type ClosedEvaluation = EvaluationInfo & { open: false; status: 'DRAFT' | 'CLOSED' };
export type EvaluationLookup = Evaluation | ClosedEvaluation;
export type Answers = Record<string, Answer>;
export type ValidationError = { questionId: string; message: string; rowIndex?: number };

export function scaleValues(min: number, max: number): number[] {
  const values: number[] = [];
  for (let i = min; i <= max; i++) values.push(i);
  return values;
}

export function labelForScaleValue(
  value: number,
  min: number,
  labels: string[] | null | undefined,
): string | null {
  if (!labels || labels.length === 0) return null;
  const idx = value - min;
  const label = labels[idx];
  return label?.trim() ? label.trim() : null;
}

export type VisibilityOp =
  | 'choiceEquals'
  | 'choiceIn'
  | 'choiceIncludesAny'
  | 'choiceIncludesAll'
  | 'scaleEq'
  | 'scaleLt'
  | 'scaleLte'
  | 'scaleGt'
  | 'scaleGte'
  | 'scaleAnyRowLt'
  | 'scaleAnyRowLte'
  | 'scaleAnyRowGt'
  | 'scaleAnyRowGte'
  | 'answered'
  | 'empty';

export type VisibilityCondition = {
  sourceKey: string;
  op: VisibilityOp;
  choiceIndexes?: number[];
  scaleValue?: number;
  matrixItemIndex?: number;
};

export type ShowWhen =
  | VisibilityCondition
  | { anyOf: VisibilityCondition[] };

export type Answer = {
  choiceIndexes?: number[];
  scaleValue?: number;
  scaleByRow?: Record<number, number>;
  textValue?: string;
};

function asConditionList(showWhen: ShowWhen | null | undefined): VisibilityCondition[] {
  if (!showWhen) return [];
  if ('anyOf' in showWhen && Array.isArray(showWhen.anyOf)) {
    return showWhen.anyOf;
  }
  return [showWhen as VisibilityCondition];
}

function hasAnswer(answer: Answer | undefined): boolean {
  if (!answer) return false;
  if (answer.choiceIndexes && answer.choiceIndexes.length > 0) return true;
  if (answer.scaleValue !== null && answer.scaleValue !== undefined) return true;
  if (answer.scaleByRow && Object.keys(answer.scaleByRow).length > 0) return true;
  if (answer.textValue && answer.textValue.trim()) return true;
  return false;
}

function compareScale(op: VisibilityOp, left: number, right: number): boolean {
  switch (op) {
    case 'scaleEq':
      return left === right;
    case 'scaleLt':
    case 'scaleAnyRowLt':
      return left < right;
    case 'scaleLte':
    case 'scaleAnyRowLte':
      return left <= right;
    case 'scaleGt':
    case 'scaleAnyRowGt':
      return left > right;
    case 'scaleGte':
    case 'scaleAnyRowGte':
      return left >= right;
    default:
      return false;
  }
}

function evaluateCondition(
  condition: VisibilityCondition,
  answersByKey: Map<string, Answer>,
): boolean {
  const answer = answersByKey.get(condition.sourceKey);
  const op = condition.op;

  if (op === 'answered') return hasAnswer(answer);
  if (op === 'empty') return !hasAnswer(answer);
  if (!answer) return false;

  if (
    op === 'choiceEquals' ||
    op === 'choiceIn' ||
    op === 'choiceIncludesAny' ||
    op === 'choiceIncludesAll'
  ) {
    const selected = answer.choiceIndexes ?? [];
    const wanted = condition.choiceIndexes ?? [];
    if (wanted.length === 0) return false;
    if (op === 'choiceEquals') {
      return selected.length === 1 && selected[0] === wanted[0];
    }
    if (op === 'choiceIn') {
      return selected.some((i) => wanted.includes(i));
    }
    if (op === 'choiceIncludesAny') {
      return wanted.some((i) => selected.includes(i));
    }
    return wanted.every((i) => selected.includes(i));
  }

  const threshold = condition.scaleValue;
  if (threshold === undefined || threshold === null) return false;

  if (
    op === 'scaleAnyRowLt' ||
    op === 'scaleAnyRowLte' ||
    op === 'scaleAnyRowGt' ||
    op === 'scaleAnyRowGte'
  ) {
    const rows = answer.scaleByRow ?? {};
    const values = Object.values(rows);
    if (values.length === 0 && answer.scaleValue != null) {
      values.push(answer.scaleValue);
    }
    return values.some((v) => compareScale(op, v, threshold));
  }

  if (
    op === 'scaleEq' ||
    op === 'scaleLt' ||
    op === 'scaleLte' ||
    op === 'scaleGt' ||
    op === 'scaleGte'
  ) {
    let value: number | undefined;
    if (
      condition.matrixItemIndex !== undefined &&
      condition.matrixItemIndex !== null
    ) {
      value = answer.scaleByRow?.[condition.matrixItemIndex];
    } else if (answer.scaleValue != null) {
      value = answer.scaleValue;
    } else if (answer.scaleByRow) {
      const vals = Object.values(answer.scaleByRow);
      if (vals.length === 1) value = vals[0];
    }
    if (value === undefined) return false;
    return compareScale(op, value, threshold);
  }

  return false;
}

function isVisible(
  showWhen: ShowWhen | null | undefined,
  answersByKey: Map<string, Answer>,
): boolean {
  const conditions = asConditionList(showWhen);
  if (conditions.length === 0) return true;
  return conditions.some((c) => evaluateCondition(c, answersByKey));
}

export function visibleSections(evaluation: Evaluation, answers: Answers): Section[] {
  const sections = evaluation.sections?.length ? evaluation.sections : [
    { id: 'default', order: 0, title: 'Spørgsmål', questions: evaluation.questions ?? [] },
  ];
  // Evaluering only allows references to earlier questions. A single forward pass
  // prevents a hidden answer from opening a later branch, even on the first render.
  const answersByKey = new Map<string, Answer>();
  const visible: Section[] = [];
  for (const section of sections) {
    if (!isVisible(section.showWhen, answersByKey)) continue;
    const questions = section.questions.filter(question => {
      if (!isVisible(question.showWhen, answersByKey)) return false;
      const answer = answers[question.id];
      if (answer) answersByKey.set(question.stableKey || question.id, answer);
      return true;
    });
    if (questions.length) visible.push({ ...section, questions });
  }
  return visible;
}

export function retainVisibleAnswers(sections: Section[], answers: Answers): Answers {
  const ids = new Set(sections.flatMap(s => s.questions.map(q => q.id)));
  const entries = Object.entries(answers);
  const visible = entries.filter(([id]) => ids.has(id));
  return entries.length === visible.length ? answers : Object.fromEntries(visible);
}

export function validateSection(section: Section, answers: Answers): ValidationError | null {
  for (const q of section.questions) {
    if (!q.required) continue;
    const answer = answers[q.id];
    if (q.type === 'SCALE' && q.matrixItems?.length) {
      const rowIndex = q.matrixItems.findIndex((_, i) => answer?.scaleByRow?.[i] == null);
      if (rowIndex !== -1) {
        return { questionId: q.id, rowIndex, message: `Vælg en vurdering for “${q.matrixItems[rowIndex]}”.` };
      }
    } else if (q.type === 'SCALE') {
      if (answer?.scaleValue == null) return { questionId: q.id, message: 'Vælg en vurdering.' };
    } else if (q.type === 'TEXT') {
      if (!answer?.textValue?.trim()) return { questionId: q.id, message: 'Skriv dit svar.' };
    } else if (!answer?.choiceIndexes?.length) {
      return { questionId: q.id, message: q.type === 'MULTI_CHOICE' ? 'Vælg mindst ét svar.' : 'Vælg et svar.' };
    }
  }
  return null;
}

type SubmittedAnswer = { questionId: string } & (
  | { textValue: string }
  | { choiceIndexes: number[] }
  | { scaleValue: number; matrixItemIndex?: number }
);

export function buildPayload(evaluation: Evaluation, answers: Answers): { answers: SubmittedAnswer[] } {
  const payload: SubmittedAnswer[] = [];
  for (const section of visibleSections(evaluation, answers)) {
    for (const q of section.questions) {
      const questionId = q.id;
      const answer = answers[questionId];
      if (!answer) continue;
      if (q.type === 'TEXT') {
        const textValue = answer.textValue?.trim();
        if (textValue) payload.push({ questionId, textValue });
      } else if (q.type === 'SCALE') {
        if (q.matrixItems?.length) {
          q.matrixItems.forEach((_, matrixItemIndex) => {
            const scaleValue = answer.scaleByRow?.[matrixItemIndex];
            if (scaleValue != null) payload.push({ questionId, matrixItemIndex, scaleValue });
          });
        } else if (answer.scaleValue != null) {
          payload.push({ questionId, scaleValue: answer.scaleValue });
        }
      } else if (answer.choiceIndexes?.length) {
        payload.push({ questionId, choiceIndexes: [...new Set(answer.choiceIndexes)] });
      }
    }
  }
  return { answers: payload };
}
