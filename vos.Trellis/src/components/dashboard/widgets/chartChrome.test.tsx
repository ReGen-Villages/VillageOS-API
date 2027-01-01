import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import type { Binding, ResolveContext } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import { asked, values } from '../../../testBindingValues';
import { formatNumber } from './format';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { AxisLabel, AxisUnit, ChartBands, HistoryWindow, MonthColumn, SeriesTable, ValueGridlines } = await import('./chartChrome');

describe('ValueGridlines', () => {
  const drawn = (format?: 'percent') => render(
    <svg><ValueGridlines ticks={[0, 0.5, 1]} y={(value) => 100 - value * 100} left={40} right={300} format={format} /></svg>,
  ).container;

  it('draws a line across the plot at each tick, labelled on the axis', () => {
    const lines = [...drawn().querySelectorAll('line')];

    expect(lines.map((line) => line.getAttribute('y1'))).toEqual(['100', '50', '0']);
    expect(lines.every((line) => line.getAttribute('x1') === '40' && line.getAttribute('x2') === '300')).toBe(true);
  });

  it('labels each tick in the format it is given, whole numbers when none is', () => {
    expect([...drawn().querySelectorAll('text')].map((text) => text.textContent))
      .toEqual([0, 0.5, 1].map((tick) => formatNumber(tick, 'integer')));
    expect([...drawn('percent').querySelectorAll('text')].map((text) => text.textContent))
      .toEqual([0, 0.5, 1].map((tick) => formatNumber(tick, 'percent')));
  });
});

describe('ChartBands', () => {
  it('runs a band the model leaves without a lower bound down to the foot of the domain', () => {
    const { container } = render(
      <svg><ChartBands bands={[{ label: 'Below', colour: '#111111', from: null, to: 5 }]} domain={[0, 10]} y={(value) => 100 - value * 10} left={0} right={50} /></svg>,
    );

    const band = container.querySelector('rect[data-band="Below"]')!;
    expect([band.getAttribute('y'), band.getAttribute('height')]).toEqual(['50', '50']);
  });
});

describe('Bug 10905: a text in a chart reaches to the same side in every language', () => {
  const anchorsIn = async (language: string) => {
    await act(() => i18n.changeLanguage(language));
    const { container } = render(
      <svg>
        {(['start', 'middle', 'end'] as const).map((side) => <AxisLabel key={side} textAnchor={side}>{side}</AxisLabel>)}
      </svg>,
    );
    return [...container.querySelectorAll('text')].map((text) => text.getAttribute('text-anchor'));
  };
  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('by swapping start and end in Arabic, where a text starts on the right', async () => {
    expect(await anchorsIn('ar-SA')).toEqual(['end', 'middle', 'start']);
  });

  it('by leaving them as they are in a language read from left to right', async () => {
    expect(await anchorsIn('de')).toEqual(['start', 'middle', 'end']);
  });
});

describe('MonthColumn', () => {
  const column = (active: boolean, onActive = vi.fn()) => render(
    <svg>
      <MonthColumn monthKey="7" centre={100} markWidth={20} plotTop={8} plotBottom={228} name="Jul" readOut="Jul: 31 °C"
                   active={active} onActive={onActive}>
        <rect data-mark="bar" />
      </MonthColumn>
    </svg>,
  ).container;

  it('reads as one image named by its read-out, with its marks and its name under the axis', () => {
    const month = column(false).querySelector('[data-month="7"]')!;

    expect(month).toHaveAttribute('role', 'img');
    expect(month).toHaveAttribute('aria-label', 'Jul: 31 °C');
    expect(month.querySelector('[data-mark="bar"]')).not.toBeNull();
    expect(month).toHaveTextContent('Jul');
  });

  it('is active while focused or under the pointer, and outlined only while active', () => {
    const onActive = vi.fn();
    const month = column(false, onActive).querySelector('[data-month="7"]')!;

    fireEvent.focus(month);
    fireEvent.blur(month);
    fireEvent.mouseEnter(month);
    fireEvent.mouseLeave(month);

    expect(onActive.mock.calls).toEqual([[true], [false], [true], [false]]);
    expect(month.querySelectorAll('rect[fill="none"]')).toHaveLength(0);
    expect(column(true).querySelectorAll('rect[fill="none"]')).toHaveLength(1);
  });

  it('is a pressed button when it can be pressed, pressed again by Enter or Space and by no other key', () => {
    const onPress = vi.fn();
    const month = render(
      <svg>
        <MonthColumn monthKey="7" centre={100} markWidth={20} plotTop={8} plotBottom={228} name="Jul" readOut="Jul: 31 °C"
                     active={false} onActive={vi.fn()} pressed onPress={onPress}>
          <rect data-mark="bar" />
        </MonthColumn>
      </svg>,
    ).container.querySelector('[data-month="7"]')!;

    expect(month).toHaveAttribute('role', 'button');
    expect(month).toHaveAttribute('aria-pressed', 'true');

    fireEvent.keyDown(month, { key: 'a' });
    fireEvent.keyDown(month, { key: 'Tab' });
    expect(onPress).not.toHaveBeenCalled();

    fireEvent.keyDown(month, { key: 'Enter' });
    fireEvent.keyDown(month, { key: ' ' });
    expect(onPress).toHaveBeenCalledTimes(2);
  });
});

describe('AxisUnit', () => {
  it('writes the unit under the value axis', () => {
    const { container } = render(<svg><AxisUnit unit="°C" left={40} plotBottom={228} /></svg>);

    expect(container.querySelector('text')).toHaveTextContent('°C');
    expect(container.querySelector('text')!.getAttribute('y')).toBe('243');
  });

  it('Bug 10895: sets the unit apart in Arabic', async () => {
    await act(() => i18n.changeLanguage('ar-SA'));
    const { container } = render(<svg><AxisUnit unit="°C" left={40} plotBottom={228} /></svg>);
    const written = container.querySelector('text')!.textContent;
    await act(() => i18n.changeLanguage('en'));

    expect(written).toBe('\u2068°C\u2069');
  });

  it('writes nothing for a chart with no unit', () => {
    const { container } = render(<svg><AxisUnit unit={undefined} left={40} plotBottom={228} /></svg>);

    expect(container.querySelector('text')).toBeNull();
  });
});

describe('SeriesTable', () => {
  it('is hidden by a block that clips it, so its width cannot widen the page', () => {
    render(
      <SeriesTable
        caption="Temperature range"
        columns={['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']}
        rows={[{ name: 'Recorded high', cells: Array(12).fill('33 °C') }]}
      />,
    );

    const table = screen.getByRole('table', { name: 'Temperature range' });
    expect(table).not.toHaveClass('sr-only');
    expect(table.parentElement?.tagName).toBe('DIV');
    expect(table.parentElement).toHaveClass('sr-only');
  });

  it('shows the same table to every reader when its button is pressed, and hides it again', () => {
    render(<SeriesTable caption="Wind" columns={['Mean']} rows={[{ name: 'Jan', cells: ['12 km/h'] }]} />);
    const button = screen.getByRole('button', { name: 'Table' });
    expect(button).toHaveAttribute('aria-pressed', 'false');

    fireEvent.click(button);

    expect(button).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('table', { name: 'Wind' }).parentElement).not.toHaveClass('sr-only');
    expect(screen.getByText('12 km/h')).toBeVisible();

    fireEvent.click(button);
    expect(screen.getByRole('table', { name: 'Wind' }).parentElement).toHaveClass('sr-only');
  });

  it('builds a table too large to keep hidden only once it is asked for', () => {
    render(<SeriesTable caption="Every day" columns={['00:00']} rows={[{ name: 'Jan 1', cells: ['3'] }]} hiddenUntilShown />);
    expect(screen.queryByRole('table')).toBeNull();

    fireEvent.click(screen.getByRole('button', { name: 'Table' }));

    expect(screen.getByRole('table', { name: 'Every day' })).toBeInTheDocument();
  });
});

describe('HistoryWindow', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en');
  });

  const A_DAY = 86_400;
  const context = {} as ResolveContext;
  const over = (window: { windowSeconds: number } | { calendarYears: number }): Binding =>
    ({ kind: 'history', property: 'temperature', ...window, steps: [{ fold: 'all', function: 'Max' }] });
  const overYearsThatCounted = (calendarYears: number, countedYears: number[]): Binding => {
    const binding = over({ calendarYears });
    values.set(JSON.stringify({ ...binding, answer: 'countedYears' }), countedYears);
    return binding;
  };
  const line = (binding: Binding | undefined) =>
    render(<HistoryWindow binding={binding} context={context} />).container.textContent;

  beforeEach(() => values.clear());

  it('words a trailing window as its years or days', () => {
    expect(line(over({ windowSeconds: 11 * 365 * A_DAY }))).toBe('last 11 years');
    expect(line(over({ windowSeconds: 90 * A_DAY }))).toBe('last 90 days');
  });

  it('words a calendar window as calendar years, one or several', () => {
    expect(line(over({ calendarYears: 10 }))).toBe('last 10 calendar years');
    expect(line(over({ calendarYears: 1 }))).toBe('last calendar year');
  });

  it('names the first and the last of the years the read counted', () => {
    expect(line(overYearsThatCounted(10, [2016, 2017, 2018, 2019, 2020, 2021, 2022, 2023, 2024, 2025])))
      .toBe('last 10 calendar years · 2016–2025');
  });

  it('names the one year a read counted', () => {
    expect(line(overYearsThatCounted(1, [2025]))).toBe('last calendar year · 2025');
  });

  it('words the window alone where the read counted no complete year', () => {
    expect(line(overYearsThatCounted(10, []))).toBe('last 10 calendar years');
  });

  it('asks no years of a trailing window, which counts none', () => {
    asked.length = 0;

    line(over({ windowSeconds: 90 * A_DAY }));

    expect(asked.join()).not.toContain('countedYears');
  });

  it.each(['de', 'es', 'fr', 'it', 'nl', 'ar'])('words a calendar window in %s apart from a trailing one, and names its years', async (language) => {
    await i18n.changeLanguage(language);

    const calendar = line(overYearsThatCounted(10, [2016, 2025]));
    expect(calendar).toContain('10');
    expect(calendar).toContain('2016–2025');
    expect(calendar.split(' · ')[0]).not.toBe(line(over({ windowSeconds: 10 * 365 * A_DAY })));
    expect(calendar).not.toContain('lastCalendarYears');
  });

  it('draws nothing for a chart that reads no window', () => {
    expect(line(undefined)).toBe('');
    expect(line({ kind: 'const', value: 1 })).toBe('');
  });
});
