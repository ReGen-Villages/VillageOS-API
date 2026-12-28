import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import type { Binding, GridMapWidget } from '@tendril-ui/tendril';
import type { BindingResult, ResolveContext } from '@tendril-ui/tendril';
import { rampColour } from './chartRamp';

const values = new Map<string, BindingResult>();

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBindings: (bindings: (Binding | undefined)[]) =>
    bindings.map((binding) => ({
      loading: false,
      error: false,
      value: binding ? (values.get(JSON.stringify(binding)) ?? null) : null,
    })),
}));

const { GridMap } = await import('./GridMap');

function held(property: string, value: unknown): Binding {
  const binding: Binding = { kind: 'value', property };
  values.set(JSON.stringify(binding), value as BindingResult);
  return binding;
}

const heights = held('heights', {
  originLatitude: 25.1, originLongitude: 55.3, cellSizeMetres: 30, latitudeStepDegrees: 0.001, longitudeStepDegrees: 0.001,
  rows: 2, columns: 3, values: [84, 90, null, 96, 102, 112],
});

const boundary = held('boundary', {
  type: 'Polygon', coordinates: [[[55.3, 25.1], [55.302, 25.1], [55.302, 25.101], [55.3, 25.101], [55.3, 25.1]]],
});

const widget: GridMapWidget = { type: 'gridMap', title: 'Elevation', grid: heights, outline: boundary, unit: 'm' };

function draw(drawn: GridMapWidget = widget) {
  return render(<GridMap widget={drawn} context={{} as ResolveContext} />);
}

const cellAt = (container: HTMLElement, row: number, column: number) =>
  container.querySelector(`rect[data-row="${row}"][data-column="${column}"]`);

describe('the grid map', () => {
  it('draws a cell for each known value and leaves an unknown one blank', () => {
    const { container } = draw();

    expect(container.querySelectorAll('rect[data-row]')).toHaveLength(5);
    expect(cellAt(container, 0, 2)).toBeNull();
  });

  it('places rows northward and columns eastward', () => {
    const { container } = draw();

    const southWest = cellAt(container, 0, 0)!;
    const northEast = cellAt(container, 1, 2)!;
    expect(Number(northEast.getAttribute('x'))).toBeGreaterThan(Number(southWest.getAttribute('x')));
    expect(Number(northEast.getAttribute('y'))).toBeLessThan(Number(southWest.getAttribute('y')));
  });

  it('shades from the lowest value to the highest on one hue', () => {
    const { container } = draw();

    expect(cellAt(container, 0, 0)!.getAttribute('fill')).toBe(rampColour(0, 'light'));
    expect(cellAt(container, 1, 2)!.getAttribute('fill')).toBe(rampColour(1, 'light'));
  });

  it('shades on a logarithmic scale when the widget asks for one', () => {
    const area = held('drainageArea', {
      originLatitude: 25.1, originLongitude: 55.3, cellSizeMetres: 30, latitudeStepDegrees: 0.001, longitudeStepDegrees: 0.001,
      rows: 1, columns: 3, values: [1, 100, 10_000],
    });
    const { container } = draw({ ...widget, grid: area, outline: undefined, scale: 'logarithmic' });

    expect(cellAt(container, 0, 1)!.getAttribute('fill')).toBe(rampColour(0.5, 'light'));
  });

  it('colours each cell by the first class holding its value, and names the classes in the legend', () => {
    values.set(JSON.stringify({ kind: 'const', value: 95 }), 95);
    const { container } = draw({
      ...widget,
      classes: [
        { label: 'Low', colour: '#a6d96a', to: { kind: 'const', value: 95 } },
        { label: 'High', colour: '#d7191c', from: { kind: 'const', value: 95 } },
      ],
    });

    expect(cellAt(container, 0, 0)!.getAttribute('fill')).toBe('#a6d96a');
    expect(cellAt(container, 1, 2)!.getAttribute('fill')).toBe('#d7191c');
    expect(screen.getByText('Low')).toBeTruthy();
  });

  const unanswered: Binding = { kind: 'property', thing: '$scope', property: 'neverStated' };

  it('leaves out a class whose written bound the model does not answer, from the cells and from the legend', () => {
    values.set(JSON.stringify({ kind: 'const', value: 95 }), 95);
    const { container } = draw({
      ...widget,
      classes: [
        { label: 'Low', colour: '#a6d96a', to: unanswered },
        { label: 'High', colour: '#d7191c', from: { kind: 'const', value: 95 } },
      ],
    });

    expect(cellAt(container, 0, 0)).toBeNull();
    expect(cellAt(container, 1, 2)!.getAttribute('fill')).toBe('#d7191c');
    expect(screen.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['High']);
  });

  it('paints no cell and no colour ramp where classes are written and none is answered', () => {
    const { container } = draw({ ...widget, classes: [{ label: 'Low', colour: '#a6d96a', to: unanswered }] });

    expect(container.querySelectorAll('rect[data-row]')).toHaveLength(0);
    expect(screen.queryAllByRole('listitem')).toHaveLength(0);
    expect(screen.getByRole('list')).toBeInTheDocument();
  });

  it('draws the site\'s outline dashed over the cells', () => {
    const { container } = draw();

    const outline = container.querySelector('path[data-outline]')!;
    expect(outline.getAttribute('stroke-dasharray')).toBeTruthy();
    expect(outline.getAttribute('fill')).toBe('none');
    expect(outline.getAttribute('d')).toMatch(/^M[\d.]+,[\d.]+( L[\d.]+,[\d.]+)+ Z$/);
  });

  it('draws an outline read across a relationship', () => {
    const relatedShape: Binding = { kind: 'value', via: [{ predicate: 'outlines', direction: 'in' }], property: 'boundary' };
    values.set(JSON.stringify(relatedShape), values.get(JSON.stringify(boundary)) ?? null);

    const { container } = draw({ ...widget, outline: relatedShape });

    expect(container.querySelector('path[data-outline]')).not.toBeNull();
  });

  it('draws no outline whose shape is in a chart\'s units', () => {
    const chartShape = held('summerZone', { inChartUnits: values.get(JSON.stringify(boundary)) });

    const { container } = draw({ ...widget, outline: chartShape });

    expect(container.querySelector('path[data-outline]')).toBeNull();
    expect(container.querySelectorAll('rect[data-row]')).toHaveLength(5);
  });

  describe('a second grid drawn over the first', () => {
    const depths = held('hollowDepths', {
      originLatitude: 25.1, originLongitude: 55.3, cellSizeMetres: 30, latitudeStepDegrees: 0.001, longitudeStepDegrees: 0.001,
      rows: 2, columns: 3, values: [0, 0.5, 0.49, null, 2, 0],
    });
    const over = { grid: depths, atLeast: held('leastDepth', 0.5), label: 'Hollows', colour: '#225ea8' };
    const overCells = (container: HTMLElement) => [...container.querySelectorAll('rect[data-over]')];

    it('draws in its one colour each cell at or above the least value, in the place of the first grid\'s cell', () => {
      const { container } = draw({ ...widget, over });

      expect(overCells(container).map((cell) => cell.getAttribute('data-over'))).toEqual(['0,1', '1,1']);
      expect(overCells(container).every((cell) => cell.getAttribute('fill') === '#225ea8')).toBe(true);
      expect(overCells(container)[0].getAttribute('x')).toBe(cellAt(container, 0, 1)!.getAttribute('x'));
      expect(overCells(container)[0].getAttribute('y')).toBe(cellAt(container, 0, 1)!.getAttribute('y'));
    });

    it('names it beside the first grid\'s scale', () => {
      draw({ ...widget, over });

      expect(screen.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Hollows']);
    });

    it('names it after the first grid\'s classes', () => {
      draw({ ...widget, over, classes: [{ label: 'Any height', colour: '#a6d96a' }] });

      expect(screen.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Any height', 'Hollows']);
    });

    it.each([
      ['whose least value the model does not answer', { ...over, atLeast: unanswered }],
      ['the model does not hold', { ...over, grid: unanswered }],
      ['of more cells than a map draws', { ...over, grid: gridOfCells('overTooMany', 1, 10_001), atLeast: held('noDepth', 0) }],
    ])('draws and names nothing for one %s, and still draws the first', (_, undrawn) => {
      const { container } = draw({ ...widget, over: undrawn });

      expect(overCells(container)).toHaveLength(0);
      expect(screen.queryByText('Hollows')).toBeNull();
      expect(container.querySelectorAll('rect[data-row]')).toHaveLength(5);
    });
  });

  describe('a point marked on the map', () => {
    const point = { latitude: held('lowestLatitude', 25.101), longitude: held('lowestLongitude', 55.302), label: 'Lowest point' };
    const middleOf = (cell: Element) => ({
      x: Number(cell.getAttribute('x')) + (Number(cell.getAttribute('width')) - 0.5) / 2,
      y: Number(cell.getAttribute('y')) + (Number(cell.getAttribute('height')) - 0.5) / 2,
    });

    it('stands at its latitude and longitude and is named in the legend', () => {
      const { container } = draw({ ...widget, point });

      const mark = container.querySelector('circle[data-point]')!;
      const middle = middleOf(cellAt(container, 1, 2)!);
      expect(Number(mark.getAttribute('cx'))).toBeCloseTo(middle.x, 1);
      expect(Number(mark.getAttribute('cy'))).toBeCloseTo(middle.y, 1);
      expect(screen.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Lowest point']);
    });

    it('is inside the drawing where it stands outside the grid', () => {
      const { container } = draw({ ...widget, point: { ...point, latitude: held('farNorth', 25.2) } });

      const down = Number(container.querySelector('circle[data-point]')!.getAttribute('cy'));
      expect(down).toBeGreaterThanOrEqual(0);
      expect(down).toBeLessThanOrEqual(280);
    });

    it.each(['latitude', 'longitude'] as const)('is not drawn or named without its %s', (missing) => {
      const { container } = draw({ ...widget, point: { ...point, [missing]: unanswered } });

      expect(container.querySelector('circle[data-point]')).toBeNull();
      expect(screen.queryByText('Lowest point')).toBeNull();
    });
  });

  it('draws nothing for a value that is not a grid', () => {
    const { container } = draw({ ...widget, grid: held('notAGrid', 'twelve') });

    expect(container.querySelector('rect[data-row]')).toBeNull();
  });

  function gridOfCells(property: string, rows: number, columns: number): Binding {
    return held(property, {
      originLatitude: 25.1, originLongitude: 55.3, cellSizeMetres: 30, latitudeStepDegrees: 0.0003, longitudeStepDegrees: 0.0003,
      rows, columns, values: Array.from({ length: rows * columns }, (_, at) => at % 97),
    });
  }

  it('draws a grid of as many cells as it draws at most', () => {
    const { container } = draw({ ...widget, grid: gridOfCells('mostDrawn', 100, 100), outline: undefined });

    expect(container.querySelectorAll('rect[data-row]')).toHaveLength(10_000);
    expect(screen.queryByText(/draws at most/)).toBeNull();
  });

  it('draws no cells of a grid one cell larger, and says how many it holds and the most it draws', () => {
    const { container } = draw({ ...widget, grid: gridOfCells('oneTooMany', 1, 10_001) });

    expect(container.querySelector('rect[data-row]')).toBeNull();
    expect(screen.getByText('This grid holds 10,001 cells; a grid map draws at most 10,000.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Table' })).toBeNull();
  });

  it('draws no cells of a grid as large as the platform holds, without overflowing', () => {
    const { container } = draw({ ...widget, grid: gridOfCells('platformLimit', 256, 256), outline: undefined });

    expect(container.querySelector('rect[data-row]')).toBeNull();
    expect(screen.getByText('This grid holds 65,536 cells; a grid map draws at most 10,000.')).toBeTruthy();
  });

  it('names where a cell is, as the table numbers it, and its value once, when the pointer is over it', () => {
    const { container } = draw();

    fireEvent.mouseEnter(cellAt(container, 1, 2)!);

    const tooltip = screen.getByRole('tooltip');
    expect(tooltip.textContent).toContain('Row 2, column 3');
    expect(tooltip.textContent!.split('112 m')).toHaveLength(2);
  });

  it('shows no tooltip once the pointer leaves the cell', () => {
    const { container } = draw();
    fireEvent.mouseEnter(cellAt(container, 1, 2)!);

    fireEvent.mouseLeave(cellAt(container, 1, 2)!);

    expect(screen.queryByRole('tooltip')).toBeNull();
  });
});
