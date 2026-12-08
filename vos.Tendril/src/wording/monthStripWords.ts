import type { WidgetSentence } from '../types/dashboard';

/** January is 1. */
export type MonthNumber = number;

/** What one figure puts into a sentence: its words, an empty list of months, or no answer. */
export type FigureWords = { words: string } | { emptyList: true } | null;

const NAMED_PLACE = /\{(\w+)\}/g;

/** `drawn` holds January first. The sides match the study's ranges, so a month on the line falls where the verdict puts it. */
export function monthsCrossing(
  drawn: readonly (number | null)[],
  line: number | null,
  side: 'atOrAbove' | 'below',
): MonthNumber[] | null {
  if (line === null) return null;
  return drawn.flatMap((value, at) =>
    value !== null && (side === 'atOrAbove' ? value >= line : value < line) ? [at + 1] : []);
}

export function monthSpans(
  months: readonly MonthNumber[],
  monthName: (month: MonthNumber) => string | undefined,
  language: string,
  spanWords: (first: string, last: string) => string,
): string | null {
  const listed = new Set(months);
  const after = (month: MonthNumber) => (month % 12) + 1;
  const before = (month: MonthNumber) => ((month + 10) % 12) + 1;
  const firsts = listed.size === 12 ? [1] : [...listed].filter((month) => !listed.has(before(month))).sort((a, b) => a - b);
  const spans: string[] = [];
  for (const first of firsts) {
    let last = first;
    while (listed.has(after(last)) && after(last) !== first) last = after(last);
    const firstWords = monthName(first);
    const lastWords = monthName(last);
    if (firstWords === undefined || lastWords === undefined) return null;
    spans.push(first === last ? firstWords : spanWords(firstWords, lastWords));
  }
  return new Intl.ListFormat(language, { style: 'long', type: 'conjunction' }).format(spans);
}

export function wordedText(text: string | undefined, figures: ReadonlyMap<string, FigureWords>): string | null {
  if (text === undefined) return null;
  let unanswered = false;
  const filled = text.replace(NAMED_PLACE, (named, key: string) => {
    const figure = figures.get(key);
    if (!figure || !('words' in figure)) {
      unanswered = true;
      return named;
    }
    return figure.words;
  });
  return unanswered ? null : filled;
}

export function widgetSentences(
  says: readonly WidgetSentence[] | undefined,
  figures: ReadonlyMap<string, FigureWords>,
): string[] {
  return (says ?? []).flatMap((sentence) => {
    const namesAnEmptyList = [...sentence.reads.matchAll(NAMED_PLACE)]
      .some(([, key]) => { const figure = figures.get(key); return figure !== null && figure !== undefined && 'emptyList' in figure; });
    if (namesAnEmptyList) return sentence.whenEmpty === undefined ? [] : [sentence.whenEmpty];
    const filled = wordedText(sentence.reads, figures);
    return filled === null ? [] : [filled];
  });
}
