/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

/** WCAG 2.2: a mark needed to read a chart meets 3 to 1 against what is behind it (1.4.11), and label text 4.5 to 1 (1.4.3). */
const MARK_CONTRAST = 3;
const TEXT_CONTRAST = 4.5;
/** The smallest gap between a diverging arm's two steps in either theme before the pale steps were darkened. */
const STEPS_APART = 1.6;

const stylesheet = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'index.css'), 'utf8');

function declared(selector: ':root' | '.dark'): Map<string, string> {
  const found = new Map<string, string>();
  const blocks = new RegExp(`^${selector.replace('.', '\\.')}\\s*\\{([^}]*)\\}`, 'gm');
  for (const [, body] of stylesheet.matchAll(blocks))
    for (const [, name, value] of body.matchAll(/(--[\w-]+)\s*:\s*(#[0-9a-fA-F]{6})\s*;/g)) found.set(name, value);
  return found;
}

const themes = { light: declared(':root'), dark: new Map([...declared(':root'), ...declared('.dark')]) };

function luminance(colour: string): number {
  const [red, green, blue] = [1, 3, 5].map((at) => parseInt(colour.slice(at, at + 2), 16) / 255)
    .map((channel) => (channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4));
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

function contrast(one: string, other: string): number {
  const [lighter, darker] = [luminance(one), luminance(other)].sort((a, b) => b - a);
  return (lighter + 0.05) / (darker + 0.05);
}

const SERIES = Array.from({ length: 8 }, (_, at) => `--series-${at + 1}`);
const DIVERGING_STEPS = ['--chart-cool-far', '--chart-cool-near', '--chart-warm-near', '--chart-warm-far'];

describe.each(Object.entries(themes))('the chart palette in the %s theme', (_, theme) => {
  const tile = theme.get('--card-bg')!;

  it.each(SERIES)('draws %s at least 3 to 1 against the tile', (name) => {
    expect(contrast(theme.get(name)!, tile)).toBeGreaterThanOrEqual(MARK_CONTRAST);
  });

  it.each(DIVERGING_STEPS)('fills %s at least 3 to 1 against the tile', (name) => {
    expect(contrast(theme.get(name)!, tile)).toBeGreaterThanOrEqual(MARK_CONTRAST);
  });

  it.each(['cool', 'warm'])('keeps the near and far %s steps apart', (arm) => {
    expect(contrast(theme.get(`--chart-${arm}-near`)!, theme.get(`--chart-${arm}-far`)!)).toBeGreaterThanOrEqual(STEPS_APART);
  });

  it('writes axis, band and tick labels in muted ink at least 4.5 to 1 against the tile', () => {
    expect(contrast(theme.get('--chart-ink-muted')!, tile)).toBeGreaterThanOrEqual(TEXT_CONTRAST);
  });
});
