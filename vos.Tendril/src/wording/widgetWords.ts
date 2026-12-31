import { asNumber, asRows, type BindingResult } from '../api/dashboardApi';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import type { Binding, Widget, WidgetFigure } from '../types/dashboard';
import { groupsByKey } from './chartGroups';
import { formatNumberIn } from './formatNumber';
import { monthSpans, monthsCrossing, widgetSentences, wordedText, type FigureWords } from './monthStripWords';
import { verdictSentence, type NamedFigures } from './verdictSentence';

export interface WidgetWords {
  title: string | null;
  hint: string | null;
  says: string[];
}

function figureBinding(figure: WidgetFigure): Binding | undefined {
  return figure.value ?? figure.months?.atOrAbove ?? figure.months?.below;
}

export function widgetWordBindings(widget: Widget): (Binding | undefined)[] {
  const strip = widget.type === 'monthStrip' && (widget.figures ?? []).some((figure) => figure.months !== undefined) ? widget : undefined;
  return [strip?.value, strip?.monthWords?.rows, ...(widget.figures ?? []).map(figureBinding)];
}

/** `results` answer `widgetWordBindings` in its order. */
export function widgetWords(
  widget: Widget,
  results: readonly BindingResult[],
  language: string,
  spanWords: (first: string, last: string) => string,
): WidgetWords {
  const [drawnResult, monthWordRows, ...answers] = results;
  const scale = widget.type === 'monthStrip' ? widget.scale ?? 1 : 1;
  const drawnByMonth = groupsByKey(drawnResult ?? null);
  const drawn = Array.from({ length: 12 }, (_, at) => {
    const value = drawnByMonth.get(String(at + 1));
    return value === undefined ? null : value * scale;
  });
  const monthName = monthNamer(widget, monthWordRows ?? null, language);

  const figures = new Map<string, FigureWords>();
  for (const [at, figure] of (widget.figures ?? []).entries()) {
    const answer = answers[at] ?? null;
    figures.set(figure.key, figure.months !== undefined
      ? monthsFigure(figure, answer, drawn, monthName, language, spanWords)
      : valueFigure(figure, answer, language));
  }
  return {
    title: wordedText(widget.title, figures),
    hint: wordedText('hint' in widget ? widget.hint : undefined, figures),
    says: widgetSentences(widget.says, figures),
  };
}

function valueFigure(figure: WidgetFigure, answer: BindingResult, language: string): FigureWords {
  if (figure.value?.kind === 'verdict') {
    const held = asRows(answer)[0];
    if (held === undefined || typeof held.reads !== 'string') return null;
    const numberOrNone = (stated: unknown) => (typeof stated === 'number' ? stated : null);
    const figures = { value: numberOrNone(held.value), target: numberOrNone(held.target), named: held.figures as NamedFigures | undefined };
    const words = verdictSentence(held.reads, figures, language, figure.format, figure.unit);
    return words === '' ? null : { words };
  }
  const number = asNumber(answer);
  if (number === null) return null;
  return { words: `${formatNumberIn(number, figure.format, language)}${figure.unit ? ` ${figure.unit}` : ''}` };
}

function monthsFigure(
  figure: WidgetFigure,
  answer: BindingResult,
  drawn: readonly (number | null)[],
  monthName: (month: number) => string | undefined,
  language: string,
  spanWords: (first: string, last: string) => string,
): FigureWords {
  const months = monthsCrossing(drawn, asNumber(answer), figure.months?.atOrAbove !== undefined ? 'atOrAbove' : 'below');
  if (months === null) return null;
  if (months.length === 0) return { emptyList: true };
  const words = monthSpans(months, monthName, language, spanWords);
  return words === null ? null : { words };
}

/** The model's month words where the strip binds them, else the reader's language. */
function monthNamer(widget: Widget, rows: BindingResult, language: string): (month: number) => string | undefined {
  if (widget.type !== 'monthStrip' || widget.monthWords === undefined) {
    const format = new Intl.DateTimeFormat(language, { month: 'long', timeZone: 'UTC' });
    return (month) => format.format(new Date(Date.UTC(2001, month - 1, 1)));
  }
  return modelMonthNamer(widget.monthWords, rows, language);
}

export function modelMonthNamer(
  { orderKey, wordingKey }: { orderKey: string; wordingKey: string },
  rows: BindingResult,
  language: string,
): (month: number) => string | undefined {
  const byOrder = new Map(asRows(rows).map((row) => [Number(row[orderKey]), wordsInLanguage(wordingIn(row[wordingKey]) ?? undefined, language)]));
  return (month) => byOrder.get(month);
}
