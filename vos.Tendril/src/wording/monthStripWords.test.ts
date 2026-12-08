import { describe, it, expect } from 'vitest';
import { monthSpans, monthsCrossing, widgetSentences, wordedText, type FigureWords } from './monthStripWords';

const NAMES = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const named = (month: number) => NAMES[month - 1];
const spanned = (first: string, last: string) => `${first} to ${last}`;
const listed = (words: string[]) => new Intl.ListFormat('en', { style: 'long', type: 'conjunction' }).format(words);
const same = (text: string) => text;

function figures(entries: Record<string, FigureWords>): Map<string, FigureWords> {
  return new Map(Object.entries(entries));
}

describe('monthsCrossing', () => {
  const afternoons = [24, 26, 31, 35, 38, 41, 43, 42, 39, 34, 29, 25];

  it('lists the months drawn at or above the line, a month on the line among them', () => {
    expect(monthsCrossing(afternoons, 38, 'atOrAbove')).toEqual([5, 6, 7, 8, 9]);
  });

  it('lists the months drawn below the line', () => {
    expect(monthsCrossing(afternoons, 30, 'below')).toEqual([1, 2, 11, 12]);
  });

  it('leaves out a month with no answer', () => {
    expect(monthsCrossing([40, null, 40, 10, 10, 10, 10, 10, 10, 10, 10, 10], 38, 'atOrAbove')).toEqual([1, 3]);
  });

  it('answers nothing where the line has no answer', () => {
    expect(monthsCrossing(afternoons, null, 'atOrAbove')).toBeNull();
  });

  it('answers an empty list where no month crosses', () => {
    expect(monthsCrossing(afternoons, 50, 'atOrAbove')).toEqual([]);
  });
});

describe('monthSpans', () => {
  it('names a lone month by its own words', () => {
    expect(monthSpans([7], named, 'en', spanned)).toBe('July');
  });

  it('writes consecutive months as one span from the first to the last', () => {
    expect(monthSpans([5, 6, 7, 8, 9], named, 'en', spanned)).toBe('May to September');
  });

  it('carries a span from December on into January', () => {
    expect(monthSpans([1, 2, 3, 4, 5, 10, 11, 12], named, 'en', spanned)).toBe('October to May');
  });

  it('joins separate spans with the language list formatter, in the order their first months fall', () => {
    expect(monthSpans([3, 4, 7, 10, 11], named, 'en', spanned)).toBe(listed(['March to April', 'July', 'October to November']));
  });

  it('writes the whole year as one span from January', () => {
    expect(monthSpans([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], named, 'en', spanned)).toBe('January to December');
  });

  it('answers nothing where the model names a month it lists in no words', () => {
    expect(monthSpans([6, 7], (month) => (month === 7 ? undefined : named(month)), 'en', spanned)).toBeNull();
  });
});

describe('wordedText', () => {
  it('puts each figure where the text names its key', () => {
    expect(wordedText('A typical year at {place}', figures({ place: { words: 'Ridgeview' } }))).toBe('A typical year at Ridgeview');
  });

  it('leaves the text out whole where any figure it names has no answer', () => {
    expect(wordedText('{climate} and {rain}', figures({ climate: { words: 'Hot' }, rain: null }))).toBeNull();
  });

  it('leaves the text out whole where it names a key no figure has', () => {
    expect(wordedText('Wind: {wind}', figures({}))).toBeNull();
  });

  it('keeps a text that names no figure', () => {
    expect(wordedText('Hazards', figures({}))).toBe('Hazards');
  });

  it('answers nothing for a widget that has no such text', () => {
    expect(wordedText(undefined, figures({}))).toBeNull();
  });
});

describe('widgetSentences', () => {
  const hot = { reads: 'Afternoons are above {veryHot} in {hotMonths}.' };
  const pleasant = { reads: '{pleasantMonths} are the pleasant months.', whenEmpty: 'There is no cool season to speak of.' };

  it('reads each sentence in the page language with its figures put in', () => {
    const translate = (text: string) => (text === hot.reads ? 'Nachmittags über {veryHot} von {hotMonths}.' : text);

    expect(widgetSentences([hot], figures({ veryHot: { words: '38 °C' }, hotMonths: { words: 'May to September' } }), translate))
      .toEqual(['Nachmittags über 38 °C von May to September.']);
  });

  it('leaves out a sentence with any figure unanswered and keeps the others', () => {
    expect(widgetSentences([hot, pleasant], figures({ veryHot: null, hotMonths: { words: 'July' }, pleasantMonths: { words: 'January' } }), same))
      .toEqual(['January are the pleasant months.']);
  });

  it('reads the sentence for an empty list where a list it names is empty', () => {
    expect(widgetSentences([pleasant], figures({ pleasantMonths: { emptyList: true } }), same)).toEqual(['There is no cool season to speak of.']);
  });

  it('leaves out a sentence naming an empty list where it has no sentence for one', () => {
    expect(widgetSentences([hot], figures({ veryHot: { words: '38 °C' }, hotMonths: { emptyList: true } }), same)).toEqual([]);
  });

  it('translates the sentence for an empty list', () => {
    const translate = (text: string) => (text === pleasant.whenEmpty ? 'Keine kühle Jahreszeit.' : text);

    expect(widgetSentences([pleasant], figures({ pleasantMonths: { emptyList: true } }), translate)).toEqual(['Keine kühle Jahreszeit.']);
  });

  it('says nothing for a widget with no sentences', () => {
    expect(widgetSentences(undefined, figures({}), same)).toEqual([]);
  });
});
