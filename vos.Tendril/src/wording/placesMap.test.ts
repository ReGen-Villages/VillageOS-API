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

const readingOf = (map: PlacesMapWidget, answers: BindingResult[]) => placesMapReading(map, answers, 'en');
const nothingDrawn = { outlines: [], lines: [], plots: [] };

describe('what a map of places shows', () => {
  it('takes its answers in the order the page asks for them', () => {
    expect(bindingsOf(widget)).toEqual([outline, rows('Core'), rows('Core'), rows('ReservoirPlace'), rows('YardPlace'), windFrom]);
  });

  it('is each circle with its radius in metres', () => {
    expect(readingOf(widget, answered()).circles).toEqual([
      { label: 'Core', colour: '#b45309', latitude: 25.1, longitude: 55.2, radiusMetres: 103 },
      { label: 'Built land', colour: '#78716c', latitude: 25.1, longitude: 55.2, radiusMetres: 219 },
    ]);
  });

  it('is each place by its number, filled where something stands on it, and filled where nothing says so', () => {
    expect(readingOf(widget, answered()).places).toEqual([
      { label: 'Reservoir', colour: '#2563eb', latitude: 25.2, longitude: 55.1, number: 1, filled: true },
      { label: 'Reservoir', colour: '#2563eb', latitude: 25.3, longitude: 55.3, number: 2, filled: false },
      { label: 'Sorting yard', colour: '#7c3aed', latitude: 25.4, longitude: 55.4, number: null, filled: true },
    ]);
  });

  it('says of each entrance whether it has a mobility hub, and nothing where the model holds no answer', () => {
    const entrance = (number: number, hubs: number | null) => ({ id: `${number}`, name: 'Entrance', latitude: 25.2, longitude: 55.1, number, hubs });
    const map: PlacesMapWidget = {
      type: 'placesMap', outline,
      places: [{
        label: 'Entrance', colour: '#0f172a', rows: rows('Entrance'), latitudeKey: 'latitude', longitudeKey: 'longitude', numberKey: 'number',
        markedAsEntrances: true, mobilityHubKey: 'hubs', mobilityHubLabel: 'Mobility hub here',
      }],
    };

    const { places } = readingOf(map, [null, [entrance(1, 1), entrance(2, 0), entrance(3, null)]]);

    expect(places.map(({ number, hasMobilityHub }) => [number, hasMobilityHub])).toEqual([[1, true], [2, false], [3, undefined]]);
  });

  it.each([[330, 150], [90, 270], [180, 0], [0, 180]])('points the arrow away from where %d degrees comes from', (from, towards) => {
    expect(readingOf(widget, answered({ wind: from })).arrow).toEqual({ label: 'Wind', towardsDegrees: towards });
  });

  it('leaves out what the model holds no position, radius or direction for', () => {
    const reading = readingOf(widget, answered({
      cores: [{ ...core, coreRadius: null }],
      built: [],
      reservoirs: [{ id: 'first', name: 'First', latitude: null, longitude: 55.1, number: 1, reservoir: null }],
      yards: [],
      wind: null,
    }));

    expect(reading).toEqual({ ...nothingDrawn, circles: [], places: [], arrow: null });
  });

  it('is nothing but the border for a map that names nothing else', () => {
    expect(readingOf({ type: 'placesMap', outline }, [null])).toEqual({ ...nothingDrawn, circles: [], places: [], arrow: null });
  });
});

describe('what a map of places shows of outlines, lines and plots', () => {
  const plotKeys = {
    latitudeKey: 'latitude', longitudeKey: 'longitude', widthKey: 'width', depthKey: 'depth', bearingKey: 'bearing',
  };
  const drawn: PlacesMapWidget = {
    ...widget,
    outlines: [{ label: 'Field', colour: '#94a3b8', rows: rows('Field'), shapeKey: 'boundary' }],
    lines: [{ label: 'Channel', colour: '#64748b', rows: rows('Channel'), lineKey: 'line', widthKey: 'width' }],
    plots: [{ label: 'Panel', colour: '#a16207', rows: rows('Panel'), ...plotKeys, colourKey: 'kindColour', wordingKey: 'kindWording' }],
  };
  const corners = [[55, 25], [55.1, 25], [55.1, 25.1], [55, 25]];
  const line = [[55, 25], [55.1, 25.1]];
  const field = { id: 'field', name: 'Field 1', boundary: JSON.stringify({ type: 'Polygon', coordinates: [corners] }) };
  const channel = { id: 'channel', name: 'Channel 1', line: JSON.stringify({ type: 'LineString', coordinates: line }), width: 10 };
  const panel = {
    id: 'panel', name: 'Panel 1', latitude: 25.1, longitude: 55.2, width: 12, depth: 24, bearing: 30,
    kindColour: '#0f766e', kindWording: JSON.stringify({ en: 'Tracking panel', nl: 'Meedraaiend paneel' }),
  };
  const drawnFrom = (
    { fields = [field], channels = [channel], panels = [panel] }: { fields?: BindingResult; channels?: BindingResult; panels?: BindingResult } = {},
    language = 'en',
  ) => placesMapReading(drawn, [...answered().slice(0, -1), fields, channels, panels, 330], language);

  it('asks for their rows after the places and before the direction', () => {
    expect(bindingsOf(drawn)).toEqual([...bindingsOf(widget).slice(0, -1), rows('Field'), rows('Channel'), rows('Panel'), windFrom]);
  });

  it('is each outline, each line with its width and each plot with its sides and bearing, beside the circles, places and arrow', () => {
    expect(drawnFrom()).toEqual({
      ...readingOf(widget, answered()),
      outlines: [{ label: 'Field', colour: '#94a3b8', corners }],
      lines: [{ label: 'Channel', colour: '#64748b', line, widthMetres: 10 }],
      plots: [{
        label: 'Tracking panel', colour: '#0f766e', latitude: 25.1, longitude: 55.2, widthMetres: 12, depthMetres: 24, bearingDegrees: 30,
      }],
    });
  });

  it('reads a shape the model answers as an object like one it answers as text', () => {
    const asObjects = drawnFrom({
      fields: [{ ...field, boundary: JSON.parse(field.boundary) }],
      channels: [{ ...channel, line: JSON.parse(channel.line) }],
    });

    expect(asObjects).toEqual(drawnFrom());
  });

  it('words a plot by its kind in the page language', () => {
    expect(drawnFrom({}, 'nl').plots[0].label).toBe('Meedraaiend paneel');
  });

  it("gives a plot the page's own colour and label where its kind holds none", () => {
    expect(drawnFrom({ panels: [{ ...panel, kindColour: null, kindWording: null }] }).plots[0]).toMatchObject({ label: 'Panel', colour: '#a16207' });
  });

  it('draws every plot of rows that carry no identifier', () => {
    const { id: _, ...unidentified } = panel;
    const entry = { ...drawn.plots![0] };
    const twoEntries: PlacesMapWidget = { type: 'placesMap', outline, plots: [entry, entry] };

    expect(readingOf(twoEntries, [null, [unidentified], [unidentified]]).plots).toHaveLength(2);
  });

  it('draws a plot that several entries list once, as the last of them says', () => {
    const plain = { ...panel, kindColour: null, kindWording: null };
    const floating = { ...plain, id: 'floating', name: 'Floating panel 1' };
    const twoEntries: PlacesMapWidget = {
      type: 'placesMap', outline,
      plots: [
        { label: 'Panel', colour: '#a16207', rows: rows('Panel'), ...plotKeys },
        { label: 'Floating panel', colour: '#3f7fb5', rows: rows('FloatingPanel'), ...plotKeys },
      ],
    };

    expect(readingOf(twoEntries, [null, [floating, plain], [floating]]).plots.map(({ label, colour }) => ({ label, colour }))).toEqual([
      { label: 'Panel', colour: '#a16207' },
      { label: 'Floating panel', colour: '#3f7fb5' },
    ]);
  });

  it.each(['latitude', 'longitude', 'width', 'depth', 'bearing'])('leaves out a plot without its %s', (missing) => {
    expect(drawnFrom({ panels: [{ ...panel, [missing]: null }, panel] }).plots).toHaveLength(1);
  });

  it.each([null, 'not a shape', JSON.stringify({ type: 'Point', coordinates: [55, 25] }), JSON.stringify({ type: 'Polygon', coordinates: [[['east', 25]]] })])(
    'leaves out an outline and a line held as %s', (held) => {
      const reading = drawnFrom({ fields: [{ ...field, boundary: held }], channels: [{ ...channel, line: held }] });

      expect([reading.outlines, reading.lines]).toEqual([[], []]);
    });

  it('leaves out a line without a width, and one of a single point', () => {
    const aPoint = JSON.stringify({ type: 'LineString', coordinates: [[55, 25]] });

    expect(drawnFrom({ channels: [{ ...channel, width: null }, { ...channel, line: aPoint }] }).lines).toEqual([]);
  });

  it('is each line at the one width the page states for all of them, and none where the page states no width at all', () => {
    const { widthKey: _, ...withoutAColumn } = drawn.lines![0];
    const linesOf = (entry: NonNullable<PlacesMapWidget['lines']>[number]) =>
      readingOf({ type: 'placesMap', outline, lines: [entry] }, [null, [channel, { ...channel, id: 'second', width: null }]]).lines;

    expect(linesOf({ ...withoutAColumn, widthMetres: 4 }).map(({ widthMetres }) => widthMetres)).toEqual([4, 4]);
    expect(linesOf(withoutAColumn)).toEqual([]);
  });

  it('is an outline with its holes, and leaves out a hole that is not one', () => {
    const hole = [[55.02, 25.02], [55.04, 25.02], [55.04, 25.04], [55.02, 25.02]];
    const withHoles = { ...field, boundary: JSON.stringify({ type: 'Polygon', coordinates: [corners, hole, [['east', 25]]] }) };

    expect(drawnFrom({ fields: [withHoles] }).outlines).toEqual([{ label: 'Field', colour: '#94a3b8', corners, holes: [hole] }]);
  });

  it('says of everything drawn which group it belongs to, and of entrances none, because they are always drawn', () => {
    const inTheGroup = <Entry,>(entries: Entry[] | undefined) => entries!.map((entry) => ({ ...entry, group: 'ground' }));
    const grouped: PlacesMapWidget = {
      ...drawn,
      groups: [{ key: 'ground', label: 'Ground' }],
      circles: inTheGroup(drawn.circles),
      places: [{ ...drawn.places![0], group: 'ground' }, { ...drawn.places![1], group: 'ground', markedAsEntrances: true }],
      outlines: inTheGroup(drawn.outlines),
      lines: inTheGroup(drawn.lines),
      plots: inTheGroup(drawn.plots),
    };

    const { circles, places, outlines, lines, plots } =
      readingOf(grouped, [...answered().slice(0, -1), [field], [channel], [panel], 330]);

    expect([circles, outlines, lines, plots].map((shapes) => shapes.map(({ group }) => group)))
      .toEqual([['ground', 'ground'], ['ground'], ['ground'], ['ground']]);
    expect(places.map(({ label, group }) => [label, group]))
      .toEqual([['Reservoir', 'ground'], ['Reservoir', 'ground'], ['Sorting yard', undefined]]);
  });
});

describe('what a map of places says of the zones', () => {
  const zoned: PlacesMapWidget = {
    ...widget,
    zones: {
      label: 'Planning zone', colour: '#c2557a', rows: rows('Layer'), shapeKey: 'geometry', layerKindKey: 'layerKind', layerKind: 'planning',
      usesNotAllowedKey: 'notAllowed', sourceKey: 'statedSource', uses: rows('Use'), wordingKey: 'wording',
      limitsStated: rows('Limit'), zoneKey: 'zone', limitKey: 'limited', figureKey: 'limitFigure', limitSourceKey: 'statedSource',
      limits: [{ codeLimit: 'height', label: 'Greatest height', unit: 'm' }],
    },
  };
  const ring = [[55, 25], [55.1, 25], [55.1, 25.1], [55, 25]];
  const shape = JSON.stringify({ type: 'Polygon', coordinates: [ring] });
  const layer = { id: 'zone-1', name: 'Zone 1', layerKind: 'planning', geometry: shape, notAllowed: 'homes, parks', statedSource: 'Plan 12' };
  const uses = [{ id: 'homes', name: 'HomesUse', wording: JSON.stringify({ en: 'Homes', nl: 'Woningen' }) }, { id: 'parks', name: 'ParksUse' }];
  const limit = { id: 'limit-1', name: 'Limit', zone: 'zone-1', limited: 'height', limitFigure: 12, statedSource: 'Page 3' };
  const zonesFrom = (layers: BindingResult = [layer], limits: BindingResult = [limit], map = zoned) =>
    readingOf(map, [...(map.arrow ? answered() : answered().slice(0, -1)), layers, uses, limits]).zones;

  it('asks for the zones, every use and the limits stated after the direction', () => {
    expect(bindingsOf(zoned)).toEqual([...bindingsOf(widget), rows('Layer'), rows('Use'), rows('Limit')]);
  });

  it('is each zone with its uses, its source and the limits stated for it, and every use in the words of the reader', () => {
    expect(zonesFrom()).toEqual({
      drawn: [{
        id: 'zone-1', name: 'Zone 1', areas: [{ corners: ring }], usesNotAllowed: ['homes', 'parks'], source: 'Plan 12',
        limits: [{ limit: 'height', figure: 12, source: 'Page 3' }],
      }],
      uses: [{ id: 'homes', label: 'Homes' }, { id: 'parks', label: 'ParksUse' }],
    });
  });

  it('reads them on a map without an arrow too', () => {
    expect(zonesFrom([layer], [limit], { ...zoned, arrow: undefined })?.drawn.map(({ id }) => id)).toEqual(['zone-1']);
  });

  it('is every part of a zone in several parts', () => {
    const parts = { ...layer, geometry: { type: 'MultiPolygon', coordinates: [[ring], [ring]] } };

    expect(zonesFrom([parts])?.drawn[0].areas).toEqual([{ corners: ring }, { corners: ring }]);
  });

  it('leaves out other layers and a zone without a readable shape', () => {
    expect(zonesFrom([{ ...layer, layerKind: 'flood' }, { ...layer, geometry: 'no shape' }])?.drawn).toEqual([]);
  });

  it('is a zone that states nothing yet, and no limit without a figure or of another zone', () => {
    const silent = { id: 'zone-1', name: 'Zone 1', layerKind: 'planning', geometry: shape, notAllowed: null };

    expect(zonesFrom([silent], [{ ...limit, limitFigure: null }, { ...limit, zone: 'zone-2' }])?.drawn)
      .toEqual([{ id: 'zone-1', name: 'Zone 1', areas: [{ corners: ring }], usesNotAllowed: [], source: '', limits: [] }]);
  });

  it('says nothing of zones where the page names none', () => {
    expect(readingOf(widget, answered())).not.toHaveProperty('zones');
  });
});
