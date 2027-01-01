export const BASE_LANGUAGE = 'en';

/** Primary subtag of a BCP 47 tag, lower-cased: `ar-SA` and `AR` both give `ar`. */
export function primarySubtag(tag: string): string {
  return tag.split('-')[0]?.toLowerCase() ?? '';
}

const RIGHT_TO_LEFT_SUBTAGS = new Set(['ar']);

/** Whether a language reads right-to-left, keyed on its primary subtag. */
export function isRightToLeft(code: string): boolean {
  return RIGHT_TO_LEFT_SUBTAGS.has(primarySubtag(code));
}
