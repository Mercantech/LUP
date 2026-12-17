import assert from 'node:assert/strict';
import test from 'node:test';
import '../api/Slides/visma/example.js';

const { rows, parts, risk, evaluate, clusters } = globalThis.vismaExample;

test('Different activity profiles can yield the same score without using the outcome', () => {
    assert.deepEqual(parts(rows[0]), [18, 9, 12, 0]);
    assert.deepEqual(parts(rows[8]), [0, 6, 18, 15]);
    assert.deepEqual(rows.map(risk), [69, 12, 51, 49, 93, 35, 77, 34, 69, 31]);
    for (const row of rows) assert.equal(risk({ ...row, churn: !row.churn }), risk(row));
    assert.equal(risk({ logins: 20, clicks: 120, tickets: 0, down: false }), 2);
    assert.equal(risk({ logins: 0, clicks: 0, tickets: 3, down: true }), 99);
});

test('Threshold includes ties and accounts for all ten cases at either extreme', () => {
    assert.deepEqual(evaluate(0),   { tp: 4, fp: 6, tn: 0, fn: 0 });
    assert.deepEqual(evaluate(50),  { tp: 3, fp: 2, tn: 4, fn: 1 });
    assert.deepEqual(evaluate(60),  { tp: 3, fp: 1, tn: 5, fn: 1 });
    assert.deepEqual(evaluate(69),  { tp: 3, fp: 1, tn: 5, fn: 1 });
    assert.deepEqual(evaluate(70),  { tp: 1, fp: 1, tn: 5, fn: 3 });
    assert.deepEqual(evaluate(100), { tp: 0, fp: 0, tn: 6, fn: 4 });
});

test('Clustering by contributions separates A from I and preserves the data', () => {
    const original = structuredClone(rows);
    const expected = [['A', 'D', 'E', 'G'], ['B', 'F', 'H', 'J'], ['C', 'I']];
    assert.deepEqual(clusters(), expected);
    assert.deepEqual(clusters(), expected);
    assert.deepEqual(rows, original);
});
