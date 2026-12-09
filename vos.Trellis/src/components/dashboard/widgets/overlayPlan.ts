import type { DrawnClass } from './chartClasses';

export type OverlayDrawing = 'classTint' | 'bearingLines' | 'leaningDrops' | 'arcDisc';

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

export function overlayPlan(_draws: readonly OverlayDrawing[], _year: OverlayYear, _month: number): OverlayPlan {
  return {};
}
