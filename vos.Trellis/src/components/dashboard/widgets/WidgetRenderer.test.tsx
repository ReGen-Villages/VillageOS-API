import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { Widget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: () => ({ loading: false, error: false, value: null }),
  useBindings: (bindings: unknown[]) => bindings.map(() => ({ loading: false, error: false, value: null })),
}));

vi.mock('./OverlayMap', () => ({
  OverlayMap: ({ widget }: { widget: { title?: string } }) => <p>{`the overlay map stand-in for ${widget.title}`}</p>,
}));

const { WidgetRenderer } = await import('./WidgetRenderer');

function draw(widget: unknown) {
  render(<WidgetRenderer widget={widget as Widget} context={{} as ResolveContext} />);
}

describe('a widget kind this build has no drawing for', () => {
  it('names the kind it could not draw', () => {
    draw({ type: 'sankey', title: 'Flows' });

    expect(screen.getByText(/sankey/)).toBeInTheDocument();
  });

  it('says so even where the specification names no kind at all', () => {
    draw({ title: 'Flows' });

    expect(screen.getByText('Widget not drawn')).toBeInTheDocument();
  });

  it('draws a grid map without the notice', () => {
    draw({ type: 'gridMap', title: 'Elevation', grid: { kind: 'value', property: 'heights' } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Elevation')).toBeInTheDocument();
  });

  it('draws a map of places without the notice', () => {
    draw({ type: 'placesMap', title: 'First places', outline: { kind: 'value', property: 'boundary' } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('First places')).toBeInTheDocument();
  });

  it('draws a profile line without the notice', () => {
    draw({ type: 'profileLine', title: 'West to east', profile: { kind: 'value', property: 'levels' } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('West to east')).toBeInTheDocument();
  });

  it('draws a month strip without the notice', () => {
    draw({ type: 'monthStrip', title: 'Rain', value: { kind: 'value', property: 'rainfall' } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByRole('heading', { name: 'Rain' })).toBeInTheDocument();
  });

  it('draws a raised surface without the notice', () => {
    draw({ type: 'raisedSurface', title: 'Levels in 3D', surface: { kind: 'value', property: 'levels' } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Levels in 3D')).toBeInTheDocument();
  });

  it('draws a kind it does know without the notice', () => {
    draw({ type: 'kpi', title: 'Throughput', value: { kind: 'const', value: 1 } });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Throughput')).toBeInTheDocument();
  });

  it('draws a list with detail without the notice', () => {
    draw({ type: 'listDetail', title: 'Springs assessed', rows: { kind: 'thingList', archetype: 'Spring' }, label: { key: 'name' }, detail: [{ key: 'level', label: 'Graded' }] });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Springs assessed')).toBeInTheDocument();
  });

  it('names the kind and the part of a list with detail written without its detail', () => {
    draw({ type: 'listDetail', title: 'Springs assessed', rows: { kind: 'thingList', archetype: 'Spring' }, label: { key: 'name' } });

    expect(screen.getByText('Widget not drawn')).toBeInTheDocument();
    expect(screen.getByText(/listDetail.*detail/)).toBeInTheDocument();
    expect(screen.queryByText('Springs assessed')).toBeNull();
  });
});

// A widget whose binding this build cannot answer is refused rather than drawn, because drawing it
// puts a figure on screen that reads as an answer.
describe('a widget asking for binding vocabulary this build cannot answer', () => {
  it('names the binding kind it could not answer', () => {
    draw({ type: 'kpi', title: 'Throughput', value: { kind: 'runningTotal', property: 'volume' } });

    expect(screen.getByText(/runningTotal/)).toBeInTheDocument();
  });

  it('names a field the binding kind does not read', () => {
    draw({
      type: 'kpi', title: 'Throughput',
      value: {
        kind: 'timeseries', archetype: 'Reading', happenedAt: 'recordedAt', reduction: 'sum',
        property: 'volume', bucketSeconds: 900, buckets: 32, smoothing: 'exponential',
      },
    });

    expect(screen.getByText(/smoothing/)).toBeInTheDocument();
  });

  it('does not draw the widget it refused', () => {
    draw({ type: 'kpi', title: 'Throughput', value: { kind: 'runningTotal', property: 'volume' } });

    expect(screen.queryByText('Throughput')).toBeNull();
  });

  it('says the kind was not given where the specification names none', () => {
    draw({ type: 'kpi', title: 'Throughput', value: { property: 'volume' } });

    expect(screen.getByText(/none given/)).toBeInTheDocument();
  });

  it('draws a widget whose every binding it can answer', () => {
    draw({
      type: 'kpi', title: 'Throughput',
      value: {
        kind: 'timeseries', archetype: 'Reading', happenedAt: 'recordedAt', reduction: 'sum',
        property: 'volume', bucketSeconds: 900, buckets: 32, bucketsPerPoint: 4,
      },
    });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Throughput')).toBeInTheDocument();
  });
});

describe('the chart parts a page of calendar years, scaled lines and columns asks for', () => {
  const overTheYear = { kind: 'history', property: 'rainfall', calendarYears: 10, minimumDaysPerYear: 365, steps: [{ fold: 'monthOfYear', function: 'Sum' }] };

  it('draws a columns chart without the notice', () => {
    draw({ type: 'columns', title: 'Monthly precipitation', unit: 'mm', series: [{ label: 'Rain', value: overTheYear }] });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByRole('img', { name: 'Monthly precipitation' })).toBeInTheDocument();
  });

  it('draws a table of history questions without the notice', () => {
    draw({ type: 'historyTable', title: 'Rain by month', series: [{ label: 'Rain', unit: 'mm', value: overTheYear }] });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByText('Rain by month')).toBeInTheDocument();
  });

  it('draws a line chart over calendar years with a scaled line beside its unit', () => {
    draw({ type: 'lineSeries', title: 'Wind speed', unit: 'km/h', series: [{ label: 'At ten metres', scale: 3.6, value: overTheYear }] });

    expect(screen.queryByText('Widget not drawn')).toBeNull();
    expect(screen.getByRole('img', { name: /^Wind speed/ })).toBeInTheDocument();
  });

  it('refuses a line chart whose scaled line has no unit beside it, naming the scale', () => {
    draw({ type: 'lineSeries', title: 'Wind speed', series: [{ label: 'At ten metres', scale: 3.6, value: overTheYear }] });

    expect(screen.getByText('Widget not drawn')).toBeInTheDocument();
    expect(screen.getByText(/"scale"/)).toBeInTheDocument();
    expect(screen.queryByText('Wind speed')).toBeNull();
  });

  it('refuses a chart whose history binding states two windows, naming both', () => {
    draw({ type: 'columns', title: 'Monthly precipitation', series: [{ label: 'Rain', value: { ...overTheYear, windowSeconds: 31_536_000 } }] });

    expect(screen.getByText(/"windowSeconds, calendarYears"/)).toBeInTheDocument();
    expect(screen.queryByText('Monthly precipitation')).toBeNull();
  });
});

describe('a widget written without a part its kind requires', () => {
  const asked = { kind: 'property', thing: '$scope', property: 'asked' };

  it.each([
    ['funnel', 'stages'],
    ['bullet', 'rows'],
    ['verdict', 'rows'],
    ['working', 'rows'],
    ['exceptionBar', 'buckets'],
    ['lineSeries', 'series'],
    ['stackedShares', 'classes'],
    ['divergingBar', 'up, down'],
    ['smallMultiples', 'bars, line'],
    ['action', 'writes'],
    ['form', 'fields'],
  ])('draws a card naming the kind %s and the missing %s, in place of the widget', (type, parts) => {
    draw({ type, title: 'Wrongly written' });

    expect(screen.getByText('Widget not drawn')).toBeInTheDocument();
    expect(screen.getByText(`This view writes a widget of kind "${type}" without "${parts}", which that kind requires.`)).toBeInTheDocument();
    expect(screen.queryByText('Wrongly written')).toBeNull();
  });

  it('names the choices of an action that writes without any', () => {
    draw({ type: 'action', title: 'Decide', rows: asked, writes: { property: 'decision' } });

    expect(screen.getByText('This view writes a widget of kind "action" without "writes.choices", which that kind requires.')).toBeInTheDocument();
  });

  it('names only the part left out where a kind requires two', () => {
    draw({ type: 'divergingBar', title: 'Above and below', up: { label: 'Above', value: asked } });

    expect(screen.getByText('This view writes a widget of kind "divergingBar" without "down", which that kind requires.')).toBeInTheDocument();
  });

  it('draws the widget beside it', () => {
    render(
      <>
        <WidgetRenderer widget={{ type: 'lineSeries', title: 'Wrongly written' } as unknown as Widget} context={{} as ResolveContext} />
        <WidgetRenderer widget={{ type: 'kpi', title: 'Stored', value: asked } as unknown as Widget} context={{} as ResolveContext} />
      </>,
    );

    expect(screen.getByText('Stored')).toBeInTheDocument();
    expect(screen.getByText(/without "series"/)).toBeInTheDocument();
  });
});

describe('a widget that needs one site while All is chosen (Bug 10209)', () => {
  const fromTheSite = (property: string) => ({ kind: 'related', via: [{ predicate: 'has' }], property });
  const drawWithNoSiteChosen = (widget: unknown) =>
    render(<WidgetRenderer widget={widget as Widget} context={{} as ResolveContext} entityToChoose="site" />);

  it('shows its hint in place of a title whose figures only a chosen site fills', () => {
    drawWithNoSiteChosen({
      type: 'monthStrip',
      title: '{climate} and {rain}',
      hint: 'Rain and temperature by month',
      value: fromTheSite('rainfall'),
      figures: [{ key: 'climate', value: fromTheSite('climate') }, { key: 'rain', value: fromTheSite('rainfall') }],
    });

    expect(screen.getByRole('heading', { name: 'Rain and temperature by month' })).toBeInTheDocument();
    expect(screen.queryByText(/\{climate\}/)).toBeNull();
    expect(screen.getByText(/choose one above/)).toBeInTheDocument();
  });

  it('shows no title where its hint also names a figure', () => {
    drawWithNoSiteChosen({
      type: 'monthStrip',
      title: '{rain} by month',
      hint: 'Rain in {rain}',
      value: fromTheSite('rainfall'),
      figures: [{ key: 'rain', value: fromTheSite('rainfall') }],
    });

    expect(screen.queryByRole('heading')).toBeNull();
    expect(screen.queryByText(/\{rain\}/)).toBeNull();
    expect(screen.getByText(/choose one above/)).toBeInTheDocument();
  });

  it('keeps a title that names no figure', () => {
    drawWithNoSiteChosen({ type: 'monthStrip', title: 'Rain', hint: 'By month', value: fromTheSite('rainfall') });

    expect(screen.getByRole('heading', { name: 'Rain' })).toBeInTheDocument();
    expect(screen.getByText(/choose one above/)).toBeInTheDocument();
  });
});

describe('an overlay map widget', () => {
  it('is drawn by the overlay map', () => {
    draw({ type: 'overlayMap', title: 'Map' });

    expect(screen.getByText('the overlay map stand-in for Map')).toBeInTheDocument();
  });
});
