import assert from 'node:assert/strict';
import { registerHooks } from 'node:module';
import test from 'node:test';
import { isVisible } from '../src/eval-teacher/lib/visibility.ts';

const resolver = registerHooks({
  resolve(specifier, context, next) {
    return next(['./scale', './visibility', './branchRules'].includes(specifier) ? specifier + '.ts' : specifier, context);
  },
});
const { branchItems, changeOperator, ruleProblem, sameRule, selectRow, setRules, suggestedRule } =
  await import('../src/eval-teacher/lib/branchRules.ts');
const { invalidOrder, removeAnswer, validateBuilder } = await import('../src/eval-teacher/lib/builderRules.ts');
resolver.deregister();

const scale = { key: 'scale', text: 'Forløbet', type: 'SCALE', matrixItems: ['Tempo', 'Støtte'], scaleMin: 0, scaleMax: 3 };
const choice = { key: 'choice', text: 'Materialer', type: 'MULTI_CHOICE', choiceOptions: ['Video', 'Bog', 'Quiz'] };
const sections = [
  { key: 'one', title: 'Undervisning', questions: [scale, choice] },
  { key: 'two', title: 'Uddyb', questions: [{ key: 'why', type: 'TEXT', text: 'Hvorfor?' }] },
];

test('Et bestemt udsagn med værdien nul kan styre visningen uden at matche de andre udsagn', () => {
  const any = suggestedRule(scale);
  const rule = { ...changeOperator(scale, selectRow(any, 1), 'scaleEq'), scaleValue: 0 };
  const answers = new Map([['scale', { scaleByRow: { 0: 0, 1: 3 } }]]);
  assert.equal(isVisible(any, answers), true);
  assert.equal(isVisible(rule, answers), false);
  assert.equal(isVisible(selectRow(rule, 0), answers), true);
  assert.ok(ruleProblem(selectRow(rule, 4), branchItems(sections)[1]));
  assert.ok(ruleProblem({ ...rule, op: 'scaleLt' }, branchItems(sections)[1]));
  assert.equal(ruleProblem(rule, branchItems(sections)[1]), '');
});

test('Flere valg kan betyde alle eller mindst ét. En dublet genkendes også i omvendt rækkefølge', () => {
  const either = { ...suggestedRule(choice), choiceIndexes: [0, 2] };
  const both = changeOperator(choice, either, 'choiceIncludesAll');
  const answers = new Map([['choice', { choiceIndexes: [2] }]]);
  assert.equal(isVisible(either, answers), true);
  assert.equal(isVisible(both, answers), false);
  assert.equal(sameRule(either, both), false);
  assert.equal(sameRule(both, { ...both, choiceIndexes: [2, 0] }), true);
  assert.deepEqual(changeOperator(choice, either, 'empty'), { sourceKey: 'choice', op: 'empty' });
});

test('Flere veje til samme afsnit er alternativer og bevarer andre betingelser ved redigering', () => {
  const added = setRules(sections, 'why', [suggestedRule(choice)]);
  const changed = setRules(added, 'two', [suggestedRule(choice), suggestedRule(scale)]);
  assert.deepEqual(branchItems(changed).map(item => item.key), ['one', 'scale', 'choice', 'two', 'why']);
  assert.equal(isVisible(changed[1].showWhen, new Map([['choice', { choiceIndexes: [0] }]])), true);
  assert.equal(isVisible(changed[1].showWhen, new Map([['scale', { scaleByRow: { 1: 0 } }]])), true);
  assert.equal(isVisible(changed[1].showWhen, new Map()), false);
  const cleared = setRules(changed, 'two', []);
  assert.equal(cleared[1].showWhen, null);
  assert.deepEqual(cleared[1].questions[0].showWhen, suggestedRule(choice));
  assert.equal(sections[1].questions[0].showWhen, undefined);
});


test('Sletning holder fast i udsagn og svar, selv når de ligger i et andet afsnit', () => {
  const branch = setRules(sections, 'two', [{ ...suggestedRule(choice), choiceIndexes: [1, 2] }]);
  const after = removeAnswer(branch, choice, 0);
  assert.deepEqual(after[1].showWhen.choiceIndexes, [0, 1]);
  assert.deepEqual(after[0].questions[1].choiceOptions, ['Bog', 'Quiz']);
  assert.throws(() => removeAnswer(branch, choice, 1), /forgrening/);
  const rows = setRules(sections, 'why', [selectRow(suggestedRule(scale), 1)]);
  assert.equal(removeAnswer(rows, scale, 0)[1].questions[0].showWhen.matrixItemIndex, 0);
  assert.throws(() => removeAnswer(rows, scale, 1), /forgrening/);
  assert.deepEqual(choice.choiceOptions, ['Video', 'Bog', 'Quiz']);
});

test('Gem stopper ved baglæns regler, tomme svarmuligheder og ugyldige skalaer', () => {
  const valid = setRules(sections, 'two', [suggestedRule(choice)]);
  assert.equal(validateBuilder(valid), undefined);
  assert.equal(invalidOrder([...valid].reverse()).key, 'two');
  assert.equal(validateBuilder(setRules(sections, 'two', [{...suggestedRule(scale), scaleValue: 4}])).key, 'two');
  const incomplete = [{...sections[0], questions:[{...choice, choiceOptions:['Video', '', 'Bog']}]}];
  assert.equal(validateBuilder(incomplete).key, 'choice');
});
