import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import type { Binding, BindingResult, MonthStripWidget, ResolveContext } from '@tendril-ui/tendril';

import i18n from '../../../i18n';
import { values } from '../../../testBindingValues';
import { monthNames } from './historySeries';
import { BulletinMonth } from './bulletinMonth';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { MonthStrip } = await import('./MonthStrip');

function monthly(property: string, figures: (number | null)[]): Binding {
  const binding: Binding = {
    kind: 'history', property, calendarYears: 10, minimumDaysPerYear: 365,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
  };
  values.set(JSON.stringify(binding), figures.flatMap((value, month) => (value === null ? [] : [{ key: String(month + 1), value }])));
  return binding;
}

function line(property: string, answer: number | null): Binding {
  const binding: Binding = { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], property };
  values.set(JSON.stringify(binding), answer as BindingResult);
  return binding;
}

function rows(archetype: string, answer: Record<string, unknown>[]): Binding {
  const binding: Binding = { kind: 'thingList', archetype };
  values.set(JSON.stringify(binding), answer as BindingResult);
  return binding;
}

const HIGHS = [20, 22, 26, 30, 34, 38, 40, 40, 36, 30, 24, 20];
const LOWS = [10, 11, 14, 18, 22, 25, 27, 27, 24, 19, 13, 10];

const temperature: MonthStripWidget = {
  type: 'monthStrip',
  title: 'Temperature',
  unit: '°C',
  format: 'integer',
  value: monthly('temperatureCelsius', HIGHS),
  low: monthly('nightTemperatureCelsius', LOWS),
  classes: [
    { label: 'pleasant', to: line('warmAfternoonCelsius', 25), colour: '#a2b5a0' },
    { label: 'warm', from: line('warmAfternoonCelsius', 25), to: line('hotAfternoonCelsius', 32), colour: '#dcc8a3' },
    { label: 'hot', from: line('hotAfternoonCelsius', 32), colour: '#d56406' },
  ],
};

function draw(drawn: MonthStripWidget) {
  return render(<MonthStrip widget={drawn} context={{} as ResolveContext} />);
}

function barsOf(container: HTMLElement) {
  return [...container.querySelectorAll('rect[data-month]')].map((bar) => ({
    month: bar.getAttribute('data-month'),
    top: Number(bar.getAttribute('y')),
    bottom: Number(bar.getAttribute('y')) + Number(bar.getAttribute('height')),
    fill: bar.getAttribute('fill'),
  }));
}

describe('the month strip', () => {
  it('draws one bar a month, January first, each from its low to its value', () => {
    const bars = barsOf(draw(temperature).container);

    expect(bars.map((bar) => bar.month)).toEqual(['1', '2', '3', '4', '5', '6', '7', '8', '9', '10', '11', '12']);
    const unit = (bars[0].bottom - bars[0].top) / (HIGHS[0] - LOWS[0]);
    expect((bars[6].bottom - bars[6].top) / unit).toBeCloseTo(HIGHS[6] - LOWS[6], 5);
    expect(bars[6].top).toBeLessThan(bars[0].top);
    expect(bars[6].bottom).toBeLessThan(bars[0].bottom);
  });

  it('raises a bar from nought where the strip has no low', () => {
    const bars = barsOf(draw({ ...temperature, low: undefined }).container);

    expect(bars[0].bottom).toBeCloseTo(bars[6].bottom, 5);
    expect((bars[6].bottom - bars[6].top) / (bars[0].bottom - bars[0].top)).toBeCloseTo(HIGHS[6] / HIGHS[0], 5);
  });

  it('draws no bar for a month whose low the model does not answer, rather than raise it from nought', () => {
    const lowsWithAGap = [...LOWS.slice(0, 6), null, ...LOWS.slice(7)];
    const bars = barsOf(draw({ ...temperature, low: monthly('nightTemperatureWithAGap', lowsWithAGap) }).container);

    expect(bars).toHaveLength(11);
    expect(bars.map((bar) => bar.month)).not.toContain('7');
  });

  it('colours each bar by the first class holding its value, from inclusive and to exclusive', () => {
    const fills = barsOf(draw(temperature).container).map((bar) => bar.fill);

    expect(fills.slice(0, 7)).toEqual(['#a2b5a0', '#a2b5a0', '#dcc8a3', '#dcc8a3', '#d56406', '#d56406', '#d56406']);
  });

  it('leaves out a class whose bound the model does not answer, from the bars and the legend', () => {
    const unanswered = { ...temperature, classes: [temperature.classes![0], { label: 'warm', from: line('neverAnswered', null), colour: '#dcc8a3' }] };
    const { container } = draw(unanswered);

    expect(barsOf(container).map((bar) => bar.fill)).not.toContain('#dcc8a3');
    expect(screen.queryByText('warm')).toBeNull();
    expect(screen.getByText('pleasant')).toBeInTheDocument();
  });

  it('multiplies each figure by its scale before it is drawn and coloured', () => {
    const wind: MonthStripWidget = {
      type: 'monthStrip', title: 'Wind', unit: 'km/h', format: 'integer', scale: 3.6,
      value: monthly('windSpeedMetresPerSecond', [5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 10]),
      classes: [{ label: 'windy', from: line('windyKilometresPerHour', 30), colour: '#3d6f8f' }],
    };
    const { container } = draw(wind);

    expect(barsOf(container).map((bar) => bar.fill).slice(10)).toEqual([expect.not.stringMatching('#3d6f8f'), '#3d6f8f']);
    expect([...container.querySelectorAll('table tbody tr')][11].querySelector('td')?.textContent).toBe('36 km/h');
  });

  it('writes the note under each month it answers', () => {
    const rainy = { ...temperature, note: { value: monthly('rainyDays', [3, 2, 1, 0, 0, 0, 0, 0, 1, 2, 4, null]), format: 'integer' as const, unit: 'days' } };
    const { container } = draw(rainy);

    const notes = [...container.querySelectorAll('[data-note]')].map((note) => [note.getAttribute('data-note'), note.textContent]);
    expect(notes).toHaveLength(11);
    expect(notes[0]).toEqual(['1', '3']);
  });

  it('draws an arrow under each month the prevailing-wind rows name, turned to its bearing, and none under a month they leave out', () => {
    const prevailing = rows('MonthlyPrevailingWind', [{ month: 1, degrees: 90 }, { month: 2, degrees: 270 }]);
    const { container } = draw({ ...temperature, bearing: { rows: prevailing, monthKey: 'month', bearingKey: 'degrees' } });

    const arrows = [...container.querySelectorAll('[data-bearing]')];
    expect(arrows.map((arrow) => arrow.getAttribute('data-bearing'))).toEqual(['1', '2']);
    expect(arrows[0].getAttribute('transform')).toContain('rotate(90');
    expect(arrows[1].getAttribute('transform')).toContain('rotate(270');
  });

  it('draws its icon on each bar it draws', () => {
    const { container } = draw({ ...temperature, icon: 'sun' });

    expect(container.querySelectorAll('[data-icon="sun"]')).toHaveLength(12);
  });

  it('names each month by the model\'s own words where the strip binds them', () => {
    const words = rows('MonthOfTheYear', HIGHS.map((_, month) => ({ order: month + 1, wording: JSON.stringify({ en: `Month ${month + 1}` }) })));
    const { container } = draw({ ...temperature, monthWords: { rows: words, orderKey: 'order', wordingKey: 'wording' } });

    expect([...container.querySelectorAll('table tbody th')].map((cell) => cell.textContent)).toContain('Month 7');
  });

  it('writes the short month name under each bar, as every monthly chart does, and reads out the model\'s own words', () => {
    const words = rows('MonthOfTheYear', HIGHS.map((_, month) => ({ order: month + 1, wording: JSON.stringify({ en: `Month ${month + 1}` }) })));
    const { container } = draw({ ...temperature, monthWords: { rows: words, orderKey: 'order', wordingKey: 'wording' } });
    const july = container.querySelector('g[data-month="7"]')!;

    expect(july.querySelector(':scope > text')).toHaveTextContent(monthNames(i18n.language)[6]);
    expect(july.getAttribute('aria-label')).toMatch(/^Month 7: /);
  });

  it('carries a table twin of every month with its value and its low, and a legend of its classes', () => {
    const { container } = draw(temperature);

    const tableRows = [...container.querySelectorAll('table tbody tr')];
    expect(tableRows).toHaveLength(12);
    expect([...tableRows[6].querySelectorAll('td')].map((cell) => cell.textContent)).toEqual(['40 °C', '27 °C']);
    for (const label of ['pleasant', 'warm', 'hot']) expect(screen.getByText(label)).toBeInTheDocument();
  });

  it('reads out a month in a tooltip while it has the focus, and takes the tooltip away when the focus leaves', () => {
    const { container } = draw(temperature);
    const july = container.querySelector('g[data-month="7"]')!;

    fireEvent.focus(july);
    const tooltip = screen.getByRole('tooltip');
    expect(within(tooltip).getByText(monthNames(i18n.language)[6])).toBeInTheDocument();
    expect(within(tooltip).getByText('27 °C – 40 °C')).toBeInTheDocument();

    fireEvent.blur(july);
    expect(screen.queryByRole('tooltip')).not.toBeInTheDocument();
  });

  it('names the chart for a reader who cannot see it', () => {
    draw(temperature);

    expect(screen.getByRole('img', { name: 'Temperature' })).toBeInTheDocument();
  });
});

describe('the month strip on a bulletin page', () => {
  function drawShowing(month: number, showMonth = vi.fn()) {
    render(
      <BulletinMonth.Provider value={{ month, showMonth, moving: false, page: temperature }}>
        <MonthStrip widget={temperature} context={{} as ResolveContext} />
      </BulletinMonth.Provider>,
    );
    return showMonth;
  }
  const monthButton = (name: string) => screen.getByRole('button', { name: new RegExp(`^${name}:`) });
  const monthsToPress = () => screen.queryAllByRole('button').filter((button) => button.hasAttribute('data-month'));

  it('marks the month the bulletin shows, and only that month', () => {
    drawShowing(7);

    expect(monthButton('Jul')).toHaveAttribute('aria-pressed', 'true');
    expect(monthButton('Mar')).toHaveAttribute('aria-pressed', 'false');
    expect(monthsToPress()).toHaveLength(12);
  });

  it('shows the month pressed, by pointer or by key', () => {
    const showMonth = drawShowing(7);

    fireEvent.click(monthButton('Mar'));
    expect(showMonth).toHaveBeenLastCalledWith(3);
    fireEvent.keyDown(monthButton('Oct'), { key: 'Enter' });
    expect(showMonth).toHaveBeenLastCalledWith(10);
    fireEvent.keyDown(monthButton('May'), { key: ' ' });
    expect(showMonth).toHaveBeenLastCalledWith(5);
  });

  it('offers no month to press outside a bulletin', () => {
    draw(temperature);

    expect(monthsToPress()).toHaveLength(0);
  });
});
