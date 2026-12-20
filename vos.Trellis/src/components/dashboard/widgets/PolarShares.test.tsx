import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, fireEvent, within, act } from '@testing-library/react';
import type { Binding, PolarSharesWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import i18n from '../../../i18n';

import { values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { PolarShares } = await import('./PolarShares');

const TEN_YEARS = 10 * 365 * 86_400;
const BEARINGS = Array.from({ length: 16 }, (_, sector) => sector * 22.5);
const CLASSES = [
  { name: 'calm', order: 1, colour: '#cfe3f3' },
  { name: 'breeze', order: 2, colour: '#3b7dd8' },
];

/** One cell Thing per sector and speed class, as a thing list with its related columns answers them. */
const cellRows = BEARINGS.flatMap((bearing, sector) => CLASSES.map((speed) => ({
  id: `C${sector}-${speed.order}`,
  name: `${bearing} ${speed.name}`,
  centreDegrees: bearing,
  classOrder: speed.order,
  className: speed.name,
  classColour: speed.colour,
})));

const cells: Binding = { kind: 'thingList', archetype: 'WindRoseCell' };
values.set(JSON.stringify(cells), cellRows);

function counted(fold: 'value' | 'monthOfYear,value', rows: { key: string; value: number }[]): Binding {
  const binding: Binding = { kind: 'history', property: 'windRoseCell', windowSeconds: TEN_YEARS, steps: [{ fold, function: 'Count' }] };
  values.set(JSON.stringify(binding), rows);
  return binding;
}

/** North blows most, east half as much, every other sector a little; the platform keys cells lower-case. */
const year = counted('value', [
  { key: 'c0-1', value: 30 }, { key: 'c0-2', value: 10 },
  { key: 'c4-1', value: 15 }, { key: 'c4-2', value: 5 },
  ...BEARINGS.slice(1).filter((_, at) => at !== 3).map((_, at) => ({ key: `c${at < 3 ? at + 1 : at + 2}-1`, value: 4 })),
  { key: 'c99-1', value: 50 },
]);

const widget: PolarSharesWidget = {
  type: 'polarShares',
  title: 'Wind rose',
  counts: year,
  cells,
  bearingKey: 'centreDegrees',
  classOrderKey: 'classOrder',
  classLabelKey: 'className',
  classColourKey: 'classColour',
};

function draw(drawn: PolarSharesWidget = widget) {
  return render(<PolarShares widget={drawn} context={{} as ResolveContext} />);
}

const outerRadius = (wedge: Element) => Number(wedge.getAttribute('data-outer'));

describe('the polar share chart', () => {
  it('draws a wedge for each sector and class present, coloured by its class and stacked outward in class order', () => {
    const { container } = draw();

    const north = container.querySelector('[data-sector="0"]')!;
    const wedges = [...north.querySelectorAll('path[data-class]')];
    expect(wedges.map((wedge) => wedge.getAttribute('fill'))).toEqual(['#cfe3f3', '#3b7dd8']);
    expect(outerRadius(wedges[1])).toBeGreaterThan(outerRadius(wedges[0]));
    expect(container.querySelectorAll('[data-sector]')).toHaveLength(16);
  });

  it('reaches out in proportion to each sector\'s share of the hours counted, on one scale', () => {
    const { container } = draw();

    const reachOf = (sector: string) => {
      const wedges = [...container.querySelectorAll(`[data-sector="${sector}"] path[data-class]`)];
      return outerRadius(wedges[wedges.length - 1]);
    };
    expect(reachOf('90') / reachOf('0')).toBeCloseTo(20 / 40, 5);
  });

  it('leaves out a count whose key names no cell the model declares', () => {
    draw();

    fireEvent.focus(screen.getByRole('img', { name: /^0°/ }));

    // 30 + 10 of the 116 hours that name a declared cell; the 50 under an undeclared key are not counted.
    expect(within(screen.getByRole('tooltip')).getByText('26%')).toBeInTheDocument();
  });

  it('names a sector while the pointer is over it or it has the focus, and no longer once either leaves', () => {
    draw();
    const north = screen.getByRole('img', { name: /^0°/ });

    fireEvent.mouseEnter(north);
    expect(screen.getByRole('tooltip')).toBeInTheDocument();
    fireEvent.mouseLeave(north);
    expect(screen.queryByRole('tooltip')).toBeNull();
    fireEvent.focus(north);
    fireEvent.blur(north);
    expect(screen.queryByRole('tooltip')).toBeNull();
  });

  it('draws twelve roses on one scale from a count by month', () => {
    const byMonth = counted('monthOfYear,value', [
      { key: '1,c0-1', value: 10 }, { key: '1,c4-1', value: 10 },
      { key: '7,c0-1', value: 40 },
    ]);
    const { container } = draw({ ...widget, counts: byMonth });

    expect([...container.querySelectorAll('[data-month]')].map((rose) => rose.getAttribute('data-month'))).toEqual(['1', '7']);
    const reach = (month: string, sector: string) =>
      outerRadius(container.querySelector(`[data-month="${month}"] [data-sector="${sector}"] path[data-class]`)!);
    expect(reach('1', '0') / reach('7', '0')).toBeCloseTo(0.5, 5);
  });

  it('carries a legend of the classes in order and a table twin of every sector', () => {
    draw();

    expect(within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['calm', 'breeze']);
    const rows = within(screen.getByRole('table')).getAllByRole('row');
    expect(rows).toHaveLength(17);
    expect(rows[1].textContent).toBe('0°26%9%');
  });

  it('draws nothing where neither the counts nor the cells are answered', () => {
    const { container } = draw({ ...widget, counts: { kind: 'const', value: 0 } });

    expect(container.querySelectorAll('[data-sector]')).toHaveLength(0);
  });
});

describe('the polar share chart over shares the model holds', () => {
  const DIRECTIONS = ['North', 'Northeast', 'East', 'Southeast', 'South', 'Southwest', 'West', 'Northwest'];
  const shareRows = (percentOf: (name: string) => number | null) => [
    { id: 'f', name: 'share of Flat', facing: 'Flat', order: 9, colour: '#c8c8c8', percent: percentOf('Flat') },
    ...DIRECTIONS.map((facing, at) => ({
      id: `d${at}`, name: `share of ${facing}`, facing, order: at + 1, colour: `#00000${at}`, degrees: at * 45, percent: percentOf(facing),
    })),
  ];

  function drawShares(archetype: string, percentOf: (name: string) => number | null, changed: Partial<PolarSharesWidget> = {}) {
    const rows: Binding = { kind: 'thingList', archetype };
    values.set(JSON.stringify(rows), shareRows(percentOf));
    return draw({
      type: 'polarShares', title: 'Which way the land faces', cells: rows, shareKey: 'percent',
      bearingKey: 'degrees', classOrderKey: 'order', classLabelKey: 'facing', classColourKey: 'colour', ...changed,
    });
  }

  const sloping = (name: string) => ({ Flat: 30, North: 10, South: 30 })[name] ?? 5;
  const listed = () => within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent);

  it('draws one petal for each direction, in its own colour and as long as its share', () => {
    const { container } = drawShares('SlopingShares', sloping);

    const petal = (bearing: number) => container.querySelector(`[data-sector="${bearing}"] path`)!;
    expect(container.querySelectorAll('[data-sector]')).toHaveLength(8);
    expect(container.querySelectorAll('[data-sector] path')).toHaveLength(8);
    expect(petal(180).getAttribute('fill')).toBe('#000004');
    expect(outerRadius(petal(0)) / outerRadius(petal(180))).toBeCloseTo(10 / 30, 5);
  });

  it('lists every row with its share in class order, so land that faces no way is named after the directions', () => {
    drawShares('ListedShares', sloping);

    expect(listed()).toEqual([
      'North 10.0%', 'Northeast 5.0%', 'East 5.0%', 'Southeast 5.0%', 'South 30.0%', 'Southwest 5.0%', 'West 5.0%', 'Northwest 5.0%', 'Flat 30.0%',
    ]);
  });

  it('carries the same shares in its table', () => {
    drawShares('TabledShares', sloping);

    const rows = within(screen.getByRole('table')).getAllByRole('row');
    expect(rows).toHaveLength(10);
    expect(rows[1].textContent).toBe('North10.0%');
    expect(rows[9].textContent).toBe('Flat30.0%');
  });

  it('names a petal and its share to a reader who points at it', () => {
    drawShares('PointedShares', sloping);

    fireEvent.focus(screen.getByRole('img', { name: 'South 30.0%' }));

    expect(screen.getByRole('tooltip')).toHaveTextContent('South');
    expect(screen.getByRole('tooltip')).toHaveTextContent('30.0%');
  });

  it('names a petal while the pointer is over it or it has the focus, and no longer once either leaves', () => {
    drawShares('LeftShares', sloping);
    const south = screen.getByRole('img', { name: 'South 30.0%' });

    fireEvent.mouseEnter(south);
    expect(screen.getByRole('tooltip')).toHaveTextContent('South');
    fireEvent.mouseLeave(south);
    expect(screen.queryByRole('tooltip')).toBeNull();
    fireEvent.focus(south);
    fireEvent.blur(south);
    expect(screen.queryByRole('tooltip')).toBeNull();
  });

  it('draws no petal for a direction with no share, and keeps the others as wide as before', () => {
    const { container: whole } = drawShares('WholeShares', sloping);
    const { container: parted } = drawShares('PartedShares', (name) => (name === 'East' ? null : name === 'West' ? 0 : sloping(name)));

    const north = (rose: HTMLElement) => rose.querySelector('[data-sector="0"] path')!.getAttribute('d');
    expect(parted.querySelector('[data-sector="90"]')).toBeNull();
    expect(parted.querySelector('[data-sector="270"]')).toBeNull();
    expect(north(parted)).toBe(north(whole));
  });

  it('shows a dash in the list for a share nothing has worked out', () => {
    drawShares('UnknownShares', () => null);

    expect(listed()[0]).toBe('North —');
    expect(listed()).toHaveLength(9);
  });

  it('names each row with its words in the page language', async () => {
    const worded: Binding = { kind: 'thingList', archetype: 'WordedShares' };
    values.set(JSON.stringify(worded), shareRows(sloping).map((row) => ({
      ...row, wording: JSON.stringify(row.facing === 'Flat' ? { en: 'Flat', de: 'Eben' } : { en: row.facing }),
    })));
    await act(() => i18n.changeLanguage('de'));

    drawShares('UnwordedShares', sloping, { cells: worded, classWordingKey: 'wording' });

    expect(listed().at(-1)).toMatch(/^Eben 30,0/);
    await act(() => i18n.changeLanguage('en'));
  });
});

describe('the polar share chart on a page in another language', () => {
  function wordedCells(archetype: string, wordingOf: (order: number) => string | undefined): Binding {
    const binding: Binding = { kind: 'thingList', archetype };
    values.set(JSON.stringify(binding), cellRows.map((row) => ({ ...row, classWording: wordingOf(row.classOrder) })));
    return binding;
  }

  async function drawIn(language: string, cellsBinding: Binding) {
    await act(() => i18n.changeLanguage(language));
    return draw({ ...widget, cells: cellsBinding, classWordingKey: 'classWording' });
  }

  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('labels each class in the legend, the tooltip and the table with its words in the page language', async () => {
    await drawIn('de', wordedCells('GermanCells', (order) => JSON.stringify(
      order === 1 ? { en: 'Calm', de: 'Windstill' } : { en: 'Breeze', de: 'Brise' })));

    expect(within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Windstill', 'Brise']);
    expect(within(screen.getByRole('table')).getAllByRole('columnheader').map((header) => header.textContent)).toContain('Windstill');
    fireEvent.focus(screen.getByRole('img', { name: /^0°/ }));
    expect(within(screen.getByRole('tooltip')).getByText('Brise')).toBeInTheDocument();
  });

  it('falls back to the English words, then to the label column, where the page language has none', async () => {
    await drawIn('de', wordedCells('EnglishOnlyCells', (order) => (order === 1 ? JSON.stringify({ en: 'Calm' }) : undefined)));

    expect(within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Calm', 'breeze']);
  });

  it('reads a wording column that is not words by language as no wording, and shows the label column', async () => {
    await drawIn('de', wordedCells('MalformedCells', (order) => (order === 1 ? '{"de": ' : JSON.stringify(['Brise']))));

    expect(within(screen.getByRole('list')).getAllByRole('listitem').map((item) => item.textContent)).toEqual(['calm', 'breeze']);
  });
});
