import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import type { NumberFormat } from '../types/dashboard';
import { formatNumberIn } from './formatNumber';

const PLACEHOLDER = /\{(\w+)(?::(\w+))?\}/g;

/** What the properties of a judged Thing hold, by name: a figure or a text. A property without a value yet is
 *  null, and a name that no property has is absent. */
export type NamedFigures = Readonly<Record<string, number | string | null>>;

const isTheJudgedFigure = (name: string) => name === 'value' || name === 'target';

export function propertiesNamedIn(reads: string): string[] {
  return [...new Set([...reads.matchAll(PLACEHOLDER)].map(([, name]) => name))].filter((name) => !isTheJudgedFigure(name));
}

/**
 * The sentence a verdict reads as: the wording the model supplied, with the judged figure and the
 * target it was tested against put into it.
 *
 * A placeholder the verdict has no figure for is dropped along with the space beside it, so one
 * wording serves a balance that was assessed and a balance nobody assessed. It is dropped rather
 * than filled with a zero or a dash: a measurement of zero and no measurement at all are the
 * distinction the withheld verdicts exist to keep.
 *
 * Any other placeholder names a property of the judged Thing, and may state a format of its own:
 * `{panels:integer}`. A translated wording reads in the reader's language and any other text as it stands. A
 * property without a value shows a dash, and a name no property has stays as written.
 */
export function verdictSentence(
  reads: string,
  figures: { value: number | null; target: number | null; named?: NamedFigures },
  language: string,
  format?: NumberFormat,
  unit?: string,
): string {
  const named = figures.named ?? {};
  const substituted = reads.replace(PLACEHOLDER, (written: string, name: string, ownFormat?: string) => {
    const figureFormat = (ownFormat as NumberFormat | undefined) ?? format;
    if (!isTheJudgedFigure(name)) return Object.hasOwn(named, name) ? namedFigureIn(named[name], figureFormat, language) : written;
    const figure = name === 'value' ? figures.value : figures.target;
    return figure === null ? '' : `${formatNumberIn(figure, figureFormat, language)}${unit ? ` ${unit}` : ''}`;
  });
  return substituted.replace(/\s{2,}/g, ' ').trim();
}

function namedFigureIn(held: number | string | null, format: NumberFormat | undefined, language: string): string {
  if (typeof held === 'string') return wordsInLanguage(wordingIn(held) ?? undefined, language) ?? held;
  return formatNumberIn(held, format, language);
}
