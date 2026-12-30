import { asNumber, asRows, nullableNumber, type BindingResult, type Row } from '../api/dashboardApi';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import type { RangeBand } from '../types/dashboard';

/** The groups a history binding resolved to, by key, in the platform's order. A row whose value is
 *  not a number is left out rather than read as zero. */
export function groupsByKey(result: BindingResult): Map<string, number> {
  const groups = new Map<string, number>();
  for (const row of asRows(result)) {
    const value = nullableNumber(row.value);
    if (typeof row.key === 'string' && value !== null) groups.set(row.key, value);
  }
  return groups;
}

export function rowLabel(row: Row, labelKey: string, wordingKey: string | undefined, language: string): string {
  const words = wordingKey === undefined ? undefined : wordingIn(row[wordingKey]) ?? undefined;
  return wordsInLanguage(words, language) ?? String(row[labelKey] ?? '');
}

/** A row that states no number comes last, and rows that state the same one keep the order they came in. */
export function rowsInStatedOrder(rows: readonly Row[], orderKey: string | undefined): Row[] {
  const placeOf = (row: Row) => (orderKey === undefined ? null : nullableNumber(row[orderKey])) ?? Infinity;
  return [...rows].sort((one, other) => (placeOf(one) === placeOf(other) ? 0 : placeOf(one) - placeOf(other)));
}

export type DrawnClass = { label: string; colour: string; from: number | null; to: number | null };

/** The bands or classes a chart draws, where `bounds` holds each one's `from` then `to` in the written order.
 *  One whose written bound has no answer is left out, because drawn it would read as having no limit on that side. */
export function answeredRanges(stated: RangeBand[] | undefined, bounds: readonly { value: BindingResult }[]): DrawnClass[] {
  return (stated ?? [])
    .map((entry, at) => ({
      entry,
      from: entry.from ? asNumber(bounds[at * 2]?.value ?? null) : null,
      to: entry.to ? asNumber(bounds[at * 2 + 1]?.value ?? null) : null,
    }))
    .filter(({ entry, from, to }) => (!entry.from || from !== null) && (!entry.to || to !== null))
    .map(({ entry, from, to }) => ({ label: entry.label, colour: entry.colour, from, to }));
}

export function classHolding(classes: readonly DrawnClass[], value: number): DrawnClass | undefined {
  return classes.find((entry) => (entry.from === null || value >= entry.from) && (entry.to === null || value < entry.to));
}

/** Each class with its share of the values, one that holds none with a share of nought. */
export function sharesOfClasses(classes: readonly DrawnClass[], values: Iterable<number>): (DrawnClass & { share: number })[] {
  const counts = new Map<DrawnClass, number>();
  let answered = 0;
  for (const value of values) {
    answered += 1;
    const holding = classHolding(classes, value);
    if (holding) counts.set(holding, (counts.get(holding) ?? 0) + 1);
  }
  return classes.map((entry) => ({ ...entry, share: answered === 0 ? 0 : (counts.get(entry) ?? 0) / answered }));
}
