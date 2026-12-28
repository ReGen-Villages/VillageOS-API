import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import type { Binding, ColumnsWidget } from '@tendril-ui/tendril';
import type { BindingResult, ResolveContext } from '@tendril-ui/tendril';
import type { HistoryStep } from '@tendril-ui/tendril';

import { values } from '../../../testBindingValues';
import { expectASmallPictureOf } from '../../../testSmallPicture';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { Columns } = await import('./Columns');

function history(name: string, calendarYears: number, steps: HistoryStep[], rows: BindingResult): Binding {
  const binding: Binding = { kind: 'history', property: name, calendarYears, minimumDaysPerYear: 365, steps };
  values.set(JSON.stringify(binding), rows);
  return binding;
}

const MILLIMETRES = [12, 9, 14, 6, 2, 0, 1, 0, 3, 8, 16, 24];

const byMonth: ColumnsWidget = {
  type: 'columns',
  title: 'Monthly precipitation',
  unit: 'mm',
  format: 'integer',
  series: [{
    label: 'Precipitation',
    value: history('precipitationMillimetres', 1, [{ fold: 'monthOfYear', function: 'Sum' }],
      MILLIMETRES.map((value, month) => ({ key: String(month + 1), value }))),
  }],
};

const byYear: ColumnsWidget = {
  type: 'columns',
  title: 'Annual precipitation',
  unit: 'mm',
  format: 'integer',
  series: [{
    label: 'Precipitation',
    value: history('precipitationMillimetres', 10, [{ fold: 'year', function: 'Sum' }],
      [{ key: '2023', value: 80 }, { key: '2024', value: 120 }, { key: '2025', value: 40 }]),
  }],
};

function draw(drawn: ColumnsWidget) {
  return render(<Columns widget={drawn} context={{} as ResolveContext} />);
}

function barsOf(container: HTMLElement) {
  return [...container.querySelectorAll('rect[data-column]')].map((bar) => ({
    key: bar.getAttribute('data-column'),
    left: Number(bar.getAttribute('x')),
    top: Number(bar.getAttribute('y')),
    height: Number(bar.getAttribute('height')),
  }));
}

describe('the columns chart', () => {
  it('draws one bar per group, left to right in the order the platform answered', () => {
    const bars = barsOf(draw(byMonth).container);

    expect(bars.map((bar) => bar.key)).toEqual(['1', '2', '3', '4', '5', '6', '7', '8', '9', '10', '11', '12']);
    for (let at = 1; at < bars.length; at++) expect(bars[at].left).toBeGreaterThan(bars[at - 1].left);
  });

  it('raises every bar from nought, so a bar is as long as its value', () => {
    const bars = barsOf(draw(byYear).container);

    expect(bars).toHaveLength(3);
    const feet = bars.map((bar) => bar.top + bar.height);
    expect(feet[1]).toBeCloseTo(feet[0], 5);
    expect(feet[2]).toBeCloseTo(feet[0], 5);
    expect(bars[1].height / bars[0].height).toBeCloseTo(120 / 80, 5);
    expect(bars[2].height / bars[0].height).toBeCloseTo(40 / 80, 5);
  });

  it('draws a group of nought as a bar of no height rather than leaving it out', () => {
    const bars = barsOf(draw(byMonth).container);

    expect(bars.find((bar) => bar.key === '6')).toMatchObject({ height: 0 });
  });

  it('drops a bar below the line for a value under nought', () => {
    const balance: ColumnsWidget = {
      ...byYear,
      series: [{
        label: 'Balance',
        value: history('waterBalanceMillimetres', 10, [{ fold: 'year', function: 'Sum' }],
          [{ key: '2024', value: 50 }, { key: '2025', value: -25 }]),
      }],
    };

    const bars = barsOf(draw(balance).container);

    expect(bars).toHaveLength(2);
    const [above, below] = bars;
    expect(below.top).toBeCloseTo(above.top + above.height, 5);
    expect(below.height / above.height).toBeCloseTo(25 / 50, 5);
  });

  it('names the months of the year in the page language, each reachable from the keyboard', () => {
    draw(byMonth);

    const columns = screen.getAllByRole('img', { name: /^(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec): / });
    expect(columns).toHaveLength(12);
    expect(columns[11]).toHaveAccessibleName('Dec: 24 mm');
    expect(columns.map((column) => column.getAttribute('tabindex'))).toEqual(Array(12).fill('0'));
  });

  it('names any other group by the key the platform gave it', () => {
    draw(byYear);

    expect(screen.getByRole('img', { name: '2024: 120 mm' })).toBeInTheDocument();
  });

  it('reads out the bar under the focus', () => {
    draw(byYear);

    fireEvent.focus(screen.getByRole('img', { name: '2025: 40 mm' }));

    const tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText('2025')).toBeInTheDocument();
    expect(within(tooltip).getByText('40 mm')).toBeInTheDocument();
  });

  it('carries the window it draws and a table twin of every bar', () => {
    const { container } = draw(byYear);

    expect(screen.getByText('last 10 calendar years')).toBeInTheDocument();
    const rows = [...container.querySelectorAll('table tbody tr')];
    expect(rows.map((row) => [row.querySelector('th')?.textContent, row.querySelector('td')?.textContent])).toEqual([
      ['2023', '80 mm'], ['2024', '120 mm'], ['2025', '40 mm'],
    ]);
  });

  it('draws no bar and no table row for a question the platform answered nothing for', () => {
    const unanswered: ColumnsWidget = {
      ...byYear,
      series: [{ label: 'Never read', value: { kind: 'history', property: 'neverRead', calendarYears: 10, steps: [{ fold: 'year', function: 'Sum' }] } }],
    };

    const { container } = draw(unanswered);

    expect(barsOf(container)).toEqual([]);
    expect(container.querySelectorAll('table tbody tr')).toHaveLength(0);
    expect(screen.getByRole('img', { name: 'Annual precipitation' })).toBeInTheDocument();
  });

  it('names the chart for a reader who cannot see it', () => {
    draw(byMonth);

    expect(screen.getByRole('img', { name: 'Monthly precipitation' })).toBeInTheDocument();
  });
});

const monthlySums = (property: string, rows: { key: string; value: number }[]) =>
  history(property, 10, [{ fold: 'monthOfYear', function: 'Sum' }], rows);

const rainAndSnow: ColumnsWidget = {
  type: 'columns',
  title: 'Monthly rain and snow',
  unit: 'mm',
  format: 'integer',
  series: [
    { label: 'Rain', colour: '#3987e5', value: monthlySums('rainMillimetres', [{ key: '1', value: 30 }, { key: '2', value: 10 }, { key: '7', value: 5 }]) },
    { label: 'Snow', value: monthlySums('snowfallWaterMillimetres', [{ key: '1', value: 60 }, { key: '2', value: 20 }, { key: '12', value: 15 }]) },
  ],
};

describe('a columns chart of several parts', () => {
  const partsOf = (container: HTMLElement, key: string) => [...container.querySelectorAll(`rect[data-column="${key}"]`)].map((part) => ({
    label: part.getAttribute('data-part'),
    fill: part.getAttribute('fill'),
    top: Number(part.getAttribute('y')),
    height: Number(part.getAttribute('height')),
  }));

  it('stacks the parts from nought in the order listed, each in its own colour', () => {
    const { container } = draw(rainAndSnow);
    const [rain, snow] = partsOf(container, '1');

    expect([rain.label, snow.label]).toEqual(['Rain', 'Snow']);
    expect([rain.fill, snow.fill]).toEqual(['#3987e5', 'var(--series-2)']);
    expect(rain.top + rain.height).toBeCloseTo(Number(container.querySelector('line[data-mark="baseline"]')!.getAttribute('y1')), 5);
    expect(snow.top + snow.height).toBeCloseTo(rain.top, 5);
    expect(snow.height / rain.height).toBeCloseTo(60 / 30, 5);
  });

  it('leaves a part the platform answered nothing for out of that bar, and draws the bar of the other', () => {
    const { container } = draw(rainAndSnow);

    expect(partsOf(container, '7').map((part) => part.label)).toEqual(['Rain']);
    expect(partsOf(container, '12').map((part) => part.label)).toEqual(['Snow']);
    expect(barsOf(container).map((bar) => bar.key)).toEqual(['1', '1', '2', '2', '7', '12']);
  });

  it('stacks parts under nought downwards, apart from those above it', () => {
    const { container } = draw({
      ...rainAndSnow,
      series: [
        { label: 'Gained', value: monthlySums('gained', [{ key: '1', value: 40 }]) },
        { label: 'Drained', value: monthlySums('drained', [{ key: '1', value: -10 }]) },
        { label: 'Evaporated', value: monthlySums('evaporated', [{ key: '1', value: -20 }]) },
      ],
    });
    const [gained, drained, evaporated] = partsOf(container, '1');

    expect(drained.top).toBeCloseTo(gained.top + gained.height, 5);
    expect(evaporated.top).toBeCloseTo(drained.top + drained.height, 5);
    expect(evaporated.height / drained.height).toBeCloseTo(2, 5);
  });

  it('names every part in the legend, the read-out, the tooltip and the table', () => {
    const { container } = draw(rainAndSnow);
    fireEvent.focus(screen.getByRole('img', { name: 'Jan: Rain 30 mm, Snow 60 mm' }));

    expect(screen.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Rain', 'Snow']);
    expect(within(screen.getByRole('tooltip')).getByText('Snow 60 mm')).toBeInTheDocument();
    expect([...container.querySelectorAll('thead th')].map((heading) => heading.textContent)).toEqual(['', 'Rain', 'Snow']);
    expect([...container.querySelectorAll('tbody tr')].map((row) => row.textContent)).toEqual([
      'Jan30 mm60 mm', 'Feb10 mm20 mm', 'Jul5 mm—', 'Dec—15 mm',
    ]);
  });

  it('draws no legend for a chart of one part', () => {
    draw(byMonth);

    expect(screen.queryAllByRole('listitem')).toHaveLength(0);
  });
});

describe('Columns as a small picture', () => {
  it.each([byMonth, rainAndSnow])('draws its marks with no legend, labels, tooltip or table button', (drawn) => {
    expectASmallPictureOf(<Columns widget={drawn} context={{} as ResolveContext} />);
  });
});
