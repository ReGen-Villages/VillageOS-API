import { describe, it, expect } from 'vitest';
import { dateIn, formatNumberIn, formatWithUnitIn } from './formatNumber';

describe('formatNumberIn', () => {
  it('writes a dash where there is no figure', () => {
    expect(formatNumberIn(null, 'decimal1', 'en')).toBe('—');
    expect(formatNumberIn(undefined, undefined, 'en')).toBe('—');
    expect(formatNumberIn(NaN, 'integer', 'en')).toBe('—');
  });

  it('writes each format a page description can name', () => {
    expect(formatNumberIn(1234.5, undefined, 'en')).toBe('1,234.5');
    expect(formatNumberIn(1234.5, 'integer', 'en')).toBe('1,235');
    expect(formatNumberIn(12.345, 'decimal1', 'en')).toBe('12.3');
    expect(formatNumberIn(12.345, 'decimal2', 'en')).toBe('12.35');
    expect(formatNumberIn(0.813, 'percent', 'en')).toBe('81%');
    expect(formatNumberIn(0.813, 'percent1', 'en')).toBe('81.3%');
    expect(formatNumberIn(81.3, 'percentOutOf100', 'en')).toBe('81%');
    expect(formatNumberIn(2.84, 'hours', 'en')).toBe('2.8 h');
    expect(formatNumberIn(12400, 'compact', 'en')).toBe('12.4K');
    expect(formatNumberIn(1234.5, 'money', 'en')).toBe('$1,234.50');
  });

  it('groups and separates a figure the way the language asked for writes it', () => {
    expect(formatNumberIn(1234.5, 'decimal1', 'de')).toBe('1.234,5');
    // Which no-break space French puts before the sign differs between versions of the locale data.
    expect(formatNumberIn(0.813, 'percent', 'fr')).toMatch(/^81[\u00a0\u202f]%$/);
  });

  it('words two languages in turn without one leaking into the other', () => {
    expect(formatNumberIn(1234.5, 'decimal1', 'en')).toBe('1,234.5');
    expect(formatNumberIn(1234.5, 'decimal1', 'de')).toBe('1.234,5');
    expect(formatNumberIn(1234.5, 'decimal1', 'en')).toBe('1,234.5');
  });

  it('keeps Western digits when the language is Arabic', () => {
    expect(formatNumberIn(1234, 'integer', 'ar-SA')).toMatch(/^[0-9٬,.‎‏\s]+$/);
    expect(formatNumberIn(1234, 'integer', 'ar-SA')).toContain('1');
  });

  it('writes a byte count in binary units and moves up a unit where the rounded figure would read 1,024', () => {
    expect(formatNumberIn(512, 'bytes', 'en')).toBe('512 B');
    expect(formatNumberIn(32_500_000_000, 'bytes', 'en')).toBe('30.3 GiB');
    expect(formatNumberIn(1024 * 1024 - 1, 'bytes', 'en')).toBe('1 MiB');
    expect(formatNumberIn(-2048, 'bytes', 'en')).toBe('-2 KiB');
    expect(formatNumberIn(1024 ** 7, 'bytes', 'en')).toBe('1,048,576 PiB');
    expect(formatNumberIn(1536, 'bytes', 'de')).toBe('1,5 KiB');
  });

  it('writes a latitude as two decimals of a degree and N or S', () => {
    expect(formatNumberIn(25.13181, 'latitude', 'en')).toBe('25.13° N');
    expect(formatNumberIn(-26.2041, 'latitude', 'en')).toBe('26.20° S');
    expect(formatNumberIn(0, 'latitude', 'en')).toBe('0.00° N');
    expect(formatNumberIn(25.13181, 'latitude', 'de')).toBe('25,13° N');
    expect(formatNumberIn(null, 'latitude', 'en')).toBe('—');
  });

  it('writes a longitude as two decimals of a degree and E or W', () => {
    expect(formatNumberIn(55.339806, 'longitude', 'en')).toBe('55.34° E');
    expect(formatNumberIn(-0.1276, 'longitude', 'en')).toBe('0.13° W');
    expect(formatNumberIn(0, 'longitude', 'en')).toBe('0.00° E');
    expect(formatNumberIn(undefined, 'longitude', 'en')).toBe('—');
  });

  it('writes a number of seconds as the offset from UTC in hours and minutes', () => {
    expect(formatNumberIn(14400, 'utcOffset', 'en')).toBe('UTC+4');
    expect(formatNumberIn(19800, 'utcOffset', 'en')).toBe('UTC+5:30');
    expect(formatNumberIn(-12600, 'utcOffset', 'en')).toBe('UTC-3:30');
    expect(formatNumberIn(20700, 'utcOffset', 'en')).toBe('UTC+5:45');
    expect(formatNumberIn(-18000, 'utcOffset', 'en')).toBe('UTC-5');
    expect(formatNumberIn(34200, 'utcOffset', 'en')).toBe('UTC+9:30');
    expect(formatNumberIn(3900, 'utcOffset', 'en')).toBe('UTC+1:05');
    expect(formatNumberIn(19799, 'utcOffset', 'en')).toBe('UTC+5:30');
    expect(formatNumberIn(0, 'utcOffset', 'en')).toBe('UTC+0');
    expect(formatNumberIn(NaN, 'utcOffset', 'en')).toBe('—');
  });

  it('writes an offset under thirty seconds either side of nought with no minus sign', () => {
    expect(formatNumberIn(-10, 'utcOffset', 'en')).toBe('UTC+0');
    expect(formatNumberIn(-29, 'utcOffset', 'en')).toBe('UTC+0');
    expect(formatNumberIn(29, 'utcOffset', 'en')).toBe('UTC+0');
    expect(formatNumberIn(-30, 'utcOffset', 'en')).toBe('UTC-0:01');
  });
});

describe('formatWithUnitIn', () => {
  it.each(['°C', '% of the site', 'm'])('Bug 10895: sets the unit %s apart in Arabic', (unit) => {
    expect(formatWithUnitIn(21, 'integer', unit, 'ar-SA')).toBe(`21 \u2068${unit}\u2069`);
  });

  it('adds nothing but a space in a language read from left to right', () => {
    expect(formatWithUnitIn(21, 'integer', '°C', 'en')).toBe('21 °C');
    expect(formatWithUnitIn(21, 'integer', undefined, 'ar-SA')).toBe('21');
  });

  it('writes no unit behind a figure that is not there', () => {
    expect(formatWithUnitIn(null, 'integer', '°C', 'ar-SA')).toBe('—');
  });
});

describe('dateIn', () => {
  const day = new Date('2027-01-05T00:00:00Z');

  it('Bug 10896: writes a date in Western digits in Arabic', () => {
    const written = dateIn(day, 'ar-SA', { day: 'numeric', month: 'long', timeZone: 'UTC' });

    expect(written).toMatch(/[0-9]/);
    expect(written).not.toMatch(/[٠-٩]/);
  });

  it('writes two languages in turn without one leaking into the other', () => {
    const written = (language: string) => dateIn(day, language, { day: 'numeric', month: 'long', timeZone: 'UTC' });

    expect([written('en'), written('de'), written('en')]).toEqual(['January 5', '5. Januar', 'January 5']);
  });
});
