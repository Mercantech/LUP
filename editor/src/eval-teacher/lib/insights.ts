type Scale = { scaleMin: number; scaleMax: number; average: number };
type ScaleRow = Scale & { distribution: Record<string, number>; scaleLabels?: string[] };

const decimal = new Intl.NumberFormat('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

// A proportional score: 1 on a 1–4 scale is 2.50/10. The original options
// and midpoint stay intact for distributions and agreement percentages.
export function score(row: Pick<Scale, 'average' | 'scaleMax'>) {
  return row.average * 10 / row.scaleMax;
}

export function formatAverage(row: Pick<Scale, 'average' | 'scaleMax'>) {
  return decimal.format(score(row));
}

export function averageTone(row: Scale) {
  const value = score(row);
  return value >= 8 ? 'is-high' : value >= 5 ? 'is-mid' : 'is-low';
}

export function pctOf(count: number, total: number) {
  return total > 0 ? Math.round((count / total) * 100) : 0;
}

// A neutral score on an odd-numbered scale counts in the total only.
// Convert each answered statement before averaging. Round only for display.
export function summarizeScales(rows: ScaleRow[]) {
  const agreement = rows.length > 0 && rows.every(r =>
    /uenig/i.test(r.scaleLabels?.[0] || '') && /\benig\b/i.test(r.scaleLabels?.at(-1) || ''));
  let above = 0, below = 0, total = 0;
  for (const row of rows) {
    const middle = (row.scaleMin + row.scaleMax) / 2;
    for (const [value, count] of Object.entries(row.distribution)) {
      total += count;
      if (Number(value) > middle) above += count;
      if (Number(value) < middle) below += count;
    }
  }
  const sum = rows.reduce((total, row) => total + score(row), 0);
  return {
    above, below, total,
    overall: rows.length ? decimal.format(sum / rows.length) : '–',
    agreePct: pctOf(above, total),
    disagreePct: pctOf(below, total),
    neutralPct: pctOf(total - above - below, total),
    high: agreement ? 'enig eller meget enig' : 'over midten',
    low: agreement ? 'uenig eller meget uenig' : 'under midten',
  };
}
