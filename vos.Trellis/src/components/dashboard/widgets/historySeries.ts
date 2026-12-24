/** Shared, so every chart reads a series and names a month the same way. */
import { asRows, nullableNumber, type BindingResult } from '@tendril-ui/tendril';
import type { Binding } from '@tendril-ui/tendril';

const SECONDS_PER_DAY = 86_400;
const SECONDS_PER_YEAR = 365 * SECONDS_PER_DAY;

/** The reach of a history binding, as a chart labels it: the calendar years it asks for, or for a
 *  trailing window whole years once it spans a year and days under that. Nothing for a binding of
 *  another kind. */
export function windowOf(binding: Binding | undefined): { unit: 'calendarYears' | 'years' | 'days'; count: number } | null {
  if (binding?.kind !== 'history') return null;
  if (binding.calendarYears !== undefined) return { unit: 'calendarYears', count: binding.calendarYears };
  const seconds = binding.windowSeconds ?? 0;
  return seconds >= SECONDS_PER_YEAR
    ? { unit: 'years', count: Math.round(seconds / SECONDS_PER_YEAR) }
    : { unit: 'days', count: Math.round(seconds / SECONDS_PER_DAY) };
}

export function countedYearsOf(binding: Binding | undefined): Binding | undefined {
  return binding?.kind === 'history' && binding.calendarYears !== undefined
    ? { ...binding, answer: 'countedYears' }
    : undefined;
}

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

/** One figure of each month from rows that name their month by its number, January first; null where no row gives it. */
export function numbersByMonth(rows: BindingResult, monthKey: string, valueKey: string): (number | null)[] {
  const figures = new Map(asRows(rows).map((row) => [nullableNumber(row[monthKey]), nullableNumber(row[valueKey])]));
  return Array.from({ length: 12 }, (_, at) => figures.get(at + 1) ?? null);
}

/** Keys in the order the platform answers them: by number where both are numbers, as text otherwise. */
export function inPlatformOrder(keys: Iterable<string>): string[] {
  return [...keys].sort((left, right) => {
    const [first, second] = [Number(left), Number(right)];
    if (Number.isFinite(first) && Number.isFinite(second)) return first - second;
    return left < right ? -1 : left > right ? 1 : 0;
  });
}

export function foldsByMonthOfYear(binding: Binding | undefined): boolean {
  return binding?.kind === 'history' && binding.steps[binding.steps.length - 1]?.fold === 'monthOfYear';
}

export function groupNamesOf(binding: Binding | undefined, locale: string): (key: string) => string {
  if (!foldsByMonthOfYear(binding)) return (key) => key;
  const months = monthNames(locale);
  return (key) => months[Number(key) - 1] ?? key;
}

/** The platform keys a month of one year `2026-07`. */
export function periodNamesOf(binding: Binding | undefined, locale: string): (key: string) => string {
  const foldsByMonth = binding?.kind === 'history' && binding.steps[binding.steps.length - 1]?.fold === 'month';
  if (!foldsByMonth) return groupNamesOf(binding, locale);
  const format = new Intl.DateTimeFormat(locale, { month: 'short', year: 'numeric', timeZone: 'UTC' });
  return (key) => format.format(new Date(key));
}

/** The twelve month names in the reader's language, abbreviated, January first. */
export function monthNames(locale: string): string[] {
  const format = new Intl.DateTimeFormat(locale, { month: 'short', timeZone: 'UTC' });
  return Array.from({ length: 12 }, (_, month) => format.format(new Date(Date.UTC(2001, month, 1))));
}

/** A leap year, so the 366th day of a fold has a date to be named by. */
const LEAP_YEAR = 2000;

/** A day of the year as a date in the reader's language — "Jan 1", "1 janv." — with no year, since a
 *  fold by day of year lays every year over the same days. */
export function dayOfYearLabel(dayOfYear: number, locale: string): string {
  const format = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', timeZone: 'UTC' });
  return format.format(new Date(Date.UTC(LEAP_YEAR, 0, dayOfYear)));
}

/** The first day of the year of each month, for an axis over days of the year. */
export function monthStarts(): number[] {
  return Array.from({ length: 12 }, (_, month) =>
    Math.round((Date.UTC(LEAP_YEAR, month, 1) - Date.UTC(LEAP_YEAR, 0, 1)) / 86_400_000) + 1);
}
