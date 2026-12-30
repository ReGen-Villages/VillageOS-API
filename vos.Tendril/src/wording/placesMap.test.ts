import { describe, it, expect } from 'vitest';
import type { BindingResult } from '../api/dashboardApi';
import { bindingsOf } from '../api/pageSelector';
import type { Binding, PlacesMapWidget } from '../types/dashboard';
import { placesMapReading } from './placesMap';

const rows = (archetype: string): Binding => ({ kind: 'thingList', archetype });
const outline: Binding = { kind: 'value', property: 'boundary' };
const windFrom: Binding = { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], property: 'windFromDegrees' };

const widget: PlacesMapWidget = {
  type: 'placesMap',
  outline,
  circles: [
    { label: 'Core', colour: '#b45309', rows: rows('Core'), latitudeKey: 'latitude', longitudeKey: 'longitude', radiusKey: 'coreRadius' },
    { label: 'Built land', colour: '#78716c', rows: rows('Core'), latitudeKey: 'latitude', longitudeKey: 'longitude', radiusKey: 'builtRadius' },
  ],
  places: [
    { label: 'Reservoir', colour: '#2563eb', rows: rows('ReservoirPlace'), latitudeKey: 'latitude', longitudeKey: 'longitude', numberKey: 'number', filledKey: 'reservoir' },
    { label: 'Sorting yard', colour: '#7c3aed', rows: rows('YardPlace'), latitudeKey: 'latitude', longitudeKey: 'longitude' },
  ],
  arrow: { label: 'Wind', fromDegrees: windFrom },
};

const core = { id: 'core', name: 'Core', latitude: 25.1, longitude: 55.2, coreRadius: 103, builtRadius: 219 };
const answered = (changed: Partial<Record<'cores' | 'built' | 'reservoirs' | 'yards' | 'wind', BindingResult>> = {}): BindingResult[] => [
  null,
  changed.cores ?? [core],
  changed.built ?? [core],
  changed.reservoirs ?? [
    { id: 'second', name: 'Second', latitude: 25.3, longitude: 55.3, number: 2, reservoir: null },
    { id: 'first', name: 'First', latitude: 25.2, longitude: 55.1, number: 1, reservoir: 'Reservoir A' },
  ],
  changed.yards ?? [{ id: 'yard', name: 'Yard', latitude: 25.4, longitude: 55.4 }],
  'wind' in changed ? changed.wind! : 330,
];

describe('what a map of places shows', () => {
  it('takes its answers in the order the page asks for them', () => {
    expect(bindingsOf(widget)).toEqual([outline, rows('Core'), rows('Core'), rows('ReservoirPlace'), rows('YardPlace'), windFrom]);
  });

  it('is each circle with its radius in metres', () => {
    expect(placesMapReading(widget, answered()).circles).toEqual([
      { label: 'Core', colour: '#b45309', latitude: 25.1, longitude: 55.2, radiusMetres: 103 },
      { label: 'Built land', colour: '#78716c', latitude: 25.1, longitude: 55.2, radiusMetres: 219 },
    ]);
  });

  it('is each place by its number, filled where something stands on it, and filled where nothing says so', () => {
    expect(placesMapReading(widget, answered()).places).toEqual([
      { label: 'Reservoir', colour: '#2563eb', latitude: 25.2, longitude: 55.1, number: 1, filled: true },
      { label: 'Reservoir', colour: '#2563eb', latitude: 25.3, longitude: 55.3, number: 2, filled: false },
      { label: 'Sorting yard', colour: '#7c3aed', latitude: 25.4, longitude: 55.4, number: null, filled: true },
    ]);
  });

  it.each([[330, 150], [90, 270], [180, 0], [0, 180]])('points the arrow away from where %d degrees comes from', (from, towards) => {
    expect(placesMapReading(widget, answered({ wind: from })).arrow).toEqual({ label: 'Wind', towardsDegrees: towards });
  });

  it('leaves out what the model holds no position, radius or direction for', () => {
    const reading = placesMapReading(widget, answered({
      cores: [{ ...core, coreRadius: null }],
      built: [],
      reservoirs: [{ id: 'first', name: 'First', latitude: null, longitude: 55.1, number: 1, reservoir: null }],
      yards: [],
      wind: null,
    }));

    expect(reading).toEqual({ circles: [], places: [], arrow: null });
  });

  it('is nothing but the border for a map that names nothing else', () => {
    expect(placesMapReading({ type: 'placesMap', outline }, [null])).toEqual({ circles: [], places: [], arrow: null });
  });
});
