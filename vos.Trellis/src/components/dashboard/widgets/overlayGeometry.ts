import type { OverlayPlan } from './overlayPlan';

export type Point = { x: number; y: number };
export type Stroke = { from: Point; to: Point };
export type DiscArc = { start: Point; end: Point; rise: number };

export const MOST_WAVE = 7;
export const DROP_LENGTH = 10;

const LINE_COUNT = 26;
const LINE_LENGTH = 64;
const LINE_SEGMENTS = 16;
const SLOWEST_LINE_PACE = 30;
const FASTEST_LINE_PACE = 140;
const DROP_FALL_PACE = 260;
const MOST_DROP_SLANT = 0.75;
const DISC_CROSSING_SECONDS = 4;
/** The share of the map's shorter side; more, and the arc of a summer month near the polar circle leaves the map. */
const ARC_REACH = 0.28;

/** The same scatter on every frame, so a still picture does not change between draws. */
function spread(index: number, salt: number): number {
  const scattered = Math.sin(index * 12.9898 + salt * 78.233) * 43758.5453;
  return scattered - Math.floor(scattered);
}

function wrapped(value: number, span: number): number {
  return ((value % span) + span) % span;
}

/** Degrees clockwise from north, as the month strip's arrow turns, on a screen whose y runs down. */
export function headingOf(bearing: number): Point {
  const radians = (bearing * Math.PI) / 180;
  return { x: Math.sin(radians), y: -Math.cos(radians) };
}

export function linePace(waviness: number): number {
  return SLOWEST_LINE_PACE + (FASTEST_LINE_PACE - SLOWEST_LINE_PACE) * (1 - waviness);
}

export function lineStrokes({ bearing, waviness }: NonNullable<OverlayPlan['bearingLines']>, width: number, height: number, seconds: number): Point[][] {
  const along = headingOf(bearing);
  const across = { x: -along.y, y: along.x };
  const reach = Math.hypot(width, height);
  const pace = linePace(waviness);
  return Array.from({ length: LINE_COUNT }, (_, line) => {
    const sideways = (spread(line, 1) - 0.5) * reach;
    const forward = wrapped(spread(line, 2) * reach + seconds * pace, reach + LINE_LENGTH) - (reach + LINE_LENGTH) / 2;
    const startX = width / 2 + across.x * sideways + along.x * forward;
    const startY = height / 2 + across.y * sideways + along.y * forward;
    return Array.from({ length: LINE_SEGMENTS + 1 }, (_, segment) => {
      const travelled = (segment / LINE_SEGMENTS) * LINE_LENGTH;
      const wave = waviness * MOST_WAVE * Math.sin((travelled / LINE_LENGTH) * Math.PI * 2 + spread(line, 3) * Math.PI * 2);
      return { x: startX + along.x * travelled + across.x * wave, y: startY + along.y * travelled + across.y * wave };
    });
  });
}

export function dropStrokes({ count, lean, bearing }: NonNullable<OverlayPlan['leaningDrops']>, width: number, height: number, seconds: number): Stroke[] {
  const slant = bearing === null ? 0 : headingOf(bearing).x * lean * MOST_DROP_SLANT;
  return Array.from({ length: count }, (_, drop) => {
    const fallen = seconds * DROP_FALL_PACE * (0.8 + 0.4 * spread(drop, 6));
    const y = wrapped(spread(drop, 5) * height + fallen, height + DROP_LENGTH) - DROP_LENGTH;
    const x = wrapped(spread(drop, 4) * width + fallen * slant, width);
    return { from: { x, y }, to: { x: x + slant * DROP_LENGTH, y: y + DROP_LENGTH } };
  });
}

export function discArc(
  { startBearing, endBearing, topHeight }: Omit<NonNullable<OverlayPlan['arcDisc']>, 'radius'>, width: number, height: number,
): DiscArc {
  const reach = ARC_REACH * Math.min(width, height);
  const onTheGround = (bearing: number): Point => {
    const towards = headingOf(bearing);
    return { x: width / 2 + reach * towards.x, y: height / 2 + reach * towards.y };
  };
  return { start: onTheGround(startBearing), end: onTheGround(endBearing), rise: reach * Math.sin((topHeight * Math.PI) / 180) };
}

/** `share` is how much of the arc is behind the disc: nought at its start, a half at its top, one at its end. */
export function placeOnArc({ start, end, rise }: DiscArc, share: number): Point {
  const angle = Math.PI * share;
  const along = (1 - Math.cos(angle)) / 2;
  return { x: start.x + (end.x - start.x) * along, y: start.y + (end.y - start.y) * along - rise * Math.sin(angle) };
}

/** `secondsOnPage` counts from when the page opened, or is null for a still picture. */
export function discPlace(arc: DiscArc, secondsOnPage: number | null): Point {
  return placeOnArc(arc, secondsOnPage === null || secondsOnPage >= DISC_CROSSING_SECONDS ? 0.5 : secondsOnPage / DISC_CROSSING_SECONDS);
}

/** `now` is in milliseconds, as an animation frame gives it; the answer is in seconds. */
export function pageClock(): (page: unknown, now: number) => number {
  let shown: unknown;
  let openedAt = 0;
  let started = false;
  return (page, now) => {
    if (!started || page !== shown) {
      shown = page;
      openedAt = now;
      started = true;
    }
    return (now - openedAt) / 1000;
  };
}
