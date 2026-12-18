import type { DraftQuestion, DraftSection } from './draftQuestions';
import { branchItems, ruleProblem } from './branchRules';
import { conditionsFromShowWhen, showWhenFromConditions, type VisibilityCondition } from './visibility';

export function targets(sections: DraftSection[]) {
  return sections.flatMap(s => [s, ...s.questions]);
}

export function invalidOrder(sections: DraftSection[]) {
  const prior = new Set<string>();
  for (const item of targets(sections)) {
    if (conditionsFromShowWhen(item.showWhen).some(c => !prior.has(c.sourceKey))) return item;
    if ('type' in item) prior.add(item.key);
  }
}

// A rule stores row/option indexes. Never silently attach it to the next answer.
export function removeAnswer(sections: DraftSection[], source: DraftQuestion, index: number) {
  function adjust(c: VisibilityCondition) {
    if (c.sourceKey !== source.key) return c;
    if (c.choiceIndexes?.includes(index) || c.matrixItemIndex === index) {
      throw new Error('Dette svar bruges i en forgrening. Ret betingelsen i Forgreninger, før du fjerner det.');
    }
    const shift = (i: number) => i > index ? i - 1 : i;
    if (c.choiceIndexes) return {...c, choiceIndexes: c.choiceIndexes.map(shift)};
    if (c.matrixItemIndex != null) return {...c, matrixItemIndex: shift(c.matrixItemIndex)};
    return c;
  }
  function update<T extends DraftSection | DraftQuestion>(item: T) {
    const rules = conditionsFromShowWhen(item.showWhen);
    return rules.some(c => c.sourceKey === source.key)
      ? {...item, showWhen: showWhenFromConditions(rules.map(adjust))} : item;
  }
  const field = source.type === 'SCALE' ? 'matrixItems' : 'choiceOptions';
  return sections.map(s => ({ ...update(s), questions: s.questions.map(q =>
    q.key === source.key ? {...q, [field]: q[field]?.filter((_, i) => i !== index)} : update(q)) }));
}

export function validateBuilder(sections: DraftSection[]) {
  const questions = sections.flatMap(s => s.questions);
  if (!questions.length) return {key: sections[0].key, message: 'Vælg en spørgsmålstype for at tilføje dit første spørgsmål.'};
  const misplaced = invalidOrder(sections);
  if (misplaced) return {key: misplaced.key, message: 'Vælg et tidligere spørgsmål som kilde i Forgreninger.'};
  const byKey = new Map(branchItems(sections).map(item => [item.key, item]));
  for (const item of targets(sections)) {
    const key = item.key;
    for (const rule of conditionsFromShowWhen(item.showWhen)) {
      const problem = ruleProblem(rule, byKey.get(rule.sourceKey));
      if (problem) return {key, message: 'Ret betingelsen i Forgreninger. ' + problem};
    }
    if (!('type' in item)) {
      if (!item.title.trim()) return {key, message: 'Giv afsnittet et navn.'};
      continue;
    }
    if (!item.text.trim()) return {key, message: item.type === 'SCALE' ? 'Skriv en overskrift til skalaen.' : 'Skriv selve spørgsmålet.'};
    if (item.type === 'SCALE') {
      if (!item.matrixItems?.length || item.matrixItems.some(s => !s.trim())) return {key, message: 'Udfyld eller fjern tomme udsagn. Der skal være mindst ét udsagn.'};
      const labels = item.scaleLabels ?? [];
      if (labels.some(s => s.trim()) && labels.some(s => !s.trim())) return {key, message: 'Giv alle skalatrin en tekst, eller brug kun tal.'};
    }
    if (item.type === 'MULTI_CHOICE' || item.type === 'SINGLE_CHOICE') {
      if ((item.choiceOptions?.length ?? 0) < 2 || item.choiceOptions?.some(s => !s.trim())) {
        return {key, message: 'Udfyld eller fjern tomme svarmuligheder. Der skal være mindst to.'};
      }
    }
  }
}
