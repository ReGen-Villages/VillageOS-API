import { asNumber, asRows, formatNumberIn } from '@tendril-ui/tendril';
import type { Binding, BindingResult, BindingState, CardDetailFigure, SectionCard } from '@tendril-ui/tendril';
import { rowLabel } from './widgets/rowLabel';

export interface CardFigures {
  reading: string | null;
  unit: string | undefined;
  detail: string | null;
  ticked: boolean;
  tickWords: string;
  waiting: boolean;
}

export function cardBindings(card: SectionCard | undefined): (Binding | undefined)[] {
  return [
    card?.reading,
    card?.tick,
    ...(card?.detail?.figures ?? []).map((figure) => figure.value),
    ...(card?.waiting === undefined ? [] : [card.waiting]),
  ];
}

/** Nothing while any answer is awaited, so a card does not read "not assessed" before the model has answered. */
export function answersOf(states: readonly BindingState[]): BindingResult[] | null {
  return states.some((state) => state.loading) ? null : states.map((state) => state.value);
}

/** `results` answer `cardBindings` in its order. */
export function cardFigures(
  card: SectionCard | undefined,
  results: readonly BindingResult[],
  translate: (text: string) => string,
  language: string,
): CardFigures {
  const [reading, tick, ...rest] = results;
  const figureCount = card?.detail?.figures?.length ?? 0;
  const figures = rest.slice(0, figureCount);
  const answered = asNumber(reading ?? null);
  const held = asRows(tick ?? null);
  const words = held[0]?.reads;
  return {
    reading: answered === null ? null : formatNumberIn(answered, card?.format, language),
    unit: answered === null || card?.unit === undefined ? undefined : translate(card.unit),
    detail: answered === null ? null : detailLine(card?.detail, figures, translate, language),
    ticked: held.length > 0,
    tickWords: typeof words === 'string' ? translate(words) : '',
    waiting: card?.waiting !== undefined && asRows(rest[figureCount]).length > 0,
  };
}

function detailLine(
  detail: SectionCard['detail'],
  results: readonly BindingResult[],
  translate: (text: string) => string,
  language: string,
): string | null {
  if (detail === undefined) return null;
  const texts = new Map<string, string>();
  for (const [at, figure] of detail.figures.entries()) {
    const text = figureText(figure, results[at] ?? null, language);
    if (text === null) return null;
    texts.set(figure.key, text);
  }
  return translate(detail.wordingKey).replace(/\{(\w+)\}/g, (named, key: string) => texts.get(key) ?? named);
}

function figureText(figure: CardDetailFigure, result: BindingResult, language: string): string | null {
  if (figure.wordingKey !== undefined) {
    const words = asRows(result).map((row) => rowLabel(row, 'name', figure.wordingKey, language));
    return words.length === 0 ? null : listed(words.sort(new Intl.Collator(language).compare), language);
  }
  const answered = asNumber(result);
  return answered === null ? null : formatNumberIn(answered, figure.format, language);
}

export function listed(items: string[], language: string): string {
  return new Intl.ListFormat(language, { type: 'conjunction' }).format(items);
}
