import { describe, it, expect } from 'vitest';
import type { Binding, BindingState, RangeBand } from '@tendril-ui/tendril';

import { answeredRanges, classHolding } from './chartClasses';

const written: Binding = { kind: 'property', thing: '$scope', property: 'written' };
const answered = (value: number | null): BindingState => ({ loading: false, error: false, value });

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
