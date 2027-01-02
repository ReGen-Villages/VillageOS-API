import { describe, it, expect, vi, beforeAll, beforeEach } from 'vitest';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import type { Polygon } from 'geojson';
import type { Binding, BindingResult, PlacesMapWidget, ResolveContext } from '@tendril-ui/tendril';

import { refusalIn } from '../../../api/refusals';
import i18n from '../../../i18n';
import { EntranceChangesProvider, type ChangeEntrance, type MarkedEntrance } from '../../../study/entranceChanges';
import { ZoneChangesProvider, type ChangeZone } from '../../../study/zoneChanges';
import { values } from '../../../testBindingValues';
import type { BasemapSource } from '../../../types/basemap';
import type { BoundaryPoint } from '../../../utils/borderGeometry';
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
  onPositionPick?: (position: BoundaryPoint) => void;
  pickAtMiddleLabel?: string;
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

  it('draws circles, then outlines, then lines as wide as they are on the ground, then plots at full strength, and names each once', async () => {
    const panel = { id: 'panel', name: 'Panel', latitude: 25, longitude: 55, width: 20, depth: 10, bearing: 0 };
    const line = (...points: number[][]) => ({ type: 'LineString', coordinates: points });
    const { layerFeatures } = await drawnMap({
      ...holding(border(0.005), null),
      places: [],
      outlines: [{
        label: 'Field', colour: '#94a3b8', shapeKey: 'boundary',
        rows: bound({ kind: 'thingList', archetype: 'Field' }, [{ id: 'field', name: 'Field', boundary: border(0.001) }]),
      }],
      lines: [{
        label: 'Channel', colour: '#64748b', lineKey: 'line', widthKey: 'width',
        rows: bound({ kind: 'thingList', archetype: 'Channel' }, [
          { id: 'channel', name: 'Channel', width: 30, line: line([54.999, 25], [55.001, 25]) },
          { id: 'without length', name: 'Channel', width: 30, line: line([55, 25], [55, 25]) },
        ]),
      }],
      plots: [{
        label: 'Panel', colour: '#a16207', latitudeKey: 'latitude', longitudeKey: 'longitude', widthKey: 'width', depthKey: 'depth', bearingKey: 'bearing',
        rows: bound({ kind: 'thingList', archetype: 'Panel' }, [panel, { ...panel, id: 'second', longitude: 55.001 }]),
      }],
    });

    expect(layerFeatures.map(({ colour }) => colour)).toEqual(['#78716c', '#94a3b8', '#64748b', '#a16207', '#a16207']);
    expect(layerFeatures.map(({ solidAcrossMetres }) => solidAcrossMetres)).toEqual([undefined, undefined, undefined, 10, 10]);
    const metresFromSouthToNorth = layerFeatures.slice(2, 4).map(({ geometry }) => {
      const latitudes = (geometry as Polygon).coordinates[0].map(([, latitude]) => latitude);
      return (Math.max(...latitudes) - Math.min(...latitudes)) * METRES_PER_DEGREE_OF_LATITUDE;
    });
    expect(metresFromSouthToNorth[0]).toBeCloseTo(30, 1);
    expect(metresFromSouthToNorth[1]).toBeCloseTo(20, 1);
    expect(screen.getAllByRole('listitem').map((entry) => entry.textContent)).toEqual(['Built land', 'Field', 'Channel', 'Panel']);
    expect(layerFeatures.map(({ name }) => name)).toEqual(['Built land', 'Field', 'Channel', 'Panel', 'Panel']);
    const swatches = screen.getAllByRole('listitem').map((entry) => entry.querySelector('i')!);
    expect(swatches.map((swatch) => swatch.classList.contains('border-white'))).toEqual([false, false, false, true]);
    expect(swatches[3].style.background).toBe('rgb(161, 98, 7)');
  });

  it.each([
    ['takes the focus', fireEvent.focus, fireEvent.blur],
    ['is pointed at', fireEvent.mouseEnter, fireEvent.mouseLeave],
    ['is pressed', fireEvent.click, fireEvent.blur],
  ])('marks the shapes of a legend entry and fades the other plots while it %s', async (_, start, end) => {
    await drawnMap({
      ...holding(border(0.005), null),
      plots: ['Panel', 'Pump'].map((label) => ({
        label, colour: '#a16207', latitudeKey: 'latitude', longitudeKey: 'longitude', widthKey: 'width', depthKey: 'depth', bearingKey: 'bearing',
        rows: bound({ kind: 'thingList', archetype: label }, [{ id: label, name: label, latitude: 25, longitude: 55, width: 20, depth: 10, bearing: 0 }]),
      })),
    });
    const named = (has: (feature: DrawnLayerFeature) => boolean | undefined) =>
      (maps[maps.length - 1] as MapDrawn).layerFeatures.filter(has).map(({ name }) => name);
    const marked = () => named(({ highlighted }) => highlighted);
    const faded = () => named((feature) => feature.faded);
    const pressed = () => screen.getAllByRole('button', { pressed: true }).map((entry) => entry.textContent);
    expect([marked(), faded()]).toEqual([[], []]);
    expect(screen.queryAllByRole('button', { pressed: true })).toEqual([]);

    start(screen.getByRole('button', { name: 'Pump' }));
    expect([marked(), faded(), pressed()]).toEqual([['Pump'], ['Panel'], ['Pump']]);
    end(screen.getByRole('button', { name: 'Pump' }));

    start(screen.getByRole('button', { name: 'Built land' }));
    expect([marked(), faded(), pressed()]).toEqual([['Built land'], ['Panel', 'Pump'], ['Built land']]);
    end(screen.getByRole('button', { name: 'Built land' }));

    expect([marked(), faded()]).toEqual([[], []]);
    expect(screen.queryAllByRole('button', { pressed: true })).toEqual([]);
  });

  it('gives the focus only to a legend entry that has shapes to mark', async () => {
    await drawnMap(holding(border(0.005)));

    expect(screen.getAllByRole('button').map((entry) => entry.textContent)).toEqual(['Built land']);
  });

  it('leaves the hole of an outline free', async () => {
    const [outer] = border(0.004).coordinates;
    const [hole] = border(0.002).coordinates;
    const { layerFeatures } = await drawnMap({
      ...holding(border(0.005), null),
      circles: [],
      outlines: [{
        label: 'Ring', colour: '#c2410c', shapeKey: 'ring',
        rows: bound({ kind: 'thingList', archetype: 'Ring' }, [{ id: 'ring', name: 'Ring', ring: { type: 'Polygon', coordinates: [outer, hole] } }]),
      }],
    });

    const [drawnOuter, drawnHole] = (layerFeatures[0].geometry as Polygon).coordinates;
    expect(drawnOuter).toEqual(expect.arrayContaining(outer));
    expect(drawnHole).toEqual(expect.arrayContaining(hole));
  });

  describe('whose shapes and places are in groups', () => {
    const grouped = (labels = { land: 'Land', water: 'Water' }): PlacesMapWidget => {
      const { circles, places, ...rest } = holding(border(0.005), null);
      return {
        ...rest,
        groups: [{ key: 'land', label: labels.land }, { key: 'water', label: labels.water, startsOff: true }, { key: 'empty', label: 'Empty' }],
        circles: circles!.map((circle) => ({ ...circle, group: 'land' })),
        places: [
          ...places!.map((place) => ({ ...place, group: 'water' })),
          {
            label: 'Entrance', colour: '#0f172a', latitudeKey: 'latitude', longitudeKey: 'longitude', numberKey: 'number', markedAsEntrances: true,
            rows: bound({ kind: 'thingList', archetype: 'Entrance' }, [{ id: 'entrance', name: 'Entrance', latitude: 24.995, longitude: 55, number: 1 }]),
          },
        ],
      };
    };
    const latest = () => maps[maps.length - 1] as MapDrawn;
    const drawnNow = () => [
      ...latest().layerFeatures.map(({ name }) => name),
      ...latest().markers.map(({ element }) => element.getAttribute('aria-label')),
    ];
    const listed = () => screen.getAllByRole('listitem').map((entry) => entry.textContent);
    const switchNamed = (name: string) => screen.getByRole('switch', { name });

    beforeEach(() => localStorage.clear());

    it('opens without the groups that start off, and offers a switch for each group that has something to draw', async () => {
      await drawnMap(grouped());

      expect(drawnNow()).toEqual(['Built land', 'Entrance 1']);
      expect(listed()).toEqual(['Entrance', 'Built land']);
      expect(screen.getAllByRole('switch').map((entry) => [entry.closest('label')!.textContent, (entry as HTMLInputElement).checked]))
        .toEqual([['Land', true], ['Water', false]]);
    });

    it('draws a group and names its kinds while its switch is on', async () => {
      await drawnMap(grouped());

      fireEvent.click(switchNamed('Water'));
      expect(drawnNow()).toEqual(['Built land', 'Reservoir 1', 'Reservoir 2', 'Entrance 1']);
      expect(listed()).toEqual(['Entrance', 'Built land', 'Reservoir']);

      fireEvent.click(switchNamed('Land'));
      expect(drawnNow()).toEqual(['Reservoir 1', 'Reservoir 2', 'Entrance 1']);
      expect(listed()).toEqual(['Entrance', 'Reservoir']);
    });

    it('keeps the focus on the switch a person used', async () => {
      await drawnMap(grouped());
      const water = switchNamed('Water');
      water.focus();

      fireEvent.click(water);

      expect(switchNamed('Water')).toHaveFocus();
    });

    it('opens again as a person left it, in another language too', async () => {
      await drawnMap(grouped());
      fireEvent.click(switchNamed('Water'));
      fireEvent.click(switchNamed('Land'));
      cleanup();

      await drawnMap(grouped({ land: 'Grond', water: 'Wasser' }));

      expect(drawnNow()).toEqual(['Reservoir 1', 'Reservoir 2', 'Entrance 1']);
    });

    it('draws what names a group the map does not list', async () => {
      const widget = grouped();
      await drawnMap({ ...widget, circles: widget.circles!.map((circle) => ({ ...circle, group: 'unlisted' })) });

      expect(drawnNow()).toEqual(['Built land', 'Entrance 1']);
      expect(listed()).toEqual(['Built land', 'Entrance']);
    });

    it('lets a person mark and drag the entrances with every group off', async () => {
      const change = vi.fn<ChangeEntrance>().mockResolvedValue({ number: 1, latitude: 24.995, longitude: 55.001 });
      render(
        <EntranceChangesProvider value={change}>
          <PlacesMap widget={grouped()} context={{} as ResolveContext} />
        </EntranceChangesProvider>,
      );
      await screen.findByTestId('map');
      fireEvent.click(switchNamed('Land'));

      expect(drawnNow()).toEqual(['Entrance 1']);
      expect(latest().markers[0].onDragged).toBeDefined();
      expect(screen.getByRole('button', { name: 'Remove Entrance 1' })).toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Mark on the map: Entrance' }));
      await act(async () => latest().onPositionPick!({ latitude: 24.995, longitude: 55.001 }));

      expect(change).toHaveBeenCalledExactlyOnceWith({ latitude: 24.995, longitude: 55.001 });
    });
  });

  describe('whose places a person marks as entrances', () => {
    const change = vi.fn<ChangeEntrance>();
    const entrances = (...numbers: number[]): PlacesMapWidget => ({
      ...holding(border(0.005), null),
      circles: [],
      places: [
        ...holding(border(0.005)).places!,
        {
          label: 'Entrance', colour: '#0f172a', latitudeKey: 'latitude', longitudeKey: 'longitude', numberKey: 'number', markedAsEntrances: true,
          rows: bound({ kind: 'thingList', archetype: 'Entrance' },
            numbers.map((number) => ({ id: `entrance-${number}`, name: 'Entrance', latitude: 24.995, longitude: 55, number }))),
        },
      ],
    });
    const drawEditable = async (widget: PlacesMapWidget) => {
      render(
        <EntranceChangesProvider value={change}>
          <PlacesMap widget={widget} context={{} as ResolveContext} />
        </EntranceChangesProvider>,
      );
      await screen.findByTestId('map');
    };
    const latestMap = () => maps[maps.length - 1] as MapDrawn;
    const markButton = () => screen.getByRole('button', { name: 'Mark on the map: Entrance' });
    const markAt = (latitude: number, longitude: number) => act(async () => latestMap().onPositionPick!({ latitude, longitude }));
    const markerNamed = (name: string) => latestMap().markers.find(({ element }) => element.getAttribute('aria-label') === name)!;

    beforeEach(() => {
      change.mockReset();
    });

    it('offers nothing on a page that takes no edits', async () => {
      await drawnMap(entrances(1));

      expect(screen.queryAllByRole('button')).toHaveLength(0);
      expect(markerNamed('Entrance 1').onDragged).toBeUndefined();
    });

    it('offers nothing where the page names no entrances', async () => {
      await drawEditable(holding(border(0.005)));

      expect(screen.getAllByRole('button').map((button) => button.textContent)).toEqual(['Built land']);
      expect(latestMap().markers.some(({ onDragged }) => onDragged)).toBe(false);
    });

    it('takes a press on the map only while marking is on', async () => {
      await drawEditable(entrances());
      expect(latestMap().onPositionPick).toBeUndefined();

      fireEvent.click(markButton());
      expect(markButton()).toHaveAttribute('aria-pressed', 'true');
      expect(latestMap().onPositionPick).toBeDefined();
      expect(latestMap().pickAtMiddleLabel).toBe('Mark at the middle of the map');

      fireEvent.click(markButton());
      expect(latestMap().onPositionPick).toBeUndefined();
    });

    it('marks an entrance where the map is pressed, and says which one it became', async () => {
      change.mockResolvedValue({ number: 2, latitude: 24.995, longitude: 55.001 });
      await drawEditable(entrances(1));
      fireEvent.click(markButton());

      await markAt(24.996, 55.001);

      expect(change).toHaveBeenCalledExactlyOnceWith({ latitude: 24.996, longitude: 55.001 });
      expect(screen.getByRole('status')).toHaveTextContent('Entrance 2 is marked on the border.');
    });

    it('moves an entrance that is dragged, and only an entrance', async () => {
      change.mockResolvedValue({ number: 1, latitude: 24.995, longitude: 55.002 });
      await drawEditable(entrances(1));
      expect(markerNamed('Reservoir 1').onDragged).toBeUndefined();

      await act(async () => markerNamed('Entrance 1').onDragged!({ latitude: 24.994, longitude: 55.002 }));

      expect(change).toHaveBeenCalledExactlyOnceWith({ number: 1, latitude: 24.994, longitude: 55.002 });
      expect(screen.getByRole('status')).toHaveTextContent('Entrance 1 is marked on the border.');
    });

    it('lets no entrance be dragged while marking is on', async () => {
      await drawEditable(entrances(1));

      fireEvent.click(markButton());

      expect(markerNamed('Entrance 1').onDragged).toBeUndefined();
    });

    it('removes the entrance its button names, says so, and moves the focus to the button that marks', async () => {
      change.mockResolvedValue(null);
      await drawEditable(entrances(1, 2));

      await act(async () => fireEvent.click(screen.getByRole('button', { name: 'Remove Entrance 2' })));

      expect(change).toHaveBeenCalledExactlyOnceWith({ number: 2, remove: true });
      expect(screen.getByRole('status')).toHaveTextContent('Entrance 2 is removed.');
      expect(markButton()).toHaveFocus();
    });

    it('says why a change was refused, and leaves the focus where it was', async () => {
      change.mockRejectedValue(new Error('A village has at most 20 entrances.'));
      await drawEditable(entrances(1));
      const removeButton = screen.getByRole('button', { name: 'Remove Entrance 1' });
      removeButton.focus();

      await act(async () => fireEvent.click(removeButton));

      expect(screen.getByRole('alert')).toHaveTextContent('A village has at most 20 entrances.');
      expect(screen.getByRole('status')).toBeEmptyDOMElement();
      expect(removeButton).toHaveFocus();
    });

    it('sends one change at a time, and says so until it is answered', async () => {
      let answer: (entrance: MarkedEntrance) => void = () => {};
      change.mockReturnValue(new Promise((resolve) => { answer = resolve; }));
      await drawEditable(entrances(1));
      const removeButton = screen.getByRole('button', { name: 'Remove Entrance 1' });
      fireEvent.click(markButton());

      await markAt(24.996, 55.001);
      await markAt(24.996, 55.002);
      await act(async () => fireEvent.click(removeButton));

      expect(change).toHaveBeenCalledTimes(1);
      expect(screen.getByRole('status')).toHaveTextContent('The change is being sent. Make the next one after it.');
      expect(removeButton).toHaveAttribute('aria-disabled', 'true');

      await act(async () => answer({ number: 2, latitude: 24.995, longitude: 55.001 }));

      expect(screen.getByRole('status')).toHaveTextContent('Entrance 2 is marked on the border.');
      expect(removeButton).toHaveAttribute('aria-disabled', 'false');
    });

    it('lets no entrance be dragged while a change is sent', async () => {
      change.mockReturnValue(new Promise(() => {}));
      await drawEditable(entrances(1, 2));

      await act(async () => markerNamed('Entrance 1').onDragged!({ latitude: 24.994, longitude: 55.002 }));

      expect(markerNamed('Entrance 1').onDragged).toBeUndefined();
      expect(markerNamed('Entrance 2').onDragged).toBeUndefined();
    });

    describe('with a mobility hub that is switched on and off', () => {
      const withHubs = (...hubs: (number | null)[]): PlacesMapWidget => {
        const widget = entrances();
        const rows = bound({ kind: 'thingList', archetype: 'Entrance' },
          hubs.map((hub, at) => ({ id: `entrance-${at + 1}`, name: 'Entrance', latitude: 24.995, longitude: 55, number: at + 1, hubs: hub })));
        return {
          ...widget,
          places: widget.places!.map((entry) => (entry.markedAsEntrances ? { ...entry, rows, mobilityHubKey: 'hubs', mobilityHubLabel: 'Mobility hub here' } : entry)),
        };
      };
      const hubAt = (number: number) => screen.getByRole('switch', { name: `Mobility hub here: Entrance ${number}` });

      it('shows a switch for each entrance, on where the model holds a hub', async () => {
        await drawEditable(withHubs(1, 0));

        expect(hubAt(1)).toBeChecked();
        expect(hubAt(2)).not.toBeChecked();
      });

      it.each([[1, false], [0, true]])('asks for the other answer by the number of the entrance alone, where %d is held', async (held, asked) => {
        change.mockResolvedValue({ number: 1, latitude: 24.995, longitude: 55 });
        await drawEditable(withHubs(held));

        await act(async () => fireEvent.click(hubAt(1)));

        expect(change).toHaveBeenCalledExactlyOnceWith({ number: 1, mobilityHub: asked });
        expect(screen.getByRole('status')).toHaveTextContent('Entrance 1 is changed.');
      });

      it('shows what the model holds until the change is answered, and takes no other one', async () => {
        change.mockReturnValue(new Promise(() => {}));
        await drawEditable(withHubs(1));

        await act(async () => fireEvent.click(hubAt(1)));
        await act(async () => fireEvent.click(hubAt(1)));

        expect(change).toHaveBeenCalledTimes(1);
        expect(hubAt(1)).toBeChecked();
        expect(hubAt(1)).toHaveAttribute('aria-disabled', 'true');
      });

      it.each<[string, () => PlacesMapWidget]>([
        ['the model holds no answer', () => withHubs(null)],
        ['the page names no column for it', () => entrances(1)],
      ])('offers no switch where %s', async (_, widget) => {
        await drawEditable(widget());

        expect(screen.getByRole('button', { name: 'Remove Entrance 1' })).toBeInTheDocument();
        expect(screen.queryByRole('switch')).toBeNull();
      });

      it('offers no switch on a page that takes no edits', async () => {
        await drawnMap(withHubs(1));

        expect(screen.queryByRole('switch')).toBeNull();
      });
    });
  });

  describe('whose zones a person draws', () => {
    const change = vi.fn<ChangeZone>();
    const ring = [[54.999, 24.999], [55.001, 24.999], [55.001, 25.001], [54.999, 24.999]];
    const zoned = (drawn: readonly object[] = [{ id: 'zone-1', name: 'Zone 1', geometry: { type: 'Polygon', coordinates: [ring] }, kind: 'planning', excluded: 'homes', stated: '' }]): PlacesMapWidget => ({
      ...holding(border(0.005), null),
      circles: [],
      zones: {
        label: 'Planning zone', colour: '#c2557a', shapeKey: 'geometry', layerKindKey: 'kind', layerKind: 'planning',
        rows: bound({ kind: 'thingList', archetype: 'Layer' }, drawn),
        usesNotAllowedKey: 'excluded', sourceKey: 'stated', wordingKey: 'wording',
        uses: bound({ kind: 'thingList', archetype: 'Use' }, [
          { id: 'homes', name: 'Homes', wording: '{"en": "Homes"}' }, { id: 'parks', name: 'Parks', wording: '{"en": "Parks"}' },
        ]),
        limitsStated: bound({ kind: 'thingList', archetype: 'Limit' }, [
          { id: 'limit-1', name: 'Limit', zone: 'zone-1', limited: 'height', figure: 12, limitSource: 'Plan 7' },
        ]),
        zoneKey: 'zone', limitKey: 'limited', figureKey: 'figure', limitSourceKey: 'limitSource',
        limits: [{ codeLimit: 'height', label: 'Greatest height', unit: 'm' }, { codeLimit: 'levels', label: 'Most levels' }],
      },
    });
    const drawEditable = async (widget = zoned()) => {
      render(
        <ZoneChangesProvider value={change}>
          <PlacesMap widget={widget} context={{} as ResolveContext} />
        </ZoneChangesProvider>,
      );
      await screen.findByTestId('map');
      openTheZones();
    };
    const openTheZones = () => document.querySelectorAll('details').forEach((zone) => { zone.open = true; });
    const latestMap = () => maps[maps.length - 1] as MapDrawn;
    const press = (name: string) => act(async () => fireEvent.click(screen.getByRole('button', { name })));
    const placeAt = (latitude: number, longitude: number) => act(async () => latestMap().onPositionPick!({ latitude, longitude }));
    const inTheColourOfZones = () => latestMap().layerFeatures.filter(({ colour }) => colour === '#c2557a');
    const cornerMarkers = () => latestMap().markers.filter(({ element }) => /^\d+$/.test(element.getAttribute('aria-label') ?? ''));

    beforeEach(() => {
      change.mockReset().mockResolvedValue('zone-1');
    });

    it('draws each part of a zone in its colour under its name, and names the zones in the legend', async () => {
      const parts = { type: 'MultiPolygon', coordinates: [[ring], [ring.map(([longitude, latitude]) => [longitude + 0.003, latitude])]] };
      await drawEditable(zoned([{ id: 'zone-1', name: 'Zone 1', geometry: parts, kind: 'planning', excluded: '', stated: '' }]));

      expect(inTheColourOfZones().map(({ name }) => name)).toEqual(['Zone 1', 'Zone 1']);
      expect(screen.getAllByRole('listitem').map((entry) => entry.textContent)).toContain('Planning zone');
    });

    it('says what a zone rules out and limits, and offers no change, on a page that takes no edits', async () => {
      await drawnMap(zoned());

      expect(screen.queryByRole('button', { name: 'Draw a zone' })).toBeNull();
      expect(screen.queryByRole('form')).toBeNull();
      expect(screen.getByText('Homes')).toBeInTheDocument();
      expect(screen.getByText('12 m (Plan 7)')).toBeInTheDocument();
      expect(screen.getAllByText('not known')).toHaveLength(2);
    });

    it('stores the corners a person places, one at a time', async () => {
      await drawEditable();
      await press('Draw a zone');

      await placeAt(24.999, 54.999);
      expect(inTheColourOfZones()).toHaveLength(1);
      await placeAt(24.999, 55.001);
      expect(inTheColourOfZones()[1].geometry.type).toBe('LineString');
      await placeAt(25.001, 55.001);
      expect(inTheColourOfZones()[1].geometry.type).toBe('Polygon');
      expect(cornerMarkers()).toHaveLength(3);

      await press('Finish the zone');

      expect(change).toHaveBeenCalledExactlyOnceWith({
        corners: [{ latitude: 24.999, longitude: 54.999 }, { latitude: 24.999, longitude: 55.001 }, { latitude: 25.001, longitude: 55.001 }],
      });
      expect(latestMap().onPositionPick).toBeUndefined();
      expect(cornerMarkers()).toHaveLength(0);
      expect(screen.getByRole('status')).toHaveTextContent('The zone is stored.');
      expect(screen.getByRole('button', { name: 'Draw a zone' })).toHaveFocus();
    });

    it('takes the last corner back, and drops them all when the person stops', async () => {
      await drawEditable();
      await press('Draw a zone');
      await placeAt(24.999, 54.999);
      await placeAt(24.999, 55.001);

      await press('Undo corner');
      expect(cornerMarkers()).toHaveLength(1);

      await press('Stop drawing');
      expect(cornerMarkers()).toHaveLength(0);
      expect(change).not.toHaveBeenCalled();
    });

    it('sends no zone that encloses no land, and keeps its corners', async () => {
      await drawEditable();
      await press('Draw a zone');
      await placeAt(24.999, 54.999);
      await placeAt(24.999, 55.001);

      await press('Finish the zone');

      expect(change).not.toHaveBeenCalled();
      expect(screen.getByRole('alert')).toBeInTheDocument();
      expect(cornerMarkers()).toHaveLength(2);
    });

    it('takes no corner that makes the sides cross', async () => {
      await drawEditable();
      await press('Draw a zone');
      await placeAt(24.999, 54.999);
      await placeAt(25.001, 55.001);
      await placeAt(25.001, 54.999);
      await placeAt(24.999, 55.001);

      expect(cornerMarkers()).toHaveLength(3);
      expect(screen.getByRole('alert')).toBeInTheDocument();
    });

    it('keeps the corners of a zone that was refused, and says why', async () => {
      change.mockRejectedValue(refusalIn({ code: 'zoneOutsideTheSite' }, 400));
      await drawEditable();
      await press('Draw a zone');
      await placeAt(24.999, 54.999);
      await placeAt(24.999, 55.001);
      await placeAt(25.001, 55.001);

      await press('Finish the zone');

      expect(cornerMarkers()).toHaveLength(3);
      expect(screen.getByRole('alert')).toHaveTextContent(i18n.t('refusal.zoneOutsideTheSite'));
    });

    it('sends only what a person changed about a zone', async () => {
      await drawEditable();
      expect(screen.getByRole('checkbox', { name: 'Homes' })).not.toBeChecked();
      expect(screen.getByRole('checkbox', { name: 'Parks' })).toBeChecked();

      fireEvent.click(screen.getByRole('checkbox', { name: 'Parks' }));
      fireEvent.change(screen.getByRole('spinbutton', { name: 'Most levels' }), { target: { value: '3' } });
      await press('Save');

      expect(change).toHaveBeenCalledExactlyOnceWith({
        id: 'zone-1', usesNotAllowed: ['homes', 'parks'], limits: [{ limit: 'levels', figure: 3, source: '' }],
      });
      expect(screen.getByRole('status')).toHaveTextContent('Zone 1 is changed.');
    });

    it('withdraws a limit whose figure is emptied', async () => {
      await drawEditable();

      fireEvent.change(screen.getByRole('spinbutton', { name: 'Greatest height' }), { target: { value: '' } });
      await press('Save');

      expect(change).toHaveBeenCalledExactlyOnceWith({ id: 'zone-1', limits: [{ limit: 'height' }] });
    });

    it('sends nothing where nothing was changed', async () => {
      await drawEditable();

      await press('Save');

      expect(change).not.toHaveBeenCalled();
    });

    it('keeps what a person typed while the model changes', async () => {
      const drawn = (widget: PlacesMapWidget) => (
        <ZoneChangesProvider value={change}><PlacesMap widget={widget} context={{} as ResolveContext} /></ZoneChangesProvider>
      );
      const { rerender } = render(drawn(zoned()));
      await screen.findByTestId('map');
      openTheZones();
      fireEvent.change(screen.getByRole('spinbutton', { name: 'Most levels' }), { target: { value: '3' } });

      rerender(drawn(zoned([
        { id: 'zone-1', name: 'Zone 1', geometry: { type: 'Polygon', coordinates: [ring] }, kind: 'planning', excluded: '', stated: 'Plan 9' },
      ])));

      expect(screen.getByRole('spinbutton', { name: 'Most levels' })).toHaveValue(3);
      expect(screen.getByRole('checkbox', { name: 'Homes' })).toBeChecked();
    });

    it('removes the zone its button names', async () => {
      change.mockResolvedValue(null);
      await drawEditable();

      await press('Remove Zone 1');

      expect(change).toHaveBeenCalledExactlyOnceWith({ id: 'zone-1', remove: true });
      expect(screen.getByRole('status')).toHaveTextContent('Zone 1 is removed.');
    });

    it('sends one change at a time', async () => {
      change.mockReturnValue(new Promise(() => {}));
      await drawEditable();

      await press('Remove Zone 1');
      await press('Remove Zone 1');

      expect(change).toHaveBeenCalledTimes(1);
      expect(screen.getByRole('status')).toHaveTextContent('The change is being sent.');
    });

    it('places a corner and marks no entrance while a zone is drawn', async () => {
      const changeEntrance = vi.fn<ChangeEntrance>();
      const widget = zoned();
      widget.places![0] = { ...widget.places![0], markedAsEntrances: true };
      render(
        <EntranceChangesProvider value={changeEntrance}>
          <ZoneChangesProvider value={change}><PlacesMap widget={widget} context={{} as ResolveContext} /></ZoneChangesProvider>
        </EntranceChangesProvider>,
      );
      await screen.findByTestId('map');
      await press('Mark on the map: Reservoir');

      await press('Draw a zone');
      await placeAt(24.999, 54.999);

      expect(changeEntrance).not.toHaveBeenCalled();
      expect(cornerMarkers()).toHaveLength(1);
      expect(latestMap().markers.some(({ onDragged }) => onDragged)).toBe(false);
      expect(screen.queryByRole('button', { name: 'Mark on the map: Reservoir' })).toBeNull();
    });
  });

  it('says that there is no border, and draws no map, where the model holds none', () => {
    draw(holding(null));

    expect(screen.getByText('The border of the site is not known, so there is no map.')).toBeInTheDocument();
    expect(screen.queryByTestId('map')).toBeNull();
  });
});
