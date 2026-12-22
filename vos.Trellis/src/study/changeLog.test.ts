import { describe, expect, it } from 'vitest';
import { changesAsCsv, changesWithTheirState, type StudyChangeStep } from './changeLog';

const step = (at: string, changes: StudyChangeStep['changes']): StudyChangeStep => ({ at, changes });
const share = (thingId: string, before: unknown, after: unknown) => ({ thingId, thingName: `Willow Bend ${thingId}`, inputId: 'share', before, after });
const first = step('2026-03-02T12:00:00Z', [share('food', null, 60), share('water', 10, 12)]);
const second = step('2026-03-02T12:05:00Z', [share('food', 60, 55)]);
const named = (inputId: string) => (inputId === 'share' ? 'share of the land, in %' : inputId);
const headings = { at: 'When', thing: 'What', input: 'Input', before: 'Before', after: 'After' };

describe('the changes a person made to a study, to take away', () => {
  it('are one line each, oldest first, with the input in words', () => {
    expect(changesAsCsv([second, first], named, headings).split('\r\n')).toEqual([
      'When,What,Input,Before,After',
      '2026-03-02T12:00:00Z,Willow Bend food,"share of the land, in %",,60',
      '2026-03-02T12:00:00Z,Willow Bend water,"share of the land, in %",10,12',
      '2026-03-02T12:05:00Z,Willow Bend food,"share of the land, in %",60,55',
      '',
    ]);
  });

  it('name a Thing chosen, and double a quotation mark inside a cell', () => {
    const chosen = step('2026-03-02T12:00:00Z', [
      { thingId: 'pond', thingName: 'The "old" pond', inputId: 'linedWith', before: { id: 'c', name: 'Clay' }, after: { id: 's', name: 'Stone' } },
    ]);

    expect(changesAsCsv([chosen], named, headings)).toContain('"The ""old"" pond",linedWith,Clay,Stone');
  });

  it('are never read as a formula by a spreadsheet, and a negative number stays a number', () => {
    const written = step('2026-03-02T12:00:00Z', [{ thingId: 'pond', thingName: '=1+1', inputId: 'share', before: -3, after: '@sum' }]);

    expect(changesAsCsv([written], named, headings)).toContain("'=1+1,\"share of the land, in %\",-3,'@sum");
  });

  it('carry with each step every changed input as that step left it', () => {
    const [afterFirst, afterSecond] = changesWithTheirState([second, first]);

    expect(afterFirst.at).toBe(first.at);
    expect(afterFirst.state).toEqual([
      { thingId: 'food', thingName: 'Willow Bend food', inputId: 'share', value: 60 },
      { thingId: 'water', thingName: 'Willow Bend water', inputId: 'share', value: 12 },
    ]);
    expect(afterSecond.changes).toEqual(second.changes);
    expect(afterSecond.state.map((held) => held.value)).toEqual([55, 12]);
  });
});
