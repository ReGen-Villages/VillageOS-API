import { describe, it, expect } from 'vitest';

import { DROP_LENGTH, MOST_WAVE, discArc, discPlace, dropStrokes, headingOf, linePace, lineStrokes, pageClock, type Point } from './overlayGeometry';

const width = 400;
const height = 300;
const reach = Math.hypot(width, height);

const lines = (waviness: number, bearing = 45) => ({ bearing, speed: 10, waviness });
const drops = (lean: number, bearing: number | null) => ({ count: 50, lean, bearing });

function across(point: Point, start: Point, heading: Point): number {
  return (point.x - start.x) * heading.y - (point.y - start.y) * heading.x;
}

function along(point: Point, start: Point, heading: Point): number {
  return (point.x - start.x) * heading.x + (point.y - start.y) * heading.y;
}

describe('the direction of a bearing', () => {
  it('turns a bearing clockwise from north into a direction on a screen whose y runs down', () => {
    for (const [bearing, x, y] of [[0, 0, -1], [90, 1, 0], [180, 0, 1], [270, -1, 0]]) {
      expect(headingOf(bearing).x).toBeCloseTo(x);
      expect(headingOf(bearing).y).toBeCloseTo(y);
    }
  });
});

describe('the lines the overlay map draws', () => {
  it('runs each line along its bearing, straight where the lines have no waviness', () => {
    const heading = headingOf(45);
    const drawn = lineStrokes(lines(0), width, height, 0);

    expect(drawn.length).toBeGreaterThan(0);
    for (const line of drawn) {
      expect(line.length).toBeGreaterThan(2);
      expect(along(line[line.length - 1], line[0], heading)).toBeGreaterThan(0);
      for (const point of line) expect(across(point, line[0], heading)).toBeCloseTo(0);
    }
  });

  it('bends a wavy line across its bearing by no more than the most wave, half as far at half the waviness', () => {
    const heading = headingOf(45);
    const halfWidthOf = (line: Point[]) => {
      const sideways = line.map((point) => across(point, line[0], heading));
      return (Math.max(...sideways) - Math.min(...sideways)) / 2;
    };
    const furthest = (waviness: number) => Math.max(...lineStrokes(lines(waviness), width, height, 0).map(halfWidthOf));

    expect(furthest(1)).toBeGreaterThan(1);
    expect(furthest(1)).toBeLessThanOrEqual(MOST_WAVE + 1e-9);
    expect(furthest(0.5)).toBeCloseTo(furthest(1) / 2);
  });

  it('moves each line forward along its bearing as the seconds pass, a straighter line faster', () => {
    const heading = headingOf(45);
    const before = lineStrokes(lines(0.5), width, height, 3);
    const after = lineStrokes(lines(0.5), width, height, 3.05);
    const moved = before.map((line, at) => ({ along: along(after[at][0], line[0], heading), across: across(after[at][0], line[0], heading) }));

    for (const step of moved) expect(step.across).toBeCloseTo(0);
    const forward = moved.filter((step) => step.along > 0);
    expect(forward.length).toBeGreaterThan(0);
    for (const step of forward) expect(step.along).toBeCloseTo(linePace(0.5) * 0.05);
    expect(linePace(0)).toBeGreaterThan(linePace(1));
    expect(linePace(1)).toBeGreaterThan(0);
  });

  it('starts every line within reach of the middle of the picture', () => {
    for (const seconds of [0, 1.3, 40]) {
      const drawn = lineStrokes(lines(0.3, 200), width, height, seconds);
      expect(drawn.length).toBeGreaterThan(0);
      for (const line of drawn) {
        expect(Math.hypot(line[0].x - width / 2, line[0].y - height / 2)).toBeLessThanOrEqual(reach);
      }
    }
  });

  it('draws the same lines at the same second, so a still picture holds still', () => {
    const drawn = lineStrokes(lines(0.4, 300), width, height, 2.5);

    expect(drawn.length).toBeGreaterThan(0);
    expect(drawn).toEqual(lineStrokes(lines(0.4, 300), width, height, 2.5));
  });
});

describe('the drops the overlay map draws', () => {
  it('draws one stroke for each drop the plan counts', () => {
    expect(dropStrokes(drops(1, 90), width, height, 0)).toHaveLength(50);
  });

  it('lets each drop fall straight down, one drop long, where the plan gives no bearing or the bearing runs north and south', () => {
    for (const bearing of [null, 0, 180]) {
      const drawn = dropStrokes(drops(1, bearing), width, height, 0);
      expect(drawn).toHaveLength(50);
      for (const { from, to } of drawn) {
        expect(to.x - from.x).toBeCloseTo(0);
        expect(to.y - from.y).toBeCloseTo(DROP_LENGTH);
      }
    }
  });

  it('slants each drop to the side its bearing points to, half as far with half the lean', () => {
    const slant = (lean: number, bearing: number) => {
      const [{ from, to }] = dropStrokes(drops(lean, bearing), width, height, 0);
      return to.x - from.x;
    };

    expect(slant(1, 90)).toBeGreaterThan(0);
    expect(slant(1, 270)).toBeLessThan(0);
    expect(slant(0.5, 90)).toBeCloseTo(slant(1, 90) / 2);
    expect(slant(0, 90)).toBeCloseTo(0);
  });

  it('keeps every drop on the picture', () => {
    for (const seconds of [0, 1.3, 40]) {
      const drawn = dropStrokes(drops(1, 60), width, height, seconds);
      expect(drawn).toHaveLength(50);
      for (const { from } of drawn) {
        expect(from.x).toBeGreaterThanOrEqual(0);
        expect(from.x).toBeLessThan(width);
        expect(from.y).toBeGreaterThanOrEqual(-DROP_LENGTH);
        expect(from.y).toBeLessThan(height);
      }
    }
  });

  it('lets each drop fall along its own slant as the seconds pass', () => {
    const before = dropStrokes(drops(1, 90), width, height, 2);
    const after = dropStrokes(drops(1, 90), width, height, 2.01);
    const fell = before.map(({ from, to }, at) => ({ down: after[at].from.y - from.y, sideways: after[at].from.x - from.x, slant: (to.x - from.x) / (to.y - from.y) }))
      .filter((step) => step.down > 0 && step.sideways > 0);

    expect(fell.length).toBeGreaterThan(0);
    for (const step of fell) expect(step.sideways / step.down).toBeCloseTo(step.slant);
  });

  it('draws the same drops at the same second, so a still picture holds still', () => {
    const drawn = dropStrokes(drops(0.6, 120), width, height, 2.5);

    expect(drawn).toHaveLength(50);
    expect(drawn).toEqual(dropStrokes(drops(0.6, 120), width, height, 2.5));
  });
});

describe('the disc the overlay map draws', () => {
  const top = { x: width / 2, y: height * 0.62 - height / 2 };

  it('draws the arc from 8 % to 92 % of the width, its ends at 62 % of the height, rising half the height', () => {
    const arc = discArc(width, height);

    expect(arc.centreX - arc.across).toBeCloseTo(width * 0.08);
    expect(arc.centreX + arc.across).toBeCloseTo(width * 0.92);
    expect(arc.endsY).toBeCloseTo(height * 0.62);
    expect(arc.rise).toBeCloseTo(height / 2);
  });

  it('starts the disc at the arc\'s left end when the page opens', () => {
    expect(discPlace(width, height, 0).x).toBeCloseTo(width * 0.08);
    expect(discPlace(width, height, 0).y).toBeCloseTo(height * 0.62);
  });

  it('carries the disc once across the arc in four seconds, at the top after two', () => {
    const [first, second, third] = [1, 2, 3].map((seconds) => discPlace(width, height, seconds));

    expect(second.x).toBeCloseTo(top.x);
    expect(second.y).toBeCloseTo(top.y);
    expect(first.x).toBeLessThan(second.x);
    expect(third.x).toBeGreaterThan(second.x);
    expect(first.x + third.x).toBeCloseTo(width);
    expect(first.y).toBeCloseTo(third.y);
    expect(first.y).toBeGreaterThan(top.y);
    expect(first.y).toBeLessThan(height * 0.62);
  });

  it('rests the disc at the top once it has crossed', () => {
    for (const seconds of [4, 4.5, 9, 60]) {
      expect(discPlace(width, height, seconds).x).toBeCloseTo(top.x);
      expect(discPlace(width, height, seconds).y).toBeCloseTo(top.y);
    }
  });

  it('draws the disc at the top in a still picture', () => {
    expect(discPlace(width, height, null).x).toBeCloseTo(top.x);
    expect(discPlace(width, height, null).y).toBeCloseTo(top.y);
  });
});

describe('the clock of the overlay map', () => {
  it('counts the seconds from when the page shown opened, not from when the month changed', () => {
    const clock = pageClock();
    const [first, second] = [{ title: 'first' }, { title: 'second' }];

    expect(clock(first, 1000)).toBe(0);
    expect(clock(first, 2500)).toBe(1.5);
    expect(clock(first, 4000)).toBe(3);
    expect(clock(second, 5000)).toBe(0);
    expect(clock(second, 5500)).toBe(0.5);
    expect(clock(first, 6000)).toBe(0);
  });
});
