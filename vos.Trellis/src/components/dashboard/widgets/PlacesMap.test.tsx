import { describe, it, expect, vi, beforeAll, beforeEach } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import type { Polygon } from 'geojson';
import type { Binding, BindingResult, PlacesMapWidget, ResolveContext } from '@tendril-ui/tendril';

import i18n from '../../../i18n';
import { values } from '../../../testBindingValues';
import type { BasemapSource } from '../../../types/basemap';
import type { DrawnLayerFeature, DrawnMarker } from '../../map/MapView';
import { MapSources } from './mapSources';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

interface MapDrawn {
  latitude: number;
  longitude: number;
  initialZoom: number;
  showMarker: boolean;
  sources: BasemapSource[];
  boundary: { latitude: number; longitude: number }[];
  layerFeatures: DrawnLayerFeature[];
  markers: DrawnMarker[];
}

const maps = vi.hoisted(() => [] as unknown[]);
vi.mock('../../map/MapView', () => ({
  MapView: (drawn: unknown) => {
    maps.push(drawn);
    return <div data-testid="map" />;
  },
}));

const { PlacesMap } = await import('./PlacesMap');

const METRES_PER_DEGREE_OF_LATITUDE = 111_195;
const source = { id: 'streets', name: 'Streets', attribution: '' } as unknown as BasemapSource;
const border = (halfDegrees: number) => ({
  type: 'Polygon',
  coordinates: [[
    [55 - halfDegrees, 25 - halfDegrees], [55 + halfDegrees, 25 - halfDegrees],
    [55 + halfDegrees, 25 + halfDegrees], [55 - halfDegrees, 25 + halfDegrees], [55 - halfDegrees, 25 - halfDegrees],
  ]],
});

function bound(binding: Binding, result: unknown): Binding {
  values.set(JSON.stringify(binding), result as BindingResult);
  return binding;
}

const holding = (outline: unknown, wind: number | null = 330): PlacesMapWidget => ({
  type: 'placesMap',
  title: 'First places',
  outline: bound({ kind: 'value', property: 'boundary' }, outline),
  circles: [{
    label: 'Built land', colour: '#78716c', latitudeKey: 'latitude', longitudeKey: 'longitude', radiusKey: 'radius',
    rows: bound({ kind: 'thingList', archetype: 'Core' }, [{ id: 'core', name: 'Core', latitude: 25, longitude: 55, radius: 219 }]),
  }],
  places: [{
    label: 'Reservoir', colour: '#2563eb', latitudeKey: 'latitude', longitudeKey: 'longitude', numberKey: 'number', filledKey: 'reservoir',
    rows: bound({ kind: 'thingList', archetype: 'ReservoirPlace' }, [
      { id: 'first', name: 'First', latitude: 25.001, longitude: 55.001, number: 1, reservoir: 'Reservoir A' },
      { id: 'second', name: 'Second', latitude: 25.002, longitude: 55.002, number: 2, reservoir: null },
    ]),
  }],
  arrow: { label: 'Wind', fromDegrees: bound({ kind: 'property', thing: '$scope', property: 'windFrom' }, wind) },
});

function draw(widget: PlacesMapWidget) {
  return render(
    <MapSources.Provider value={[source]}>
      <PlacesMap widget={widget} context={{} as ResolveContext} />
    </MapSources.Provider>,
  );
}

async function drawnMap(widget: PlacesMapWidget): Promise<MapDrawn> {
  draw(widget);
  await screen.findByTestId('map');
  return maps[maps.length - 1] as MapDrawn;
}

beforeAll(() => i18n.changeLanguage('en'));
beforeEach(() => {
  values.clear();
  maps.length = 0;
});

describe('a map of places', () => {
  it('opens on the middle of the border, on the page\'s basemaps, without a pin', async () => {
    const map = await drawnMap(holding(border(0.005)));

    expect(map.latitude).toBeCloseTo(25, 9);
    expect(map.longitude).toBeCloseTo(55, 9);
    expect(map.sources).toEqual([source]);
    expect(map.boundary).toHaveLength(5);
    expect(map.showMarker).toBe(false);
  });

  it('opens one zoom further out for a site twice as wide', async () => {
    const near = await drawnMap(holding(border(0.005)));
    cleanup();
    const far = await drawnMap(holding(border(0.01)));

    expect(near.initialZoom - far.initialZoom).toBeCloseTo(1, 2);
  });

  it('draws a circle as an area of the ground, its radius in metres', async () => {
    const { layerFeatures } = await drawnMap(holding(border(0.005)));

    expect(layerFeatures).toHaveLength(1);
    expect(layerFeatures[0].colour).toBe('#78716c');
    const latitudes = (layerFeatures[0].geometry as Polygon).coordinates[0].map(([, latitude]) => latitude);
    expect(((Math.max(...latitudes) - Math.min(...latitudes)) / 2) * METRES_PER_DEGREE_OF_LATITUDE).toBeCloseTo(219, 0);
  });

  it('numbers each place, filled where something stands on it and an outline where nothing does', async () => {
    const { markers } = await drawnMap(holding(border(0.005)));

    const [first, second] = markers;
    expect([first.element.textContent, second.element.textContent]).toEqual(['1', '2']);
    expect([first.element.getAttribute('aria-label'), second.element.getAttribute('aria-label')]).toEqual(['Reservoir 1', 'Reservoir 2']);
    expect(first.element.style.backgroundColor).toBe('rgb(37, 99, 235)');
    expect(second.element.style.backgroundColor).toBe('white');
    expect(second.element.style.color).toBe('rgb(37, 99, 235)');
    expect(first.latitude).toBe(25.001);
  });

  it('turns the arrow the way the wind blows, at the north-west of the site, and names it', async () => {
    const { markers } = await drawnMap(holding(border(0.005)));

    const arrow = markers[markers.length - 1];
    expect(arrow.turnedDegrees).toBe(150);
    expect(arrow.element.getAttribute('aria-label')).toBe('Wind');
    expect(arrow.latitude).toBeCloseTo(25.005, 9);
    expect(arrow.longitude).toBeCloseTo(54.995, 9);
  });

  it('names in the legend only what it draws', async () => {
    await drawnMap(holding(border(0.005), null));

    expect(screen.getAllByRole('listitem').map((entry) => entry.textContent)).toEqual(['Built land', 'Reservoir']);
  });

  it('says that there is no border, and draws no map, where the model holds none', () => {
    draw(holding(null));

    expect(screen.getByText('The border of the site is not known, so there is no map.')).toBeInTheDocument();
    expect(screen.queryByTestId('map')).toBeNull();
  });
});
