/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { readdirSync, readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

/** jsdom draws no colours, so this reads the class names. */

const STUDY_DIRECTORY = dirname(fileURLToPath(import.meta.url));
const LIGHT_THEME_TEXT = /(?<![\w:-])text-(zinc|red)-\d+/;

function classListsColouredForTheLightThemeOnly(file: string): string[] {
  return readFileSync(join(STUDY_DIRECTORY, file), 'utf8')
    .split(/["'`\n]/)
    .filter((classList) => LIGHT_THEME_TEXT.test(classList) && !classList.includes('dark:text-'))
    .map((classList) => `${file}: ${classList}`);
}

describe('grey and red text in the site study', () => {
  it('names a colour for the dark theme wherever it names one for the light theme', () => {
    const pages = readdirSync(STUDY_DIRECTORY).filter((file) => file.endsWith('.tsx') && !file.endsWith('.test.tsx'));

    expect(pages).toContain('StudyPage.tsx');
    expect(pages.flatMap(classListsColouredForTheLightThemeOnly)).toEqual([]);
  });
});
