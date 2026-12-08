import type { WidgetSentence } from '../types/dashboard';

/** January is 1. */
export type MonthNumber = number;

/** What one figure puts into a sentence: its words, an empty list of months, or no answer. */
export type FigureWords = { words: string } | { emptyList: true } | null;

export function monthsCrossing(
  drawn: readonly (number | null)[],
  line: number | null,
  side: 'atOrAbove' | 'below',
): MonthNumber[] | null {
  void drawn; void line; void side;
  return [0];
}

export function monthSpans(
  months: readonly MonthNumber[],
  monthName: (month: MonthNumber) => string | undefined,
  language: string,
  spanWords: (first: string, last: string) => string,
): string | null {
  void months; void monthName; void language; void spanWords;
  return 'not built';
}

export function wordedText(text: string | undefined, figures: ReadonlyMap<string, FigureWords>): string | null {
  void text; void figures;
  return 'not built';
}

export function widgetSentences(
  says: readonly WidgetSentence[] | undefined,
  figures: ReadonlyMap<string, FigureWords>,
  translate: (text: string) => string,
): string[] {
  void says; void figures; void translate;
  return ['not built'];
}
