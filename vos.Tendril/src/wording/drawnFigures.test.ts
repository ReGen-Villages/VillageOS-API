import { describe, it, expect } from 'vitest';
import { buildModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { ModelReads } from '../api/modelReads';
import type { Binding, TableColumn, Widget } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import { readWidget } from './readWidget';

type Answers = Record<string, Record<string, number | null>>;
type Held = { state: string; id: string; property: string; atLeast: number; wording: Record<string, string> };

const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;
const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing =>
  ({ Id, Name, IsArchetype, Properties }) as unknown as VosThing;
const gate = (Id: string, Name: string, isOpen: boolean | null): VosThing =>
  ({ ...thing(Id, Name, { isOpen }), PropertyTypes: { isOpen: 'vos.Boolean' } });

const members = {
  crop: [
    thing('orchard', 'Orchard', { order: 1, share: 34.2, areaSquareMetres: 1250, wholeSquareMetres: 3655, colour: '#0a0' }),
    thing('meadow', 'Meadow', { order: 2, share: 53.8, areaSquareMetres: null, wholeSquareMetres: 3655, colour: '#aa0' }),
  ],
  sector: [
    thing('east', 'East wind', { bearing: 90, order: 1, share: 12.5, colour: '#00a' }),
    thing('calm', 'Calm', { order: 2, share: 87.5, colour: '#ccc' }),
  ],
  criterion: [thing('enough-water', 'Enough water', { order: 1 }), thing('good-access', 'Good access', { order: 2 })],
  spring: [
    thing('dry', 'Dry spring', { advice: 'In name of location water is scarce' }),
    {
      ...thing('fern', 'Fern spring', { district: 'Hillside' }),
      InheritedOverrides: { spring: { SourceId: 'spring', SourceName: 'spring', Properties: { advice: 'In name of location water is scarce' } } },
    } as unknown as VosThing,
  ],
  answer: [thing('covered-state', 'Covered', { result: 'OK' })],
  gate: [gate('north-gate', 'North gate', true), gate('south-gate', 'South gate', false), gate('west-gate', 'West gate', null)],
  reservoir: [
    thing('upper', 'Upper reservoir', { group: 'site', chosen: 1, filled: 0.62, leaking: 0.1, clayPercent: 18.26, order: 1 }),
    thing('lower', 'Lower reservoir', { group: 'site', chosen: 0, filled: 0.31, leaking: null, clayPercent: null, order: 2 }),
  ],
};

function contextWith(answers: Answers = {}, held: Held[] = [], language = 'en'): ResolveContext {
  const kinds = Object.keys(members) as (keyof typeof members)[];
  return {
    index: buildModelIndex(
      [thing('is', 'is'), thing('answeredBy', 'answeredBy'), thing('site', 'Hillside', { filled: 0.62 }), ...kinds.map((kind) => thing(kind, kind, {}, true)), ...kinds.flatMap((kind) => members[kind])],
      [...kinds.flatMap((kind) => members[kind].map((member) => edge(member.Id, 'is', kind))), edge('enough-water', 'answeredBy', 'covered-state')],
    ),
    scopeId: 'site',
    reads: {
      reduce: async ({ property }: { property: string }) => ({
        Groups: Object.entries(answers[property] ?? {}).map(([Key, Value]) => ({ Key, Value })),
      }),
      thingsInState: async (state: string) => ({
        StateName: state, Things: held.filter((one) => one.state === state).map(({ id }) => ({ Id: id, Name: id })),
      }),
      thingRanges: async (id: string) => ({
        ThingId: id, ThingName: id, InheritedRanges: [],
        OwnRanges: held.filter((one) => one.id === id).map(({ state, property, atLeast, wording }) => ({
          Name: state, Criteria: '', IsInherited: false, ActiveBindings: 0, Bindings: [],
          Comparisons: [{ PropertyName: property, Operator: '>=', Value: atLeast }], Wording: JSON.stringify(wording),
        })),
      }),
    } as unknown as ModelReads,
    language,
  };
}

const byMonth = (property: string): Binding =>
  ({ kind: 'history', property, windowSeconds: 86400, steps: [{ fold: 'monthOfYear', function: 'Average' }] });
const listOf = (archetype: keyof typeof members): Binding => ({ kind: 'thingList', archetype });

describe('the figures of a chart, read out for a reader with no screen as the page writes them', () => {
  it('reads each line by the name in its legend, converted, with the unit of the chart', async () => {
    const widget: Widget = {
      type: 'lineSeries', title: 'Wind', unit: 'km/h', format: 'decimal1',
      series: [{ label: 'Strongest', value: byMonth('strongest'), scale: 3.6 }, { label: 'Weakest', value: byMonth('weakest'), scale: 3.6 }],
    };

    expect(await readWidget(widget, contextWith({ strongest: { 1: 4, 2: null }, weakest: { 1: 1 } }))).toEqual({
      type: 'lineSeries', title: 'Wind', slots: [],
      series: [
        { label: 'Strongest', unit: 'km/h', figures: [{ key: '1', value: 14.4, worded: '14.4' }, { key: '2', value: null, worded: '—' }] },
        { label: 'Weakest', unit: 'km/h', figures: [{ key: '1', value: 3.6, worded: '3.6' }] },
      ],
    });
  });

  it('gives the bounds of a chart\'s bands as they were answered', async () => {
    const widget: Widget = {
      type: 'lineSeries', series: [{ label: 'High', value: byMonth('high') }], bands: [{ label: 'Hot', colour: '#f00', from: { kind: 'const', value: 30 } }],
    };

    expect(await readWidget(widget, contextWith({ high: { 1: 20 } }))).toMatchObject({ slots: [{ kind: 'const', result: 30 }] });
  });

  it('reads each figure of an overlay map\'s tag converted and with its unit, under the sentence naming it', async () => {
    const widget: Widget = {
      type: 'overlayMap',
      overlayTag: [{ wordingKey: 'Wind of {speed} in {month}', figures: [{ key: 'speed', value: byMonth('speed'), scale: 3.6, format: 'decimal1', unit: 'km/h' }] }],
    };

    expect(await readWidget(widget, contextWith({ speed: { 1: 4 } }))).toMatchObject({
      tag: [{ reads: 'Wind of {speed} in {month}', series: [{ label: 'speed', unit: 'km/h', figures: [{ key: '1', value: 14.4, worded: '14.4' }] }] }],
      slots: [],
    });
  });

  it('reads a density grid as each cell\'s percentage of all hours, with the unit of the shares and of both axes stated once', async () => {
    const widget: Widget = {
      type: 'densityGrid', across: { label: 'Temperature', unit: '°C' }, up: { label: 'Humidity', unit: 'g/kg' },
      cells: {
        kind: 'history', property: 'temperature', windowSeconds: 86400, steps: [{ fold: 'cell', function: 'Count' }],
        bins: { width: 2 }, pairedWith: { property: 'humidity', bins: { width: 5 } },
      },
    };

    expect(await readWidget(widget, contextWith({ temperature: { '20,5': 438, '22,5': 8322 } }))).toEqual({
      type: 'densityGrid', slots: [],
      grid: {
        across: { label: 'Temperature', unit: '°C', cellWidth: 2 }, up: { label: 'Humidity', unit: 'g/kg', cellWidth: 5 },
        unit: '%', cells: [{ across: 20, up: 5, value: 5 }, { across: 22, up: 5, value: 95 }],
      },
    });
  });

  describe('a rose', () => {
    const rose = { type: 'polarShares', cells: listOf('sector'), bearingKey: 'bearing', classOrderKey: 'order', classLabelKey: 'name', classColourKey: 'colour' } as const;

    it('reads counted hours as the share of all counted hours each class has in each direction', async () => {
      const widget: Widget = {
        ...rose, bearingKey: 'order', counts: { kind: 'history', property: 'windBin', windowSeconds: 86400, steps: [{ fold: 'value', function: 'Count' }] },
      };

      const read = await readWidget(widget, contextWith({ windBin: { east: 438, calm: 8322 } }));

      expect(read).toMatchObject({
        series: [
          { label: 'East wind', figures: [{ key: '1', label: '1°', value: 0.05, worded: '5%' }] },
          { label: 'Calm', figures: [{ key: '2', label: '2°', value: 0.95, worded: '95%' }] },
        ],
      });
      expect((read as unknown as { slots: { kind: string }[] }).slots.map((slot) => slot.kind)).toEqual(['thingList']);
    });

    it('reads a column of shares as percentages, by the name of each row', async () => {
      expect(await readWidget({ ...rose, shareKey: 'share' }, contextWith())).toMatchObject({
        series: [{
          label: 'Share',
          figures: [{ key: 'east', label: 'East wind', value: 0.125, worded: '12.5%' }, { key: 'calm', label: 'Calm', value: 0.875, worded: '87.5%' }],
        }],
      });
    });
  });

  it('reads a pie as each part\'s share and amount with its unit, and what is not used', async () => {
    const widget: Widget = {
      type: 'pie', rows: listOf('crop'), shareKey: 'share', labelKey: 'name', colourKey: 'colour', orderKey: 'order',
      amountKey: 'areaSquareMetres', wholeKey: 'wholeSquareMetres', format: 'integer', unit: 'm²',
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [
        {
          label: 'Share',
          figures: [
            { key: 'orchard', label: 'Orchard', worded: '34.2%' }, { key: 'meadow', label: 'Meadow', worded: '53.8%' },
            { key: 'notUsed', label: 'Not used', value: 0.12, worded: '12.0%' },
          ],
        },
        {
          label: 'amount', unit: 'm²',
          figures: [{ key: 'orchard', label: 'Orchard', value: 1250, worded: '1,250' }, { key: 'meadow', label: 'Meadow', value: null, worded: '—' }],
        },
        { label: 'whole', unit: 'm²', figures: [{ key: 'orchard', value: 3655, worded: '3,655' }, { key: 'meadow', value: 3655, worded: '3,655' }] },
      ],
    });
  });

  it('reads share boxes as the share in force, with the amount and its unit', async () => {
    const widget: Widget = {
      type: 'shareBoxes', rows: listOf('crop'), property: 'share', labelKey: 'name', colourKey: 'colour', orderKey: 'order',
      amountKey: 'areaSquareMetres', format: 'integer', unit: 'm²',
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [
        { label: 'Share', figures: [{ key: 'orchard', label: 'Orchard', worded: '34.2%' }, { key: 'meadow', label: 'Meadow', worded: '53.8%' }] },
        { label: 'amount', unit: 'm²', figures: [{ key: 'orchard', label: 'Orchard', value: 1250, worded: '1,250' }, { key: 'meadow', value: null, worded: '—' }] },
      ],
    });
  });

  it('reads each input a person sets as its own figure', async () => {
    const widget: Widget = { type: 'inputs', fields: [{ thing: 'upper', property: 'clayPercent', format: 'decimal1' }, { thing: 'lower', property: 'clayPercent' }] };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [
        { label: 'clayPercent', figures: [{ key: 'upper', value: 18.26, worded: '18.3' }] },
        { label: 'clayPercent', figures: [{ key: 'lower', value: null, worded: '—' }] },
      ],
    });
  });

  it('reads an input answered by yes or no in the words of the page language', async () => {
    const widget: Widget = { type: 'inputs', fields: ['north-gate', 'south-gate', 'west-gate'].map((id) => ({ thing: id, property: 'isOpen' })) };

    expect(await readWidget(widget, contextWith({}, [], 'de'))).toMatchObject({
      series: [
        { label: 'isOpen', figures: [{ key: 'north-gate', value: true, worded: 'Ja' }] },
        { label: 'isOpen', figures: [{ key: 'south-gate', value: false, worded: 'Nein' }] },
        { label: 'isOpen', figures: [{ key: 'west-gate', value: null, worded: '—' }] },
      ],
    });
  });

  it('reads an input that chooses a Thing by the name of the one chosen, and as missing where none is', async () => {
    const widget: Widget = {
      type: 'inputs', fields: ['enough-water', 'good-access'].map((criterion) => ({ thing: criterion, predicate: 'answeredBy', label: 'Answer', choicesFrom: listOf('answer') })),
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [
        { label: 'Answer', figures: [{ key: 'enough-water', value: 'covered-state', worded: 'Covered' }] },
        { label: 'Answer', figures: [{ key: 'good-access', value: null, worded: '—' }] },
      ],
    });
  });

  it('reads a range bar by the names in its legend, the whole window beside the months, with the unit', async () => {
    const statistics = ['recordedHigh', 'designHigh', 'averageHigh', 'mean', 'averageLow', 'designLow', 'recordedLow'] as const;
    const parts = (suffix: string) => Object.fromEntries(statistics.map((name) => [name, byMonth(`${name}${suffix}`)])) as never;
    const widget: Widget = { type: 'rangeBar', months: parts(''), annual: parts('OfAll'), format: 'decimal1', unit: '°C' };

    expect(await readWidget(widget, contextWith({ recordedHigh: { 1: 31.42 }, recordedHighOfAll: { all: 44.06 } }))).toMatchObject({
      series: [{ label: 'Recorded high', unit: '°C', figures: [{ key: '1', value: 31.42, worded: '31.4' }, { key: 'annual', value: 44.06, worded: '44.1' }] }],
      slots: [],
    });
  });

  it('reads a box plot by the percentile each part asks for, with the unit', async () => {
    const percentile = (percent: number): Binding =>
      ({ kind: 'history', property: `p${percent}`, windowSeconds: 86400, steps: [{ fold: 'monthOfYear', function: 'Percentile', percentile: percent }] });
    const widget: Widget = {
      type: 'boxPlot', format: 'decimal1', unit: '°C',
      months: { whiskerLow: percentile(5), boxLow: percentile(25), median: byMonth('middle'), boxHigh: percentile(75), whiskerHigh: percentile(95) },
    };

    expect(await readWidget(widget, contextWith({ p5: { 1: 31.42 }, middle: { 1: 33 } }))).toMatchObject({
      series: [
        { label: 'Percentile 5', unit: '°C', figures: [{ key: '1', value: 31.42, worded: '31.4' }] },
        { label: 'Median', unit: '°C', figures: [{ key: '1', value: 33, worded: '33.0' }] },
      ],
    });
  });

  it('reads a heat map as its cells with the unit stated once, and the share of the cells each class holds', async () => {
    const value: Binding = { kind: 'history', property: 'temperature', windowSeconds: 86400, steps: [{ fold: 'monthOfYear,hourOfDay', function: 'Average' }] };
    const widget: Widget = {
      type: 'heatmap', value, unit: '°C', format: 'decimal1',
      classes: [{ label: 'Hot', colour: '#f00', from: { kind: 'const', value: 30 } }, { label: 'Mild', colour: '#0f0', to: { kind: 'const', value: 30 } }],
    };

    expect(await readWidget(widget, contextWith({ temperature: { '1,0': 31.42, '1,1': 20, '1,2': 21, '1,3': 22 } }))).toMatchObject({
      unit: '°C', cells: [{ key: '1,0', value: 31.42 }, { key: '1,1', value: 20 }, { key: '1,2', value: 21 }, { key: '1,3', value: 22 }],
      series: [{ label: 'Share', figures: [{ key: 'Hot', value: 0.25, worded: '25%' }, { key: 'Mild', value: 0.75, worded: '75%' }] }],
    });
  });

  it('reads the parts of each column by name, with the unit', async () => {
    const widget: Widget = { type: 'columns', series: [{ label: 'Rain', value: byMonth('rain') }], format: 'decimal1', unit: 'mm' };

    expect(await readWidget(widget, contextWith({ rain: { 1: 52.38 } }))).toEqual({
      type: 'columns', slots: [], series: [{ label: 'Rain', unit: 'mm', figures: [{ key: '1', value: 52.38, worded: '52.4' }] }],
    });
  });

  it('reads both sides of a diverging bar by the names in its legend, with the unit', async () => {
    const widget: Widget = {
      type: 'divergingBar', format: 'integer', unit: 'degree days',
      up: { label: 'Cooling', value: byMonth('cooling'), threshold: { kind: 'const', value: 18 } }, down: { label: 'Heating', value: byMonth('heating') },
    };

    expect(await readWidget(widget, contextWith({ cooling: { 1: 214.6 }, heating: { 1: 12 } }))).toEqual({
      type: 'divergingBar', slots: [],
      series: [
        { label: 'Cooling · above 18', unit: 'degree days', figures: [{ key: '1', value: 214.6, worded: '215' }] },
        { label: 'Heating', unit: 'degree days', figures: [{ key: '1', value: 12, worded: '12' }] },
      ],
    });
  });

  it('reads the bars and the line of small multiples each with its own unit', async () => {
    const widget: Widget = {
      type: 'smallMultiples',
      bars: { label: 'Humidity', value: byMonth('humidity'), format: 'integer', unit: '%' },
      line: { label: 'Temperature', value: byMonth('temperature'), format: 'decimal1', unit: '°C' },
    };

    expect(await readWidget(widget, contextWith({ humidity: { '1,0': 61.3 }, temperature: { '1,0': 24.18 } }))).toMatchObject({
      series: [
        { label: 'Humidity', unit: '%', figures: [{ key: '1,0', value: 61.3, worded: '61' }] },
        { label: 'Temperature', unit: '°C', figures: [{ key: '1,0', value: 24.18, worded: '24.2' }] },
      ],
    });
  });

  it('reads each part of a depth profile by its name, a figure for each layer, with the unit', async () => {
    const widget: Widget = {
      type: 'depthProfile', rows: listOf('reservoir'), labelKey: 'name', orderKey: 'order', parts: [{ label: 'Clay', key: 'clayPercent', colour: '#a00' }],
      format: 'decimal1', unit: '%',
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [{ label: 'Clay', unit: '%', figures: [{ key: 'upper', label: 'Upper reservoir', value: 18.26, worded: '18.3' }] }],
    });
  });

  it('reads the layers of a depth profile in the order the widget names', async () => {
    const widget: Widget = {
      type: 'depthProfile', rows: listOf('reservoir'), labelKey: 'name', orderKey: 'order', parts: [{ label: 'Filled', key: 'filled', colour: '#00a' }],
      format: 'percent', unit: '',
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [{ label: 'Filled', figures: [{ key: 'upper', worded: '62%' }, { key: 'lower', worded: '31%' }] }],
    });
  });

  it('reads a bullet row that states no format as the percentage the page writes', async () => {
    const widget: Widget = { type: 'bullet', rows: [{ label: 'Filled', value: { kind: 'const', value: 0.62 } }] };

    expect(await readWidget(widget, contextWith())).toEqual({
      type: 'bullet', slots: [], series: [{ label: 'Filled', figures: [{ key: 'value', value: 0.62, worded: '62%' }] }],
    });
  });

  describe('stacked shares', () => {
    it('reads the share of each class as a percentage, the whole window beside the months', async () => {
      const widget: Widget = { type: 'stackedShares', classes: [{ label: 'Hot', colour: '#f00', share: byMonth('hot'), annual: byMonth('hotOfAll') }] };

      expect(await readWidget(widget, contextWith({ hot: { 1: 0.18 }, hotOfAll: { all: 0.25 } }))).toEqual({
        type: 'stackedShares', slots: [],
        series: [{ label: 'Hot', figures: [{ key: '1', value: 0.18, worded: '18%' }, { key: 'annual', value: 0.25, worded: '25%' }] }],
      });
    });

    it('reads counted hours as each group\'s share of the hours counted that month', async () => {
      const widget: Widget = {
        type: 'stackedShares', classes: [],
        counted: {
          counts: { kind: 'history', property: 'windBin', windowSeconds: 86400, steps: [{ fold: 'monthOfYear,value', function: 'Count' }] },
          groups: listOf('sector'), orderKey: 'order', labelKey: 'name', colourKey: 'colour',
        },
      };

      expect(await readWidget(widget, contextWith({ windBin: { '1,east': 134, '1,calm': 610 } }))).toMatchObject({
        series: [
          { label: 'East wind', figures: [{ key: '1', value: 134 / 744, worded: '18%' }] },
          { label: 'Calm', figures: [{ key: '1', value: 610 / 744, worded: '82%' }] },
        ],
      });
    });
  });

  it('reads a leaderboard in its order, each metric in its format and the score, and a missing figure as missing', async () => {
    const widget: Widget = {
      type: 'leaderboard', entities: listOf('reservoir'),
      metrics: [{ key: 'filled', label: 'Filled', format: 'percent', weight: 1, best: 1, worst: 0 }, { key: 'leaking', label: 'Leaking', format: 'percent' }],
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [
        { label: 'Filled', figures: [{ key: 'upper', label: 'Upper reservoir', value: 0.62, worded: '62%' }, { key: 'lower', label: 'Lower reservoir', value: 0.31, worded: '31%' }] },
        { label: 'Leaking', figures: [{ key: 'upper', value: 0.1, worded: '10%' }, { key: 'lower', value: null, worded: '—' }] },
        { label: 'Score', figures: [{ key: 'upper', value: 62, worded: '62.0' }, { key: 'lower', value: 31, worded: '31.0' }] },
      ],
    });
  });

  it('gives no score to a row of a leaderboard without one of the figures the score is made of', async () => {
    const widget: Widget = {
      type: 'leaderboard', entities: listOf('reservoir'),
      metrics: [{ key: 'leaking', label: 'Leaking', format: 'percent', weight: 1, direction: 'down-good', best: 0, worst: 1 }],
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [{ label: 'Leaking' }, { label: 'Score', figures: [{ key: 'upper', value: 90 }, { key: 'lower', value: null, worded: '—' }] }],
    });
  });

  it('gives no share kept from a funnel\'s stage that has no count, or holds none', async () => {
    const stages = [100, null, 40, 0, 5].map((value, at) => ({
      label: `Stage ${at + 1}`,
      count: (value === null ? { kind: 'property', thing: '$scope', property: 'checked' } : { kind: 'const', value }) as Binding,
    }));

    const missing = { value: null, worded: '—' };
    expect(await readWidget({ type: 'funnel', stages }, contextWith())).toMatchObject({
      series: [
        { label: 'count' },
        {
          label: 'kept',
          figures: [
            { key: 'Stage 2', ...missing }, { key: 'Stage 3', ...missing }, { key: 'Stage 4', value: 0, worded: '0% kept' }, { key: 'Stage 5', ...missing },
          ],
        },
      ],
    });
  });

  it('reads the number fields of a list and its details in their format, and a sentence of figures as written', async () => {
    const widget: Widget = {
      type: 'listDetail', rows: listOf('reservoir'), label: { key: 'name' },
      detail: [
        { key: 'filled', label: 'Filled', numeric: true, format: 'percent' },
        { label: 'Together', wording: 'Together {filled} full', figures: { filled: { kind: 'const', value: 0.62 } }, format: 'percent' },
      ],
    };

    expect(await readWidget(widget, contextWith())).toMatchObject({
      series: [{ label: 'Filled', figures: [{ key: 'lower', label: 'Lower reservoir', value: 0.31, worded: '31%' }, { key: 'upper', label: 'Upper reservoir', value: 0.62, worded: '62%' }] }],
      sentences: [{ label: 'Together', sentence: 'Together 62% full' }],
    });
  });

  it.each([
    ['a table', (advice: TableColumn): Widget => ({ type: 'table', rows: listOf('spring'), columns: [advice] })],
    ['a list and its details', (advice: TableColumn): Widget => ({ type: 'listDetail', rows: listOf('spring'), label: { key: 'name' }, detail: [advice] })],
  ])('puts the place into the words of %s that stand for it, as the page does', async (_kind, drawing) => {
    const widget = drawing({ key: 'advice', label: 'Advice', fill: { words: 'name of location', key: 'district' } });

    expect(await readWidget(widget, contextWith())).toMatchObject({
      slots: [{
        kind: 'thingList',
        result: [
          { id: 'dry', advice: 'In water is scarce' },
          { id: 'fern', district: 'Hillside', advice: 'In Hillside water is scarce', '{spring}.advice': 'In Hillside water is scarce' },
        ],
      }],
    });
  });

  it('reads a funnel as the count of each stage and the share kept from the stage before', async () => {
    const widget: Widget = {
      type: 'funnel', stages: [{ label: 'Proposed', count: { kind: 'const', value: 40 } }, { label: 'Built', count: { kind: 'const', value: 30 } }],
    };

    expect(await readWidget(widget, contextWith())).toEqual({
      type: 'funnel', slots: [],
      series: [
        { label: 'count', figures: [{ key: 'Proposed', value: 40, worded: '40' }, { key: 'Built', value: 30, worded: '30' }] },
        { label: 'kept', figures: [{ key: 'Built', value: 0.75, worded: '75% kept' }] },
      ],
    });
  });

  describe('the reason beside an item', () => {
    const covered = (id: string): Held => ({
      state: 'Covered', id, property: 'filled', atLeast: 0.5,
      wording: { en: 'Covers {value} of the need, at least {target} is asked for.', de: 'Deckt {value} des Bedarfs, verlangt sind {target}.' },
    });
    const sentence = 'Covers 62% of the need, at least 50% is asked for.';

    it('is read as its sentence with its figures written, in a check list, with whether the item is included', async () => {
      const widget: Widget = {
        type: 'checkList', rows: listOf('reservoir'), property: 'isChosen', inForceKey: 'chosen', labelKey: 'name', groupKey: 'group', groups: ['site'],
        reasons: ['Covered'], format: 'percent',
      };

      expect(await readWidget(widget, contextWith({}, [covered('upper')]))).toMatchObject({
        slots: [{ kind: 'thingList' }],
        items: [
          { key: 'lower', label: 'Lower reservoir', group: 'Hillside', included: false, reasons: [] },
          { key: 'upper', label: 'Upper reservoir', group: 'Hillside', included: true, reasons: [sentence] },
        ],
      });
    });

    it('is read as its sentence under the criterion it answers, with the result', async () => {
      const widget: Widget = {
        type: 'criteriaList', judged: { kind: 'related', via: [], identifier: true }, labelKey: 'name', orderKey: 'order', answersKey: 'answers', resultKey: 'result', format: 'percent',
        rows: { kind: 'thingList', archetype: 'criterion', computed: [{ key: 'answers', value: { kind: 'thingList', archetype: 'answer', via: [{ predicate: 'answeredBy' }] } }] },
      };

      expect(await readWidget(widget, contextWith({}, [covered('site')]))).toMatchObject({
        criteria: [
          { key: 'enough-water', label: 'Enough water', answers: [{ result: 'OK', reason: sentence }] },
          { key: 'good-access', label: 'Good access', answers: [] },
        ],
      });
    });
  });
});

it('reads a kind of widget this build does not know by its title, with no figure', async () => {
  const widget = { type: 'kindOfALaterBuild', title: 'Rain', value: { kind: 'const', value: 30 } } as unknown as Widget;

  expect(await readWidget(widget, contextWith())).toEqual({ type: 'kindOfALaterBuild', title: 'Rain', slots: [] });
});

describe('the words around a widget, read out with their figures', () => {
  const worded = {
    type: 'exceptionBar', buckets: [], title: 'Wind up to {speed}', hint: 'Measured near {place}',
    figures: [{ key: 'speed', value: { kind: 'const', value: 14.4 }, format: 'decimal1', unit: 'km/h' }, { key: 'place', value: { kind: 'property', thing: '$scope', property: 'nearestPlace' } }],
    says: [{ reads: 'The wind reaches {speed}.' }, { reads: 'It is measured near {place}.' }],
  } as Widget;

  it('fills each figure into the title and the sentences, and leaves out words whose figure has no answer', async () => {
    expect(await readWidget(worded, contextWith())).toEqual({
      type: 'exceptionBar', title: 'Wind up to 14.4 km/h', says: ['The wind reaches 14.4 km/h.'], slots: [],
    });
  });

  it('names the months of a strip at or above a bound, in the page language', async () => {
    const widget: Widget = {
      type: 'monthStrip', value: byMonth('high'), scale: 2,
      figures: [{ key: 'hot', months: { atOrAbove: { kind: 'const', value: 30 } } }], says: [{ reads: '{hot}' }],
    };

    expect(await readWidget(widget, contextWith({ high: { 1: 10, 5: 15, 6: 20, 7: 16 } }, [], 'de'))).toMatchObject({ says: ['Mai bis Juli'], slots: [] });
  });
});
