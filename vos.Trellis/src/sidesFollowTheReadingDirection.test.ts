/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { readdirSync, readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Arabic is read from right to left, and a class naming left or right stays where it is when the page turns.
 *  jsdom lays nothing out, so this reads the class names. */

const SOURCE_DIRECTORY = dirname(fileURLToPath(import.meta.url));

const NAMES_A_SIDE =
  /^-?(?:(?:m|p|scroll-m|scroll-p)[lr]-(?:\d|\[|\(|auto|px)|(?:left|right)-(?:\d|\[|\(|auto|px|full)|border-[lr](?:-|$)|rounded-(?:[lr]|[tb][lr])(?:-|$)|(?:text|float|clear)-(?:left|right)$)/;

const FIGURES = 'a column of figures is aligned right in every language, so the digits stand under each other';
const OVER_A_PICTURE = 'it stands over a map, a graph or a drawing, which does not turn with the language';
const IN_A_CHART = 'it is measured along a chart that runs from left to right in every language';

const STAYS: Record<string, { classes: string[]; because: string }> = {
  'components/auth/ChoiceScreen.tsx': { classes: ['text-right'], because: FIGURES },
  'components/dashboard/widgets/DataTable.tsx': { classes: ['text-right'], because: FIGURES },
  'components/dashboard/widgets/Leaderboard.tsx': { classes: ['text-right', 'left-0'], because: `${FIGURES}; ${IN_A_CHART}` },
  'components/dashboard/widgets/chartChrome.tsx': { classes: ['text-right'], because: FIGURES },
  'components/dashboard/widgets/BulletChart.tsx': { classes: ['left-0'], because: IN_A_CHART },
  'components/dashboard/widgets/OverlayMap.tsx': { classes: ['left-3'], because: OVER_A_PICTURE },
  'components/map/MapView.tsx': { classes: ['left-1/2', 'left-2', 'right-2'], because: OVER_A_PICTURE },
  'components/model/ViewerToolbar.tsx': { classes: ['right-3'], because: OVER_A_PICTURE },
  'components/graph/GraphSearchBar.tsx': { classes: ['left-3'], because: OVER_A_PICTURE },
  'components/graph/GraphToolbar.tsx': { classes: ['left-3'], because: OVER_A_PICTURE },
  'components/graph/RadialPredicateMenu.tsx': { classes: ['left-0', 'right-0', 'right-0.5'], because: OVER_A_PICTURE },
  'components/pipeline/ConnectionSettingsPanel.tsx': { classes: ['left-2'], because: OVER_A_PICTURE },
  'components/pipeline/NodeInspector.tsx': { classes: ['right-2'], because: OVER_A_PICTURE },
  'components/pipeline/WireInspector.tsx': { classes: ['right-2'], because: OVER_A_PICTURE },
  'components/pipeline/PipelineNodeView.tsx': { classes: ['pl-3', 'pr-3'], because: OVER_A_PICTURE },
  'pages/GraphPage.tsx': { classes: ['right-3'], because: OVER_A_PICTURE },
  'pages/ModelPage.tsx': { classes: ['left-3', 'right-3'], because: OVER_A_PICTURE },
  'study/LocationPage.tsx': { classes: ['right-2'], because: OVER_A_PICTURE },
  'components/common/Toast.tsx': { classes: ['right-4'], because: 'a notice comes up in the same corner of the screen in every language' },
};

function sidesNamedIn(source: string): string[] {
  return source.split(/["'`\n]/).flatMap((classList) => {
    const names = classList.split(/[\s{}]+/).map((name) => name.slice(name.lastIndexOf(':') + 1));
    const holdsFigures = names.includes('tabular-nums');
    return names.filter((name) => NAMES_A_SIDE.test(name) && !(holdsFigures && name === 'text-right'));
  });
}

const sidesByFile = new Map(
  readdirSync(SOURCE_DIRECTORY, { recursive: true, encoding: 'utf8' })
    .filter((path) => /\.tsx?$/.test(path) && !/\.test\.tsx?$/.test(path))
    .map((path) => [path, new Set(sidesNamedIn(readFileSync(join(SOURCE_DIRECTORY, path), 'utf8')))] as const),
);

describe('Bug 10872: the sides a class names', () => {
  it.each([
    ['ml-2 flex', ['ml-2']],
    ['md:border-l dark:border-zinc-700', ['border-l']],
    ['absolute -left-1 top-0', ['-left-1']],
    ['text-right font-medium', ['text-right']],
    ['text-right tabular-nums', []],
    ['ms-2 pe-1 border-s-2 text-start end-0', []],
    ['read from left to right, left-aligned', []],
  ])('are read out of "%s"', (classList, sides) => {
    expect(sidesNamedIn(classList)).toEqual(sides);
  });

  it('follow the reading direction (ms-, pe-, start-, border-e, text-start), except where one is listed with its reason', () => {
    const unlisted = [...sidesByFile].flatMap(([path, sides]) =>
      [...sides].filter((side) => !STAYS[path]?.classes.includes(side)).map((side) => `${path}: ${side}`));

    expect(sidesByFile.has('App.tsx')).toBe(true);
    expect(unlisted).toEqual([]);
  });

  it('are listed only while the file still names them', () => {
    const noLongerNamed = Object.entries(STAYS).flatMap(([path, { classes }]) =>
      classes.filter((side) => !sidesByFile.get(path)?.has(side)).map((side) => `${path}: ${side}`));

    expect(noLongerNamed).toEqual([]);
  });

  it('are not set to the start on a row or a table, where a browser still centres the heading cells', () => {
    const centred = [...sidesByFile.keys()].filter((path) =>
      /<(?:table|thead|tr)\b[^>]*["'\s]text-start\b/.test(readFileSync(join(SOURCE_DIRECTORY, path), 'utf8')));

    expect(centred).toEqual([]);
  });
});
