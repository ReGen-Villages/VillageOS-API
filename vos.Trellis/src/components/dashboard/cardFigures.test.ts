import { describe, expect, it } from 'vitest';
import type { Binding, SectionCard } from '@tendril-ui/tendril';
import { answersOf, cardBindings, cardFigures } from './cardFigures';

const reading: Binding = { kind: 'const', value: 21.44 };
const lowest: Binding = { kind: 'const', value: 3.2 };
const peak: Binding = { kind: 'const', value: 44.06 };
const tick: Binding = { kind: 'verdict', states: [{ state: 'TemperatureDataFound', reads: 'Data found' }] };

const card: SectionCard = {
  reading,
  format: 'decimal1',
  unit: '°C',
  detail: {
    wordingKey: 'Between {lowest} and {peak} °C',
    figures: [
      { key: 'lowest', value: lowest, format: 'integer' },
      { key: 'peak', value: peak, format: 'decimal1' },
    ],
  },
  tick,
};

const held = [{ state: 'TemperatureDataFound', reads: 'Data found' }];
const asWritten = (text: string) => text;

describe('cardBindings', () => {
  it('asks the reading, the tick, then each detail figure in the order the card lists them', () => {
    expect(cardBindings(card)).toEqual([reading, tick, lowest, peak]);
  });

  it('asks nothing for a section with no card', () => {
    expect(cardBindings(undefined)).toEqual([undefined, undefined]);
  });
});

describe('answersOf', () => {
  const answered = { loading: false, error: false, value: 21.44 };

  it('gives nothing while any answer is awaited', () => {
    expect(answersOf([answered, { loading: true, error: false, value: null }])).toBeNull();
  });

  it('gives each answer in order once none is awaited, an absent one as null', () => {
    expect(answersOf([answered, { loading: false, error: false, value: null }])).toEqual([21.44, null]);
  });
});

describe('cardFigures', () => {
  it('reads the reading in its format with its unit, and the sentence with each figure where its key is named', () => {
    expect(cardFigures(card, [21.44, held, 3.2, 44.06], asWritten, 'en')).toEqual({
      reading: '21.4',
      unit: '°C',
      detail: 'Between 3 and 44.1 °C',
      ticked: true,
      tickWords: 'Data found',
      waiting: false,
    });
  });

  it('gives no reading, unit or detail line where the reading has no answer, and keeps the tick', () => {
    expect(cardFigures(card, [null, held, 3.2, 44.06], asWritten, 'en')).toEqual({
      reading: null,
      unit: undefined,
      detail: null,
      ticked: true,
      tickWords: 'Data found',
      waiting: false,
    });
  });

  it('reads nought as an answer', () => {
    expect(cardFigures({ reading, format: 'integer' }, [0, null], asWritten, 'en').reading).toBe('0');
  });

  it('leaves the detail line out whole where any one figure has no answer', () => {
    const first = cardFigures(card, [21.44, held, null, 44.06], asWritten, 'en');
    const last = cardFigures(card, [21.44, held, 3.2, null], asWritten, 'en');

    expect([first.reading, first.detail]).toEqual(['21.4', null]);
    expect([last.reading, last.detail]).toEqual(['21.4', null]);
  });

  it('gives no detail line for a card that declares none', () => {
    expect(cardFigures({ reading, format: 'decimal1' }, [21.44, null], asWritten, 'en').detail).toBeNull();
  });

  it('leaves a name the card lists no figure for as the sentence wrote it', () => {
    const unlisted: SectionCard = { reading, detail: { wordingKey: 'Peak {peak} in {month}', figures: [{ key: 'peak', value: peak, format: 'integer' }] } };

    expect(cardFigures(unlisted, [21.44, null, 44.06], asWritten, 'en').detail).toBe('Peak 44 in {month}');
  });

  it('words the sentence, the unit and the tick through the page\'s translations, with numbers as the language writes them', () => {
    const german: Record<string, string> = {
      '°C': 'Grad Celsius',
      'Between {lowest} and {peak} °C': 'Zwischen {lowest} und {peak} °C',
      'Data found': 'Daten gefunden',
    };

    expect(cardFigures(card, [21.44, held, 3.2, 44.06], (text) => german[text] ?? text, 'de')).toEqual({
      reading: '21,4',
      unit: 'Grad Celsius',
      detail: 'Zwischen 3 und 44,1 °C',
      ticked: true,
      tickWords: 'Daten gefunden',
      waiting: false,
    });
  });

  it('is not ticked where the verdict holds no state, or the card declares no tick', () => {
    expect(cardFigures(card, [21.44, [], 3.2, 44.06], asWritten, 'en').ticked).toBe(false);
    expect(cardFigures({ reading }, [21.44, null], asWritten, 'en').ticked).toBe(false);
  });

  it('gives nothing for a section with no card', () => {
    expect(cardFigures(undefined, [null, null], asWritten, 'en')).toEqual({
      reading: null,
      unit: undefined,
      detail: null,
      ticked: false,
      tickWords: '',
      waiting: false,
    });
  });
});
