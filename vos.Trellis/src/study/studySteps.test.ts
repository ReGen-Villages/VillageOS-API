import { describe, expect, it } from 'vitest';
import { editionChosen, chooseEdition } from './studySteps';

function storage(initial: Record<string, string> = {}): Storage {
  const held = new Map(Object.entries(initial));
  return {
    get length() {
      return held.size;
    },
    clear: () => held.clear(),
    getItem: (key) => held.get(key) ?? null,
    key: (index) => [...held.keys()][index] ?? null,
    removeItem: (key) => void held.delete(key),
    setItem: (key, value) => void held.set(key, value),
  };
}

describe('the edition kept per browser', () => {
  it('is Lite until Pro is chosen', () => {
    expect(editionChosen(storage())).toBe('lite');
  });

  it('is the edition chosen last', () => {
    const kept = storage();

    chooseEdition(kept, 'pro');
    expect(editionChosen(kept)).toBe('pro');

    chooseEdition(kept, 'lite');
    expect(editionChosen(kept)).toBe('lite');
  });

  it('reads anything other than Pro as Lite', () => {
    expect(editionChosen(storage({ studyEdition: 'gold' }))).toBe('lite');
  });

  it('is Lite where the browser keeps nothing', () => {
    const refusing = { ...storage(), getItem: () => { throw new Error('storage is off'); } } as Storage;

    expect(editionChosen(refusing)).toBe('lite');
  });
});
