import { describe, it, expect } from 'vitest';
import type { Binding, BindingResult, OverlaySentence } from '@tendril-ui/tendril';

import { bearingWordsByMonth, overlayTagLines } from './overlayTag';

const byMonth: Binding = { kind: 'history', property: 'reading', steps: [{ fold: 'monthOfYear', function: 'Average' }] };
const groups = (byKey: Record<string, number>): BindingResult => Object.entries(byKey).map(([key, value]) => ({ key, value }));

const amountAndDays: OverlaySentence = {
  wordingKey: '{amount} · {days} days',
  figures: [
    { key: 'amount', value: byMonth, format: 'decimal1', unit: 'mm' },
    { key: 'days', value: byMonth, format: 'integer' },
  ],
};
const fromBearing: OverlaySentence = { wordingKey: '{speed} from the {bearing}', figures: [{ key: 'speed', value: byMonth, format: 'integer', unit: 'km/h' }] };
const named: OverlaySentence = { wordingKey: '{month}', figures: [] };

const amounts = groups({ '1': 12.34, '2': 0.5 });
const days = groups({ '1': 3, '2': 1 });
const speeds = groups({ '1': 14, '2': 9 });
const words = { month: 'January', bearing: 'north-west' };

describe('the tag the overlay map writes for the month shown', () => {
  it('writes each sentence with its figures in their format and unit, read at the month shown', () => {
    expect(overlayTagLines([amountAndDays], [[amounts, days]], 1, words, 'en')).toEqual(['12.3 mm · 3 days']);
    expect(overlayTagLines([amountAndDays], [[amounts, days]], 2, words, 'en')).toEqual(['0.5 mm · 1 days']);
  });

  it('turns each figure into the unit it shows by its scale', () => {
    const scaled: OverlaySentence = { wordingKey: '{speed} from the {bearing}', figures: [{ key: 'speed', value: byMonth, scale: 3.6, format: 'integer', unit: 'km/h' }] };
    const metresPerSecond = groups({ '1': 5, '2': 2.5 });

    expect(overlayTagLines([scaled], [[metresPerSecond]], 1, words, 'en')).toEqual(['18 km/h from the north-west']);
    expect(overlayTagLines([scaled], [[metresPerSecond]], 2, words, 'en')).toEqual(['9 km/h from the north-west']);
  });

  it('writes the figures the way the page language writes numbers', () => {
    expect(overlayTagLines([amountAndDays], [[amounts, days]], 1, words, 'de')).toEqual(['12,3 mm · 3 days']);
  });

  it('leaves out whole a sentence with a figure unanswered for the month, and keeps the others', () => {
    const noDaysInFebruary = groups({ '1': 3 });

    expect(overlayTagLines([amountAndDays, fromBearing], [[amounts, noDaysInFebruary], [speeds]], 2, words, 'en')).toEqual(['9 km/h from the north-west']);
    expect(overlayTagLines([amountAndDays], [[amounts, null]], 1, words, 'en')).toEqual([]);
  });

  it('puts the month\'s words and the bearing\'s words where a sentence names them', () => {
    expect(overlayTagLines([named, fromBearing], [[], [speeds]], 1, words, 'en')).toEqual(['January', '14 km/h from the north-west']);
  });

  it('leaves out a sentence naming the bearing in a month with no bearing', () => {
    expect(overlayTagLines([named, fromBearing], [[], [speeds]], 1, { month: 'January', bearing: null }, 'en')).toEqual(['January']);
  });

  it('writes nothing where the page carries no tag', () => {
    expect(overlayTagLines(undefined, [], 1, words, 'en')).toEqual([]);
  });
});

describe('the words of each month\'s bearing', () => {
  const bearing = { rows: { kind: 'thingList', archetype: 'MonthlyBearing' } as Binding, monthKey: 'month', bearingKey: 'degrees', wordingKey: 'wording' };
  const rows: BindingResult = [
    { month: 1, degrees: 315, wording: JSON.stringify({ en: 'north-west', de: 'Nordwesten' }) },
    { month: 2, degrees: 0, wording: JSON.stringify({ en: 'north' }) },
    { month: 3, degrees: 90, wording: null },
  ];

  it('reads the words of each month\'s row in the page language, the base language where it has none', () => {
    const inGerman = bearingWordsByMonth(bearing, rows, 'de');

    expect(inGerman.get('1')).toBe('Nordwesten');
    expect(inGerman.get('2')).toBe('north');
  });

  it('holds no words for a month whose row states none', () => {
    expect(bearingWordsByMonth(bearing, rows, 'en').has('3')).toBe(false);
  });
});
