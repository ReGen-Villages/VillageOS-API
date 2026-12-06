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
  value: history('precipitationMillimetres', 1, [{ fold: 'monthOfYear', function: 'Sum' }],
    MILLIMETRES.map((value, month) => ({ key: String(month + 1), value }))),
};

const byYear: ColumnsWidget = {
  type: 'columns',
  title: 'Annual precipitation',
  unit: 'mm',
  format: 'integer',
  value: history('precipitationMillimetres', 10, [{ fold: 'year', function: 'Sum' }],
    [{ key: '2023', value: 80 }, { key: '2024', value: 120 }, { key: '2025', value: 40 }]),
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
      value: history('waterBalanceMillimetres', 10, [{ fold: 'year', function: 'Sum' }],
        [{ key: '2024', value: 50 }, { key: '2025', value: -25 }]),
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
      value: { kind: 'history', property: 'neverRead', calendarYears: 10, steps: [{ fold: 'year', function: 'Sum' }] },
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

describe('Columns as a small picture', () => {
  it('draws its marks with no legend, labels, tooltip or table button', () => {
    expectASmallPictureOf(<Columns widget={byMonth} context={{} as ResolveContext} />);
  });
});
