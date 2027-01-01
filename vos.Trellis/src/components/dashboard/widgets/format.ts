import { statedForName, type BadgeTone, type NumberFormat, type TableColumn } from '@tendril-ui/tendril';
import type { OriginKind } from '@tendril-ui/tendril';
import type { Row } from '@tendril-ui/tendril';
import { formatNumberIn, formatWithUnitIn, unitIn } from '@tendril-ui/tendril';
import i18n from '../../../i18n';

/** A figure in the format a page description names for it, in the page language. */
export function formatNumber(value: number | null | undefined, fmt?: NumberFormat): string {
  return formatNumberIn(value, fmt, i18n.language);
}

/** The same with its unit behind it, for a text that cannot hold a `<bdi>` around the unit. */
export function formatWithUnit(value: number | null | undefined, format: NumberFormat | undefined, unit: string | null | undefined): string {
  return formatWithUnitIn(value, format, unit, i18n.language);
}

export function labelWithUnit(label: string, unit: string | undefined): string {
  return unit ? `${label} (${unitIn(unit, i18n.language)})` : label;
}

/** Shared by the table's badge cell and the detail window's state pills, so the tones agree. Only neutral status
 *  words are listed, because Trellis draws any model; a model's own term takes the neutral tone. */
export function badgeTone(value: string): string {
  const v = value.toLowerCase();
  if (/crit|overdue|fail|error|out|held|block|below/.test(v)) return BADGE_CLASSES.critical;
  if (/warn|risk|high|tight|over/.test(v)) return BADGE_CLASSES.warning;
  if (/good|track|ok|normal|done|ship|complete/.test(v)) return BADGE_CLASSES.good;
  return NEUTRAL_BADGE;
}

const BADGE_CLASSES: Record<BadgeTone, string> = {
  critical: 'bg-red-100 text-red-700 dark:bg-red-900/30 dark:text-red-400',
  warning: 'bg-amber-100 text-amber-700 dark:bg-amber-900/30 dark:text-amber-400',
  good: 'bg-emerald-100 text-emerald-700 dark:bg-emerald-900/30 dark:text-emerald-400',
};
const NEUTRAL_BADGE = 'bg-zinc-100 text-zinc-600 dark:bg-zinc-700 dark:text-zinc-300';

export function statedBadgeTone(column: Pick<TableColumn, 'reads' | 'tones'>, held: unknown): string | undefined {
  if (column.reads === undefined && column.tones === undefined) return undefined;
  const tone = statedForName(column.tones, held);
  return tone === undefined ? NEUTRAL_BADGE : BADGE_CLASSES[tone];
}

/** Tailwind classes colouring an origin line by where the value came from — one tone per origin, so
 *  a submitted figure and a fetched one are told apart before either is read. The tones say
 *  "different", not "better": an assumption and an unrecorded origin are the ones a reader has to
 *  notice, so they carry the ones that stand out. The words beside them are the model's, and carry
 *  the same distinction for a reader who cannot tell the colours apart. */
export function originTone(origin: OriginKind): string {
  switch (origin) {
    case 'stated': return 'text-zinc-400 dark:text-zinc-500';
    case 'measured': return 'text-sky-600 dark:text-sky-400';
    case 'assumed': return 'text-amber-600 dark:text-amber-500';
    case 'unknown': return 'text-rose-600 dark:text-rose-400';
  }
}

/** Signed delta with a leading arrow, e.g. "▲ 6.1". */
export function formatDelta(value: number | null | undefined, fmt?: NumberFormat): string {
  if (value === null || value === undefined || isNaN(value)) return '';
  const arrow = value > 0 ? '▲' : value < 0 ? '▼' : '•';
  return `${arrow} ${formatNumber(Math.abs(value), fmt)}`;
}

/** 'up' when the delta is favourable given the metric's good-direction. */
export function deltaTone(
  value: number | null | undefined,
  direction: 'up-good' | 'down-good' | 'neither-good' = 'up-good',
): 'up' | 'down' | 'flat' {
  if (value === null || value === undefined || isNaN(value) || value === 0) return 'flat';
  // Some deltas are a discrepancy rather than a trend: a measured area differing from the one
  // somebody stated is worth noticing whichever way it went, and colouring one direction good would
  // say the opposite of what the figure means.
  if (direction === 'neither-good') return 'flat';
  const rising = value > 0;
  const good = direction === 'up-good' ? rising : !rising;
  return good ? 'up' : 'down';
}

/** A loop rather than `Math.max(...values)`, because a roster has no row cap, and spreading a very long one over
 *  a call overflows the stack. */
export function columnMaxima(rows: Row[], columns: TableColumn[]): Record<string, number> {
  const maxima: Record<string, number> = {};
  for (const column of columns) {
    if (column.render !== 'agebar') continue;
    let largest = 1;
    for (const row of rows) {
      const value = Number(row[column.key]) || 0;
      if (value > largest) largest = value;
    }
    maxima[column.key] = largest;
  }
  return maxima;
}
