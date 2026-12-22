import { describe, it, expect } from 'vitest';

import { colourReader, paintOverlay } from './overlayCanvas';
import { discArc, discPlace, placeOnArc } from './overlayGeometry';
import type { OverlayPlan } from './overlayPlan';

const WIDTH = 200;
const HEIGHT = 100;

/** jsdom draws nothing, so the pen records what it is asked to do. */
function painted(plan: OverlayPlan, secondsOnPage: number | null): string[] {
  const record: string[] = [];
  const pen = new Proxy({}, {
    get: (_, name) => (...values: unknown[]) => record.push(`${String(name)}(${values.join(',')})`),
    set: (_, name, value) => {
      record.push(`${String(name)}=${value}`);
      return true;
    },
  }) as CanvasRenderingContext2D;
  paintOverlay(pen, plan, (stated) => `resolved ${stated}`, WIDTH, HEIGHT, secondsOnPage);
  return record;
}

const lines: OverlayPlan['bearingLines'] = { bearing: 315, speed: 20, waviness: 0.5 };
const drops: OverlayPlan['leaningDrops'] = { count: 40, lean: 0.5, bearing: 315 };
const disc: NonNullable<OverlayPlan['arcDisc']> = { radius: 30, startBearing: 65, endBearing: 295, topHeight: 60 };

describe('the colours the overlay map draws in', () => {
  it('reads a named colour from the page, keeps a stated colour as it is, and draws grey where the page leaves the name unset', () => {
    const page: Record<string, string> = { '--series-2': ' #123456 ' };
    const colourOf = colourReader((name) => page[name] ?? '');

    expect(colourOf('var(--series-2)')).toBe('#123456');
    expect(colourOf('#abcdef')).toBe('#abcdef');
    expect(colourOf('var(--series-9)')).toBe('#888888');
  });
});

describe('painting the overlay map\'s plan for the month shown', () => {
  it('clears the canvas and leaves it fully opaque when the plan draws nothing', () => {
    expect(painted({}, null)).toEqual([`clearRect(0,0,${WIDTH},${HEIGHT})`, 'globalAlpha=1']);
  });

  it('tints the whole canvas in the plan\'s colour at the plan\'s strength', () => {
    expect(painted({ classTint: { colour: '#111111', opacity: 0.3 } }, null))
      .toEqual(expect.arrayContaining(['globalAlpha=0.3', 'fillStyle=resolved #111111', `fillRect(0,0,${WIDTH},${HEIGHT})`]));
  });

  it('draws the bearing lines in the muted ink and the drops and the disc each in its own series colour', () => {
    expect(painted({ bearingLines: lines, leaningDrops: drops, arcDisc: disc }, null)).toEqual(expect.arrayContaining([
      'strokeStyle=resolved var(--chart-ink-muted)',
      'strokeStyle=resolved var(--series-2)',
      'strokeStyle=resolved var(--series-3)',
      'fillStyle=resolved var(--series-3)',
    ]));
  });

  it('draws the lines and drops of a still picture where they stand as the page opens', () => {
    const plan: OverlayPlan = { bearingLines: lines, leaningDrops: drops };

    expect(painted(plan, null)).toEqual(painted(plan, 0));
  });

  it('draws the disc at the plan\'s size on a dashed arc between the plan\'s bearings', () => {
    const arc = discArc(disc, WIDTH, HEIGHT);
    const place = discPlace(arc, null);

    expect(painted({ arcDisc: disc }, null)).toEqual(expect.arrayContaining([
      'setLineDash(4,4)',
      `moveTo(${arc.start.x},${arc.start.y})`,
      `lineTo(${placeOnArc(arc, 1).x},${placeOnArc(arc, 1).y})`,
      'setLineDash()',
      `arc(${place.x},${place.y},30,0,${2 * Math.PI})`,
    ]));
  });
});
