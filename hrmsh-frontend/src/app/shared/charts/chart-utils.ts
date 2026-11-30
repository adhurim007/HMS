export type ValueFormat = 'number' | 'currency' | 'percent' | 'minutes' | 'hours';

const numberFmt = new Intl.NumberFormat('de-DE', { maximumFractionDigits: 1 });
const moneyFmt = new Intl.NumberFormat('de-DE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const compactFmt = new Intl.NumberFormat('de-DE', { notation: 'compact', maximumFractionDigits: 1 });

/** Formats a value for labels and tooltips (European grouping: 1.234,56 €). */
export function formatValue(value: number | null | undefined, format: ValueFormat | string = 'number'): string {
  if (value === null || value === undefined || Number.isNaN(value)) return '—';
  switch (format) {
    case 'currency':
      return `${moneyFmt.format(value)} €`;
    case 'percent':
      return `${numberFmt.format(value)}%`;
    case 'minutes':
      return `${numberFmt.format(value)} min`;
    case 'hours':
      return `${numberFmt.format(value)} h`;
    default:
      return numberFmt.format(value);
  }
}

/** Short axis label (1,2k € / 15%). */
export function formatAxis(value: number, format: ValueFormat | string = 'number'): string {
  const compact = Math.abs(value) >= 1000 ? compactFmt.format(value) : numberFmt.format(value);
  if (format === 'currency') return `${compact} €`;
  if (format === 'percent') return `${compact}%`;
  return compact;
}

/** A "nice" axis maximum (1, 2, 2.5, 5 × 10ⁿ) at or above the data maximum. */
export function niceMax(max: number): number {
  if (max <= 0) return 1;
  const exp = Math.pow(10, Math.floor(Math.log10(max)));
  const f = max / exp;
  const nice = f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10;
  return nice * exp;
}

export const SERIES_VARS = ['--viz-1', '--viz-2', '--viz-3', '--viz-4', '--viz-5', '--viz-6'];

/** Categorical colour for slot i (fixed order, never cycled – callers fold extras into "Other"). */
export function seriesColor(i: number): string {
  return `var(${SERIES_VARS[Math.min(i, SERIES_VARS.length - 1)]})`;
}

/** Status colour for a tone name; status colours are reserved for state, never for series identity. */
export function toneColor(tone: string | null | undefined): string {
  switch (tone) {
    case 'good':
      return 'var(--viz-good)';
    case 'warning':
      return 'var(--viz-warning)';
    case 'serious':
      return 'var(--viz-serious)';
    case 'critical':
      return 'var(--viz-critical)';
    case 'neutral':
      return 'var(--viz-neutral)';
    default:
      return 'var(--viz-1)';
  }
}

/** SVG path for a bar with 4px rounded corners on its data end only (anchored flat to the baseline). */
export function barPath(x: number, y: number, w: number, h: number, negative = false, r = 4): string {
  if (h <= 0) return '';
  const rr = Math.min(r, w / 2, h);
  if (!negative) {
    // flat bottom at y + h, rounded top at y
    return `M${x},${y + h} V${y + rr} Q${x},${y} ${x + rr},${y} H${x + w - rr} Q${x + w},${y} ${x + w},${y + rr} V${y + h} Z`;
  }
  // flat top at y, rounded bottom at y + h
  return `M${x},${y} V${y + h - rr} Q${x},${y + h} ${x + rr},${y + h} H${x + w - rr} Q${x + w},${y + h} ${x + w},${y + h - rr} V${y} Z`;
}
