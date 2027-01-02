import { asRows, nullableNumber, type BindingResult } from '../api/dashboardApi';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import type { PlacesMapWidget, PlacesMapZones } from '../types/dashboard';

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

interface AreaOnTheGround {
  corners: GroundPosition[];
  holes?: GroundPosition[][];
}

export interface OutlineOnTheGround extends Drawn, AreaOnTheGround {}

export interface LineOnTheGround extends Drawn {
  line: GroundPosition[];
  widthMetres: number;
}

export interface PlotOnTheGround extends OnTheGround {
  widthMetres: number;
  depthMetres: number;
  bearingDegrees: number;
}

export interface ZoneOnTheGround {
  id: string;
  name: string;
  areas: AreaOnTheGround[];
  usesNotAllowed: string[];
  source: string;
  limits: { limit: string; figure: number; source: string }[];
}

export interface ZonesReading {
  drawn: ZoneOnTheGround[];
  uses: { id: string; label: string }[];
}

export interface PlacesMapReading {
  circles: CircleOnTheGround[];
  places: PlaceOnTheGround[];
  outlines: OutlineOnTheGround[];
  lines: LineOnTheGround[];
  plots: PlotOnTheGround[];
  arrow: { label: string; towardsDegrees: number } | null;
  /** Absent where the page names no zones. */
  zones?: ZonesReading;
}

/** `answers` stand in the order the page asks for a widget's bindings: the outline, the rows of each circle, kind of
 *  place, outline, line and plot, the arrow's direction, then the zones, every use and the limits stated. */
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
        return shape?.type === 'Polygon' ? areaIn(shape.coordinates).map((area) => ({ label, colour, group, ...area })) : [];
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
    ...(widget.zones && { zones: zonesRead(widget.zones, answers.slice(plotsFrom + plots.length + (arrow ? 1 : 0)), language) }),
  };
}

function zonesRead(zones: PlacesMapZones, [rows, uses, limitsStated]: readonly BindingResult[], language: string): ZonesReading {
  const limits = asRows(limitsStated).flatMap((row) => {
    const figure = nullableNumber(row[zones.figureKey]);
    return figure === null ? [] : [{ zone: row[zones.zoneKey], limit: textHeld(row[zones.limitKey]), figure, source: textHeld(row[zones.limitSourceKey]) }];
  });
  return {
    drawn: asRows(rows).filter((row) => row[zones.layerKindKey] === zones.layerKind).flatMap((row) => {
      const areas = areasHeld(row[zones.shapeKey]);
      return areas.length === 0 || typeof row.id !== 'string' ? [] : [{
        id: row.id,
        name: textHeld(row.name),
        areas,
        usesNotAllowed: textHeld(row[zones.usesNotAllowedKey]).split(', ').filter((use) => use !== ''),
        source: textHeld(row[zones.sourceKey]),
        limits: limits.filter(({ zone }) => zone === row.id).map(({ limit, figure, source }) => ({ limit, figure, source })),
      }];
    }),
    uses: asRows(uses).flatMap((row) => typeof row.id !== 'string' ? [] : [{
      id: row.id, label: wordsInLanguage(wordingIn(row[zones.wordingKey]) ?? undefined, language) ?? textHeld(row.name),
    }]),
  };
}

function textHeld(held: unknown): string {
  return typeof held === 'string' ? held : '';
}

function areasHeld(held: unknown): AreaOnTheGround[] {
  const shape = geometryHeld(held);
  if (shape?.type === 'Polygon') return areaIn(shape.coordinates);
  return shape?.type === 'MultiPolygon' && Array.isArray(shape.coordinates) ? shape.coordinates.flatMap(areaIn) : [];
}

function areaIn(rings: unknown): AreaOnTheGround[] {
  const [corners = [], ...inner] = Array.isArray(rings) ? rings.map(positionsIn) : [];
  const holes = inner.filter((hole) => hole.length > 0);
  return corners.length === 0 ? [] : [{ corners, ...(holes.length > 0 && { holes }) }];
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
