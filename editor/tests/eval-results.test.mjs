import test from 'node:test';
import assert from 'node:assert/strict';
import { distributionFor, percent, scaleRows, sectionRows, submissionsByDay } from '../src/eval-teacher/lib/resultData.ts';
import { formatAverage, score, summarizeScales } from '../src/eval-teacher/lib/insights.ts';

const question = { type: 'SCALE', text: 'Tempo', questionId: 'tempo', scaleMin: 0, scaleMax: 2,
  rows: [
    { index: 0, average: 0, answerCount: 1, distribution: {0: 1} },
    { index: 1, average: 1.5, answerCount: 4, distribution: {1: 2, 2: 2} },
    { index: 2, average: null, answerCount: 0, distribution: {} },
  ] };

test('Skalaer med nul, manglende svar og forskellig vægt pr. udsagn', () => {
  const rows = scaleRows([question], [{ id: 'a', title: 'Tempo', questions: [{id: 'tempo'}] }]);
  assert.equal(rows.length, 2);
  assert.equal(rows[0].average, 0);
  assert.equal(summarizeScales(rows).overall, '3,75');
  const sections = sectionRows(rows);
  assert.equal(sections[0].average, 0.75);
  assert.equal(sections[0].answerCount, 5);
  assert.deepEqual(distributionFor(sections).totals, [1, 2, 2]);
  assert.deepEqual(distributionFor(rows).totals, [1, 2, 2]);
  assert.equal(summarizeScales(rows).above, 2);
  assert.deepEqual(scaleRows([], []), []);
});

test('Blandede skalaer og lange talskalaer beholder midten', () => {
  const extra = { ...question, questionId: 'score', rows: undefined, scaleMax: 100,
    answerCount: 3, distribution: { 0: 1, 50: 1, 100: 1 }, average: 50 };
  const rows = scaleRows([question, extra]);
  const chart = distributionFor(rows);
  assert.deepEqual(chart.labels, ['Under midten', 'På midten', 'Over midten']);
  assert.deepEqual(chart.totals, [2,3,3]);
  assert.equal(chart.same, false);
  assert.equal(summarizeScales(rows).overall, '4,17');
  const labels = { ...question, questionId: 'mood', scaleLabels: ['A', 'B', 'C'] };
  assert.equal(distributionFor(scaleRows([question, labels])).same, false);
  assert.equal(percent(0,0), '—');
  assert.equal(percent(1,5000), '<0,1%');
  assert.equal(percent(4999,5000), '>99,9%');
  assert.equal(percent(1,3), '33,3%');
});

test('Tidslinjen tæller danske dage med tomme dage og overgang til sommertid', () => {
  const bins = (...values) => submissionsByDay(values.map(submittedAt => ({submittedAt})));
  assert.deepEqual(bins(), []);
  assert.deepEqual(bins('2026-03-28T22:30Z','2026-03-29T22:30Z','2026-03-30T00:10Z').map(b => b.count),[1,0,2]);
  const long = bins('2024-01-01T10:00Z','2026-07-14T16:30Z');
  assert.ok(long.length <= 12);
  assert.equal(long.reduce((n, b) => n + b.count, 0), 2);
});


test('Gennemsnit ganges op til 10 før sortering, sammenlægning og afrunding', () => {
  const scale = (average, scaleMax) => ({ average, scaleMin: 1, scaleMax, distribution: {} });
  assert.equal(formatAverage(scale(3.47, 4)), '8,68');
  assert.equal(formatAverage(scale(1, 4)), '2,50');
  assert.equal(formatAverage(scale(4, 4)), '10,00');
  assert.equal(formatAverage(scale(8.25, 10)), '8,25');
  assert.equal(formatAverage(scale(0, 10)), '0,00');
  assert.equal(summarizeScales([]).overall, '–');
  const rows = [scale(3.47, 4), scale(4, 5)];
  assert.equal(summarizeScales(rows).overall, '8,34');
  assert.equal(summarizeScales([scale(3.47, 4), scale(3.46, 4)]).overall, '8,66');
  assert.ok(score(scale(3, 4)) > score(scale(7.4, 10)));
});
