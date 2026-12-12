import { wordingIn, wordsInLanguage } from '@tendril-ui/tendril';
import type { Row } from '@tendril-ui/tendril';

export function rowLabel(row: Row, labelKey: string, wordingKey: string | undefined, language: string): string {
  const words = wordingKey === undefined ? undefined : wordingIn(row[wordingKey]) ?? undefined;
  return wordsInLanguage(words, language) ?? String(row[labelKey] ?? '');
}
