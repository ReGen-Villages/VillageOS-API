import { describe, it, expect } from 'vitest';
import { borderAreaHectares } from './borderArea';
import {
  AREA_MATCH_TOLERANCE, areaMatch, circleOfAreaAround, draftSquareAround, groundAlong, middleOfExtent, rectangleAround,
} from './borderGeometry';

describe('the middle of a border', () => {
  it('is the middle of the box round it, however its corners are spread', () => {
    const border = [
      { latitude: 25.1, longitude: 55.5 },
      { latitude: 25.1, longitude: 55.6 },
      { latitude: 25.3, longitude: 55.6 },
      { latitude: 25.12, longitude: 55.52 },
    ];

    expect(middleOfExtent(border).latitude).toBeCloseTo(25.2, 9);
    expect(middleOfExtent(border).longitude).toBeCloseTo(55.55, 9);
  });
});

describe('the circle of an approximate area', () => {
  it.each([0, 45, 60])('placed at latitude %d° measures back the area it was placed from', (latitude) => {
    const circle = circleOfAreaAround({ latitude, longitude: -8.4 }, 200);

    expect(Math.abs(borderAreaHectares(circle, 'meanSphereAreaMethod') - 200) / 200).toBeLessThan(0.005);
  });

  it('keeps every corner the same distance from the centre', () => {
    const centre = { latitude: 24, longitude: 47 };
    const circle = circleOfAreaAround(centre, 200);
    const metresPerDegree = (6371008.8 * Math.PI) / 180;
    const distances = circle.map((corner) =>
      Math.hypot(
        (corner.latitude - centre.latitude) * metresPerDegree,
        (corner.longitude - centre.longitude) * metresPerDegree * Math.cos((centre.latitude * Math.PI) / 180),
      ),
    );

    distances.forEach((distance) => expect(distance).toBeCloseTo(Math.sqrt(2_000_000 / Math.PI), 3));
  });

  it('is nothing when the area is nothing or less', () => {
    expect(circleOfAreaAround({ latitude: 24, longitude: 47 }, 0)).toEqual([]);
    expect(circleOfAreaAround({ latitude: 24, longitude: 47 }, -3)).toEqual([]);
  });
});

describe('the draft square', () => {
  it.each([0, 45, 60])('placed at latitude %d° measures back the area it was placed from', (latitude) => {
    const square = draftSquareAround({ latitude, longitude: -8.4 }, 24);

    expect(square).toHaveLength(4);
    expect(borderAreaHectares(square, 'meanSphereAreaMethod')).toBeCloseTo(24, 2);
  });

  it('is centred on the point it was placed at', () => {
    const square = draftSquareAround({ latitude: 39.5, longitude: -8.4 }, 24);
    const meanLatitude = square.reduce((sum, corner) => sum + corner.latitude, 0) / square.length;
    const meanLongitude = square.reduce((sum, corner) => sum + corner.longitude, 0) / square.length;

    expect(meanLatitude).toBeCloseTo(39.5, 9);
    expect(meanLongitude).toBeCloseTo(-8.4, 9);
  });

  it('is nothing when the stated area is nothing or less', () => {
    expect(draftSquareAround({ latitude: 39.5, longitude: -8.4 }, 0)).toEqual([]);
    expect(draftSquareAround({ latitude: 39.5, longitude: -8.4 }, -3)).toEqual([]);
  });
});

describe('drawn against stated', () => {
  it('matches when the two are the same', () => {
    expect(areaMatch(24, 24)).toEqual({ kind: 'match' });
  });

  it('still matches just inside the tolerance', () => {
    expect(areaMatch(24 * (1 + AREA_MATCH_TOLERANCE - 0.001), 24)).toEqual({ kind: 'match' });
  });

  it('differs just outside the tolerance, and says by how much', () => {
    const compared = areaMatch(24 * (1 + AREA_MATCH_TOLERANCE + 0.001), 24);

    expect(compared.kind).toBe('differs');
    expect(compared.kind === 'differs' && compared.relativeDifference).toBeCloseTo(
      AREA_MATCH_TOLERANCE + 0.001,
      9,
    );
  });

  it('reports the worked example from the design: 9.7 drawn against 24 stated', () => {
    const compared = areaMatch(9.7, 24);

    expect(compared.kind === 'differs' && compared.relativeDifference).toBeCloseTo(0.5958333, 6);
  });

  it('matches nothing drawn against nothing stated, and nothing else', () => {
    expect(areaMatch(0, 0)).toEqual({ kind: 'match' });
    expect(areaMatch(5, 0)).toEqual({ kind: 'differs', relativeDifference: Infinity });
  });
});

describe('ground worked out from metres', () => {
  const METRES_PER_DEGREE = (6371008.8 * Math.PI) / 180;
  const middle = { latitude: 25, longitude: 55 };
  const metresOf = (corners: readonly { latitude: number; longitude: number }[]) => corners.map(({ latitude, longitude }) => [
    Math.round((longitude - 55) * METRES_PER_DEGREE * Math.cos((25 * Math.PI) / 180) * 1000) / 1000 + 0,
    Math.round((latitude - 25) * METRES_PER_DEGREE * 1000) / 1000 + 0,
  ]);
  const at = (east: number, north: number) => ({
    latitude: 25 + north / METRES_PER_DEGREE,
    longitude: 55 + east / (METRES_PER_DEGREE * Math.cos((25 * Math.PI) / 180)),
  });

  it.each([
    [0, [[-5, -20], [-5, 20], [5, 20], [5, -20]]],
    [90, [[-20, 5], [20, 5], [20, -5], [-20, -5]]],
    [30, [[-14.33, -14.821], [5.67, 19.821], [14.33, 14.821], [-5.67, -19.821]]],
  ])('lays a rectangle of 40 by 10 metres with its width along a bearing of %d degrees', (bearing, corners) => {
    expect(metresOf(rectangleAround(middle, 40, 10, bearing))).toEqual(corners);
  });

  it('covers a straight line by its length times the width', () => {
    const ground = groundAlong([at(0, 0), at(0, 100)], 10);

    expect(metresOf(ground)).toEqual([[5, 0], [5, 100], [-5, 100], [-5, 0]]);
    expect(borderAreaHectares(ground, 'meanSphereAreaMethod')).toBeCloseTo(0.1, 5);
  });

  it('keeps the width through a right-angled bend', () => {
    expect(metresOf(groundAlong([at(0, 0), at(0, 100), at(100, 100)], 10)))
      .toEqual([[5, 0], [5, 95], [100, 95], [100, 105], [-5, 105], [-5, 0]]);
  });

  it('keeps the corner of a line that nearly turns back within one width of it', () => {
    const farthest = Math.max(...metresOf(groundAlong([at(0, 0), at(0, 100), at(1, 0)], 10)).map(([, north]) => north));

    expect(farthest).toBeLessThanOrEqual(110);
    expect(farthest).toBeGreaterThan(105);
  });

  it('covers a line that turns straight back without losing a corner', () => {
    expect(metresOf(groundAlong([at(0, 0), at(0, 100), at(0, 0)], 10)).flat().every(Number.isFinite)).toBe(true);
  });

  it('passes over a point held twice, and covers nothing for a line of one point', () => {
    expect(groundAlong([at(0, 0), at(0, 0), at(0, 100)], 10)).toEqual(groundAlong([at(0, 0), at(0, 100)], 10));
    expect(groundAlong([at(0, 0), at(0, 0)], 10)).toEqual([]);
  });
});
