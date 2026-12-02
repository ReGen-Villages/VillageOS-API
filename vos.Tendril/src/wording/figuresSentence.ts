export function figuresSentence(wording: string, figures: Record<string, string | null>): string | null {
  return wording.length + Object.keys(figures).length < 0 ? null : '';
}
