import { asRows, nullableNumber, type BindingResult } from '../api/dashboardApi';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import type { PlacesMapWidget } from '../types/dashboard';

interface Drawn {
  label: string;
  colour: string;
  group?: string;
}

interface OnTheGround extends Drawn {
  latitude: number;
  longitude: number;
}

export interface CircleOnTheGround extends OnTheGround {
  radiusMetres: number;
}

export interface PlaceOnTheGround extends OnTheGround {
  number: number | null;
  filled: boolean;
  /** Absent where the page names no column for it or the model holds no answer. */
  hasMobilityHub?: boolean;
}

/** Longitude, then latitude, as GeoJson holds them. */
export type GroundPosition = [number, number];

export interface OutlineOnTheGround extends Drawn {
  corners: GroundPosition[];
  holes?: GroundPosition[][];
}

export interface LineOnTheGround extends Drawn {
  line: GroundPosition[];
  widthMetres: number;
}

export interface PlotOnTheGround extends OnTheGround {
  widthMetres: number;
  depthMetres: number;
  bearingDegrees: number;
}

export interface PlacesMapReading {
  circles: CircleOnTheGround[];
  places: PlaceOnTheGround[];
  outlines: OutlineOnTheGround[];
  lines: LineOnTheGround[];
  plots: PlotOnTheGround[];
  arrow: { label: string; towardsDegrees: number } | null;
}

/** `answers` stand in the order the page asks for a widget's bindings: the outline, the rows of each circle, kind of
 *  place, outline, line and plot, then the arrow's direction. */
export function placesMapReading(widget: PlacesMapWidget, answers: readonly BindingResult[], language: string): PlacesMapReading {
  const { circles = [], places = [], outlines = [], lines = [], plots = [], arrow } = widget;
  const placesFrom = 1 + circles.length;
  const outlinesFrom = placesFrom + places.length;
  const linesFrom = outlinesFrom + outlines.length;
  const plotsFrom = linesFrom + lines.length;
  const plotRows = plots.map((_, at) => asRows(answers[plotsFrom + at]));
  const lastEntryListing = new Map(plotRows.flatMap((rows, at) => rows.map(({ id }) => [id, at] as const)));
  const fromDegrees = arrow ? nullableNumber(answers[plotsFrom + plots.length]) : null;
  return {
    circles: circles.flatMap(({ label, colour, group, latitudeKey, longitudeKey, radiusKey }, at) =>
      asRows(answers[1 + at]).flatMap((row) => {
        const [latitude, longitude, radiusMetres] = [latitudeKey, longitudeKey, radiusKey].map((key) => nullableNumber(row[key]));
        return latitude === null || longitude === null || radiusMetres === null ? [] : [{ label, colour, group, latitude, longitude, radiusMetres }];
      })),
    places: places.flatMap(({ label, colour, group, latitudeKey, longitudeKey, numberKey, filledKey, markedAsEntrances, mobilityHubKey }, at) =>
      asRows(answers[placesFrom + at]).flatMap((row) => {
        const [latitude, longitude] = [latitudeKey, longitudeKey].map((key) => nullableNumber(row[key]));
        if (latitude === null || longitude === null) return [];
        const number = numberKey ? nullableNumber(row[numberKey]) : null;
        const hubs = mobilityHubKey ? nullableNumber(row[mobilityHubKey]) : null;
        return [{
          label, colour, latitude, longitude, number,
          group: markedAsEntrances ? undefined : group,
          filled: filledKey === undefined || Boolean(row[filledKey]),
          ...(hubs !== null && { hasMobilityHub: hubs > 0 }),
        }];
      }).sort((one, other) => (one.number ?? 0) - (other.number ?? 0))),
    outlines: outlines.flatMap(({ label, colour, group, shapeKey }, at) =>
      asRows(answers[outlinesFrom + at]).flatMap((row) => {
        const shape = geometryHeld(row[shapeKey]);
        const [corners = [], ...inner] = shape?.type === 'Polygon' && Array.isArray(shape.coordinates) ? shape.coordinates.map(positionsIn) : [];
        const holes = inner.filter((hole) => hole.length > 0);
        return corners.length === 0 ? [] : [{ label, colour, group, corners, ...(holes.length > 0 && { holes }) }];
      })),
    lines: lines.flatMap(({ label, colour, group, lineKey, widthKey, widthMetres: statedMetres }, at) =>
      asRows(answers[linesFrom + at]).flatMap((row) => {
        const shape = geometryHeld(row[lineKey]);
        const line = shape?.type === 'LineString' ? positionsIn(shape.coordinates) : [];
        const widthMetres = widthKey === undefined ? statedMetres ?? null : nullableNumber(row[widthKey]);
        return line.length < 2 || widthMetres === null ? [] : [{ label, colour, group, line, widthMetres }];
      })),
    plots: plots.flatMap(({ label, colour, group, latitudeKey, longitudeKey, widthKey, depthKey, bearingKey, colourKey, wordingKey }, at) =>
      plotRows[at].filter(({ id }) => id === undefined || lastEntryListing.get(id) === at).flatMap((row) => {
        const [latitude, longitude, widthMetres, depthMetres, bearingDegrees] =
          [latitudeKey, longitudeKey, widthKey, depthKey, bearingKey].map((key) => nullableNumber(row[key]));
        if (latitude === null || longitude === null || widthMetres === null || depthMetres === null || bearingDegrees === null) return [];
        const words = wordingKey === undefined ? null : wordingIn(row[wordingKey]);
        const colourOfItsKind = colourKey === undefined ? null : row[colourKey];
        return [{
          label: wordsInLanguage(words ?? undefined, language) ?? label,
          colour: typeof colourOfItsKind === 'string' && colourOfItsKind !== '' ? colourOfItsKind : colour,
          group, latitude, longitude, widthMetres, depthMetres, bearingDegrees,
        }];
      })),
    arrow: arrow && fromDegrees !== null ? { label: arrow.label, towardsDegrees: (fromDegrees + 180) % 360 } : null,
  };
}

// The platform sends a shape in a row as its text.
function geometryHeld(held: unknown): { type?: unknown; coordinates?: unknown } | null {
  if (typeof held !== 'string') return held !== null && typeof held === 'object' ? held : null;
  try {
    const parsed: unknown = JSON.parse(held);
    return parsed !== null && typeof parsed === 'object' ? parsed : null;
  } catch {
    return null;
  }
}

function positionsIn(coordinates: unknown): GroundPosition[] {
  const isPosition = (point: unknown): point is GroundPosition =>
    Array.isArray(point) && Number.isFinite(point[0]) && Number.isFinite(point[1]);
  return Array.isArray(coordinates) && coordinates.every(isPosition) ? coordinates : [];
}
