import { describe, it, expect, afterEach } from 'vitest';
import i18n from '../../../i18n';
import type { TableColumn } from '@tendril-ui/tendril';
import type { Row } from '@tendril-ui/tendril';
import { columnMaxima, deltaTone, formatNumber, formatWithUnit, labelWithUnit } from './format';

describe('columnMaxima', () => {
  const ageColumns: TableColumn[] = [
    { key: 'name', label: 'Location' },
    { key: 'age', label: 'Age', numeric: true, render: 'agebar' },
  ];

  it('scales a bar column to its largest value', () => {
    const rows: Row[] = [{ age: 3 }, { age: 11 }, { age: 7 }];

    expect(columnMaxima(rows, ageColumns)).toEqual({ age: 11 });
  });

  it('holds the floor at one, so an all-zero column draws no bar rather than dividing by zero', () => {
    expect(columnMaxima([{ age: 0 }, { age: 0 }], ageColumns)).toEqual({ age: 1 });
  });

  it('measures only the columns drawn as bars', () => {
    expect(columnMaxima([{ name: 'x', age: 2 }], [{ key: 'name', label: 'Location' }])).toEqual({});
  });

  it('measures a list far longer than an argument list could hold', () => {
    const rows: Row[] = Array.from({ length: 200_000 }, (_, i) => ({ age: i }));

    expect(columnMaxima(rows, ageColumns)).toEqual({ age: 199_999 });
  });
});

describe('deltaTone', () => {
  it('colours a rising figure by which way its widget calls good', () => {
    expect(deltaTone(4, 'up-good')).toBe('up');
    expect(deltaTone(4, 'down-good')).toBe('down');
  });

  it('leaves a discrepancy uncoloured, whichever way it went', () => {
    expect(deltaTone(60, 'neither-good')).toBe('flat');
    expect(deltaTone(-60, 'neither-good')).toBe('flat');
  });

  it('reads no figure, and no change, as flat', () => {
    expect(deltaTone(null)).toBe('flat');
    expect(deltaTone(0, 'neither-good')).toBe('flat');
  });
});

describe('formatNumber', () => {
  afterEach(async () => {
    await i18n.changeLanguage('en');
  });

  it('groups and separates a figure the way the chosen language writes it', async () => {
    await i18n.changeLanguage('de');

    expect(formatNumber(1234567, 'integer')).toBe('1.234.567');
    expect(formatNumber(12.5, 'decimal1')).toBe('12,5');
    expect(formatNumber(3.14159, 'decimal2')).toBe('3,14');
  });

  it('writes a share with the percent sign where the chosen language puts it', async () => {
    await i18n.changeLanguage('fr');

    expect(formatNumber(0.42, 'percent')).toBe('42\u00a0%');
  });

  // 32.5 billion bytes is 30.3 of the binary gigabytes memory is sold in, and "32.5B" would read as 32.5 of them.
  it('writes a byte count in binary units, the unit memory is sold and reported in', () => {
    expect(formatNumber(32_500_000_000, 'bytes')).toBe('30.3 GiB');
    expect(formatNumber(5 * 1024 ** 3, 'bytes')).toBe('5 GiB');
    expect(formatNumber(1536, 'bytes')).toBe('1.5 KiB');
    expect(formatNumber(1024, 'bytes')).toBe('1 KiB');
    expect(formatNumber(1023, 'bytes')).toBe('1,023 B');
  });

  it('moves up a unit when the rounded figure would read 1,024 of the smaller one', () => {
    expect(formatNumber(1024 ** 2 - 1, 'bytes')).toBe('1 MiB');
    expect(formatNumber(1023.96, 'bytes')).toBe('1 KiB');
    expect(formatNumber(1023.94, 'bytes')).toBe('1,023.9 B');
    expect(formatNumber(1_030_000, 'bytes')).toBe('1,005.9 KiB');
  });

  it('scales a negative byte count by its size', () => {
    expect(formatNumber(-2 * 1024 ** 3, 'bytes')).toBe('-2 GiB');
  });

  it('stops at the largest binary unit rather than running out of names', () => {
    expect(formatNumber(2 * 1024 ** 6, 'bytes')).toBe('2,048 PiB');
  });

  it('writes the number of a byte count the way the chosen language writes it', async () => {
    await i18n.changeLanguage('de');

    expect(formatNumber(32_500_000_000, 'bytes')).toBe('30,3 GiB');
  });

  it('keeps the digits the rest of the page uses when the language is Arabic', async () => {
    // Every count the translations interpolate is written in Western digits, so a figure beside one
    // in Arabic-Indic digits would read as two different number systems on one line.
    await i18n.changeLanguage('ar-SA');

    expect(formatNumber(1234, 'integer')).toBe('1,234');
    expect(formatNumber(0.42, 'percent')).toBe('42٪');
  });

  it('Bug 10895: sets a unit apart from the text before it in Arabic alone', async () => {
    expect([formatWithUnit(21, 'integer', '°C'), labelWithUnit('Mean', '°C')]).toEqual(['21 °C', 'Mean (°C)']);

    await i18n.changeLanguage('ar-SA');

    expect([formatWithUnit(21, 'integer', '°C'), labelWithUnit('Mean', '°C')]).toEqual(['21 \u2068°C\u2069', 'Mean (\u2068°C\u2069)']);
    expect(labelWithUnit('Mean', undefined)).toBe('Mean');
  });
});
