import { describe, it, expect } from 'vitest';
import type { Binding, RangeBand } from '../types/dashboard';
import { answeredRanges, classHolding, groupsByKey, rowsInStatedOrder } from './chartGroups';

const written: Binding = { kind: 'property', thing: '$scope', property: 'written' };
const answered = (value: number | null) => ({ value });

describe('the groups a history binding resolved to', () => {
  it('are read by key, skipping a row that carries no number', () => {
    const groups = groupsByKey([{ key: '1', value: 27.4 }, { key: '2', value: null }, { key: '3', value: 26.1 }]);
    expect([...groups.entries()]).toEqual([['1', 27.4], ['3', 26.1]]);
  });

  it('are none where the binding resolved to nothing or to a scalar', () => {
    expect(groupsByKey(null).size).toBe(0);
    expect(groupsByKey(42).size).toBe(0);
  });
});

describe('rows put in the order they state', () => {
  const rows = [{ id: 'unplaced', order: null }, { id: 'second', order: 2 }, { id: 'also second', order: 2 }, { id: 'unstated' }, { id: 'first', order: 1 }];

  it('go by their number, those without one last, and equal ones as they came', () => {
    expect(rowsInStatedOrder(rows, 'order').map(({ id }) => id)).toEqual(['first', 'second', 'also second', 'unplaced', 'unstated']);
  });

  it('stay as they came where no order is named', () => {
    expect(rowsInStatedOrder(rows, undefined)).toEqual(rows);
  });
});

describe('the bands and classes a chart draws', () => {
  it('keeps a range whose every written bound has an answer, with its numbers', () => {
    const stated: RangeBand[] = [{ label: 'Between', from: written, to: written, colour: '#111111' }];

    expect(answeredRanges(stated, [answered(20), answered(26.5)])).toEqual([{ label: 'Between', colour: '#111111', from: 20, to: 26.5 }]);
  });

  it('leaves out a range whose written lower or upper bound has no answer', () => {
    const stated: RangeBand[] = [
      { label: 'No lower answer', from: written, to: written, colour: '#111111' },
      { label: 'No upper answer', from: written, to: written, colour: '#222222' },
      { label: 'Kept', from: written, to: written, colour: '#333333' },
    ];
    const bounds = [answered(null), answered(5), answered(5), answered(null), answered(5), answered(9)];

    expect(answeredRanges(stated, bounds).map((range) => range.label)).toEqual(['Kept']);
  });

  it('keeps a side the page leaves unwritten open, so the range holds every value on that side', () => {
    const stated: RangeBand[] = [
      { label: 'Up to', to: written, colour: '#111111' },
      { label: 'From', from: written, colour: '#222222' },
    ];

    const ranges = answeredRanges(stated, [answered(null), answered(30), answered(30), answered(null)]);

    expect(ranges).toEqual([
      { label: 'Up to', colour: '#111111', from: null, to: 30 },
      { label: 'From', colour: '#222222', from: 30, to: null },
    ]);
    expect(classHolding(ranges, -1000)?.label).toBe('Up to');
    expect(classHolding(ranges, 1000)?.label).toBe('From');
  });

  it('leaves out every range while no written bound has an answer, and none where none is written', () => {
    expect(answeredRanges([{ label: 'Waiting', from: written, colour: '#111111' }], [])).toEqual([]);
    expect(answeredRanges(undefined, [])).toEqual([]);
  });
});
