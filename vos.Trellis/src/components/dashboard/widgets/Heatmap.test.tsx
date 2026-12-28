import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import type { Binding, HeatmapWidget } from '@tendril-ui/tendril';
import type { BindingResult, ResolveContext } from '@tendril-ui/tendril';

import { values } from '../../../testBindingValues';
import { expectASmallPictureOf } from '../../../testSmallPicture';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { Heatmap } = await import('./Heatmap');

/** What the canvas was asked to paint: jsdom draws nothing, so the drawing calls are recorded. */
const painted: { fillStyle: string; x: number; y: number; width: number; height: number }[] = [];
let fillStyle = '';

beforeEach(() => {
  painted.length = 0;
  Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', {
    configurable: true,
    value: () => ({
      set fillStyle(style: string) { fillStyle = style; },
      get fillStyle() { return fillStyle; },
      fillRect: (x: number, y: number, width: number, height: number) => painted.push({ fillStyle, x, y, width, height }),
      clearRect: () => undefined,
      strokeRect: () => undefined,
      scale: () => undefined,
      setTransform: () => undefined,
    }),
  });
});

const TEN_YEARS = 10 * 365 * 86_400;

/** Every hour of every day of the year, warm in the afternoon and in the southern summer. */
function hourByDay(): { key: string; value: number }[] {
  const rows: { key: string; value: number }[] = [];
  for (let day = 1; day <= 366; day++) {
    for (let hour = 0; hour < 24; hour++) {
      const season = Math.cos(((day - 1) / 366) * 2 * Math.PI);
      const diurnal = -Math.cos(((hour - 2) / 24) * 2 * Math.PI);
      rows.push({ key: `${hour},${day}`, value: 15 + 5 * season + 6 * diurnal });
    }
  }
  return rows;
}

const HOUR_BY_DAY = hourByDay();

function bound(binding: Binding, result: BindingResult): Binding {
  values.set(JSON.stringify(binding), result);
  return binding;
}

const widget: HeatmapWidget = {
  type: 'heatmap',
  title: 'Daily temperature',
  value: bound(
    { kind: 'history', property: 'temperature', windowSeconds: TEN_YEARS, steps: [{ fold: 'hourOfDay,dayOfYear', function: 'Average' }] },
    HOUR_BY_DAY,
  ),
  unit: '°C',
  format: 'decimal1',
};

const everyMonth = Array.from({ length: 12 }, (_, at) => ({ month: at + 1, rises: 5 + at / 10, sets: 19 - at / 10 }));

function sunOver(rows: BindingResult): HeatmapWidget['sun'] {
  return {
    rows: bound({ kind: 'thingList', archetype: 'MonthlySun', where: [{ property: JSON.stringify(rows), operator: '=', value: 1 }] }, rows),
    monthKey: 'month', sunriseKey: 'rises', sunsetKey: 'sets',
  };
}

function draw(drawn: HeatmapWidget = widget) {
  return render(<Heatmap widget={drawn} context={{} as ResolveContext} />);
}

describe('the hour-by-day heatmap', () => {
  it('paints one cell per group on the canvas, sized to the grid', () => {
    draw();

    expect(painted).toHaveLength(366 * 24);
    expect(new Set(painted.map((cell) => cell.width.toFixed(3))).size).toBe(1);
    expect(new Set(painted.map((cell) => cell.x.toFixed(3))).size).toBe(366);
    expect(new Set(painted.map((cell) => cell.y.toFixed(3))).size).toBe(24);
  });

  it('colours the coldest cell at the light end of the ramp and the warmest at the dark end', () => {
    draw();

    const coldest = HOUR_BY_DAY.reduce((low, row) => (row.value < low.value ? row : low));
    const warmest = HOUR_BY_DAY.reduce((high, row) => (row.value > high.value ? row : high));
    const cellOf = (key: string) => {
      const [hour, day] = key.split(',').map(Number);
      return painted[(day - 1) * 24 + hour];
    };
    expect(cellOf(coldest.key).fillStyle).toBe('#cde2fb');
    expect(cellOf(warmest.key).fillStyle).toBe('#0d366b');
  });

  it('draws no sunrise and sunset curves, since the model holds the sun by month', () => {
    const { container } = draw({ ...widget, sun: sunOver(everyMonth) });

    expect(container.querySelector('path[data-curve]')).toBeNull();
  });

  it('reads the cell under the pointer, and walks the grid from the keyboard', () => {
    const { container } = draw();
    const canvas = container.querySelector('canvas')!;
    Object.defineProperty(canvas, 'getBoundingClientRect', { value: () => ({ left: 0, top: 0, width: 366, height: 240 }) });

    fireEvent.mouseMove(canvas, { clientX: 0.5, clientY: 145 });
    let tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText(/Jan 1\b|1 Jan/)).toBeInTheDocument();
    expect(within(tooltip).getByText(/14:00/)).toBeInTheDocument();

    fireEvent.keyDown(canvas, { key: 'ArrowRight' });
    fireEvent.keyDown(canvas, { key: 'ArrowUp' });
    tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText(/Jan 2\b|2 Jan/)).toBeInTheDocument();
    expect(within(tooltip).getByText(/13:00/)).toBeInTheDocument();
    expect(within(tooltip).getByText(/°C/)).toBeInTheDocument();
  });

  it('carries a scale legend from the floor to the ceiling, and the window it draws', () => {
    draw({ ...widget, floor: 0, ceiling: 30 });

    expect(screen.getByText('0.0 °C')).toBeInTheDocument();
    expect(screen.getByText('30.0 °C')).toBeInTheDocument();
    expect(screen.getByText('last 10 years')).toBeInTheDocument();
  });

  it('names the warmest and coldest hours for a reader who cannot see the grid', () => {
    draw();

    const name = screen.getByRole('img').getAttribute('aria-label')!;
    expect(name).toMatch(/Daily temperature/);
    expect(name).toMatch(/26\.0 °C/);
    expect(name).toMatch(/4\.0 °C/);
  });

  it('paints nothing where the platform answered nothing', () => {
    draw({ ...widget, value: { kind: 'const', value: 0 } });

    expect(painted).toHaveLength(0);
  });
});

/** Each month and hour of the day, keyed month first as the platform folds `monthOfYear,hourOfDay`. */
function monthByHour(): { key: string; value: number }[] {
  const rows: { key: string; value: number }[] = [];
  for (let month = 1; month <= 12; month++)
    for (let hour = 0; hour < 24; hour++)
      rows.push({ key: `${month},${hour}`, value: 20 + month + hour / 2 });
  return rows;
}

const timetable: HeatmapWidget = {
  ...widget,
  title: 'Temperature by hour',
  value: bound(
    { kind: 'history', property: 'temperature', windowSeconds: TEN_YEARS, steps: [{ fold: 'monthOfYear,hourOfDay', function: 'Average' }] },
    monthByHour(),
  ),
};

describe('the month-by-hour timetable', () => {
  it('paints one column per month and one row per hour', () => {
    const { container } = draw(timetable);

    expect(painted).toHaveLength(12 * 24);
    expect(new Set(painted.map((cell) => cell.x.toFixed(3))).size).toBe(12);
    expect(new Set(painted.map((cell) => cell.y.toFixed(3))).size).toBe(24);
    expect(within(container.querySelector('svg')! as unknown as HTMLElement).getAllByText(/^(Jan|Dec)$/)).toHaveLength(2);
  });

  it('reads a cell as its month and hour', () => {
    const { container } = draw(timetable);
    const canvas = container.querySelector('canvas')!;
    Object.defineProperty(canvas, 'getBoundingClientRect', { value: () => ({ left: 0, top: 0, width: 120, height: 240 }) });

    fireEvent.mouseMove(canvas, { clientX: 15, clientY: 145 });

    const tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText(/Feb, 14:00/)).toBeInTheDocument();
    expect(within(tooltip).getByText('29.0 °C')).toBeInTheDocument();
  });

  it('carries a table twin of a row a month and a column an hour', () => {
    draw(timetable);

    const rows = within(screen.getByRole('table')).getAllByRole('row');
    expect(rows).toHaveLength(13);
    expect(rows[2].textContent).toMatch(/^Feb22\.0 °C22\.5 °C/);
  });

  it('builds the table of every day only once it is asked for', () => {
    draw();
    expect(screen.queryByRole('table')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Table' }));

    expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(367);
  });

  const hoursOf = (container: HTMLElement, curve: 'sunrise' | 'sunset') =>
    [...container.querySelector(`path[data-curve="${curve}"]`)!.getAttribute('d')!.matchAll(/([ML])[\d.]+,([\d.]+)/g)]
      .map(([, step, down]) => ({ step, hour: (Number(down) - 8) / (240 / 24) }));

  it('draws the sunrise and sunset curves at the hours the model holds, whatever order its months arrive in', () => {
    const { container } = draw({ ...timetable, sun: sunOver([...everyMonth].reverse()) });

    const [sunrise, sunset] = [hoursOf(container, 'sunrise'), hoursOf(container, 'sunset')];
    expect(sunrise.map((point) => point.step).join('')).toBe('MLLLLLLLLLLL');
    everyMonth.forEach((month, at) => {
      expect(sunrise[at].hour).toBeCloseTo(month.rises, 1);
      expect(sunset[at].hour).toBeCloseTo(month.sets, 1);
    });
    expect(screen.getByText('Sunrise')).toBeInTheDocument();
    expect(screen.getByText('Sunset')).toBeInTheDocument();
  });

  it('breaks the curves over a month the sun does not rise or set in', () => {
    const polarSummer = everyMonth.map((row) => (row.month === 6 || row.month === 7 ? { month: row.month } : row));
    const { container } = draw({ ...timetable, sun: sunOver(polarSummer) });

    expect(hoursOf(container, 'sunrise').map((point) => point.step).join('')).toBe('MLLLLMLLLL');
  });

  it.each([
    ['binds no sun', undefined],
    ['holds no month of the sun', sunOver([])],
    ['holds months with no hours', sunOver([{ month: 1 }, { month: 2 }])],
  ])('draws no curves where the page or the model %s', (_, sun) => {
    const { container } = draw({ ...timetable, sun });

    expect(container.querySelector('path[data-curve]')).toBeNull();
    expect(screen.queryByText('Sunrise')).toBeNull();
  });
});

describe('a heatmap drawn in classes', () => {
  const classed: HeatmapWidget = {
    ...timetable,
    classes: [
      { label: 'below 30', to: { kind: 'const', value: 30 }, colour: '#2b83ba' },
      { label: '30 to 40', from: { kind: 'const', value: 30 }, to: { kind: 'const', value: 40 }, colour: '#fdae61' },
      { label: '40 and above', from: { kind: 'const', value: 40 }, colour: '#d7191c' },
    ],
  };
  values.set(JSON.stringify({ kind: 'const', value: 30 }), 30);
  values.set(JSON.stringify({ kind: 'const', value: 40 }), 40);

  it('paints each cell in the colour of the class holding its value', () => {
    draw(classed);

    const colourAt = (month: number, hour: number) => painted[(month - 1) * 24 + hour].fillStyle;
    expect(colourAt(1, 0)).toBe('#2b83ba');
    expect(colourAt(10, 0)).toBe('#fdae61');
    expect(colourAt(12, 20)).toBe('#d7191c');
  });

  it('gives each class its share of the cells in the legend', () => {
    draw(classed);

    const legend = within(screen.getByRole('list'));
    const items = legend.getAllByRole('listitem').map((item) => item.textContent);
    const below30 = monthByHour().filter((row) => row.value < 30).length;
    expect(items[0]).toBe(`below 30 ${Math.round((below30 / 288) * 100)}%`);
    expect(items).toHaveLength(3);
  });

  it('leaves a cell no class holds unpainted', () => {
    draw({ ...classed, classes: [classed.classes![1]] });

    expect(painted.every((cell) => cell.fillStyle === '#fdae61')).toBe(true);
    expect(painted.length).toBeLessThan(288);
  });

  const unanswered = { kind: 'property', thing: '$scope', property: 'neverStated' } as const;

  it('leaves out a class whose written bound the model does not answer, from the cells and from the legend', () => {
    draw({
      ...classed,
      classes: [
        { label: 'below an unanswered bound', to: unanswered, colour: '#000000' },
        classed.classes![1],
        { label: 'between 40 and an unanswered bound', from: { kind: 'const', value: 40 }, to: unanswered, colour: '#000000' },
      ],
    });

    expect(painted.every((cell) => cell.fillStyle === '#fdae61')).toBe(true);
    expect(painted.length).toBeLessThan(288);
    const items = within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent);
    const from30To40 = monthByHour().filter((row) => row.value >= 30 && row.value < 40).length;
    expect(items).toEqual([`30 to 40 ${Math.round((from30To40 / 288) * 100)}%`]);
  });

  it('paints no cell and no colour ramp where classes are written and none is answered', () => {
    draw({ ...classed, classes: [{ label: 'below an unanswered bound', to: unanswered, colour: '#000000' }] });

    expect(painted).toHaveLength(0);
    expect(screen.queryAllByRole('listitem')).toHaveLength(0);
    expect(screen.queryByText('below an unanswered bound', { exact: false })).toBeNull();
    expect(screen.getByRole('list')).toBeInTheDocument();
  });
});

describe('Heatmap as a small picture', () => {
  it('draws its marks with no legend, labels, tooltip or table button', () => {
    expectASmallPictureOf(<Heatmap widget={widget} context={{} as ResolveContext} />);
  });
});
