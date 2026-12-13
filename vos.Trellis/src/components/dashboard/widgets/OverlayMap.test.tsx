import { describe, it, expect, vi, beforeAll, beforeEach, afterEach } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import type { Binding, BindingResult, OverlayMapWidget, OverlaySentence, ResolveContext, Widget } from '@tendril-ui/tendril';

import i18n from '../../../i18n';
import { values } from '../../../testBindingValues';
import type { BasemapSource } from '../../../types/basemap';
import { BulletinMonth } from './bulletinMonth';
import { MapSources } from './mapSources';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

vi.mock('../../map/MapView', () => ({
  MapView: ({ latitude, longitude }: { latitude: number; longitude: number }) =>
    <div data-testid="map" data-latitude={latitude} data-longitude={longitude} />,
}));

const { OverlayMap } = await import('./OverlayMap');

const WIDTH = 200;
const HEIGHT = 100;

let painted: string[] = [];
let frames: FrameRequestCallback[] = [];

/** jsdom draws nothing, so the pen records its calls; an animation frame runs only when a test runs it. */
beforeEach(() => {
  painted = [];
  frames = [];
  Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', {
    configurable: true,
    value: () => new Proxy({}, {
      get: (_, name) => (...values: unknown[]) => painted.push(`${String(name)}(${values.join(',')})`),
      set: (_, name, value) => {
        painted.push(`${String(name)}=${value}`);
        return true;
      },
    }),
  });
  Object.defineProperty(HTMLCanvasElement.prototype, 'clientWidth', { configurable: true, get: () => WIDTH });
  Object.defineProperty(HTMLCanvasElement.prototype, 'clientHeight', { configurable: true, get: () => HEIGHT });
  vi.stubGlobal('requestAnimationFrame', (draw: FrameRequestCallback) => frames.push(draw));
  vi.stubGlobal('cancelAnimationFrame', () => undefined);
  vi.stubGlobal('devicePixelRatio', 2);
});

afterEach(() => vi.unstubAllGlobals());

beforeAll(() => i18n.changeLanguage('en'));

function runFrames() {
  const waiting = frames;
  frames = [];
  waiting.forEach((draw) => draw(1000));
}

const clears = () => painted.filter((call) => call.startsWith('clearRect')).length;

function bound(binding: Binding, result: unknown): Binding {
  values.set(JSON.stringify(binding), result as BindingResult);
  return binding;
}

const byMonth = (property: string, figures: Record<string, number>) =>
  bound({ kind: 'history', property, steps: [{ fold: 'monthOfYear', function: 'Average' }] }, Object.entries(figures).map(([key, value]) => ({ key, value })));

const outline = (ring: [number, number][]) => bound({ kind: 'property', thing: '$scope', property: 'boundary' }, { type: 'Polygon', coordinates: [ring] });

const plain: OverlayMapWidget = { type: 'overlayMap' };
const source = { id: 'streets', name: 'Streets', attribution: '' } as unknown as BasemapSource;

function draw(widget: OverlayMapWidget, { month = 2, moving = false, sentences = [] as OverlaySentence[], overlays = [] as string[], sources = [] as BasemapSource[] } = {}) {
  const page = { overlays, overlayTag: sentences } as unknown as Widget;
  return render(
    <MapSources.Provider value={sources}>
      <BulletinMonth.Provider value={{ month, showMonth: () => undefined, moving, page }}>
        <OverlayMap widget={widget} context={{} as ResolveContext} />
      </BulletinMonth.Provider>
    </MapSources.Provider>,
  );
}

async function settle() {
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0));
  });
}

describe('the ground of the overlay map', () => {
  it('draws the border on a plain ground, kept square and inset by a tenth, when the model declares no map source', () => {
    const { container } = draw({ ...plain, outline: outline([[0, 0], [0.002, 0], [0.002, 0.001], [0, 0.001], [0, 0]]) });

    const corners = container.querySelector('polygon')!.getAttribute('points')!.split(' ').map((corner) => corner.split(',').map(Number));
    [[10, 50], [90, 50], [90, 10], [10, 10], [10, 50]].forEach(([across, down], at) => {
      expect(corners[at][0]).toBeCloseTo(across, 6);
      expect(corners[at][1]).toBeCloseTo(down, 6);
    });
    expect(screen.queryByTestId('map')).toBeNull();
  });

  it('draws neither ground nor map for a border the model does not answer', async () => {
    const { container } = draw(plain, { sources: [source] });
    await settle();

    expect(container.querySelector('polygon')).toBeNull();
    expect(screen.queryByTestId('map')).toBeNull();
  });

  it('draws a border whose points all stand in one place at the inset corner of the ground', () => {
    const { container } = draw({ ...plain, outline: outline([[1, 1], [1, 1], [1, 1], [1, 1]]) });

    expect(container.querySelector('polygon')!.getAttribute('points')).toBe('10,10 10,10 10,10 10,10');
  });

  it('draws the map centred on the border\'s points when the model declares a map source', async () => {
    draw({ ...plain, outline: outline([[10, 50], [12, 50], [11, 53], [10, 50]]) }, { sources: [source] });

    const map = await screen.findByTestId('map');
    expect(map).toHaveAttribute('data-latitude', '50.75');
    expect(map).toHaveAttribute('data-longitude', '10.75');
  });
});

describe('the tag of the overlay map', () => {
  const inMonth: OverlaySentence = { wordingKey: 'In {month}', figures: [] };

  it('names the month shown by the model\'s own words', () => {
    const words = bound({ kind: 'thingList', archetype: 'MonthOfTheYear' }, [{ order: 2, wording: JSON.stringify({ en: 'Rain month' }) }]);
    draw({ ...plain, monthWords: { rows: words, orderKey: 'order', wordingKey: 'wording' } }, { sentences: [inMonth] });

    expect(screen.getByText('In Rain month')).toBeInTheDocument();
  });

  it('names the month shown in the reader\'s language when the model names no month', () => {
    draw(plain, { sentences: [inMonth] });

    expect(screen.getByText('In February')).toBeInTheDocument();
  });

  it('leaves out a sentence naming the bearing when the model gives no bearing for the month shown', () => {
    const bearing = bound({ kind: 'thingList', archetype: 'Bearing' }, [{ month: 3, toward: 90, wording: JSON.stringify({ en: 'east' }) }]);
    const widget: OverlayMapWidget = {
      ...plain,
      bearingLines: { speed: byMonth('speed', { '3': 9 }), bearing: { rows: bearing, monthKey: 'month', bearingKey: 'toward', wordingKey: 'wording' }, straightAt: 30 },
    };
    draw(widget, { sentences: [inMonth, { wordingKey: 'From the {bearing}', figures: [] }] });

    expect(screen.getByText('In February')).toBeInTheDocument();
    expect(screen.queryByText(/From the/)).toBeNull();
  });

  it('reads each sentence\'s own figures in turn and names the bearing of the month shown', () => {
    const bearing = bound({ kind: 'thingList', archetype: 'Bearing' }, [{ month: 2, toward: 315, wording: JSON.stringify({ en: 'north-west' }) }]);
    const widget: OverlayMapWidget = {
      ...plain,
      bearingLines: { speed: byMonth('speed', { '2': 9 }), bearing: { rows: bearing, monthKey: 'month', bearingKey: 'toward', wordingKey: 'wording' }, straightAt: 30 },
    };
    const sentences: OverlaySentence[] = [
      { wordingKey: '{amount} · {days} days', figures: [{ key: 'amount', value: byMonth('amount', { '2': 41 }), format: 'integer' }, { key: 'days', value: byMonth('days', { '2': 6 }), format: 'integer' }] },
      { wordingKey: '{wind} from the {bearing}', figures: [{ key: 'wind', value: byMonth('wind', { '2': 14 }), format: 'integer' }] },
    ];
    draw(widget, { sentences });

    expect(screen.getByText('41 · 6 days')).toBeInTheDocument();
    expect(screen.getByText('14 from the north-west')).toBeInTheDocument();
  });
});

describe('the canvas of the overlay map', () => {
  it('paints the drawings the page lists for the month shown', () => {
    draw({ ...plain, classTint: { value: byMonth('tint', { '1': 20, '2': 30 }), classes: [{ label: 'Any', colour: '#111111' }] } }, { overlays: ['classTint'] });
    runFrames();

    expect(painted).toContain(`fillRect(0,0,${WIDTH},${HEIGHT})`);
  });

  it('draws a still page once, at the screen\'s pixel ratio', () => {
    const { container } = draw(plain);
    runFrames();

    const canvas = container.querySelector('canvas')!;
    expect([canvas.width, canvas.height]).toEqual([2 * WIDTH, 2 * HEIGHT]);
    expect(painted).toContain('setTransform(2,0,0,2,0,0)');
    expect(frames).toHaveLength(0);
  });

  it('takes a screen that gives no pixel ratio as one pixel to a point', () => {
    vi.stubGlobal('devicePixelRatio', 0);
    const { container } = draw(plain);
    runFrames();

    expect(container.querySelector('canvas')!.width).toBe(WIDTH);
    expect(painted).toContain('setTransform(1,0,0,1,0,0)');
  });

  it('draws nothing and asks for no frame on a canvas that gives no pen', () => {
    Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', { configurable: true, value: () => null });
    draw(plain);

    expect(frames).toHaveLength(0);
  });

  it('draws a moving page frame after frame', () => {
    draw(plain, { moving: true });
    runFrames();
    runFrames();

    expect(clears()).toBe(2);
    expect(frames).toHaveLength(1);
  });

  it('draws a still page again when its canvas is resized, and leaves a moving page\'s size to its next frame', () => {
    const watched: (() => void)[] = [];
    vi.stubGlobal('ResizeObserver', class {
      constructor(resized: () => void) {
        watched.push(resized);
      }
      observe = () => undefined;
      disconnect = () => undefined;
    });

    draw(plain);
    runFrames();
    watched[0]();
    expect(clears()).toBe(2);

    draw(plain, { moving: true });
    expect(watched).toHaveLength(1);
  });
});

describe('an overlay map outside a bulletin', () => {
  it('draws its ground and paints a still, empty canvas once, with no tag', () => {
    const { container } = render(
      <MapSources.Provider value={[]}>
        <OverlayMap widget={{ ...plain, outline: outline([[0, 0], [0.002, 0], [0.002, 0.001], [0, 0]]) }} context={{} as ResolveContext} />
      </MapSources.Provider>,
    );
    runFrames();

    expect(container.querySelector('polygon')).not.toBeNull();
    expect(container.querySelector('p')).toBeNull();
    expect(clears()).toBe(1);
    expect(frames).toHaveLength(0);
  });
});
