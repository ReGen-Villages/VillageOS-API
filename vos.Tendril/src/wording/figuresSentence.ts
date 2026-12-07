const NAMED_PLACE = /\{(\w+)\}/g;

export function figuresSentence(wording: string, figures: Record<string, string | null>): string | null {
  const named = [...wording.matchAll(NAMED_PLACE)].map(([, name]) => name);
  if (named.some((name) => figures[name] == null)) return null;
  return wording.replace(NAMED_PLACE, (_, name: string) => figures[name] as string);
}
