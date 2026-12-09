import type { BindingResult, OverlayMapWidget, OverlaySentence } from '@tendril-ui/tendril';

export type TagWords = { month: string; bearing: string | null };

type BearingRows = NonNullable<OverlayMapWidget['bearingLines']>['bearing'];

export function overlayTagLines(
  _sentences: readonly OverlaySentence[] | undefined,
  _answers: readonly (readonly BindingResult[])[],
  _month: number,
  _words: TagWords,
  _language: string,
): string[] {
  return [];
}

export function bearingWordsByMonth(_bearing: BearingRows, _rows: BindingResult, _language: string): Map<string, string> {
  return new Map();
}
