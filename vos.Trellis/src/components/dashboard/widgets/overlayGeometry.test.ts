import { describe, it, expect } from 'vitest';

import { DROP_LENGTH, MOST_WAVE, discArc, discPlace, dropStrokes, headingOf, linePace, lineStrokes, pageClock, placeOnArc, type Point } from './overlayGeometry';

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
  const bearingFromTheMiddle = (point: Point) => {
    const degrees = (Math.atan2(point.x - width / 2, height / 2 - point.y) * 180) / Math.PI;
    return (degrees + 360) % 360;
  };
  const arcOf = (startBearing: number, endBearing: number, topHeight: number) => discArc({ startBearing, endBearing, topHeight }, width, height);
  const summer = arcOf(60, 300, 62);
  const top = placeOnArc(summer, 0.5);

  it.each([[60, 300], [118, 242], [90, 270]])('ends the arc at the bearings %d and %d from the middle of the map', (startBearing, endBearing) => {
    const arc = arcOf(startBearing, endBearing, 40);

    expect(bearingFromTheMiddle(placeOnArc(arc, 0))).toBeCloseTo(startBearing);
    expect(bearingFromTheMiddle(placeOnArc(arc, 1))).toBeCloseTo(endBearing);
  });

  it('raises the arc by the height of its top, highest where the top stands overhead', () => {
    const rises = [0, 30, 90].map((topHeight) => {
      const arc = arcOf(90, 270, topHeight);
      return placeOnArc(arc, 0).y - placeOnArc(arc, 0.5).y;
    });

    expect(rises[0]).toBeCloseTo(0);
    expect(rises[1] / rises[2]).toBeCloseTo(0.5);
  });

  it('keeps every month\'s arc inside the map, from the equator to the polar circles', () => {
    const radians = Math.PI / 180;
    for (let latitude = -66; latitude <= 66; latitude += 6) {
      for (const declination of [-23.44, 0, 23.44]) {
        const riseBearing = Math.acos(Math.sin(declination * radians) / Math.cos(latitude * radians)) / radians;
        const arc = arcOf(riseBearing, 360 - riseBearing, 90 - Math.abs(latitude - declination));
        for (const share of [0, 0.25, 0.5, 0.75, 1]) {
          const place = placeOnArc(arc, share);
          expect(place.y).toBeGreaterThanOrEqual(0);
          expect(place.y).toBeLessThanOrEqual(height);
          expect(place.x).toBeGreaterThanOrEqual(0);
          expect(place.x).toBeLessThanOrEqual(width);
        }
      }
    }
  });

  it('starts the disc at the arc\'s start when the page opens', () => {
    expect(discPlace(summer, 0)).toEqual(placeOnArc(summer, 0));
  });

  it('carries the disc once along the arc in four seconds, at the top after two', () => {
    expect([1, 2, 3].map((seconds) => discPlace(summer, seconds))).toEqual([0.25, 0.5, 0.75].map((share) => placeOnArc(summer, share)));
    expect(discPlace(summer, 3.9).x).toBeLessThan(top.x);
  });

  it('rests the disc at the top once it has crossed, and in a still picture', () => {
    for (const seconds of [4, 4.5, 9, 60, null]) expect(discPlace(summer, seconds)).toEqual(top);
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
