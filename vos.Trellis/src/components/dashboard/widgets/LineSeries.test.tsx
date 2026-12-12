import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import type { Binding, LineSeriesWidget } from '@tendril-ui/tendril';
import type { BindingResult, ResolveContext } from '@tendril-ui/tendril';
import type { HistoryStep } from '@tendril-ui/tendril';

import { values } from '../../../testBindingValues';
import { expectASmallPictureOf } from '../../../testSmallPicture';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { LineSeries } = await import('./LineSeries');

const ELEVEN_YEARS = 11 * 365 * 86_400;

/** Monthly figures from January 2015 to December 2025, keyed as the platform keys a month fold. */
function monthly(offset: number, swing: number): { key: string; value: number }[] {
  const rows: { key: string; value: number }[] = [];
  for (let year = 2015; year <= 2025; year++) {
    for (let month = 1; month <= 12; month++) {
      const season = Math.cos(((month - 1) / 12) * 2 * Math.PI);
      rows.push({ key: `${year}-${String(month).padStart(2, '0')}`, value: offset + swing * season });
    }
  }
  return rows;
}

function history(name: string, steps: HistoryStep[], rows: BindingResult): Binding {
  const binding: Binding = { kind: 'history', property: name, windowSeconds: ELEVEN_YEARS, steps };
  values.set(JSON.stringify(binding), rows);
  return binding;
}

const widget: LineSeriesWidget = {
  type: 'lineSeries',
  title: 'Average monthly temperature',
  series: [
    { label: 'Daily high', value: history('temperature', [{ fold: 'day', function: 'Max' }, { fold: 'month', function: 'Average' }], monthly(24, 5)) },
    { label: 'Daily mean', value: history('temperature', [{ fold: 'month', function: 'Average' }], monthly(17, 5)) },
    { label: 'Daily low', value: history('temperature', [{ fold: 'day', function: 'Min' }, { fold: 'month', function: 'Average' }], monthly(11, 5)) },
  ],
  unit: '°C',
  format: 'decimal1',
};

function draw(drawn: LineSeriesWidget = widget) {
  return render(<LineSeries widget={drawn} context={{} as ResolveContext} />);
}

describe('the multi-line series', () => {
  it('draws one line with a point per group for each series, in the palette order', () => {
    const { container } = draw();

    const lines = [...container.querySelectorAll('path[data-series]')];
    expect(lines.map((line) => line.getAttribute('data-series'))).toEqual(['Daily high', 'Daily mean', 'Daily low']);
    expect(lines.map((line) => line.getAttribute('stroke'))).toEqual(['var(--series-1)', 'var(--series-2)', 'var(--series-3)']);
    expect(container.querySelectorAll('circle[data-series="Daily mean"]')).toHaveLength(132);
  });

  it('labels the years along the bottom, once each, at the first month of each', () => {
    draw();

    for (const year of ['2015', '2020', '2025']) expect(screen.getByText(year)).toBeInTheDocument();
    expect(screen.queryByText('2014')).toBeNull();
  });

  it('carries a legend for the series, the window it draws, and a table twin of every group', () => {
    const { container } = draw();

    const legend = screen.getByRole('list');
    expect(within(legend).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'Daily high', 'Daily mean', 'Daily low',
    ]);
    expect(screen.getByText('last 11 years')).toBeInTheDocument();
    // Counted off the DOM rather than by role: a role query walks every node of the 133-row table,
    // which took the loaded build agent past the test timeout.
    expect(container.querySelectorAll('table tr')).toHaveLength(133);
  });

  it('opens a readout of every series at the group nearest the pointer', () => {
    const { container } = draw();
    const chart = container.querySelector('svg')!;
    Object.defineProperty(chart, 'getBoundingClientRect', { value: () => ({ left: 0, top: 0, width: 480, height: 260 }) });

    fireEvent.mouseMove(chart, { clientX: 479, clientY: 100 });

    const tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText('2025-12')).toBeInTheDocument();
    expect(within(tooltip).getByText('Daily high')).toBeInTheDocument();
    expect(within(tooltip).getAllByText(/°C/)).toHaveLength(3);
  });

  it('walks the groups from the keyboard once the chart has focus', () => {
    const { container } = draw();
    const chart = container.querySelector('svg')!;

    fireEvent.focus(chart);
    expect(within(screen.getByRole('tooltip')).getByText('2025-12')).toBeInTheDocument();

    fireEvent.keyDown(chart, { key: 'ArrowLeft' });
    expect(within(screen.getByRole('tooltip')).getByText('2025-11')).toBeInTheDocument();

    fireEvent.keyDown(chart, { key: 'Home' });
    expect(within(screen.getByRole('tooltip')).getByText('2015-01')).toBeInTheDocument();

    fireEvent.blur(chart);
    expect(screen.queryByRole('tooltip')).toBeNull();
  });

  it('leaves out a series the platform answered nothing for, legend and all', () => {
    const { container } = draw({
      ...widget,
      series: [widget.series[0], { label: 'Never answered', value: { kind: 'const', value: 0 } }],
    });

    expect(container.querySelectorAll('path[data-series]')).toHaveLength(1);
    expect(screen.queryByText('Never answered')).toBeNull();
  });

  it('names the chart and its series for a reader who cannot see it', () => {
    draw();

    expect(screen.getByRole('img', { name: /Average monthly temperature/ })).toBeInTheDocument();
  });
});

describe('a line with a scale', () => {
  const steps: HistoryStep[] = [{ fold: 'month', function: 'Average' }];
  const metresASecond = monthly(4, 2);
  const gusts = history('gustKilometresAnHour', steps, monthly(20, 3));
  const scaled: LineSeriesWidget = {
    ...widget,
    unit: 'km/h',
    series: [
      { label: 'At ten metres', scale: 3.6, value: history('windSpeedMetresASecond', steps, metresASecond) },
      { label: 'Gusts', value: gusts },
    ],
  };
  const alreadyConverted: LineSeriesWidget = {
    ...scaled,
    series: [
      { label: 'At ten metres', value: history('windSpeedKilometresAnHour', steps, metresASecond.map((row) => ({ ...row, value: row.value * 3.6 }))) },
      { label: 'Gusts', value: gusts },
    ],
  };
  const lineOf = (container: HTMLElement, label: string) => container.querySelector(`path[data-series="${label}"]`)?.getAttribute('d');

  it('draws each point where its value times the scale stands, on an axis fitted to it', () => {
    const drawnScaled = draw(scaled).container;
    const drawnConverted = draw(alreadyConverted).container;

    expect(lineOf(drawnScaled, 'At ten metres')).toBe(lineOf(drawnConverted, 'At ten metres'));
  });

  it('leaves a line stating no scale as the platform answered it', () => {
    const drawnScaled = draw(scaled).container;
    const drawnConverted = draw(alreadyConverted).container;

    expect(lineOf(drawnScaled, 'Gusts')).toBe(lineOf(drawnConverted, 'Gusts'));
  });

  it('tells the value times the scale beside the unit, in the readout and in the table', () => {
    const { container } = draw(scaled);

    fireEvent.focus(container.querySelector('svg')!);
    const tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText('20.6 km/h')).toBeInTheDocument();
    expect(within(tooltip).getByText('22.6 km/h')).toBeInTheDocument();

    const december = [...container.querySelectorAll('table tbody tr')].at(-1)!;
    expect([...december.querySelectorAll('td')].map((cell) => cell.textContent)).toEqual(['20.6 km/h', '22.6 km/h']);
  });
});

describe('the bands behind the lines of a line chart', () => {
  function bound(name: string, value: number): Binding {
    const binding: Binding = { kind: 'property', thing: '$scope', property: name };
    values.set(JSON.stringify(binding), value);
    return binding;
  }

  const banded: LineSeriesWidget = {
    ...widget,
    bands: [
      { label: 'Comfortable in summer clothing', from: bound('summerComfortLowerCelsius', 23), to: bound('summerComfortUpperCelsius', 26), colour: '#4f9a6a' },
      { label: 'Above the limit', from: bound('upperLimitCelsius', 40), colour: '#dc2626' },
    ],
  };

  it('draws each band between the bounds the model states, in its colour, under the lines', () => {
    const { container } = draw({ ...banded, floor: 0, ceiling: 45 });

    const bands = [...container.querySelectorAll('rect[data-band]')];
    expect(bands.map((band) => band.getAttribute('data-band'))).toEqual(['Comfortable in summer clothing', 'Above the limit']);
    expect(bands[0]).toHaveAttribute('fill', '#4f9a6a');
    // Three degrees of comfort against the five between the limit and the ceiling of 45.
    expect(Number(bands[0].getAttribute('height')) / Number(bands[1].getAttribute('height'))).toBeCloseTo(3 / 5, 5);
    expect(screen.getByText('Comfortable in summer clothing')).toBeInTheDocument();

    const firstLine = container.querySelector('path[data-series]')!;
    expect(bands[1].compareDocumentPosition(firstLine) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('fits the axis to the bands as well as the lines where the specification fixes neither end', () => {
    const { container } = draw(banded);

    const limit = container.querySelector('rect[data-band="Above the limit"]');
    expect(limit).not.toBeNull();
    expect(Number(limit!.getAttribute('y'))).toBeGreaterThanOrEqual(8);
    expect(Number(limit!.getAttribute('height'))).toBeGreaterThan(0);
  });

  it('leaves out a band whose stated bound the model does not answer, never shading to the edge for it', () => {
    const { container } = draw({
      ...banded,
      bands: [{ label: 'Never answered', from: { kind: 'property', thing: '$scope', property: 'neverStated' }, colour: '#000000' }],
    });

    expect(container.querySelector('rect[data-band]')).toBeNull();
    expect(container.querySelectorAll('path[data-series]')).toHaveLength(3);
  });
});

describe('a line chart over the months of the year', () => {
  /** Twelve rows keyed as the platform keys a month-of-year fold, in the order it answers them. */
  function byMonth(first: number): { key: string; value: number }[] {
    return Array.from({ length: 12 }, (_, month) => ({ key: String(month + 1), value: first + month }));
  }

  const steps: HistoryStep[] = [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }];
  const overTheYear: LineSeriesWidget = {
    type: 'lineSeries',
    title: 'Relative air humidity',
    unit: '%',
    series: [
      { label: 'Daily high', value: history('relativeHumidityHigh', steps, byMonth(60)) },
      { label: 'Daily low', value: history('relativeHumidityLow', steps, byMonth(30)) },
    ],
  };

  it('draws January to December from left to right', () => {
    const { container } = draw(overTheYear);

    const points = [...container.querySelectorAll('circle[data-series="Daily high"]')]
      .map((point) => ({ across: Number(point.getAttribute('cx')), down: Number(point.getAttribute('cy')) }))
      .sort((left, right) => left.across - right.across);
    expect(points).toHaveLength(12);
    // The values rise month by month, so a later month stands higher on the chart.
    for (let month = 1; month < 12; month++) expect(points[month].down).toBeLessThan(points[month - 1].down);
  });

  it('names each month along the axis and in the table, and labels no year', () => {
    const { container } = draw(overTheYear);

    const axis = [...container.querySelectorAll('svg text')].map((label) => label.textContent);
    expect(axis).toEqual(expect.arrayContaining(['Jan', 'Jun', 'Dec']));
    expect([...container.querySelectorAll('table tbody th')].map((cell) => cell.textContent)).toEqual([
      'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec',
    ]);
  });

  it('keeps every month label inside the chart: the first starts at its line, the last ends at its line, the rest are centred', () => {
    const { container } = draw(overTheYear);

    const anchorOf = (month: string) =>
      [...container.querySelectorAll('svg text')].find((label) => label.textContent === month)!.getAttribute('text-anchor');
    expect(anchorOf('Jan')).toBe('start');
    expect(['Feb', 'Jun', 'Nov'].map(anchorOf)).toEqual(['middle', 'middle', 'middle']);
    expect(anchorOf('Dec')).toBe('end');
  });

  it('starts each year label at its line on a chart over the years', () => {
    const { container } = draw();

    const years = [...container.querySelectorAll('svg text')].filter((label) => /^\d{4}$/.test(label.textContent ?? ''));
    expect(years.length).toBeGreaterThan(0);
    for (const year of years) expect(year).toHaveAttribute('text-anchor', 'start');
  });

  it('reads out a month by its name, walking December back to January', () => {
    const { container } = draw(overTheYear);
    const chart = container.querySelector('svg')!;

    fireEvent.focus(chart);
    expect(within(screen.getByRole('tooltip')).getByText('Dec')).toBeInTheDocument();

    fireEvent.keyDown(chart, { key: 'Home' });
    expect(within(screen.getByRole('tooltip')).getByText('Jan')).toBeInTheDocument();
  });
});

describe('LineSeries as a small picture', () => {
  it('draws its marks with no legend, labels, tooltip or table button', () => {
    expectASmallPictureOf(<LineSeries widget={widget} context={{} as ResolveContext} />);
  });
});
