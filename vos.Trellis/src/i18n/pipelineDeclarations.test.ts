import { describe, it, expect } from 'vitest';
import { en } from './locales/en';
import { de } from './locales/de';
import { es } from './locales/es';
import { fr } from './locales/fr';
import { it as itLocale } from './locales/it';
import { nl } from './locales/nl';
import { ar } from './locales/ar';

const LOCALES = { en, de, es, fr, it: itLocale, nl, ar };

describe('what a save says a model does not declare', () => {
  for (const [name, locale] of Object.entries(LOCALES)) {
    it(`${name} names no predicate called has, since a pipeline is joined along the predicates its roles bind`, () => {
      const texts = Object.values(locale.pipeline.declarations);
      expect(texts.filter((text) => /\bhas\b/.test(text))).toEqual([]);
    });
  }
});
