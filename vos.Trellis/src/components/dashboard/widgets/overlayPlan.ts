import type { OverlayDrawing } from '@tendril-ui/tendril';
import { classHolding, type DrawnClass } from './chartClasses';

/** Each drawing's figures for the twelve months, January first, as the overlay map declares them. */
export type OverlayYear = {
  classTint?: { values: readonly (number | null)[]; classes: readonly DrawnClass[] };
  bearingLines?: { speeds: readonly (number | null)[]; bearings: readonly (number | null)[]; straightAt: number };
  leaningDrops?: { values: readonly (number | null)[]; fullLeanAt: number };
  arcDisc?: { values: readonly (number | null)[] };
};

export type OverlayPlan = {
  classTint?: { colour: string; opacity: number };
  bearingLines?: { bearing: number; speed: number; waviness: number };
  leaningDrops?: { count: number; lean: number; bearing: number | null };
  arcDisc?: { radius: number };
};

const LEAST_TINT = 0.1;
const MOST_TINT = 0.38;
const MOST_DROPS = 380;
const SMALLEST_DISC = 22;
const DISC_GROWTH = 26;
const UNCLASSED_TINT = 'var(--series-1)';

export function overlayPlan(draws: readonly OverlayDrawing[], year: OverlayYear, month: number): OverlayPlan {
  const at = month - 1;
  const listed = new Set(draws);
  const lines = year.bearingLines ? linesIn(year.bearingLines, at) : undefined;
  const plan: OverlayPlan = {};

  const tint = listed.has('classTint') && year.classTint ? tintIn(year.classTint, at) : undefined;
  if (tint) plan.classTint = tint;
  if (listed.has('bearingLines') && lines) plan.bearingLines = lines;
  const drops = listed.has('leaningDrops') && year.leaningDrops ? dropsIn(year.leaningDrops, lines, at) : undefined;
  if (drops) plan.leaningDrops = drops;
  const disc = listed.has('arcDisc') && year.arcDisc ? discIn(year.arcDisc, at) : undefined;
  if (disc) plan.arcDisc = disc;
  return plan;
}

function answered(values: readonly (number | null)[]): number[] {
  return values.filter((value): value is number => value !== null);
}

/** How far a value stands from nought towards the year's highest, as a month strip's bar does. */
function shareOfTheHighest(values: readonly (number | null)[], value: number): number {
  const highest = Math.max(0, ...answered(values));
  return highest === 0 ? 0 : Math.max(0, value) / highest;
}

function tintIn({ values, classes }: NonNullable<OverlayYear['classTint']>, at: number): OverlayPlan['classTint'] {
  const value = values[at] ?? null;
  if (value === null) return undefined;
  const year = answered(values);
  const [lowest, highest] = [Math.min(...year), Math.max(...year)];
  const share = highest === lowest ? 0 : (value - lowest) / (highest - lowest);
  return {
    colour: classHolding(classes, value)?.colour ?? UNCLASSED_TINT,
    opacity: LEAST_TINT + (MOST_TINT - LEAST_TINT) * share,
  };
}

function linesIn({ speeds, bearings, straightAt }: NonNullable<OverlayYear['bearingLines']>, at: number): OverlayPlan['bearingLines'] {
  const [speed, bearing] = [speeds[at] ?? null, bearings[at] ?? null];
  if (speed === null || bearing === null) return undefined;
  return { bearing, speed, waviness: Math.max(0, 1 - speed / straightAt) };
}

function dropsIn(
  { values, fullLeanAt }: NonNullable<OverlayYear['leaningDrops']>,
  lines: OverlayPlan['bearingLines'],
  at: number,
): OverlayPlan['leaningDrops'] {
  const value = values[at] ?? null;
  if (value === null) return undefined;
  return {
    count: Math.round(MOST_DROPS * shareOfTheHighest(values, value)),
    lean: lines ? Math.min(1, lines.speed / fullLeanAt) : 0,
    bearing: lines?.bearing ?? null,
  };
}

function discIn({ values }: NonNullable<OverlayYear['arcDisc']>, at: number): OverlayPlan['arcDisc'] {
  const value = values[at] ?? null;
  if (value === null) return undefined;
  return { radius: SMALLEST_DISC + DISC_GROWTH * shareOfTheHighest(values, value) };
}
