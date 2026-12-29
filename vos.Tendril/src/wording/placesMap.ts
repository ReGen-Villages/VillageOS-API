import { asRows, nullableNumber, type BindingResult } from '../api/dashboardApi';
import type { PlacesMapWidget } from '../types/dashboard';

interface OnTheGround {
  label: string;
  colour: string;
  latitude: number;
  longitude: number;
}

export interface CircleOnTheGround extends OnTheGround {
  radiusMetres: number;
}

export interface PlaceOnTheGround extends OnTheGround {
  number: number | null;
  filled: boolean;
}

export interface PlacesMapReading {
  circles: CircleOnTheGround[];
  places: PlaceOnTheGround[];
  arrow: { label: string; towardsDegrees: number } | null;
}

/** `answers` stand in the order the page asks for a widget's bindings: the outline, each circle's rows, each kind of
 *  place's rows, then the arrow's direction. */
export function placesMapReading(widget: PlacesMapWidget, answers: readonly BindingResult[]): PlacesMapReading {
  const { circles = [], places = [], arrow } = widget;
  const placesFrom = 1 + circles.length;
  const fromDegrees = arrow ? nullableNumber(answers[placesFrom + places.length]) : null;
  return {
    circles: circles.flatMap(({ label, colour, latitudeKey, longitudeKey, radiusKey }, at) =>
      asRows(answers[1 + at]).flatMap((row) => {
        const [latitude, longitude, radiusMetres] = [latitudeKey, longitudeKey, radiusKey].map((key) => nullableNumber(row[key]));
        return latitude === null || longitude === null || radiusMetres === null ? [] : [{ label, colour, latitude, longitude, radiusMetres }];
      })),
    places: places.flatMap(({ label, colour, latitudeKey, longitudeKey, numberKey, filledKey }, at) =>
      asRows(answers[placesFrom + at]).flatMap((row) => {
        const [latitude, longitude] = [latitudeKey, longitudeKey].map((key) => nullableNumber(row[key]));
        if (latitude === null || longitude === null) return [];
        const number = numberKey ? nullableNumber(row[numberKey]) : null;
        return [{ label, colour, latitude, longitude, number, filled: filledKey === undefined || Boolean(row[filledKey]) }];
      }).sort((one, other) => (one.number ?? 0) - (other.number ?? 0))),
    arrow: arrow && fromDegrees !== null ? { label: arrow.label, towardsDegrees: (fromDegrees + 180) % 360 } : null,
  };
}
