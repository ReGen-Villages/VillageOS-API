import { describe, it, expect } from 'vitest';
import { rowsWithoutOverlap } from './labelRows';

describe('the rows labels take above the ends of lines', () => {
  it('keeps labels that stand apart in the first row', () => {
    expect(rowsWithoutOverlap([{ middle: 10, width: 20 }, { middle: 40, width: 20 }])).toEqual([0, 0]);
  });

  it('lifts a label that would touch the one before it, and returns to the first row where there is room', () => {
    const rows = rowsWithoutOverlap([10, 18, 26, 36].map((middle) => ({ middle, width: 20 })));

    expect(rows).toEqual([0, 1, 2, 0]);
  });

  it('answers the rows in the order the labels were given', () => {
    expect(rowsWithoutOverlap([{ middle: 18, width: 20 }, { middle: 10, width: 20 }])).toEqual([1, 0]);
  });

  it('answers no row for no label', () => {
    expect(rowsWithoutOverlap([])).toEqual([]);
  });
});
