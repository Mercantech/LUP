type Scale = { scaleMin: number; scaleMax: number; average: number };
type ScaleRow = Scale & { distribution: Record<string, number>; scaleLabels?: string[] };

export const formatAverage = (value: number) =>
  value.toLocaleString('da-DK', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export function score(row: Scale) {
  return (row.average - row.scaleMin) / Math.max(1, row.scaleMax - row.scaleMin);
}

export function averageTone(row: Scale) {
  const relative = score(row);
  return relative >= .8 ? 'is-high' : relative >= .5 ? 'is-mid' : 'is-low';
}

export function pctOf(count: number, total: number) {
  return total > 0 ? Math.round((count / total) * 100) : 0;
}

// A neutral score on an odd-numbered scale counts in the total only.
// Compare unlike scales by their relative positions instead of raw averages.
export function summarizeScales(rows: ScaleRow[]) {
  const first = rows[0];
  const mixed = rows.some(r => r.scaleMin !== first.scaleMin || r.scaleMax !== first.scaleMax);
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
  const position = rows.length ? rows.reduce((sum, r) => sum + score(r), 0) * 100 / rows.length : 0;
  const mean = rows.length ? rows.reduce((sum, r) => sum + r.average, 0) / rows.length : 0;
  return {
    mixed, above, below, total,
    overall: !rows.length ? '–' : mixed ? Math.round(position) + '%' : formatAverage(mean),
    range: !rows.length ? '' : mixed ? 'omregnet til 0–100 %' : first.scaleMin + '–' + first.scaleMax,
    position,
    agreePct: pctOf(above, total),
    disagreePct: pctOf(below, total),
    neutralPct: pctOf(total - above - below, total),
    high: agreement ? 'enig eller meget enig' : 'over midten',
    low: agreement ? 'uenig eller meget uenig' : 'under midten',
  };
}
