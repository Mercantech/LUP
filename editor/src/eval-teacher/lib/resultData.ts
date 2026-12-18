import type { Evaluation, ResponseRow, SummaryResult } from './api';

export type SummaryQuestion = SummaryResult['questions'][number];

export function scaleRows(questions: SummaryQuestion[], sections: Evaluation['sections']) {
  const sectionByQuestion = new Map(sections?.flatMap(s => s.questions.map(q => [q.id, s] as const)));
  return questions.flatMap(q => {
    if (q.type !== 'SCALE') return [];
    const section = sectionByQuestion.get(q.questionId);
    const rows = q.rows?.length ? q.rows : [{ ...q, index: 0 }];
    return rows.flatMap(row => row.average == null || !row.answerCount ? [] : [{
      key: q.questionId + '-' + row.index,
      sectionId: section?.id || '',
      sectionTitle: section?.title || 'Spørgsmål',
      questionText: q.text,
      rowText: row.text,
      average: row.average,
      answerCount: row.answerCount,
      distribution: row.distribution ?? {},
      scaleMin: q.scaleMin ?? 1,
      scaleMax: q.scaleMax ?? 4,
      scaleLabels: q.scaleLabels,
    }]);
  });
}
export type ScaleRow = ReturnType<typeof scaleRows>[number];

// Only called for identical scales. Like the main mean, every answered
// statement has equal weight. The segments count individual ratings.
export function sectionRows(rows: ScaleRow[]) {
  const groups = new Map<string, ScaleRow[]>();
  for (const row of rows) {
    if (!groups.has(row.sectionId)) groups.set(row.sectionId, []);
    groups.get(row.sectionId)!.push(row);
  }
  return [...groups.values()].map(group => {
    const first = group[0];
    const distribution: Record<string, number> = {};
    for (const row of group) {
      for (const [value, n] of Object.entries(row.distribution)) distribution[value] = (distribution[value] ?? 0) + n;
    }
    return {
      ...first, key: 'section-' + first.sectionId, rowText: first.sectionTitle,
      distribution, average: group.reduce((sum, r) => sum + r.average, 0) / group.length,
      answerCount: group.reduce((sum, r) => sum + r.answerCount, 0),
    };
  });
}

export function scaleSteps(row: Pick<ScaleRow, 'scaleMin' | 'scaleMax' | 'scaleLabels'>) {
  return Array.from({ length: row.scaleMax - row.scaleMin + 1 }, (_, index) => {
    const value = row.scaleMin + index;
    return { value, label: row.scaleLabels?.[index]?.trim() || String(value) };
  });
}

// Comparable scales retain their labels. Unlike scales or long numeric scales
// share only a midpoint. Preserve the full distribution in the expanded row.
export function distributionFor(rows: ScaleRow[]) {
  const first = rows[0];
  const steps = scaleSteps(first);
  const same = rows.every(r => r.scaleMin === first.scaleMin && r.scaleMax === first.scaleMax &&
    scaleSteps(r).every((s, i) => s.label === steps[i].label));
  const exact = same && steps.length <= 5;
  const labels = exact ? steps.map(s => s.label) : ['Under midten', 'På midten', 'Over midten'];
  const totals = labels.map(() => 0);
  const parts = new Map<string, number[]>();
  for (const row of rows) {
    const counts = labels.map(() => 0);
    const midpoint = (row.scaleMin + row.scaleMax) / 2;
    for (const [key, count] of Object.entries(row.distribution)) {
      const index = exact ? Number(key) - row.scaleMin : 1 + Math.sign(Number(key) - midpoint);
      counts[index] += count;
      totals[index] += count;
    }
    parts.set(row.key, counts);
  }
  return { labels, totals, parts, same, exact, total: totals.reduce((a, b) => a + b, 0) };
}

export function percent(count: number, total: number) {
  if (!total) return '—';
  if (!count) return '0%';
  if (count === total) return '100%';
  const n = count / total * 100;
  if (n < 0.1) return '<0,1%';
  if (n > 99.9) return '>99,9%';
  return n.toLocaleString('da-DK', { maximumFractionDigits: 1 }) + '%';
}

// Group by Danish calendar day, including gaps and DST. Bound the bar count
// for evaluations that have been open for months.
const day = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Copenhagen' });
const shortDate = new Intl.DateTimeFormat('da-DK', { timeZone: 'UTC', day: 'numeric', month: 'short' });
export function submissionsByDay(responses: Pick<ResponseRow, 'submittedAt'>[]) {
  const dates = responses.map(r => Date.parse(r.submittedAt)).filter(Number.isFinite)
    .map(time => Date.parse(day.format(time)) / 86400000);
  if (!dates.length) return [];
  const first = dates.reduce((a, b) => Math.min(a, b));
  const last = dates.reduce((a, b) => Math.max(a, b));
  const step = Math.ceil((last - first + 1) / 12);
  const bins = Array.from({ length: Math.floor((last - first) / step) + 1 }, (_, i) => {
    const start = first + i * step;
    const end = Math.min(start + step - 1, last);
    const format = (n: number) => shortDate.format(n * 86400000);
    return { label: format(start) + (end === start ? '' : ' – ' + format(end)), count: 0 };
  });
  for (const date of dates) bins[Math.floor((date - first) / step)].count++;
  return bins;
}
