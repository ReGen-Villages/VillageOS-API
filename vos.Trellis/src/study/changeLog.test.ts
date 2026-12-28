import { describe, expect, it } from 'vitest';
import { changesAsCsv, changesWithTheirState, stepsInWords, type StudyInputChange } from './changeLog';

const INPUT_WORDING = { en: 'share of the land, in %', de: 'Anteil der Fläche, in %' };
const asNamed = (_id: string, name: string) => name;
const step = (at: string, changes: StudyInputChange[], language = 'en', nameOf = asNamed) =>
  stepsInWords([{ at, changes }], language, nameOf)[0];
const share = (thingId: string, before: unknown, after: unknown) => ({
  thingId, thingName: `Willow Bend ${thingId}`, inputId: 'share', inputWording: INPUT_WORDING, before, after,
});
const first = step('2026-03-02T12:00:00Z', [share('food', null, 60), share('water', 10, 12)]);
const second = step('2026-03-02T12:05:00Z', [share('food', 60, 55)]);
const headings = { at: 'When', thing: 'What', input: 'Input', before: 'Before', after: 'After', changedBy: 'Changed by' };

describe('the changes a person made to a study, to take away', () => {
  it('name each input and each Thing chosen in one language', () => {
    const chosen = { id: 'c', name: 'Clay' };
    const { changes } = step('2026-03-02T12:00:00Z', [share('food', null, chosen)], 'de', (id) => `Name of ${id}`);

    expect(changes).toEqual([
      {
        thingId: 'food', thingName: 'Willow Bend food', inputId: 'share', input: 'Anteil der Fläche, in %',
        before: null, after: { id: 'c', name: 'Name of c' },
      },
    ]);
  });

  it('are one line each, oldest first, with the input in words', () => {
    const reviewed = { ...second, changedBy: 'Reviewing side' };

    expect(changesAsCsv([reviewed, first], headings).split('\r\n')).toEqual([
      'When,What,Input,Before,After,Changed by',
      '2026-03-02T12:00:00Z,Willow Bend food,"share of the land, in %",,60,',
      '2026-03-02T12:00:00Z,Willow Bend water,"share of the land, in %",10,12,',
      '2026-03-02T12:05:00Z,Willow Bend food,"share of the land, in %",60,55,Reviewing side',
      '',
    ]);
  });

  it('name a Thing chosen, and double a quotation mark inside a cell', () => {
    const chosen = step('2026-03-02T12:00:00Z', [
      { thingId: 'pond', thingName: 'The "old" pond', inputId: 'linedWith', before: { id: 'c', name: 'Clay' }, after: { id: 's', name: 'Stone' } },
    ]);

    expect(changesAsCsv([chosen], headings)).toContain('"The ""old"" pond",linedWith,Clay,Stone');
  });

  it('are never read as a formula by a spreadsheet, and a negative number stays a number', () => {
    const written = step('2026-03-02T12:00:00Z', [{ thingId: 'pond', thingName: '=1+1', inputId: 'share', inputWording: INPUT_WORDING, before: -3, after: '@sum' }]);

    expect(changesAsCsv([written], headings)).toContain("'=1+1,\"share of the land, in %\",-3,'@sum");
  });

  it('carry with each step every changed input as that step left it', () => {
    const [afterFirst, afterSecond] = changesWithTheirState([second, first]);

    expect(afterFirst.at).toBe(first.at);
    expect(afterFirst.state).toEqual([
      { thingId: 'food', thingName: 'Willow Bend food', inputId: 'share', input: 'share of the land, in %', value: 60 },
      { thingId: 'water', thingName: 'Willow Bend water', inputId: 'share', input: 'share of the land, in %', value: 12 },
    ]);
    expect(afterSecond.changes).toEqual(second.changes);
    expect(afterSecond.state.map((held) => held.value)).toEqual([55, 12]);
  });
});
