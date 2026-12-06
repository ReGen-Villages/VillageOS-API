import { describe, it, expect } from 'vitest';
import type { TableColumn } from '@tendril-ui/tendril';
import { csvFileName, tableToCsv } from './tableToCsv';

const columns: TableColumn[] = [
  { key: 'name', label: 'Catchment' },
  { key: 'storedLitres', label: 'Stored', numeric: true, format: 'percent' },
];

describe('tableToCsv', () => {
  it('writes the labels first, then only the drawn columns in their order', () => {
    const text = tableToCsv(columns, [{ id: 'c1', name: 'North ridge', storedLitres: 1234, hidden: 'x' }], 'en');

    expect(text).toBe('Catchment,Stored\r\nNorth ridge,1234\r\n');
  });

  it('writes a number as a number, never as the text the table draws it as', () => {
    const text = tableToCsv(columns, [{ name: 'A', storedLitres: 0.456 }], 'en');

    expect(text.split('\r\n')[1]).toBe('A,0.456');
  });

  it.each([
    ['a comma', 'North, ridge', '"North, ridge"'],
    ['a quote', 'the "north" ridge', '"the ""north"" ridge"'],
    ['a line break', 'North\nridge', '"North\nridge"'],
  ])('quotes a value holding %s, doubling its quotes', (_what, value, written) => {
    const text = tableToCsv(columns, [{ name: value, storedLitres: 1 }], 'en');

    expect(text.split('\r\n')[1]).toBe(`${written},1`);
  });

  it('writes nothing for a value the row has no answer for', () => {
    const text = tableToCsv(columns, [{ name: 'A', storedLitres: null }], 'en');

    expect(text.split('\r\n')[1]).toBe('A,');
  });

  it('writes a column naming a wordingKey as its words in the language asked for, then the English words, then its own cell (Test Case 9635)', () => {
    const worded: TableColumn[] = [{ key: 'name', label: 'Catchment', wordingKey: 'wording' }];
    const text = tableToCsv(worded, [
      { name: 'NorthRidge', wording: JSON.stringify({ en: 'North ridge', de: 'Nordkamm' }) },
      { name: 'SouthRidge', wording: JSON.stringify({ en: 'South ridge' }) },
      { name: 'EastRidge' },
    ], 'de');

    expect(text).toBe('Catchment\r\nNordkamm\r\nSouth ridge\r\nEastRidge\r\n');
  });
});

describe('csvFileName', () => {
  it('names the file after the table in words a file system takes', () => {
    expect(csvFileName('Catchments: stored / lost (2026)')).toBe('catchments-stored-lost-2026.csv');
  });

  it('falls back to a plain name when the table has none', () => {
    expect(csvFileName(undefined)).toBe('table.csv');
  });
});
