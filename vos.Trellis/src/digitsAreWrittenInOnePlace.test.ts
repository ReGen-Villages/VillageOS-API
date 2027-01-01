/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { readdirSync, readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Left to itself, a browser writes a number or a date in Arabic (Saudi Arabia) with other digits than the
 *  rest of the page. The functions below ask for Western digits in every language. */

const CONSOLE = dirname(fileURLToPath(import.meta.url));
const WIDGETS = join(CONSOLE, '../../vos.Tendril/src');

const WRITES_DIGITS = /\bIntl\.(?:NumberFormat|DateTimeFormat|RelativeTimeFormat)\(|\.toLocale(?:Date|Time)?String\(/;

const WRITTEN_HERE = new Set([join(CONSOLE, 'i18n/numbers.ts'), join(WIDGETS, 'wording/formatNumber.ts')]);

const sources = [CONSOLE, WIDGETS].flatMap((folder) =>
  readdirSync(folder, { recursive: true, encoding: 'utf8' })
    .filter((path) => /\.tsx?$/.test(path) && !/\.test\.tsx?$/.test(path))
    .map((path) => join(folder, path)));

describe('Bug 10896: numbers and dates', () => {
  it('are written by the shared functions alone', () => {
    const elsewhere = sources.filter((path) => !WRITTEN_HERE.has(path)).flatMap((path) =>
      readFileSync(path, 'utf8').split('\n')
        .map((line, at) => [line, at + 1] as const)
        .filter(([line]) => WRITES_DIGITS.test(line))
        .map(([, line]) => `${path.slice(CONSOLE.length - 'vos.Trellis/src'.length)}:${line}`));

    expect([...WRITTEN_HERE].every((path) => sources.includes(path))).toBe(true);
    expect(elsewhere).toEqual([]);
  });

  it.each([
    ['new Intl.NumberFormat(language)', true],
    ['value.toLocaleString(language)', true],
    ['at.toLocaleTimeString(undefined)', true],
    ['const ONE: Intl.NumberFormatOptions = {}', false],
    ['typed.toLocaleLowerCase()', false],
  ])('"%s" is told apart', (line, writes) => {
    expect(WRITES_DIGITS.test(line)).toBe(writes);
  });
});
