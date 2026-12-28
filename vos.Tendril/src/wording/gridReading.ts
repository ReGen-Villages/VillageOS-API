/** The one place the console's grid map and raised surface and a reader with no screen take their figures and words from. */
import type { GridMapWidget, NumberFormat } from '../types/dashboard';
import type { GridValue } from '../types/vos';
import { MOST_CELLS_A_MAP_DRAWS, cellsIn } from '../utils/gridValue';
import { formatNumberIn } from './formatNumber';

export interface GridLegend {
  floor: number;
  ceiling: number;
}

export interface SurfaceRange {
  lowest: number;
  highest: number;
}

export function hasTwoRowsAndColumns(grid: GridValue): boolean {
  return grid.rows >= 2 && grid.columns >= 2;
}

/** A loop rather than `Math.min(...values)`, because spreading a grid at the platform's limit over a call
 *  overflows the stack. */
function knownRange(values: readonly (number | null)[], counted: (value: number) => boolean): SurfaceRange | null {
  let lowest = Infinity;
  let highest = -Infinity;
  for (const value of values) {
    if (value === null || !counted(value)) continue;
    if (value < lowest) lowest = value;
    if (value > highest) highest = value;
  }
  return lowest <= highest ? { lowest, highest } : null;
}

/** A map drawn in classes has no ends, because its legend is the classes' own labels. */
export function gridLegend(grid: GridValue, widget: Pick<GridMapWidget, 'classes' | 'floor' | 'ceiling' | 'scale'>): GridLegend | null {
  if ((widget.classes ?? []).length > 0 || cellsIn(grid) > MOST_CELLS_A_MAP_DRAWS) return null;
  const all = knownRange(grid.values, () => true);
  if (!all) return null;
  const lowest = widget.scale === 'logarithmic' ? knownRange(grid.values, (value) => value > 0)?.lowest : all.lowest;
  return { floor: widget.floor ?? lowest ?? 0, ceiling: widget.ceiling ?? all.highest };
}

export function raisedSurfaceRange(grid: GridValue): SurfaceRange | null {
  return hasTwoRowsAndColumns(grid) ? knownRange(grid.values, () => true) : null;
}

export function cellWords(value: number, format: NumberFormat | undefined, unit: string | undefined, language: string): string {
  return `${formatNumberIn(value, format, language)}${unit ? ` ${unit}` : ''}`;
}

export function cellCountWords(grid: GridValue, language: string): { cells: string; most: string } {
  return { cells: formatNumberIn(cellsIn(grid), 'integer', language), most: formatNumberIn(MOST_CELLS_A_MAP_DRAWS, 'integer', language) };
}
