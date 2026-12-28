import { asRows, formatNumberIn, nullableNumber, wordingIn, wordsInLanguage } from '@tendril-ui/tendril';
import type { BindingResult, OverlayMapWidget, OverlaySentence } from '@tendril-ui/tendril';
import { groupsByKey } from './historySeries';

export type TagWords = { month: string; bearing: string | null };

type BearingRows = NonNullable<OverlayMapWidget['bearingLines']>['bearing'];

export function overlayTagLines(
  sentences: readonly OverlaySentence[] | undefined,
  answers: readonly (readonly BindingResult[])[],
  month: number,
  words: TagWords,
  language: string,
): string[] {
  return (sentences ?? []).flatMap((sentence, at) => {
    const texts = new Map<string, string>([['month', words.month]]);
    if (words.bearing !== null) texts.set('bearing', words.bearing);
    for (const [figureAt, figure] of sentence.figures.entries()) {
      const value = groupsByKey(answers[at]?.[figureAt] ?? null).get(String(month));
      if (value === undefined) return [];
      texts.set(figure.key, `${formatNumberIn(value * (figure.scale ?? 1), figure.format, language)}${figure.unit ? ` ${figure.unit}` : ''}`);
    }
    const named = [...sentence.wordingKey.matchAll(/\{(\w+)\}/g)].map((match) => match[1]);
    if (named.some((key) => !texts.has(key))) return [];
    return [sentence.wordingKey.replace(/\{(\w+)\}/g, (_, key: string) => texts.get(key)!)];
  });
}

export function bearingWordsByMonth({ monthKey, wordingKey }: BearingRows, rows: BindingResult, language: string): Map<string, string> {
  const byMonth = new Map<string, string>();
  for (const row of asRows(rows)) {
    const month = nullableNumber(row[monthKey]);
    const words = wordsInLanguage(wordingIn(row[wordingKey]) ?? undefined, language);
    if (month !== null && words !== undefined) byMonth.set(String(month), words);
  }
  return byMonth;
}
