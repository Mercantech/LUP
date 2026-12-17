(() => {
    'use strict';

    // Only the ten invented classroom rows are used for fitting these stumps.
    const { rows } = globalThis.vismaExample;
    const rate = group => group.length ? group.filter(r => r.churn).length / group.length : 0;
    function gini(group) {
        const p = rate(group);
        return 2 * p * (1 - p);
    }

    function split(group, field, cut) {
        const left = [], right = [];
        for (const r of group) (r[field] < cut ? left : right).push(r);
        const impurity = group.length
            ? (left.length * gini(left) + right.length * gini(right)) / group.length
            : 0;
        return { left, right, impurity, gain: gini(group) - impurity };
    }

    // Evaluate every midpoint between distinct observations. Ties keep the first cut.
    function bestSplit(group, fields, score = partition => partition.gain) {
        let best;
        for (const field of fields) {
            const values = [...new Set(group.map(r => r[field]))].sort((a, b) => a - b);
            for (let i = 1; i < values.length; i++) {
                const cut = (values[i - 1] + values[i]) / 2;
                const partition = split(group, field, cut);
                const gain = score(partition);
                if (!best || gain > best.gain) {
                    const { left, right } = partition;
                    best = { field, cut, left, right, gain };
                }
            }
        }
        return best;
    }

    // Freeze the bootstrap draws and feature subsets so a replay uses the same trees.
    const draws = [
        ['CIBDGEHADF', ['logins', 'tickets']],
        ['HIEGEICEHA', ['logins', 'tickets']],
        ['JCAIGHBDFA', ['logins', 'clicks']]
    ];

    function forest(sample) {
        return draws.map(([ids, fields]) => {
            const draw = [...ids];
            const training = draw.map(id => rows.find(r => r.id === id));
            const tree = bestSplit(training, fields);
            const leaf = sample[tree.field] < tree.cut ? tree.left : tree.right;
            return { draw, fields: [...fields], ...tree, probability: rate(leaf) };
        });
    }

    // Binary logistic boosting with one split per tree, initial margin 0,
    // L2 penalty 1, no split penalty and two predetermined features per round.
    const rounds = [['logins', 'clicks'], ['logins', 'tickets'], ['clicks', 'tickets']];
    const sigmoid = margin => 1 / (1 + Math.exp(-margin));
    function boost(sample, eta = 0.5) {
        const margins = new Map(rows.map(r => [r, 0]));
        let margin = 0;
        return rounds.map(fields => {
            // Derivatives are evaluated at the margins from the previous round.
            function leafStats(group) {
                let gradient = 0, hessian = 0;
                for (const r of group) {
                    const p = sigmoid(margins.get(r));
                    gradient += p - Number(r.churn);
                    hessian += p * (1 - p);
                }
                const weight = -gradient / (hessian + 1);
                return { gradient, hessian, weight, score: -gradient * weight };
            }
            const parent = leafStats(rows);
            const tree = bestSplit(rows, fields, ({ left, right }) =>
                (leafStats(left).score + leafStats(right).score - parent.score) / 2);
            const left = leafStats(tree.left), right = leafStats(tree.right);
            const select = r => r[tree.field] < tree.cut ? left : right;
            const { weight, gradient, hessian } = select(sample);
            const delta = eta * weight;
            margin += delta;

            // Apply both leaves to the training set, even when showing only one path.
            let loss = 0;
            for (const r of rows) {
                const next = margins.get(r) + eta * select(r).weight;
                margins.set(r, next);
                loss += Math.log1p(Math.exp(r.churn ? -next : next));
            }
            return {
                fields: [...fields], ...tree, gradient, hessian, weight, delta,
                margin, probability: sigmoid(margin), loss: loss / rows.length
            };
        });
    }

    globalThis.vismaTrees = { rate, gini, split, forest, boost };
})();
