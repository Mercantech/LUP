import {
  labelForScaleValue, validateSection, visibleSections,
  type Answer, type Answers, type Evaluation, type Question, type Section,
} from './survey';

export type Step = {
  key: string;
  section: Section;
  question: Question;
  rowIndex?: number;
};

export function stepsFor(evaluation: Evaluation, answers: Answers): Step[] {
  const steps: Step[] = [];
  for (const section of visibleSections(evaluation, answers)) {
    for (const question of section.questions) {
      if (question.type === 'SCALE' && question.matrixItems?.length) {
        question.matrixItems.forEach((_, rowIndex) => {
          steps.push({ key: `${question.id}-${rowIndex}`, section, question, rowIndex });
        });
      } else {
        steps.push({ key: question.id, section, question });
      }
    }
  }
  return steps;
}

function scaleValue({ question, rowIndex }: Step, answers: Answers) {
  const answer = answers[question.id];
  return rowIndex == null ? answer?.scaleValue : answer?.scaleByRow?.[rowIndex];
}

export function isAnswered(step: Step, answers: Answers): boolean {
  const { question } = step;
  const answer = answers[question.id];
  if (question.type === 'SCALE') return scaleValue(step, answers) != null;
  if (question.type === 'TEXT') return !!answer?.textValue?.trim();
  return !!answer?.choiceIndexes?.length;
}

export function answerLabel(step: Step, answers: Answers): string {
  const { question } = step;
  const answer = answers[question.id];
  if (question.type === 'SCALE') {
    const n = scaleValue(step, answers);
    if (n == null) return '';
    return labelForScaleValue(n, question.scaleMin ?? 1, question.scaleLabels) ?? String(n);
  }
  if (question.type === 'TEXT') return answer?.textValue?.trim() ?? '';
  return (answer?.choiceIndexes ?? []).map(i => question.choiceOptions[i]).join(', ');
}

// Each matrix row is one step, but the survey contract groups them by question.
export function setStepAnswer({ question, rowIndex }: Step, answers: Answers, value: Answer): Answers {
  const next = { ...answers };
  if (rowIndex != null) {
    const rows = { ...answers[question.id]?.scaleByRow };
    if (value.scaleValue == null) delete rows[rowIndex];
    else rows[rowIndex] = value.scaleValue;
    if (Object.keys(rows).length) next[question.id] = { scaleByRow: rows };
    else delete next[question.id];
  } else if (value.scaleValue != null || value.choiceIndexes?.length || value.textValue) {
    next[question.id] = value;
  } else {
    delete next[question.id];
  }
  return next;
}

export function validateStep(step: Step, answers: Answers): string {
  const { section, question, rowIndex } = step;
  if (!question.required || isAnswered(step, answers)) return '';
  if (rowIndex != null) return `Vælg en vurdering for “${question.matrixItems[rowIndex]}”.`;
  return validateSection({ ...section, questions: [question] }, answers)?.message ?? '';
}
