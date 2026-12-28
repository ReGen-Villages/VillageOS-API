import { describe, it, expect } from 'vitest';
import { filterRows, type Row } from './dashboardApi';

const rows: Row[] = [{ id: 'spring-1', flow: 'low' }, { id: 'spring-2', flow: 'high' }];
const shown = (row: Row, key: string) => (row[key] === 'low' ? 'Needs rain' : row[key]);

describe('rows filtered by what their cells show', () => {
  it('are found by the words shown and not by the value behind them', () => {
    expect(filterRows(rows, 'rain', ['flow'], shown).map((row) => row.id)).toEqual(['spring-1']);
    expect(filterRows(rows, 'low', ['flow'], shown)).toEqual([]);
  });

  it('are searched in every cell where no keys are given', () => {
    expect(filterRows(rows, 'spring-2', undefined, shown).map((row) => row.id)).toEqual(['spring-2']);
  });
});
