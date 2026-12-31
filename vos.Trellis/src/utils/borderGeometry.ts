/** A border's area is measured in borderArea.ts, as the intake service measures it, because treating latitude and
 *  longitude as flat is wrong away from the equator and every later figure is proportional to it. The flat
 *  reading only places the draft square, where the error cannot be seen. */

export interface BoundaryPoint {
  readonly latitude: number;
  readonly longitude: number;
}

const EARTH_RADIUS_METRES = 6371008.8;
const SQUARE_METRES_PER_HECTARE = 10_000;
const METRES_PER_DEGREE = (EARTH_RADIUS_METRES * Math.PI) / 180;
export const PIXELS_ROUND_THE_WORLD_AT_ZOOM_NOUGHT = 512;

/** How far apart drawn and stated may sit and still read as the same area: loose enough for
 *  hand-drawing, tight enough to catch a wrong unit. */
export const AREA_MATCH_TOLERANCE = 0.08;

export function pixelsAtZoomNought(metres: number, latitude: number): number {
  return (metres * PIXELS_ROUND_THE_WORLD_AT_ZOOM_NOUGHT) / (360 * METRES_PER_DEGREE * Math.cos(toRadians(latitude)));
}

/** Fewer than three corners describe no land, which is also why their area is nought and a submission
 *  carrying them is refused. */
export function enclosesLand(boundary: readonly BoundaryPoint[]): boolean {
  return boundary.length >= 3;
}

/** A square of the given area centred on the given point, for the planner to drag onto the real
 *  boundary. */
export function draftSquareAround(centre: BoundaryPoint, areaHectares: number): BoundaryPoint[] {
  if (areaHectares <= 0) return [];
  const halfSideMetres = Math.sqrt(areaHectares * SQUARE_METRES_PER_HECTARE) / 2;
  const latitudeHalf = halfSideMetres / METRES_PER_DEGREE;
  const longitudeHalf = halfSideMetres / (METRES_PER_DEGREE * Math.cos(toRadians(centre.latitude)));
  return [
    { latitude: centre.latitude - latitudeHalf, longitude: centre.longitude - longitudeHalf },
    { latitude: centre.latitude - latitudeHalf, longitude: centre.longitude + longitudeHalf },
    { latitude: centre.latitude + latitudeHalf, longitude: centre.longitude + longitudeHalf },
    { latitude: centre.latitude + latitudeHalf, longitude: centre.longitude - longitudeHalf },
  ];
}

export function middleOfExtent(border: readonly BoundaryPoint[]): BoundaryPoint {
  const latitudes = border.map((corner) => corner.latitude);
  const longitudes = border.map((corner) => corner.longitude);
  return {
    latitude: (Math.min(...latitudes) + Math.max(...latitudes)) / 2,
    longitude: (Math.min(...longitudes) + Math.max(...longitudes)) / 2,
  };
}

const CIRCLE_CORNERS = 64;

export function circleOfAreaAround(centre: BoundaryPoint, areaHectares: number): BoundaryPoint[] {
  return areaHectares <= 0 ? [] : circleOfRadiusAround(centre, Math.sqrt((areaHectares * SQUARE_METRES_PER_HECTARE) / Math.PI));
}

export function circleOfRadiusAround(centre: BoundaryPoint, radiusMetres: number): BoundaryPoint[] {
  const latitudeRadius = radiusMetres / METRES_PER_DEGREE;
  const longitudeRadius = radiusMetres / (METRES_PER_DEGREE * Math.cos(toRadians(centre.latitude)));
  return Array.from({ length: CIRCLE_CORNERS }, (_, corner) => {
    const angle = (2 * Math.PI * corner) / CIRCLE_CORNERS;
    return {
      latitude: centre.latitude + latitudeRadius * Math.sin(angle),
      longitude: centre.longitude + longitudeRadius * Math.cos(angle),
    };
  });
}

interface MetresFrom {
  readonly east: number;
  readonly north: number;
}

/** The width runs along the bearing, nought north and clockwise, and the depth across it. */
export function rectangleAround(middle: BoundaryPoint, widthMetres: number, depthMetres: number, bearingDegrees: number): BoundaryPoint[] {
  const bearing = toRadians(bearingDegrees);
  const corner = (alongShare: number, acrossShare: number) => {
    const [along, across] = [alongShare * widthMetres, acrossShare * depthMetres];
    return pointAt(middle, {
      east: along * Math.sin(bearing) + across * Math.cos(bearing),
      north: along * Math.cos(bearing) - across * Math.sin(bearing),
    });
  };
  return [corner(-0.5, -0.5), corner(0.5, -0.5), corner(0.5, 0.5), corner(-0.5, 0.5)];
}

// At a sharp bend the outer corner would lie far from the line, so it is kept within this many half widths.
const FARTHEST_CORNER_IN_HALF_WIDTHS = 2;

/** The ground within half the width on either side of the line, its ends cut square. */
export function groundAlong(line: readonly BoundaryPoint[], widthMetres: number): BoundaryPoint[] {
  const [start] = line;
  const points = line.map((point) => metresFrom(start, point))
    .filter((point, at, all) => at === 0 || lengthOf(between(all[at - 1], point)) > 0);
  if (points.length < 2) return [];
  const toTheRight = points.slice(1).map((point, at) => {
    const step = between(points[at], point);
    return { east: step.north / lengthOf(step), north: -step.east / lengthOf(step) };
  });
  const sideAt = (side: 1 | -1) => points.map((point, at) => {
    const before = toTheRight[Math.max(at - 1, 0)];
    const after = toTheRight[Math.min(at, toTheRight.length - 1)];
    const both = { east: before.east + after.east, north: before.north + after.north };
    // Half the sum's length is the cosine of half the bend, by which the corner lies farther out than half the width.
    const cosine = lengthOf(both) / 2;
    const direction = cosine === 0 ? after : { east: both.east / (2 * cosine), north: both.north / (2 * cosine) };
    const farOut = (side * widthMetres / 2) * Math.min(FARTHEST_CORNER_IN_HALF_WIDTHS, 1 / cosine);
    return pointAt(start, { east: point.east + direction.east * farOut, north: point.north + direction.north * farOut });
  });
  return [...sideAt(1), ...sideAt(-1).reverse()];
}

function pointAt(from: BoundaryPoint, { east, north }: MetresFrom): BoundaryPoint {
  return {
    latitude: from.latitude + north / METRES_PER_DEGREE,
    longitude: from.longitude + east / (METRES_PER_DEGREE * Math.cos(toRadians(from.latitude))),
  };
}

function metresFrom(from: BoundaryPoint, point: BoundaryPoint): MetresFrom {
  return {
    east: (point.longitude - from.longitude) * METRES_PER_DEGREE * Math.cos(toRadians(from.latitude)),
    north: (point.latitude - from.latitude) * METRES_PER_DEGREE,
  };
}

function between(one: MetresFrom, other: MetresFrom): MetresFrom {
  return { east: other.east - one.east, north: other.north - one.north };
}

function lengthOf({ east, north }: MetresFrom): number {
  return Math.hypot(east, north);
}

type AreaComparison =
  | { readonly kind: 'match' }
  | { readonly kind: 'differs'; readonly relativeDifference: number };

/** Relative to the stated area, which is what was claimed: 9.7 drawn against 24 stated is 60% apart. A
 *  stated area of nothing is matched only by drawing nothing. */
export function areaMatch(drawnHectares: number, statedHectares: number): AreaComparison {
  const apart = Math.abs(drawnHectares - statedHectares);
  if (apart <= AREA_MATCH_TOLERANCE * statedHectares) return { kind: 'match' };
  return { kind: 'differs', relativeDifference: apart / statedHectares };
}

function toRadians(degrees: number): number {
  return (degrees * Math.PI) / 180;
}
