import type { OverlayPlan } from './overlayPlan';

const LINE_COUNT = 26;
const LINE_LENGTH = 64;
const LINE_SEGMENTS = 16;
const MOST_WAVE = 7;
const SLOWEST_LINE_PACE = 30;
const FASTEST_LINE_PACE = 140;
const DROP_LENGTH = 10;
const DROP_FALL_PACE = 260;
const MOST_DROP_SLANT = 0.75;
const DISC_CROSSING_SECONDS = 4;
const LINE_COLOUR = 'var(--chart-ink-muted)';
const DROP_COLOUR = 'var(--series-2)';
const DISC_COLOUR = 'var(--series-3)';

export type ColourOf = (stated: string) => string;

/** `seconds` is how long the drawing has moved, or null for a still picture. */
export function paintOverlay(pen: CanvasRenderingContext2D, plan: OverlayPlan, colourOf: ColourOf, width: number, height: number, seconds: number | null) {
  pen.clearRect(0, 0, width, height);
  if (plan.classTint) {
    pen.globalAlpha = plan.classTint.opacity;
    pen.fillStyle = colourOf(plan.classTint.colour);
    pen.fillRect(0, 0, width, height);
    pen.globalAlpha = 1;
  }
  if (plan.bearingLines) paintLines(pen, plan.bearingLines, colourOf(LINE_COLOUR), width, height, seconds ?? 0);
  if (plan.leaningDrops) paintDrops(pen, plan.leaningDrops, colourOf(DROP_COLOUR), width, height, seconds ?? 0);
  if (plan.arcDisc) paintDisc(pen, plan.arcDisc, colourOf(DISC_COLOUR), width, height, seconds);
}

/** The same scatter on every frame, so a still picture does not change between draws. */
function spread(index: number, salt: number): number {
  const scattered = Math.sin(index * 12.9898 + salt * 78.233) * 43758.5453;
  return scattered - Math.floor(scattered);
}

/** Degrees clockwise from north, as the month strip's arrow turns, on a screen whose y runs down. */
function heading(bearing: number): { x: number; y: number } {
  const radians = (bearing * Math.PI) / 180;
  return { x: Math.sin(radians), y: -Math.cos(radians) };
}

function wrapped(value: number, span: number): number {
  return ((value % span) + span) % span;
}

function paintLines(
  pen: CanvasRenderingContext2D,
  { bearing, waviness }: NonNullable<OverlayPlan['bearingLines']>,
  colour: string,
  width: number,
  height: number,
  seconds: number,
) {
  const along = heading(bearing);
  const across = { x: -along.y, y: along.x };
  const reach = Math.hypot(width, height);
  const pace = SLOWEST_LINE_PACE + (FASTEST_LINE_PACE - SLOWEST_LINE_PACE) * (1 - waviness);
  pen.strokeStyle = colour;
  pen.lineWidth = 1.2;
  pen.globalAlpha = 0.7;
  for (let line = 0; line < LINE_COUNT; line++) {
    const sideways = (spread(line, 1) - 0.5) * reach;
    const forward = wrapped(spread(line, 2) * reach + seconds * pace, reach + LINE_LENGTH) - (reach + LINE_LENGTH) / 2;
    const startX = width / 2 + across.x * sideways + along.x * forward;
    const startY = height / 2 + across.y * sideways + along.y * forward;
    pen.beginPath();
    for (let segment = 0; segment <= LINE_SEGMENTS; segment++) {
      const travelled = (segment / LINE_SEGMENTS) * LINE_LENGTH;
      const wave = waviness * MOST_WAVE * Math.sin((travelled / LINE_LENGTH) * Math.PI * 2 + spread(line, 3) * Math.PI * 2);
      const x = startX + along.x * travelled + across.x * wave;
      const y = startY + along.y * travelled + across.y * wave;
      if (segment === 0) pen.moveTo(x, y);
      else pen.lineTo(x, y);
    }
    pen.stroke();
  }
  pen.globalAlpha = 1;
}

function paintDrops(
  pen: CanvasRenderingContext2D,
  { count, lean, bearing }: NonNullable<OverlayPlan['leaningDrops']>,
  colour: string,
  width: number,
  height: number,
  seconds: number,
) {
  const slant = bearing === null ? 0 : heading(bearing).x * lean * MOST_DROP_SLANT;
  pen.strokeStyle = colour;
  pen.lineWidth = 1.4;
  pen.globalAlpha = 0.8;
  pen.beginPath();
  for (let drop = 0; drop < count; drop++) {
    const fallen = seconds * DROP_FALL_PACE * (0.8 + 0.4 * spread(drop, 6));
    const y = wrapped(spread(drop, 5) * height + fallen, height + DROP_LENGTH) - DROP_LENGTH;
    const x = wrapped(spread(drop, 4) * width + fallen * slant, width);
    pen.moveTo(x, y);
    pen.lineTo(x + slant * DROP_LENGTH, y + DROP_LENGTH);
  }
  pen.stroke();
  pen.globalAlpha = 1;
}

function paintDisc(
  pen: CanvasRenderingContext2D,
  { radius }: NonNullable<OverlayPlan['arcDisc']>,
  colour: string,
  width: number,
  height: number,
  seconds: number | null,
) {
  const across = width * 0.42;
  const rise = height * 0.7;
  const [centreX, centreY] = [width / 2, height * 0.9];
  const travelled = seconds === null ? 0.5 : wrapped(seconds, DISC_CROSSING_SECONDS) / DISC_CROSSING_SECONDS;
  const angle = Math.PI * (1 - travelled);
  pen.strokeStyle = colour;
  pen.globalAlpha = 0.35;
  pen.setLineDash([4, 4]);
  pen.beginPath();
  pen.ellipse(centreX, centreY, across, rise, 0, Math.PI, 2 * Math.PI);
  pen.stroke();
  pen.setLineDash([]);
  pen.globalAlpha = 0.9;
  pen.fillStyle = colour;
  pen.beginPath();
  pen.arc(centreX + across * Math.cos(angle), centreY - rise * Math.sin(angle), radius, 0, 2 * Math.PI);
  pen.fill();
  pen.globalAlpha = 1;
}
