import { discArc, discPlace, dropStrokes, lineStrokes, placeOnArc } from './overlayGeometry';
import type { OverlayPlan } from './overlayPlan';

const LINE_COLOUR = 'var(--chart-ink-muted)';
const DROP_COLOUR = 'var(--series-2)';
const DISC_COLOUR = 'var(--series-3)';
const UNANSWERED_COLOUR = '#888888';
const ARC_STEPS = 48;

export type ColourOf = (stated: string) => string;

export function colourReader(readProperty: (name: string) => string): ColourOf {
  return (stated) => {
    const named = /^var\((--[\w-]+)\)$/.exec(stated)?.[1];
    if (!named) return stated;
    return readProperty(named).trim() || UNANSWERED_COLOUR;
  };
}

/** `secondsOnPage` counts from when the page opened while the drawing moves, or is null for a still picture. */
export function paintOverlay(pen: CanvasRenderingContext2D, plan: OverlayPlan, colourOf: ColourOf, width: number, height: number, secondsOnPage: number | null) {
  pen.clearRect(0, 0, width, height);
  if (plan.classTint) {
    pen.globalAlpha = plan.classTint.opacity;
    pen.fillStyle = colourOf(plan.classTint.colour);
    pen.fillRect(0, 0, width, height);
  }
  if (plan.bearingLines) {
    pen.strokeStyle = colourOf(LINE_COLOUR);
    pen.lineWidth = 1.2;
    pen.globalAlpha = 0.7;
    for (const line of lineStrokes(plan.bearingLines, width, height, secondsOnPage ?? 0)) {
      pen.beginPath();
      line.forEach((point, at) => (at === 0 ? pen.moveTo(point.x, point.y) : pen.lineTo(point.x, point.y)));
      pen.stroke();
    }
  }
  if (plan.leaningDrops) {
    pen.strokeStyle = colourOf(DROP_COLOUR);
    pen.lineWidth = 1.4;
    pen.globalAlpha = 0.8;
    pen.beginPath();
    for (const { from, to } of dropStrokes(plan.leaningDrops, width, height, secondsOnPage ?? 0)) {
      pen.moveTo(from.x, from.y);
      pen.lineTo(to.x, to.y);
    }
    pen.stroke();
  }
  if (plan.arcDisc) paintDisc(pen, plan.arcDisc, colourOf(DISC_COLOUR), width, height, secondsOnPage);
  pen.globalAlpha = 1;
}

function paintDisc(
  pen: CanvasRenderingContext2D, { radius, ...path }: NonNullable<OverlayPlan['arcDisc']>, colour: string, width: number, height: number,
  secondsOnPage: number | null,
) {
  const arc = discArc(path, width, height);
  const place = discPlace(arc, secondsOnPage);
  pen.strokeStyle = colour;
  pen.globalAlpha = 0.35;
  pen.setLineDash([4, 4]);
  pen.beginPath();
  pen.moveTo(arc.start.x, arc.start.y);
  for (let step = 1; step <= ARC_STEPS; step++) {
    const { x, y } = placeOnArc(arc, step / ARC_STEPS);
    pen.lineTo(x, y);
  }
  pen.stroke();
  pen.setLineDash([]);
  pen.globalAlpha = 0.9;
  pen.fillStyle = colour;
  pen.beginPath();
  pen.arc(place.x, place.y, radius, 0, 2 * Math.PI);
  pen.fill();
}
