import { describe, it, expect } from 'vitest';
import type { BindingResult } from '../api/dashboardApi';
import type { Binding, MonthStripWidget, Widget } from '../types/dashboard';
import { widgetWordBindings, widgetWords } from './widgetWords';

const spanned = (first: string, last: string) => `${first} to ${last}`;

const highs: Binding = {
  kind: 'history', property: 'temperatureCelsius', calendarYears: 10, minimumDaysPerYear: 365,
  steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
};
const monthWords: Binding = { kind: 'thingList', archetype: 'MonthOfTheYear' };
const climate: Binding = { kind: 'verdict', states: [{ state: 'HotClimate' }, { state: 'MildClimate' }] };
const rain: Binding = { kind: 'verdict', states: [{ state: 'VeryDryClimate' }] };

function studyLine(property: string): Binding {
  return { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], property };
}

function byMonth(figures: (number | null)[]): BindingResult {
  return figures.flatMap((value, month) => (value === null ? [] : [{ key: String(month + 1), value }]));
}

function heldState(state: string, reads: string, value: number | null = null, target: number | null = null): BindingResult {
  return [{ state, reads, property: 'p', operator: 'atLeast', target, value }];
}

const HIGHS = [20, 22, 26, 30, 34, 38, 40, 40, 36, 30, 24, 20];
const MONTH_WORDS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']
  .map((english, at) => ({ order: at + 1, wording: JSON.stringify({ en: english, de: `${english} (de)` }) }));

const temperature: Widget = {
  type: 'monthStrip',
  title: 'Temperature',
  hint: 'Afternoons above {veryHot}',
  value: highs,
  monthWords: { rows: monthWords, orderKey: 'order', wordingKey: 'wording' },
  figures: [
    { key: 'veryHot', value: studyLine('veryHotAfternoonCelsius'), format: 'integer', unit: '°C' },
    { key: 'hotMonths', months: { atOrAbove: studyLine('veryHotAfternoonCelsius') } },
    { key: 'pleasantMonths', months: { below: studyLine('pleasantAfternoonCelsius') } },
  ],
  says: [
    { reads: 'Afternoons are above {veryHot} in {hotMonths}.' },
    { reads: '{pleasantMonths} are the pleasant months.', whenEmpty: 'There is no cool season to speak of.' },
  ],
};

describe('widgetWordBindings', () => {
  it('asks for the strip\'s drawn value and its month words, then each figure\'s binding, in order', () => {
    expect(widgetWordBindings(temperature)).toEqual([
      highs, monthWords,
      studyLine('veryHotAfternoonCelsius'), studyLine('veryHotAfternoonCelsius'), studyLine('pleasantAfternoonCelsius'),
    ]);
  });

  it('asks for nothing beyond the figures where no figure lists months', () => {
    const headline: Widget = { type: 'columns', title: '{climate}', series: [{ label: 'High', value: highs }], figures: [{ key: 'climate', value: climate }] };

    expect(widgetWordBindings(headline)).toEqual([undefined, undefined, climate]);
  });
});

describe('widgetWords', () => {
  it('puts a number figure into the title and hint, formatted in the page language with its unit', () => {
    const words = widgetWords(temperature, [byMonth(HIGHS), MONTH_WORDS, 38, 38, 30], 'en', spanned);

    expect(words.title).toBe('Temperature');
    expect(words.hint).toBe('Afternoons above 38 °C');
  });

  it('lists the months whose drawn value is at or above a line, and those below another, named by the model\'s month words', () => {
    const words = widgetWords(temperature, [byMonth(HIGHS), MONTH_WORDS, 38, 38, 30], 'en', spanned);

    expect(words.says).toEqual([
      'Afternoons are above 38 °C in June to August.',
      'November to March are the pleasant months.',
    ]);
  });

  it('names the months in the page language', () => {
    const words = widgetWords(temperature, [byMonth(HIGHS), MONTH_WORDS, 38, 38, 0], 'de', spanned);

    expect(words.says[0]).toContain('June (de) to August (de)');
  });

  it('names the months in the reader\'s language where the strip binds no month words', () => {
    const unworded: MonthStripWidget = { ...(temperature as MonthStripWidget), monthWords: undefined };

    expect(widgetWords(unworded, [byMonth(HIGHS), null, 38, 38, 0], 'en', spanned).says[0])
      .toBe('Afternoons are above 38 °C in June to August.');
  });

  it('reads the sentence for an empty list where no month falls below the line', () => {
    const words = widgetWords(temperature, [byMonth(HIGHS), MONTH_WORDS, 38, 38, 15], 'en', spanned);

    expect(words.says[1]).toBe('There is no cool season to speak of.');
  });

  it('compares each month as the strip draws it, after its scale', () => {
    const wind: Widget = {
      type: 'monthStrip', value: highs, scale: 3.6,
      figures: [{ key: 'windy', months: { atOrAbove: studyLine('windyKilometresAnHour') } }],
      says: [{ reads: 'Windy in {windy}.' }],
    };
    const speeds = [2, 2, 3, 3, 2, 2, 2, 2, 2, 2, 2, 2];

    expect(widgetWords(wind, [byMonth(speeds), null, 10], 'en', spanned).says).toEqual(['Windy in March to April.']);
  });

  it('puts the held state\'s words where a figure is a verdict, with its figures put in', () => {
    const headline: Widget = {
      type: 'columns', title: '{climate} and {rain}', series: [{ label: 'High', value: highs }],
      figures: [{ key: 'climate', value: climate }, { key: 'rain', value: rain, format: 'integer', unit: 'mm' }],
    };

    const words = widgetWords(headline, [null, null, heldState('HotClimate', 'Hot'), heldState('VeryDryClimate', 'very dry ({value})', 180, 250)], 'en', spanned);

    expect(words.title).toBe('Hot and very dry (180 mm)');
  });

  it('puts the figures that a held state\'s words name by their property into those words', () => {
    const headline: Widget = { type: 'columns', title: '{climate}', series: [{ label: 'High', value: highs }], figures: [{ key: 'climate', value: climate }] };
    const held = [{ state: 'HotClimate', reads: 'Hot on {hotDays:integer} days', value: null, target: null, figures: { hotDays: 90 } }];

    expect(widgetWords(headline, [null, null, held], 'en', spanned).title).toBe('Hot on 90 days');
  });

  it('leaves the title out whole where a verdict it names holds no state', () => {
    const headline: Widget = { type: 'columns', title: '{climate} and {rain}', series: [{ label: 'High', value: highs }], figures: [{ key: 'climate', value: climate }, { key: 'rain', value: rain }] };

    expect(widgetWords(headline, [null, null, heldState('HotClimate', 'Hot'), []], 'en', spanned).title).toBeNull();
  });

  it('leaves out only the text whose figure is unanswered', () => {
    const words = widgetWords(temperature, [byMonth(HIGHS), MONTH_WORDS, null, 38, 30], 'en', spanned);

    expect(words.title).toBe('Temperature');
    expect(words.hint).toBeNull();
    expect(words.says).toEqual(['November to March are the pleasant months.']);
  });

  it('keeps the title and hint of a widget with no figures as written', () => {
    const plain: Widget = { type: 'columns', title: 'Rain', hint: 'by month', series: [{ label: 'High', value: highs }] };

    expect(widgetWords(plain, [null, null], 'en', spanned)).toEqual({ title: 'Rain', hint: 'by month', says: [] });
  });
});
