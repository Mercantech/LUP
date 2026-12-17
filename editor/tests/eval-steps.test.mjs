import assert from 'node:assert/strict';
import { registerHooks } from 'node:module';
import test from 'node:test';
import { buildPayload, retainVisibleAnswers, visibleSections } from '../src/eval/survey.ts';

// Node needs the explicit extension for the same TypeScript module Vite resolves.
const resolver = registerHooks({
  resolve(specifier, context, next) {
    return next(specifier === './survey' ? './survey.ts' : specifier, context);
  },
});
const { stepsFor, isAnswered, answerLabel, setStepAnswer, validateStep } = await import('../src/eval/steps.ts');
resolver.deregister();

const matrix = {
  id: 'scale', stableKey: 'rating', type: 'SCALE', text: 'Hvordan var det?', required: true,
  scaleMin: 0, scaleMax: 2, scaleLabels: [' Lav ', '', 'Høj'], matrixItems: ['Tempo', 'Sværhedsgrad'],
};
const text = { id: 'text', type: 'TEXT', text: 'Hvad ville du ændre?', required: true };
const choice = { id: 'choice', type: 'YES_NO', required: true, choiceOptions: ['Ja', 'Nej'] };

test('matrix rows advance independently and clearing one rating preserves every other answer', () => {
  const form = { sections: [{ id: 'one', questions: [matrix, text] }] };
  const [first, second, last] = stepsFor(form, {});
  assert.deepEqual([first.key, second.key, last.key], ['scale-0', 'scale-1', 'text']);
  assert.equal(first.section, second.section);
  assert.equal(first.question, second.question);
  const before = { text: { textValue: 'Gem mig' } };
  const partial = setStepAnswer(first, before, { scaleValue: 0 });
  assert.equal(isAnswered(first, partial), true);
  assert.equal(isAnswered(second, partial), false);
  assert.equal(validateStep(first, partial), '');
  assert.match(validateStep(second, partial), /Sværhedsgrad/);
  assert.equal(answerLabel(first, partial), 'Lav');
  assert.equal(answerLabel(second, partial), '');
  const complete = setStepAnswer(second, partial, { scaleValue: 1 });
  assert.equal(answerLabel(second, complete), '1');
  assert.equal(validateStep(second, complete), '');
  const cleared = setStepAnswer(first, complete, {});
  assert.equal(answerLabel(first, cleared), '');
  assert.equal(validateStep(second, cleared), '');
  assert.deepEqual(cleared.scale, { scaleByRow: { 1: 1 } });
  assert.deepEqual(setStepAnswer(second, cleared, {}), before);
  assert.deepEqual(partial.scale, { scaleByRow: { 0: 0 } });
  assert.deepEqual(buildPayload(form, complete).answers, [
    { questionId: 'scale', matrixItemIndex: 0, scaleValue: 0 },
    { questionId: 'scale', matrixItemIndex: 1, scaleValue: 1 },
    { questionId: 'text', textValue: 'Gem mig' },
  ]);
});

test('editing a branch changes the visible steps without moving answers between questions', () => {
  const form = { sections: [
    { id: 'start', questions: [choice, { ...matrix, showWhen: {
      sourceKey: 'choice', op: 'choiceEquals', choiceIndexes: [0],
    } }] },
    { id: 'extra', questions: [text], showWhen: {
      sourceKey: 'rating', op: 'scaleEq', matrixItemIndex: 1, scaleValue: 0,
    } },
    { id: 'end', questions: [{ id: 'last', type: 'TEXT', required: false }] },
  ] };
  const keys = answers => stepsFor(form, answers).map(s => s.key);
  const before = { last: { textValue: 'Tak' } };
  assert.deepEqual(keys(before), ['choice', 'last']);
  const [start] = stepsFor(form, before);
  const yes = setStepAnswer(start, before, { choiceIndexes: [0] });
  assert.deepEqual(keys(yes), ['choice', 'scale-0', 'scale-1', 'last']);
  const rated = setStepAnswer(stepsFor(form, yes)[2], yes, { scaleValue: 0 });
  assert.deepEqual(keys(rated), ['choice', 'scale-0', 'scale-1', 'text', 'last']);
  const no = setStepAnswer(start, rated, { choiceIndexes: [1] });
  assert.deepEqual(keys(no), ['choice', 'last']);
  assert.equal(answerLabel(start, no), 'Nej');
  assert.deepEqual(retainVisibleAnswers(visibleSections(form, no), no), { ...before, choice: no.choice });
});

test('review labels match free text, choices and numeric scales including zero', () => {
  const form = { questions: [
    text, { ...choice, type: 'SINGLE_CHOICE' },
    { id: 'many', type: 'MULTI_CHOICE', required: true, choiceOptions: ['Grupper', 'Opgaver', 'Video'] },
    { ...matrix, matrixItems: [], scaleLabels: [], required: false },
  ] };
  const [note, one, many, rating] = stepsFor(form, {});
  const blank = setStepAnswer(note, {}, { textValue: '   ' });
  assert.equal(isAnswered(note, blank), false);
  assert.equal(answerLabel(note, blank), '');
  assert.equal(validateStep(note, blank), 'Skriv dit svar.');
  const typed = setStepAnswer(note, blank, { textValue: '  Lidt mere tid ' });
  assert.equal(typed.text.textValue, '  Lidt mere tid ');
  assert.equal(answerLabel(note, typed), 'Lidt mere tid');
  assert.equal(validateStep(one, typed), 'Vælg et svar.');
  assert.equal(answerLabel(one, setStepAnswer(one, typed, { choiceIndexes: [0] })), 'Ja');
  const selected = setStepAnswer(many, typed, { choiceIndexes: [2, 0] });
  assert.equal(answerLabel(many, selected), 'Video, Grupper');
  assert.equal(validateStep(many, selected), '');
  assert.deepEqual(setStepAnswer(many, selected, { choiceIndexes: [] }), typed);
  assert.equal(validateStep(many, typed), 'Vælg mindst ét svar.');
  assert.equal(validateStep(rating, typed), '');
  assert.equal(isAnswered(rating, typed), false);
  assert.equal(answerLabel(rating, setStepAnswer(rating, typed, { scaleValue: 0 })), '0');
  assert.deepEqual(stepsFor({ sections: [] }, {}), []);
});
