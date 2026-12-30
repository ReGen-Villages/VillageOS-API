import { nullableNumber, type ModelIndex, type Row } from '../api/dashboardApi';
import { inputOn, type StudyInput } from '../api/studyInputs';
import type {
  Binding, DepthProfileWidget, LeaderMetric, PieWidget, PolarSharesWidget, ShareBoxesWidget, StackedSharesCounted,
} from '../types/dashboard';
import { rowLabel, rowsInStatedOrder } from './chartGroups';

export const shareOfHundred = (percent: number | null): number | null => (percent === null ? null : percent / 100);

export interface DensityCell {
  across: number;
  up: number;
  share: number;
}

export function densityCells(groups: ReadonlyMap<string, number>): DensityCell[] {
  let total = 0;
  for (const count of groups.values()) total += count;
  const cells: DensityCell[] = [];
  for (const [key, count] of groups) {
    const parts = key.split(',').map(Number);
    if (parts.length !== 2 || parts.some(Number.isNaN)) continue;
    cells.push({ across: parts[0], up: parts[1], share: total > 0 ? count / total : 0 });
  }
  return cells;
}

export function densityCellWidth(binding: Binding, axis: 'across' | 'up'): number {
  if (binding.kind !== 'history') return 1;
  const width = axis === 'across' ? binding.bins?.width : binding.pairedWith?.bins.width;
  return width && width > 0 ? width : 1;
}

export interface PiePart {
  id: string;
  label: string;
  colour: string;
  percent: number | null;
  laidOver: boolean;
  amount: number | null;
  whole: number | null;
}

export type PieSlice = PiePart & { percent: number; start: number };

export function pieParts(rows: readonly Row[], widget: PieWidget, language: string): PiePart[] {
  return rowsInStatedOrder(rows, widget.orderKey).map((row) => {
    const numberAt = (key: string | undefined) => (key === undefined ? null : nullableNumber(row[key]));
    return {
      id: String(row.id),
      label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
      colour: String(row[widget.colourKey] ?? ''),
      percent: numberAt(widget.shareKey),
      laidOver: (numberAt(widget.laidOverKey) ?? 0) > 0,
      amount: numberAt(widget.amountKey),
      whole: numberAt(widget.wholeKey),
    };
  });
}

export function pieSlices(parts: readonly PiePart[]): PieSlice[] {
  let start = 0;
  return parts.flatMap(({ percent, ...part }) => {
    if (part.laidOver || percent === null || percent <= 0) return [];
    const slice = { ...part, percent, start };
    start += percent;
    return [slice];
  });
}

/** What the slices leave of 100 percent, and nought while a share is unknown. */
export function pieNotUsed(parts: readonly PiePart[]): number {
  const everyShareKnown = parts.every((part) => part.laidOver || part.percent !== null);
  if (!everyShareKnown || parts.length === 0) return 0;
  const drawn = pieSlices(parts).reduce((sum, slice) => sum + slice.percent, 0);
  return Math.max(0, Math.round((100 - drawn) * 10) / 10);
}

export interface ShareBoxPart {
  row: Row;
  input: StudyInput;
  id: string;
  label: string;
  percent: number | null;
  amount: number | null;
}

export function shareBoxParts(rows: readonly Row[], widget: ShareBoxesWidget, index: ModelIndex, language: string): ShareBoxPart[] {
  return rowsInStatedOrder(rows, widget.orderKey).flatMap((row) => {
    const thing = index.byId.get(String(row.id));
    if (!thing) return [];
    const input = inputOn(thing, widget.property, index);
    return [{
      row,
      input,
      id: thing.Id,
      label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
      percent: nullableNumber(input.inForce),
      amount: widget.amountKey === undefined ? null : nullableNumber(row[widget.amountKey]),
    }];
  });
}

export interface DepthLayer {
  id: string;
  label: string;
  /** One for each of the widget's parts, in their order. */
  values: (number | null)[];
}

export function depthLayers(rows: readonly Row[], widget: DepthProfileWidget, language: string): DepthLayer[] {
  return rowsInStatedOrder(rows, widget.orderKey)
    .map((row) => ({
      id: String(row.id),
      label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
      values: widget.parts.map((part) => nullableNumber(row[part.key])),
    }))
    .filter((layer) => layer.values.some((value) => value !== null));
}

export type RoseClass = { order: number; label: string; colour: string };
export type RoseCell = { bearing: number; speed: RoseClass };
export type RoseHours = { key: string; total: number; hours: Map<number, Map<number, number>> };
export type RoseShare = Omit<RoseClass, 'order'> & { id: string; bearing: number | null; percent: number | null };

export function roseCellsById(rows: readonly Row[], widget: PolarSharesWidget, language: string): Map<string, RoseCell> {
  const cells = new Map<string, RoseCell>();
  for (const row of rows) {
    const bearing = nullableNumber(row[widget.bearingKey]);
    const order = nullableNumber(row[widget.classOrderKey]);
    if (typeof row.id !== 'string' || bearing === null || order === null) continue;
    cells.set(row.id.toLowerCase(), {
      bearing,
      speed: {
        order,
        label: rowLabel(row, widget.classLabelKey, widget.classWordingKey, language),
        colour: String(row[widget.classColourKey] ?? ''),
      },
    });
  }
  return cells;
}

export function roseClasses(cells: ReadonlyMap<string, RoseCell>): RoseClass[] {
  return [...new Map([...cells.values()].map((cell) => [cell.speed.order, cell.speed])).values()]
    .sort((one, other) => one.order - other.order);
}

export const drawsARoseAMonth = (counts: Binding | undefined): boolean =>
  counts?.kind === 'history' && counts.steps[0]?.fold === 'monthOfYear,value';

/** The hours under each declared cell, a rose for the whole window or one a month, by bearing then class order. */
export function roseHours(counts: ReadonlyMap<string, number>, cells: ReadonlyMap<string, RoseCell>, byMonth: boolean): RoseHours[] {
  const roses = new Map<string, RoseHours>();
  for (const [key, hours] of counts) {
    const [month, cellId] = byMonth ? [key.slice(0, key.indexOf(',')), key.slice(key.indexOf(',') + 1)] : ['all', key];
    const cell = cells.get(cellId.toLowerCase());
    if (!cell) continue;
    const rose = roses.get(month) ?? { key: month, total: 0, hours: new Map<number, Map<number, number>>() };
    roses.set(month, rose);
    const sector = rose.hours.get(cell.bearing) ?? new Map<number, number>();
    rose.hours.set(cell.bearing, sector);
    sector.set(cell.speed.order, (sector.get(cell.speed.order) ?? 0) + hours);
    rose.total += hours;
  }
  return [...roses.values()].sort((one, other) => Number(one.key) - Number(other.key));
}

export const shareInRose = (rose: RoseHours, bearing: number, order: number): number =>
  (rose.hours.get(bearing)?.get(order) ?? 0) / (rose.total || 1);

export function roseShares(rows: readonly Row[], widget: PolarSharesWidget, shareKey: string, language: string): RoseShare[] {
  return rowsInStatedOrder(rows, widget.classOrderKey).map((row) => ({
    id: String(row.id),
    label: rowLabel(row, widget.classLabelKey, widget.classWordingKey, language),
    colour: String(row[widget.classColourKey] ?? ''),
    bearing: nullableNumber(row[widget.bearingKey]),
    percent: nullableNumber(row[shareKey]),
  }));
}

export type StackedClass = { label: string; colour: string; groups: Map<string, number>; annual: number | undefined };

/** Each declared group's share of the hours counted under a declared group, a month at a time and over the
 *  whole window, in the groups' order; a group nothing was counted under is left out. */
export function countedClasses(
  counted: StackedSharesCounted, rows: readonly Row[], byMonth: ReadonlyMap<string, number>, wholeWindow: ReadonlyMap<string, number>, language: string,
): StackedClass[] {
  const groups = rowsInStatedOrder(rows, counted.orderKey)
    .map((row) => ({
      id: typeof row.id === 'string' ? row.id.toLowerCase() : '',
      label: rowLabel(row, counted.labelKey, counted.wordingKey, language),
      colour: String(row[counted.colourKey] ?? ''),
    }))
    .filter((group) => group.id !== '');
  const declared = new Set(groups.map((group) => group.id));
  const monthTotals = new Map<string, number>();
  const hours = new Map<string, Map<string, number>>();
  for (const [key, count] of byMonth) {
    const month = key.slice(0, key.indexOf(','));
    const group = key.slice(key.indexOf(',') + 1).toLowerCase();
    if (!declared.has(group)) continue;
    monthTotals.set(month, (monthTotals.get(month) ?? 0) + count);
    const ofGroup = hours.get(group) ?? new Map<string, number>();
    hours.set(group, ofGroup.set(month, count));
  }
  const wholeTotal = [...wholeWindow].reduce((sum, [key, count]) => sum + (declared.has(key.toLowerCase()) ? count : 0), 0);
  const wholeOf = (id: string) => [...wholeWindow].find(([key]) => key.toLowerCase() === id)?.[1];
  return groups
    .filter((group) => hours.has(group.id))
    .map((group) => {
      const whole = wholeOf(group.id);
      return {
        label: group.label,
        colour: group.colour,
        groups: new Map([...hours.get(group.id)!].map(([month, count]) => [month, count / monthTotals.get(month)!])),
        annual: whole === undefined || wholeTotal === 0 ? undefined : whole / wholeTotal,
      };
    });
}

/** The share of the stage before that a funnel's stage keeps, in whole percent, or null where there is nothing to keep a share of. */
export const percentKept = (count: number | null, before: number | null): number | null =>
  count === null || before === null || before === 0 ? null : Math.round((count / before) * 100);

/** Normalise a metric value to 0..1: its best value scores 1 and its worst 0 whichever way round the
 *  two lie. The bounds carry the direction, so `direction` only fills in the bounds a metric leaves
 *  out. */
function normalised(value: number, metric: LeaderMetric): number {
  const lowIsGood = metric.direction === 'down-good';
  const best = metric.best ?? (lowIsGood ? 0 : 100);
  const worst = metric.worst ?? (lowIsGood ? 100 : 0);
  const span = best - worst || 1;
  return Math.max(0, Math.min(1, (value - worst) / span));
}

/** Null where a weighted figure is missing, because rows scored on different metrics cannot be ranked against each other. */
function scoreOf(row: Row, metrics: readonly LeaderMetric[]): number | null {
  let total = 0;
  let weights = 0;
  for (const metric of metrics) {
    if (!metric.weight) continue;
    const value = nullableNumber(row[metric.key]);
    if (value === null) return null;
    total += normalised(value, metric) * metric.weight;
    weights += metric.weight;
  }
  return weights ? Math.round((total / weights) * 1000) / 10 : 0;
}

export function rankedByScore(rows: readonly Row[], metrics: readonly LeaderMetric[]): { row: Row; score: number | null }[] {
  const scored = rows.map((row) => ({ row, score: scoreOf(row, metrics) }));
  const placeOf = (score: number | null) => score ?? -1;
  return scored.sort((one, other) => placeOf(other.score) - placeOf(one.score));
}
