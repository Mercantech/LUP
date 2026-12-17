(() => {
    'use strict';

    // Invented monthly activity, support tickets per user, seat reduction and outcome.
    const rows = [
        ['A',  3, 15, 2, false, true],
        ['B', 18, 90, 0, false, false],
        ['C', 12, 60, 1, true,  false],
        ['D',  5, 35, 0, false, true],
        ['E',  2, 10, 3, true,  true],
        ['F', 10, 55, 0, false, false],
        ['G',  4, 40, 2, true,  false],
        ['H', 15, 70, 2, false, false],
        ['I', 12, 30, 3, true,  true],
        ['J', 14, 65, 1, false, false]
    ].map(([id, logins, clicks, tickets, down, churn]) =>
        ({ id, logins, clicks, tickets, down, churn }));

    // Classroom scoring rule. The observed outcome is used only for evaluation.
    function parts({ logins, clicks, tickets, down }) {
        return [(12 - logins) * 2, (60 - clicks) / 5, 6 * tickets, down ? 15 : 0];
    }

    function risk(row) {
        return parts(row).reduce((score, points) => score + points, 30);
    }

    function evaluate(threshold) {
        const counts = { tp: 0, fp: 0, tn: 0, fn: 0 };
        for (const row of rows) {
            if (risk(row) >= threshold) counts[row.churn ? 'tp' : 'fp']++;
            else counts[row.churn ? 'fn' : 'tn']++;
        }
        return counts;
    }

    // K-means groups similar contributions, even when total scores are identical.
    function clusters() {
        const points = rows.map(parts);
        const distance = (a, b) => a.reduce((sum, x, i) => sum + (x - b[i]) ** 2, 0);
        let centers = ['A', 'B', 'I'].map(id => points[rows.findIndex(row => row.id === id)]);
        let previous = [];
        for (;;) {
            const assignments = points.map(point => {
                const distances = centers.map(center => distance(point, center));
                return distances.indexOf(Math.min(...distances));
            });
            const groups = centers.map(() => []);
            assignments.forEach((k, i) => groups[k].push(i));
            if (assignments.every((k, i) => previous[i] === k)) {
                return groups.map(group => group.map(i => rows[i].id));
            }
            centers = groups.map((group, k) => {
                if (!group.length) return centers[k];
                return centers[k].map((_, j) =>
                    group.reduce((sum, i) => sum + points[i][j], 0) / group.length);
            });
            previous = assignments;
        }
    }

    globalThis.vismaExample = { rows, parts, risk, evaluate, clusters };
})();
