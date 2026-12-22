import { describe, it, expect, vi } from 'vitest';
import { act, cleanup, render, screen, fireEvent, within } from '@testing-library/react';
import type { Binding, DensityGridWidget } from '@tendril-ui/tendril';
import type { BindingResult, ResolveContext } from '@tendril-ui/tendril';
import { rampColour } from './chartRamp';

import { values } from '../../../testBindingValues';
import { expectASmallPictureOf } from '../../../testSmallPicture';
import { installResizeObserverDouble } from '../../../testResizeObserver';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { DensityGrid } = await import('./DensityGrid');

const TEN_YEARS = 10 * 365 * 86_400;

function paired(fold: 'cell' | 'monthOfYear,cell', rows: { key: string; value: number }[]): Extract<Binding, { kind: 'history' }> {
  const binding: Extract<Binding, { kind: 'history' }> = {
    kind: 'history', property: 'temperature', windowSeconds: TEN_YEARS,
    steps: [{ fold, function: 'Count' }],
    bins: { width: 2 }, pairedWith: { property: 'humidity', bins: { width: 5, upTo: 100 } },
  };
  values.set(JSON.stringify(binding), rows);
  return binding;
}

const cells = paired('cell', [
  { key: '20,40', value: 10 }, { key: '22,40', value: 20 }, { key: '22,95', value: 10 },
]);

function coverageOf(unpairedSamples: number): Binding {
  const binding: Binding = { ...cells, answer: 'coverage' };
  values.set(JSON.stringify(binding), [{ samples: 40, unpairedSamples, unusableSamples: 0 }]);
  return binding;
}

function heldByTheStudy(property: string, value: unknown): Binding {
  const binding: Binding = { kind: 'value', via: [{ predicate: 'studies', direction: 'in' }], property };
  values.set(JSON.stringify(binding), value as BindingResult);
  return binding;
}

const shapeOf = (property: string, geometry: unknown) => heldByTheStudy(property, { inChartUnits: geometry });

const widget: DensityGridWidget = {
  type: 'densityGrid',
  title: 'Humidity and temperature',
  cells,
  across: { label: 'Temperature', unit: '°C' },
  up: { label: 'Relative humidity', unit: '%' },
};

function draw(drawn: DensityGridWidget = widget) {
  return render(<DensityGrid widget={drawn} context={{} as ResolveContext} />);
}

const cellAt = (container: HTMLElement, across: string, up: string) =>
  container.querySelector(`rect[data-across="${across}"][data-up="${up}"]`);

describe('the density grid', () => {
  it('draws a cell at each pair of lower bounds, as wide and as tall as each axis\'s bins', () => {
    const { container } = draw();

    const drawn = [...container.querySelectorAll('rect[data-across]')];
    expect(drawn.map((cell) => `${cell.getAttribute('data-across')},${cell.getAttribute('data-up')}`)).toEqual(['20,40', '22,40', '22,95']);
    const first = cellAt(container, '20', '40')!;
    const beside = cellAt(container, '22', '40')!;
    expect(Number(beside.getAttribute('x')) - Number(first.getAttribute('x'))).toBeCloseTo(Number(first.getAttribute('width')), 5);
  });

  it('shades each cell by its share of the hours counted, the most common darkest', () => {
    const { container } = draw();

    expect(cellAt(container, '22', '40')!.getAttribute('data-share')).toBe('0.5');
    expect(cellAt(container, '20', '40')!.getAttribute('data-share')).toBe('0.25');
    expect(cellAt(container, '22', '40')!.getAttribute('fill')).toBe(rampColour(1, 'light'));
  });

  it('shades from the dark surface\'s ramp on a dark page', () => {
    document.documentElement.classList.add('dark');
    try {
      const { container } = draw();
      expect(cellAt(container, '22', '40')!.getAttribute('fill')).toBe(rampColour(1, 'dark'));
    } finally {
      cleanup();
      document.documentElement.classList.remove('dark');
    }
  });

  it('says how many readings had no partner at their hour, and only when some had none', () => {
    draw({ ...widget, coverage: coverageOf(8) });
    expect(screen.getByText(/40 hours had both readings; 8 readings had no reading of the other at the same time/)).toBeTruthy();
  });

  it('writes no coverage note when every reading had a partner', () => {
    draw({ ...widget, coverage: coverageOf(0) });
    expect(screen.queryByText(/no reading of the other/)).toBeNull();
  });

  it('draws a polygon outline filled faintly and a line outline unfilled, in the chart\'s own units', () => {
    const zone = shapeOf('summerComfortZone', { type: 'Polygon', coordinates: [[[20, 40], [24, 40], [24, 60], [20, 60], [20, 40]]] });
    const curve = shapeOf('fiftyPercentCurve', { type: 'LineString', coordinates: [[20, 50], [24, 50]] });
    const { container } = draw({
      ...widget,
      outlines: [{ label: 'Summer comfort', colour: '#e8a33d', shape: zone }, { label: '50 %', colour: '#888888', shape: curve }],
    });

    const polygon = container.querySelector('path[data-outline="Summer comfort"]')!;
    const line = container.querySelector('path[data-outline="50 %"]')!;
    expect(polygon.getAttribute('d')).toMatch(/Z$/);
    expect(polygon.getAttribute('fill')).toBe('#e8a33d');
    expect(line.getAttribute('d')).not.toMatch(/Z$/);
    expect(line.getAttribute('fill')).toBe('none');
    expect(screen.getByText('Summer comfort')).toBeTruthy();
  });

  it('places an outline on the same scale as the cells', () => {
    const zone = shapeOf('cellSizedZone', { type: 'Polygon', coordinates: [[[20, 40], [22, 40], [22, 45], [20, 45], [20, 40]]] });
    const { container } = draw({ ...widget, outlines: [{ label: 'One cell', colour: '#000000', shape: zone }] });

    const cell = cellAt(container, '20', '40')!;
    const corner = container.querySelector('path[data-outline="One cell"]')!.getAttribute('d')!.match(/^M([\d.]+),([\d.]+)/)!;
    expect(Number(corner[1])).toBeCloseTo(Number(cell.getAttribute('x')), 1);
    expect(Number(corner[2])).toBeCloseTo(Number(cell.getAttribute('y')) + Number(cell.getAttribute('height')), 1);
  });

  it('draws nothing for an outline whose property holds no shape it can read', () => {
    const broken = shapeOf('notAShape', 'twelve');
    const { container } = draw({ ...widget, outlines: [{ label: 'Broken', colour: '#000000', shape: broken }] });

    expect(container.querySelector('path[data-outline]')).toBeNull();
  });

  it('draws nothing for a shape on the ground, whose degrees are not the chart\'s units', () => {
    const ground = heldByTheStudy('boundary', { type: 'Polygon', coordinates: [[[20, 40], [24, 40], [24, 60], [20, 40]]] });
    const { container } = draw({ ...widget, outlines: [{ label: 'Border', colour: '#000000', shape: ground }] });

    expect(container.querySelector('path[data-outline]')).toBeNull();
  });

  it('draws nothing for a line the model holds empty, and lists no name for it', () => {
    const empty = shapeOf('emptyCurve', { type: 'LineString', coordinates: [] });
    const { container } = draw({ ...widget, outlines: [{ label: 'Empty', colour: '#888888', shape: empty }] });

    expect(container.querySelector('path[data-outline]')).toBeNull();
    expect(screen.queryByText('Empty')).toBeNull();
  });

  describe('with lines that write their percentage at their end', () => {
    const line = (percent: number, ...points: [number, number][]) => ({
      percentAtEnd: percent, colour: '#8a8f98', shape: shapeOf(`curve${percent}To${points.at(-1)!.join('x')}`, { type: 'LineString', coordinates: points }),
    });
    const drawnText = (container: HTMLElement, words: string) =>
      [...container.querySelectorAll('svg text')].find((label) => label.textContent === words)!;
    const at = (label: Element) => ({ x: Number(label.getAttribute('x')), y: Number(label.getAttribute('y')) });
    const endOf = (container: HTMLElement, words: string) => {
      const [x, y] = container.querySelector(`path[data-outline="${words}"]`)!.getAttribute('d')!.split('L').at(-1)!.split(',').map(Number);
      return { x, y };
    };

    it('writes each percentage beside the end of its own line, thinner than a zone, and not in the list under the chart', () => {
      const zone = shapeOf('zoneBesideCurves', { type: 'Polygon', coordinates: [[[20, 40], [24, 40], [24, 60], [20, 40]]] });
      const { container } = draw({
        ...widget,
        outlines: [line(50, [20, 30], [24, 50]), line(100, [20, 60], [22, 100]), { label: 'Summer comfort', colour: '#e8a33d', shape: zone }],
      });

      const dry = endOf(container, '50%');
      const damp = endOf(container, '100%');
      expect(at(drawnText(container, '50%')).x).toBeGreaterThan(dry.x);
      expect(Math.abs(at(drawnText(container, '50%')).y - dry.y)).toBeLessThan(5);
      expect(at(drawnText(container, '100%')).x).toBeCloseTo(damp.x, 1);
      expect(at(drawnText(container, '100%')).y).toBeLessThan(damp.y);
      expect(within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Summer comfort']);
      const strokeOf = (name: string) => Number(container.querySelector(`path[data-outline="${name}"]`)!.getAttribute('stroke-width'));
      expect(strokeOf('50%')).toBeLessThan(strokeOf('Summer comfort'));
    });

    it('shows no list where every outline writes its own percentage', () => {
      draw({ ...widget, outlines: [line(30, [20, 30], [24, 50])] });

      expect(screen.queryByRole('list')).toBeNull();
    });

    it('lifts percentages whose lines end close together, so none covers another, and keeps each inside the drawing', () => {
      const { container } = draw({
        ...widget,
        outlines: [line(100, [20, 60], [22, 100]), line(90, [20, 55], [22.1, 100]), line(80, [20, 50], [22.2, 100])],
      });

      const heights = ['100%', '90%', '80%'].map((words) => at(drawnText(container, words)).y);
      expect(new Set(heights).size).toBe(3);
      expect(Math.min(...heights)).toBeGreaterThan(8);
    });

    it('lifts a percentage whose words would meet its neighbour\'s with less than a gap between them', () => {
      const { container } = draw({ ...widget, outlines: [line(90, [20, 55], [22, 100]), line(100, [20, 60], [22.225, 100])] });

      expect(at(drawnText(container, '90%')).y).not.toBe(at(drawnText(container, '100%')).y);
    });

    it('draws at the width measured for its card on a phone, so its words keep their size and stay inside', () => {
      const observer = installResizeObserverDouble();
      try {
        const { container } = draw({
          ...widget,
          outlines: [line(100, [20, 60], [22, 100]), line(90, [20, 55], [22.5, 100]), line(80, [20, 50], [23, 100]), line(70, [20, 45], [23.5, 100])],
        });
        act(() => observer.report({ width: 310 }));

        const svg = container.querySelector('svg')!;
        expect(svg.getAttribute('width')).toBe('310');
        expect(svg.getAttribute('viewBox')).toBe(`0 0 310 ${svg.getAttribute('height')}`);
        for (const words of ['100%', '90%', '80%', '70%']) {
          const label = drawnText(container, words);
          expect(label.getAttribute('font-size')).toBe('9');
          expect(at(label).x + (words.length * 6) / 2).toBeLessThanOrEqual(310);
          expect(at(label).y).toBeGreaterThan(8);
        }
      } finally {
        observer.restore();
      }
    });

    it('leaves room at the right for a percentage beside a line that ends at the edge', () => {
      const { container } = draw({ ...widget, outlines: [line(10, [20, 10], [30, 20]), line(100, [20, 60], [22, 100])] });

      const width = Number(container.querySelector('svg')!.getAttribute('width'));
      expect(at(drawnText(container, '10%')).x).toBeLessThan(width - 15);
    });

    it('writes no percentage in a small picture', () => {
      expectASmallPictureOf(<DensityGrid widget={{ ...widget, outlines: [line(70, [20, 60], [22, 100])] }} context={{} as ResolveContext} />);
    });
  });

  it('draws no grid for a fold by month and says it draws one grid', () => {
    const byMonth = paired('monthOfYear,cell', [{ key: '7,22,40', value: 5 }]);
    const { container } = draw({ ...widget, cells: byMonth });

    expect(container.querySelector('rect[data-across]')).toBeNull();
    expect(screen.getByText(/draws one grid for the whole window/)).toBeTruthy();
  });

  it('names a cell\'s two ranges and its share when the pointer is over it', () => {
    const { container } = draw();

    fireEvent.mouseEnter(cellAt(container, '22', '40')!);

    expect(screen.getByRole('tooltip').textContent).toContain('22–24 °C');
    expect(screen.getByRole('tooltip').textContent).toContain('40–45 %');
    expect(screen.getByRole('tooltip').textContent).toContain('50%');
  });

  it('lists every cell with its share in the table', () => {
    draw();

    fireEvent.click(screen.getByRole('button', { name: 'Table' }));

    expect(screen.getByRole('rowheader', { name: '22–24 °C, 95–100 %' })).toBeTruthy();
  });
});

describe('DensityGrid as a small picture', () => {
  it('draws its marks with no legend, labels, tooltip or table button', () => {
    expectASmallPictureOf(<DensityGrid widget={widget} context={{} as ResolveContext} />);
  });
});
