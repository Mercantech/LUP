import assert from 'node:assert/strict';
import test from 'node:test';
import '../api/Slides/visma/example.js';
import '../api/Slides/visma/trees.js';

const { rows } = globalThis.vismaExample;
const { rate, gini, split, forest, boost } = globalThis.vismaTrees;
const [a, b, , , , , , , i] = rows;
const ids = group => group.map(r => r.id).join('');
const close = (actual, expected) => assert.ok(Math.abs(actual - expected) < 1e-9, actual + ' != ' + expected);

test('A value equal to the threshold goes right, and Gini weights both leaves by size', () => {
    close(rate(rows), 4 / 10);
    close(gini(rows), 0.48);
    const partition = split(rows, 'logins', 10);
    assert.equal(ids(partition.left), 'ADEG');
    assert.equal(ids(partition.right), 'BCFHIJ');
    close(rate(partition.left), 3 / 4);
    close(rate(partition.right), 1 / 6);
    close(partition.impurity, 19 / 60);
    close(partition.gain, 49 / 300);
    close(split(rows, 'clicks', 37.5).gain, 0.48);
    close(split(rows, 'clicks', 0).gain, 0);
    close(split(rows, 'tickets', 4).gain, 0);
});

test('The three bootstrap samples keep repeated observations in the fitted leaves', () => {
    const trees = forest(a);
    assert.deepEqual(trees.map(t => [t.field, t.cut, ids(t.left), ids(t.right)]), [
        ['logins', 7.5, 'DGEAD', 'CIBHF'],
        ['tickets', 2.5, 'HGCHA', 'IEEIE'],
        ['clicks', 37.5, 'AIDA', 'JCGHBF']
    ]);
    for (const tree of trees) {
        assert.equal(tree.draw.length, rows.length);
        assert.equal(tree.fields.length, 2);
        assert.ok(tree.fields.includes(tree.field));
        assert.deepEqual([...tree.draw].sort(), [...ids(tree.left), ...ids(tree.right)].sort());
    }
    close(trees[0].gain, 0.18);
    close(trees[1].gain, 0.32);
    close(trees[2].gain, 0.48);
    for (const [sample, expected] of [[a, [4/5, 1/5, 1]], [b, [1/5, 1/5, 0]], [i, [1/5, 1, 1]]]) {
        assert.deepEqual(forest(sample).map(t => t.probability), expected);
    }
});

test('The first boost fits four positive labels and six negative labels from a neutral margin', () => {
    const [left] = boost(a), [right] = boost(b);
    assert.equal(ids(left.left), 'ADEI');
    assert.equal(ids(left.right), 'BCFGHJ');
    assert.deepEqual([left.gradient, left.hessian, left.weight, left.delta], [-2, 1, 1, 0.5]);
    assert.deepEqual([right.gradient, right.hessian, right.weight, right.delta], [3, 1.5, -1.2, -0.6]);
    close(left.gain, 93 / 35);
    close(left.probability, 0.622459331);
    close(right.probability, 0.354343694);
});

test('Every boosting round refits the earlier margins, including the opposite correction for I', () => {
    const rounds = boost(i);
    assert.deepEqual(rounds.map(t => [t.field,t.cut]), [['clicks',37.5], ['logins',7.5], ['clicks',37.5]]);
    // Reference values computed independently for the fixed training groups.
    const probabilities = [0.622459331, 0.551559358, 0.642056622];
    const losses = [0.452123564, 0.403272099, 0.289391487];
    rounds.forEach((t,index) => {
        close(t.probability, probabilities[index]);
        close(t.loss, losses[index]);
    });
    close(boost(a)[2].probability, 0.746221253);
    close(boost(b)[2].probability, 0.213954011);
    close(boost(i, 1)[2].loss, 0.14206473613);
    close(boost(i, 0.1)[2].loss, 0.57402433209);
    for (const round of boost(i, 0)) {
        close(round.margin, 0);
        close(round.probability, 0.5);
        close(round.loss, Math.log(2));
    }
});

test('Changing the supplied label cannot affect predictions or alter the training set', () => {
    const original = structuredClone(rows);
    const query = { ...a, churn: !a.churn };
    assert.deepEqual(forest(query), forest(a));
    assert.deepEqual(boost(query), boost(a));
    assert.deepEqual(rows, original);
});
