import { describe, it, expect } from 'vitest';
import { cellCountWords, cellWords, gridLegend, raisedSurfaceRange } from './gridReading';

const grid = (rows: number, columns: number, values: (number | null)[]) => ({
  originLatitude: 25, originLongitude: 55, cellSizeMetres: 30, latitudeStepDegrees: 0.0003, longitudeStepDegrees: 0.0003,
  rows, columns, values,
});

describe('the legend of a grid map', () => {
  it('runs from the lowest known value to the highest', () => {
    expect(gridLegend(grid(2, 3, [84, 90, null, 96, 102, 112]), {})).toEqual({ floor: 84, ceiling: 112 });
  });

  it('starts at the lowest value above nought on a logarithmic scale, and at the lowest of all on a linear one', () => {
    const area = grid(1, 3, [0, 1, 100]);

    expect(gridLegend(area, { scale: 'logarithmic' })).toEqual({ floor: 1, ceiling: 100 });
    expect(gridLegend(area, { scale: 'linear' })).toEqual({ floor: 0, ceiling: 100 });
  });

  it('starts at nought on a logarithmic scale where no value is above nought', () => {
    expect(gridLegend(grid(1, 2, [-2, 0]), { scale: 'logarithmic' })).toEqual({ floor: 0, ceiling: 0 });
  });

  it('uses a stated floor and ceiling as stated, each in place of its own end only', () => {
    const heights = grid(1, 3, [84, 96, 112]);

    expect(gridLegend(heights, { floor: 50, ceiling: 150 })).toEqual({ floor: 50, ceiling: 150 });
    expect(gridLegend(heights, { floor: 50 })).toEqual({ floor: 50, ceiling: 112 });
  });

  it('has no ends for a grid drawn in classes, whose legend is the classes\' own labels', () => {
    const classes = [{ label: 'Low', colour: '#a6d96a', to: { kind: 'const' as const, value: 95 } }];

    expect(gridLegend(grid(1, 2, [84, 112]), { classes })).toBeNull();
    expect(gridLegend(grid(1, 2, [84, 112]), { classes: [] })).toEqual({ floor: 84, ceiling: 112 });
  });

  it('has none for a grid with no known value, even with a floor and ceiling stated', () => {
    expect(gridLegend(grid(1, 2, [null, null]), { floor: 0, ceiling: 10 })).toBeNull();
  });

  it('has none for a grid over the most a map draws', () => {
    expect(gridLegend(grid(1, 10_001, Array.from({ length: 10_001 }, (_, at) => at)), {})).toBeNull();
  });
});

describe('a grid\'s figures in words', () => {
  it('words a value in its format and the page language, with the unit after it', () => {
    expect(cellWords(3.5, 'decimal1', 'm', 'de')).toBe('3,5 m');
    expect(cellWords(3.5, 'decimal1', undefined, 'de')).toBe('3,5');
  });

  it('words how many cells a grid holds and the most a map draws as whole numbers in the page language', () => {
    expect(cellCountWords(grid(1, 10_001, Array.from({ length: 10_001 }, () => null)), 'de')).toEqual({ cells: '10.001', most: '10.000' });
  });
});

describe('the range of a raised surface', () => {
  it('runs from the lowest known value to the highest', () => {
    expect(raisedSurfaceRange(grid(2, 2, [10, 20, 30, null]))).toEqual({ lowest: 10, highest: 30 });
  });

  it('is none for a grid of one row or one column, or with no known value', () => {
    expect(raisedSurfaceRange(grid(1, 3, [1, 2, 3]))).toBeNull();
    expect(raisedSurfaceRange(grid(3, 1, [1, 2, 3]))).toBeNull();
    expect(raisedSurfaceRange(grid(2, 2, [null, null, null, null]))).toBeNull();
  });
});
