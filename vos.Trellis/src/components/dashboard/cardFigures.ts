import type { Binding, BindingResult, SectionCard } from '@tendril-ui/tendril';

export interface CardFigures {
  reading: string | null;
  unit: string | undefined;
  detail: string | null;
  ticked: boolean;
  tickWords: string;
}

export function cardBindings(_card: SectionCard | undefined): (Binding | undefined)[] {
  return [];
}

export function cardFigures(
  _card: SectionCard | undefined,
  _results: readonly BindingResult[],
  _translate: (text: string) => string,
  _language: string,
): CardFigures {
  return { reading: null, unit: undefined, detail: null, ticked: false, tickWords: '' };
}
