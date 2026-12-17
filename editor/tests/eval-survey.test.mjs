import assert from 'node:assert/strict';
import test from 'node:test';
import {
  buildPayload, labelForScaleValue, retainVisibleAnswers, scaleValues, validateSection, visibleSections,
} from '../src/eval/survey.ts';

function question(id, type, fields) {
  return { id, type, text: id, required: true, stableKey: 'key-' + id, ...fields };
}

function when(source, op, fields) {
  return { sourceKey: 'key-' + source, op, ...fields };
}

test('changing a branch drops nested answers before later questions or sections are evaluated', () => {
  const evaluation = {
    sections: [
      { id: 'start', questions: [
        question('yes', 'YES_NO'),
        question('why', 'TEXT', { showWhen: when('yes', 'choiceEquals', { choiceIndexes: [0] }) }),
      ] },
      { id: 'details', showWhen: when('why', 'answered'), questions: [question('detail', 'TEXT')] },
      { id: 'last', questions: [
        question('extra', 'TEXT', { showWhen: when('detail', 'answered') }),
        question('other', 'TEXT', { showWhen: when('why', 'empty') }),
      ] },
    ],
  };
  const yes = {
    yes: { choiceIndexes: [0] }, why: { textValue: 'Første svar' },
    detail: { textValue: 'Detalje' }, extra: { textValue: 'Ekstra' },
  };
  const ids = sections => sections.map(s => s.questions.map(q => q.id));
  const first = visibleSections(evaluation, yes);
  assert.deepEqual(ids(first), [['yes', 'why'], ['detail'], ['extra']]);
  assert.equal(retainVisibleAnswers(first, yes), yes);

  const no = { ...yes, yes: { choiceIndexes: [1] } };
  const second = visibleSections(evaluation, no);
  assert.deepEqual(ids(second), [['yes'], ['other']]);
  assert.deepEqual(retainVisibleAnswers(second, no), { yes: no.yes });
  assert.equal(validateSection(second[1], no).questionId, 'other');
  assert.deepEqual(buildPayload(evaluation, no), { answers: [{ questionId: 'yes', choiceIndexes: [1] }] });
  assert.deepEqual(ids(visibleSections(evaluation, yes)), ids(first));
});

test('selection rules use stable keys, anyOf and zero-based option indexes', () => {
  const options = op => when('multi', op, { choiceIndexes: [0, 1] });
  const evaluation = {
    sections: [{ questions: [
      question('multi', 'MULTI_CHOICE'),
      question('any', 'TEXT', { showWhen: options('choiceIncludesAny') }),
      question('both', 'TEXT', { showWhen: options('choiceIncludesAll') }),
      question('in', 'TEXT', { showWhen: { anyOf: [when('multi', 'empty'), options('choiceIn')] } }),
      question('exact', 'TEXT', { showWhen: options('choiceEquals') }),
    ] }],
  };
  const shown = choiceIndexes => visibleSections(evaluation, { multi: { choiceIndexes } })[0].questions.map(q => q.id);
  assert.deepEqual(shown([]), ['multi', 'in']);
  assert.deepEqual(shown([0]), ['multi', 'any', 'in', 'exact']);
  assert.deepEqual(shown([1, 0]), ['multi', 'any', 'both', 'in']);
  assert.deepEqual(shown([2]), ['multi']);
});

test('single scales and matrix rows use distinct fields and branch correctly on zero', () => {
  const evaluation = { sections: [{ questions: [
    question('one', 'SCALE', { matrixItems: [], scaleMin: 0 }),
    question('rows', 'SCALE', { matrixItems: ['Tempo', 'Indhold'], showWhen: when('one', 'scaleEq', { scaleValue: 0 }) }),
    question('fast', 'TEXT', { showWhen: when('rows', 'scaleGt', { matrixItemIndex: 0, scaleValue: 2 }) }),
    question('slow', 'TEXT', { showWhen: when('rows', 'scaleAnyRowLt', { scaleValue: 1 }) }),
    question('other', 'TEXT', { showWhen: when('rows', 'scaleLte', { matrixItemIndex: 0, scaleValue: 1 }) }),
  ] }] };
  const answers = { one: { scaleValue: 0 }, rows: { scaleByRow: { 0: 3, 1: 0 } } };
  const [section] = visibleSections(evaluation, answers);
  assert.deepEqual(section.questions.map(q => q.id), ['one', 'rows', 'fast', 'slow']);
  assert.equal(validateSection(section, {}).questionId, 'one');
  const error = validateSection(section, { one: answers.one, rows: { scaleByRow: { 0: 3 } } });
  assert.equal(error.rowIndex, 1);
  assert.match(error.message, /Indhold/);
  assert.equal(validateSection(section, answers).questionId, 'fast');
  assert.deepEqual(buildPayload(evaluation, answers), { answers: [
    { questionId: 'one', scaleValue: 0 },
    { questionId: 'rows', matrixItemIndex: 0, scaleValue: 3 },
    { questionId: 'rows', matrixItemIndex: 1, scaleValue: 0 },
  ] });
});

test('only visible response fields are serialized, omitting blank optional answers and unknown input', () => {
  const section = { questions: [
    question('one', 'SINGLE_CHOICE'),
    question('many', 'MULTI_CHOICE'),
    question('free', 'TEXT'),
    question('opt', 'TEXT', { required: false }),
    question('opt2', 'YES_NO', { required: false }),
  ] };
  const answers = {
    one: { choiceIndexes: [1], textValue: 'wrong field' },
    many: { choiceIndexes: [0, 1, 0] },
    free: { textValue: '  God time!  ', name: 'Student' },
    opt: { textValue: ' ' }, opt2: { choiceIndexes: [] },
    unknown: { textValue: 'Not a question' },
  };
  assert.equal(validateSection(section, {}).questionId, 'one');
  assert.equal(validateSection(section, { one: answers.one, many: { choiceIndexes: [] } }).questionId, 'many');
  assert.equal(validateSection(section, { ...answers, free: { textValue: '   ' } }).questionId, 'free');
  assert.equal(validateSection(section, answers), null);
  assert.deepEqual(buildPayload({ sections: [section] }, answers), { answers: [
    { questionId: 'one', choiceIndexes: [1] },
    { questionId: 'many', choiceIndexes: [0, 1] },
    { questionId: 'free', textValue: 'God time!' },
  ] });
});

test('legacy flat surveys and labels use the configured minimum', () => {
  const q = question('scale', 'SCALE', { scaleMin: 2, scaleMax: 4, scaleLabels: [' Lav ', '', 'Høj'] });
  const evaluation = { sections: [], questions: [q] };
  assert.deepEqual(visibleSections(evaluation, {})[0].questions, [q]);
  assert.deepEqual(visibleSections({ sections: [] }, {}), []);
  assert.deepEqual(scaleValues(q.scaleMin, q.scaleMax), [2, 3, 4]);
  assert.equal(labelForScaleValue(2, q.scaleMin, q.scaleLabels), 'Lav');
  assert.equal(labelForScaleValue(3, q.scaleMin, q.scaleLabels), null);
  assert.equal(labelForScaleValue(4, q.scaleMin, q.scaleLabels), 'Høj');
});
