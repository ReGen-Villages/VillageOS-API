import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import type { Binding, DashboardSection, ModelReads, ResolveContext, Widget } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';

import i18n from '../../i18n';
import { failed, unanswered, values } from '../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../testBindingValues')).withAnsweredBindings(importOriginal));

const { ThemedTiles } = await import('./ThemedTiles');

const asked = (property: string): Binding => ({ kind: 'value', property });
const monthly = (property: string): Binding => ({
  kind: 'history', property, calendarYears: 1, minimumDaysPerYear: 365, steps: [{ fold: 'monthOfYear', function: 'Average' }],
});
const range = (prefix: string) => ({
  recordedHigh: monthly(`${prefix}RecordedHigh`), designHigh: monthly(`${prefix}DesignHigh`), averageHigh: monthly(`${prefix}AverageHigh`),
  mean: monthly(`${prefix}Mean`), averageLow: monthly(`${prefix}AverageLow`), designLow: monthly(`${prefix}DesignLow`),
  recordedLow: monthly(`${prefix}RecordedLow`),
});
const boxes = {
  whiskerLow: monthly('whiskerLow'), boxLow: monthly('boxLow'), median: monthly('median'), boxHigh: monthly('boxHigh'),
  whiskerHigh: monthly('whiskerHigh'),
};
const horizons = asked('horizons');

const charts: Widget[] = [
  { type: 'lineSeries', title: 'Line series', series: [{ label: 'Mean', value: monthly('lineMean') }] },
  { type: 'columns', title: 'Columns', series: [{ label: 'Rain', value: monthly('rain') }] },
  { type: 'rangeBar', title: 'Range bar', months: range('range') },
  { type: 'boxPlot', title: 'Box plot', months: boxes },
  {
    type: 'heatmap',
    title: 'Heatmap',
    value: { kind: 'history', property: 'hourly', windowSeconds: 315_360_000, steps: [{ fold: 'hourOfDay,dayOfYear', function: 'Average' }] },
  },
  { type: 'stackedShares', title: 'Stacked shares', classes: [{ label: 'Hot', colour: '#dc2626', share: monthly('hotShare') }] },
  { type: 'divergingBar', title: 'Diverging bar', up: { label: 'Above', value: monthly('above') }, down: { label: 'Below', value: monthly('below') } },
  { type: 'densityGrid', title: 'Density grid', cells: asked('cells'), across: { label: 'Across' }, up: { label: 'Up' } },
  {
    type: 'depthProfile',
    title: 'Depth profile',
    rows: horizons,
    labelKey: 'name',
    orderKey: 'topCentimetres',
    parts: [{ label: 'Sand', key: 'sandPercent', colour: '#e0b973' }],
  },
];

const sections: DashboardSection[] = [{ theme: 'theme-soil', widgets: charts }];
const context: ResolveContext = { index: buildModelIndex([], []), scopeId: null, reads: {} as ModelReads };

beforeEach(async () => {
  values.clear();
  unanswered.clear();
  failed.clear();
  await i18n.changeLanguage('en');
});

function openTheTopic() {
  render(
    <ThemedTiles
      sections={sections}
      themes={[{ id: 'theme-soil', name: 'Soil', colour: '#8B5E3C', icon: 'sprout', order: 1 }]}
      wording={{}}
      context={context}
      translate={(text) => text}
    />,
  );
  fireEvent.click(screen.getByRole('button', { name: 'Soil' }));
}

const tile = (title: string) => screen.getByRole('button', { name: title });
const picture = (title: string) => tile(title).querySelector('svg[role="img"]');

describe('a chart tile whose answers arrived with nothing to draw', () => {
  it.each(charts.map((chart) => chart.title!))('reads "Not assessed" and hides the empty picture: %s', (title) => {
    openTheTopic();

    expect(within(tile(title)).getByText('Not assessed')).toBeVisible();
    expect(within(tile(title)).queryByText('Press to ask again.')).toBeNull();
    if (picture(title)) expect(picture(title)).not.toBeVisible();
  });

  it('reads "Not assessed" for depth rows that arrive holding no figure, as when the source gave up on every depth', () => {
    values.set(JSON.stringify(horizons), [
      { name: '0-5 cm', topCentimetres: 0, sandPercent: null },
      { name: '5-15 cm', topCentimetres: 5, sandPercent: null },
    ]);
    openTheTopic();

    expect(within(tile('Depth profile')).getByText('Not assessed')).toBeVisible();
  });

  it('draws the picture and does not read "Not assessed" once one depth holds a figure', () => {
    values.set(JSON.stringify(horizons), [
      { name: '0-5 cm', topCentimetres: 0, sandPercent: 41 },
      { name: '5-15 cm', topCentimetres: 5, sandPercent: null },
    ]);
    openTheTopic();

    expect(within(tile('Depth profile')).queryByText('Not assessed')).toBeNull();
    expect(picture('Depth profile')).toBeVisible();
  });

  it('says it is waiting, not "Not assessed", while its answers have not arrived', () => {
    unanswered.add(JSON.stringify(horizons));
    openTheTopic();

    expect(within(tile('Depth profile')).queryByText('Not assessed')).toBeNull();
    expect(within(tile('Depth profile')).getByText('Waiting for its figures…')).toBeVisible();
  });

  it('words "Not assessed" in the page language', async () => {
    openTheTopic();
    await act(() => i18n.changeLanguage('de'));

    expect(within(await screen.findByRole('button', { name: 'Depth profile' })).getByText(i18n.t('tiles.notAssessed'))).toBeVisible();
  });
});
