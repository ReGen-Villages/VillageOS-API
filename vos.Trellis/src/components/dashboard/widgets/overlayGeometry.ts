import type { OverlayPlan } from './overlayPlan';

export type Point = { x: number; y: number };
export type Stroke = { from: Point; to: Point };
export type DiscArc = { centreX: number; endsY: number; across: number; rise: number };

export const MOST_WAVE = 7;
export const DROP_LENGTH = 10;

export function headingOf(_bearing: number): Point {
  return { x: 0, y: 0 };
}

export function linePace(_waviness: number): number {
  return 0;
}

export function lineStrokes(_lines: NonNullable<OverlayPlan['bearingLines']>, _width: number, _height: number, _seconds: number): Point[][] {
  return [];
}

export function dropStrokes(_drops: NonNullable<OverlayPlan['leaningDrops']>, _width: number, _height: number, _seconds: number): Stroke[] {
  return [];
}

export function discArc(_width: number, _height: number): DiscArc {
  return { centreX: 0, endsY: 0, across: 0, rise: 0 };
}

export function discPlace(_width: number, _height: number, _secondsOnPage: number | null): Point {
  return { x: 0, y: 0 };
}

export function pageClock(): (page: unknown, now: number) => number {
  return () => 0;
}
