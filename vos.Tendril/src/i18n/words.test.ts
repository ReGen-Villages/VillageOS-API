import { describe, expect, it } from 'vitest';
import i18next from 'i18next';
import { designFindingSentence } from '../design/designFindings';
import { TENDRIL_NAMESPACE, TENDRIL_WORDS, tendrilWord } from './words';

async function startedByAHostThatEscapesValuesAndNamesNoFallback(language: string): Promise<void> {
  await i18next.init({
    lng: language,
    resources: { en: { [TENDRIL_NAMESPACE]: TENDRIL_WORDS.en } },
    interpolation: { escapeValue: true },
  });
}

describe('a Tendril sentence, under a host that escapes values and names no fallback language', () => {
  it('holds a name as it was written', async () => {
    await startedByAHostThatEscapesValuesAndNamesNoFallback('en');
    expect(tendrilWord('stateCountMissing', { state: 'R&D' })).toBe('The number of things in “R&D” could not be read.');
    expect(designFindingSentence({ code: 'namesAnUnknownKind', named: 'Pump & <valve>' })).toBe('Names the kind “Pump & <valve>”, which the model does not declare.');
  });

  it('is answered in the base language where the host’s language has no words', async () => {
    await startedByAHostThatEscapesValuesAndNamesNoFallback('tlh');
    expect(tendrilWord('stateCountMissing', { state: 'Full' })).toBe('The number of things in “Full” could not be read.');
    expect(designFindingSentence({ code: 'pageWithoutAnIcon' })).toBe('The page names no icon.');
  });
});
