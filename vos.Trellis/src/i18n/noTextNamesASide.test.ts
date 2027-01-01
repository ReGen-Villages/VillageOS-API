import { describe, it, expect } from 'vitest';
import { en } from './locales/en';
import { de } from './locales/de';
import { es } from './locales/es';
import { fr } from './locales/fr';
import { it as italian } from './locales/it';
import { nl } from './locales/nl';
import { ar } from './locales/ar';

/** The console is laid out from the right in Arabic, and its panels stand above each other on a phone,
 *  so a text that names a side is wrong for somebody. */

const LANGUAGES: Record<string, { texts: unknown; namesASide: RegExp }> = {
  en: { texts: en, namesASide: /\b(?:on|to|from|at) the (?:left|right)\b|\b(?:left|right)-hand\b/i },
  de: { texts: de, namesASide: /\b(?:links|rechts|linken?|linke[rs])\b/i },
  es: { texts: es, namesASide: /\b(?:izquierda|derecha)\b/i },
  fr: { texts: fr, namesASide: /\b(?:gauche|droite)\b/i },
  it: { texts: italian, namesASide: /\b(?:sinistra|destra)\b/i },
  nl: { texts: nl, namesASide: /\b(?:links|rechts|linker|rechter)\b/i },
  ar: { texts: ar, namesASide: /(?<!\p{L})[وبلف]?(?:ال|ل)?(?:يسار|يمين|أيسر|أيمن|يسرى|يمنى)(?!\p{L})/u },
};

function textsOf(held: unknown, path = ''): [string, string][] {
  if (typeof held === 'string') return [[path, held]];
  return Object.entries(held as Record<string, unknown>)
    .flatMap(([key, value]) => textsOf(value, path ? `${path}.${key}` : key));
}

describe('Bug 10898: the texts of the console', () => {
  it.each(Object.entries(LANGUAGES))('name no side of the screen in %s', (_, { texts, namesASide }) => {
    const named = textsOf(texts).filter(([, text]) => namesASide.test(text)).map(([path]) => path);

    expect(named).toEqual([]);
  });

  it.each([
    ['en', 'The pages are on the left.', true],
    ['en', 'Nothing was left out right now.', false],
    ['de', 'Wählen Sie rechts einen Dienst.', true],
    ['es', 'Elija una página a la izquierda.', true],
    ['fr', 'Les sorties sont à droite.', true],
    ['it', 'Scegli un tipo a sinistra.', true],
    ['nl', 'Kies links een soort.', true],
    ['ar', 'اختر صفحة على اليسار.', true],
    ['ar', 'مذكوران كتقييمين منفصلين لخطر واحد.', false],
  ])('in %s, "%s" is told apart', (language, text, namesOne) => {
    expect(LANGUAGES[language].namesASide.test(text)).toBe(namesOne);
  });
});
