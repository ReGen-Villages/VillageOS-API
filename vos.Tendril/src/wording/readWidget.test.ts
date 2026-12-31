import { describe, it, expect } from 'vitest';
import { buildModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { ModelReads } from '../api/modelReads';
import type { NumberFormat, Widget } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import { unwrapThing } from '../utils/propertyMapper';
import { formatNumberIn } from './formatNumber';
import { readWidget } from './readWidget';

const thing = (Id: string, Name: string, extra: Partial<VosThing> = {}): VosThing =>
  ({ Id, Name, IsArchetype: false, Properties: {}, ...extra }) as unknown as VosThing;
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;

const context = (language?: string): ResolveContext => ({
  index: buildModelIndex(
    [
      thing('is', 'is'),
      thing('reservoir-kind', 'Reservoir', { IsArchetype: true }),
      thing('r1', 'Spring reservoir', {
        Properties: { storedLitres: 12500.5, drawnLitresPerDay: 900, status: 'Running low' },
        PropertyWriteKinds: { storedLitres: 'ObservationOnly' },
        DerivedProperties: { daysOfSupply: { Expression: 'storedLitres / drawnLitresPerDay', Reads: ['storedLitres', 'drawnLitresPerDay'] } },
      }),
    ],
    [edge('r1', 'is', 'reservoir-kind')],
  ),
  scopeId: 'r1',
  reads: {
    thingsInState: async (state: string) => ({ StateName: state, Things: state === 'Short' ? [{ Id: 'r1', Name: 'Spring reservoir' }] : [] }),
    thingRanges: async () => null,
  } as unknown as ModelReads,
  language,
});

describe('a widget read out for a reader with no screen', () => {
  it('words a figure, its unit and where it came from as the console does, in the language of the context', async () => {
    const widget: Widget = {
      type: 'kpi',
      title: 'Stored',
      value: { kind: 'property', thing: '$scope', property: 'storedLitres' },
      format: 'decimal1',
      unit: 'L',
      origin: { kind: 'origin', thing: '$scope', property: 'storedLitres', reads: { measured: 'measured on site' } },
    };

    expect(await readWidget(widget, context('de'))).toEqual({
      type: 'kpi',
      title: 'Stored',
      value: 12500.5,
      worded: '12.500,5',
      unit: 'L',
      origin: [{ origin: 'measured', sentence: 'measured on site' }],
    });
  });

  it('gives a figure that is a word no unit, and words in English where no language is given', async () => {
    const widget: Widget = { type: 'kpi', title: 'Status', value: { kind: 'related', thing: '$scope', via: [], property: 'status' }, unit: 'L' };

    expect(await readWidget(widget, context())).toEqual({ type: 'kpi', title: 'Status', value: 'Running low', worded: 'Running low', origin: [] });
  });

  it('reads each verdict a row holds as its sentence', async () => {
    const widget: Widget = {
      type: 'verdict',
      rows: [{ label: 'Supply', verdicts: { kind: 'verdict', thing: '$scope', states: [{ state: 'Short', reads: 'running short' }, { state: 'Covered', reads: 'covered' }] } }],
    };

    expect(await readWidget(widget, context('en'))).toEqual({
      type: 'verdict',
      rows: [{ label: 'Supply', verdicts: [{ state: 'Short', sentence: 'running short', levers: [] }] }],
    });
  });

  describe('a verdict whose page gives no words for a state', () => {
    const judged = (wording: string | undefined, language: string): ResolveContext => ({
      ...context(language),
      reads: {
        ...context(language).reads,
        thingRanges: async () => ({
          ThingId: 'r1',
          ThingName: 'Spring reservoir',
          OwnRanges: [{
            Name: 'Short', Criteria: 'daysOfSupply < 14', IsInherited: false, ActiveBindings: 0, Bindings: [],
            Comparisons: [{ PropertyName: 'daysOfSupply', Operator: '<', Value: 14 }],
            ...(wording === undefined ? {} : { Wording: wording }),
          }],
          InheritedRanges: [],
        }),
      } as unknown as ModelReads,
    });
    const widget: Widget = { type: 'verdict', rows: [{ label: 'Supply', verdicts: { kind: 'verdict', thing: '$scope', states: [{ state: 'Short' }] } }] };
    const wording = JSON.stringify({ en: 'Running short: under {target} days left', de: 'Knapp: unter {target} Tagen' });

    it('reads the held state in its range\'s own words in the page language', async () => {
      expect(await readWidget(widget, judged(wording, 'de'))).toEqual({
        type: 'verdict',
        rows: [{ label: 'Supply', verdicts: [{ state: 'Short', sentence: 'Knapp: unter 14 Tagen', levers: [] }] }],
      });
    });

    it('reads the range\'s English words where it has none in the page language', async () => {
      expect(await readWidget(widget, judged(wording, 'fr'))).toEqual({
        type: 'verdict',
        rows: [{ label: 'Supply', verdicts: [{ state: 'Short', sentence: 'Running short: under 14 days left', levers: [] }] }],
      });
    });

    it('reads no line for a held state whose range states no words', async () => {
      expect(await readWidget(widget, judged(undefined, 'en'))).toEqual({
        type: 'verdict',
        rows: [{ label: 'Supply', verdicts: [] }],
      });
    });
  });

  it('reads a worked figure with its value, its formula and each input', async () => {
    const widget: Widget = {
      type: 'working',
      title: 'How it was worked out',
      rows: [{
        label: 'Stored',
        value: { kind: 'property', thing: '$scope', property: 'storedLitres' },
        working: { kind: 'working', thing: '$scope', property: 'daysOfSupply' },
        format: 'integer',
        unit: 'L',
      }],
    };

    expect(await readWidget(widget, context('en'))).toEqual({
      type: 'working',
      title: 'How it was worked out',
      rows: [{
        label: 'Stored',
        value: 12500.5,
        worded: '12,501',
        unit: 'L',
        runs: [{
          formula: 'storedLitres / drawnLitresPerDay',
          inputs: [{ term: 'storedLitres', value: '12,500.5' }, { term: 'drawnLitresPerDay', value: '900' }],
        }],
      }],
    });
  });

  it('reads a worked figure written with no unit as a row with no unit at all', async () => {
    const widget: Widget = {
      type: 'working',
      title: 'How it was worked out',
      rows: [{
        label: 'Drawn',
        value: { kind: 'property', thing: '$scope', property: 'drawnLitresPerDay' },
        working: { kind: 'working', thing: '$scope', property: 'daysOfSupply' },
        format: 'integer',
      }],
    };

    const read = await readWidget(widget, context('en'));

    expect(read).toMatchObject({ type: 'working', rows: [{ label: 'Drawn', value: 900, worded: '900' }] });
    expect((read as { rows: object[] }).rows[0]).not.toHaveProperty('unit');
  });

  it('reads a table as the rows its binding resolved to and the columns it declares, with no sentence', async () => {
    const columns = [{ key: 'name', label: 'Reservoir' }, { key: 'storedLitres', label: 'Stored', numeric: true, format: 'integer' as const }];
    const widget: Widget = { type: 'table', title: 'Reservoirs', columns, rows: { kind: 'thingList', archetype: 'reservoir-kind' } };

    const read = await readWidget(widget, context('en'));

    expect(read).toMatchObject({ type: 'table', title: 'Reservoirs', columns });
    expect(read).toHaveProperty('slots', [{ kind: 'thingList', result: [expect.objectContaining({ id: 'r1', name: 'Spring reservoir', storedLitres: 12500.5 })] }]);
  });

  it('reads a table of history questions as its columns, each with its label, its unit and its worded figure for each period', async () => {
    const drawn = (label: string, property: string, more: { unit?: string; format?: NumberFormat }) => ({
      label, value: { kind: 'history' as const, property, windowSeconds: 86400, steps: [{ fold: 'year' as const, function: 'Average' as const }] }, ...more,
    });
    const widget: Widget = {
      type: 'historyTable',
      title: 'Per year',
      series: [drawn('Stored', 'storedLitres', { unit: 'L', format: 'decimal1' }), drawn('Hours full', 'isFull', { format: 'percent' })],
    };
    const answers: Record<string, { Key: string; Value: number }[]> = {
      storedLitres: [{ Key: '2024', Value: 12500.5 }, { Key: '2025', Value: 900 }],
      isFull: [{ Key: '2025', Value: 0.5 }],
    };
    const reads = { reduce: async ({ property }: { property: string }) => ({ Groups: answers[property] }) } as unknown as ModelReads;

    expect(await readWidget(widget, { ...context('de'), reads })).toEqual({
      type: 'historyTable',
      title: 'Per year',
      columns: [
        { label: 'Stored', unit: 'L', periods: [{ key: '2024', value: 12500.5, worded: '12.500,5' }, { key: '2025', value: 900, worded: '900,0' }] },
        { label: 'Hours full', periods: [{ key: '2025', value: 0.5, worded: formatNumberIn(0.5, 'percent', 'de') }] },
      ],
    });
  });

  it('reads a month strip as the figures it draws, converted and with their units, and its other questions as they were answered', async () => {
    const byMonth = (property: string) => ({
      kind: 'history' as const, property, windowSeconds: 86400, steps: [{ fold: 'monthOfYear' as const, function: 'Average' as const }],
    });
    const widget: Widget = {
      type: 'monthStrip', title: 'Wind', value: byMonth('strongest'), low: byMonth('weakest'), scale: 3.6, unit: 'km/h', format: 'integer',
      note: { value: byMonth('hoursFull'), format: 'decimal1', unit: 'h' },
      bearing: { rows: byMonth('bearing'), monthKey: 'key', bearingKey: 'value' },
    };
    const answers: Record<string, { Key: string; Value: number | null }[]> = {
      strongest: [{ Key: '1', Value: 10 }, { Key: '2', Value: null }], weakest: [{ Key: '1', Value: 5 }],
      hoursFull: [{ Key: '1', Value: 7.25 }], bearing: [{ Key: '1', Value: 315 }],
    };
    const reads = { reduce: async ({ property }: { property: string }) => ({ Groups: answers[property] }) } as unknown as ModelReads;

    expect(await readWidget(widget, { ...context('de'), reads })).toEqual({
      type: 'monthStrip',
      title: 'Wind',
      columns: [
        { label: 'value', unit: 'km/h', periods: [{ key: '1', value: 36, worded: '36' }, { key: '2', value: null, worded: '—' }] },
        { label: 'low', unit: 'km/h', periods: [{ key: '1', value: 18, worded: '18' }] },
        { label: 'note', unit: 'h', periods: [{ key: '1', value: 7.25, worded: formatNumberIn(7.25, 'decimal1', 'de') }] },
      ],
      slots: [{ kind: 'history', result: [{ key: '1', value: 315 }] }],
    });
  });

  it('reads a month strip that states no conversion, unit, low or note as its stored figures', async () => {
    const widget: Widget = {
      type: 'monthStrip', value: { kind: 'history', property: 'storedLitres', windowSeconds: 86400, steps: [{ fold: 'monthOfYear', function: 'Average' }] },
    };
    const reads = { reduce: async () => ({ Groups: [{ Key: '1', Value: 12 }] }) } as unknown as ModelReads;

    expect(await readWidget(widget, { ...context('en'), reads })).toEqual({
      type: 'monthStrip', columns: [{ label: 'value', periods: [{ key: '1', value: 12, worded: '12' }] }], slots: [],
    });
  });

  it('reads a profile line as its lowest, highest and difference within the span, in words', async () => {
    const levels = { originLatitude: 25, originLongitude: 55, cellSizeMetres: 30, latitudeStepDegrees: 0.0003, longitudeStepDegrees: 0.0003, rows: 1, columns: 4, values: [84, 112, 96, 70] };
    const alongTheLine: ResolveContext = {
      ...context('en'),
      index: buildModelIndex([thing('r1', 'Spring reservoir', { Properties: { levels, spanFrom: 30, spanTo: 60 } })], []),
    };
    const widget: Widget = {
      type: 'profileLine', title: 'West to east', profile: { kind: 'value', property: 'levels' }, unit: 'm', format: 'integer',
      span: { from: { kind: 'property', thing: '$scope', property: 'spanFrom' }, to: { kind: 'property', thing: '$scope', property: 'spanTo' } },
    };

    expect(await readWidget(widget, alongTheLine)).toEqual({
      type: 'profileLine', title: 'West to east',
      span: { from: 30, to: 60 },
      figures: { lowest: 96, highest: 112, difference: 16 },
      worded: { lowest: '96 m', highest: '112 m', difference: '16 m' },
    });
  });

  describe('a grid widget', () => {
    const gridOfValues = (rows: number, columns: number, values: (number | null)[]) => ({
      originLatitude: 25, originLongitude: 55, cellSizeMetres: 30, latitudeStepDegrees: 0.001, longitudeStepDegrees: 0.001, rows, columns, values,
    });
    const boundary = { type: 'Polygon', coordinates: [[[55, 25], [55.001, 25], [55.001, 25.001], [55, 25]]] };
    const holding = (values: Record<string, unknown>, language: string): ResolveContext => ({
      ...context(language),
      index: buildModelIndex([unwrapThing(thing('r1', 'Spring reservoir', { Properties: values }))], []),
    });
    const tooManyCells = gridOfValues(1, 10_001, Array.from({ length: 10_001 }, (_, at) => at));

    it('reads a grid map as its grid and outline, how many cells it holds, and its legend\'s ends with the unit, in the page language', async () => {
      const depths = gridOfValues(1, 3, [1.5, null, 3.5]);
      const widget: Widget = {
        type: 'gridMap', title: 'Depth', grid: { kind: 'value', property: 'depths' }, outline: { kind: 'value', property: 'boundary' },
        format: 'decimal1', unit: 'm',
      };

      expect(await readWidget(widget, holding({ depths, boundary: { typeInfo: 'vos.GeoJson', value: JSON.stringify(boundary) } }, 'de'))).toEqual({
        type: 'gridMap', title: 'Depth', slots: [{ kind: 'value', result: depths }, { kind: 'value', result: boundary }],
        cells: 3, drawn: true, legend: { floor: 1.5, ceiling: 3.5 },
        worded: { cells: '3', most: '10.000', legend: { floor: '1,5 m', ceiling: '3,5 m' } },
      });
    });

    it('reads a grid map over the most a map draws as not drawn, with how many cells it holds and the most, and no legend', async () => {
      const widget: Widget = { type: 'gridMap', title: 'Depth', grid: { kind: 'value', property: 'depths' }, unit: 'm' };

      expect(await readWidget(widget, holding({ depths: tooManyCells }, 'de'))).toMatchObject({
        type: 'gridMap', cells: 10_001, drawn: false, legend: null, worded: { cells: '10.001', most: '10.000', legend: null },
      });
    });

    it('reads a grid map drawn in classes with no legend ends, since its legend is the classes\' own labels', async () => {
      const widget: Widget = {
        type: 'gridMap', title: 'Depth', grid: { kind: 'value', property: 'depths' },
        classes: [{ label: 'Shallow', colour: '#a6d96a', to: { kind: 'const', value: 2 } }],
      };

      expect(await readWidget(widget, holding({ depths: gridOfValues(1, 2, [1.5, 3.5]) }, 'en'))).toMatchObject({
        type: 'gridMap', cells: 2, drawn: true, legend: null, worded: { cells: '2', most: '10,000', legend: null },
      });
    });

    it('reads a grid map whose value is not a grid as what its bindings resolved to, with no figure', async () => {
      const widget: Widget = { type: 'gridMap', title: 'Depth', grid: { kind: 'value', property: 'depths' } };

      expect(await readWidget(widget, holding({ depths: 'not a grid' }, 'en'))).toEqual({
        type: 'gridMap', title: 'Depth', slots: [{ kind: 'value', result: 'not a grid' }], cells: null, drawn: false, legend: null, worded: null,
      });
    });

    it('reads a map of places as what its bindings resolved to, with the arrow pointing where the wind blows to', async () => {
      const widget: Widget = {
        type: 'placesMap', title: 'Places', outline: { kind: 'value', property: 'boundary' },
        arrow: { label: 'Wind', fromDegrees: { kind: 'property', thing: '$scope', property: 'windFrom' } },
      };

      expect(await readWidget(widget, holding({ boundary: { typeInfo: 'vos.GeoJson', value: JSON.stringify(boundary) }, windFrom: 330 }, 'en'))).toEqual({
        type: 'placesMap', title: 'Places', slots: [{ kind: 'value', result: boundary }, { kind: 'property', result: 330 }],
        circles: [], places: [], outlines: [], lines: [], plots: [], arrow: { label: 'Wind', towardsDegrees: 150 },
      });
    });

    it('reads a raised surface as its lowest and highest with the unit, and one too large for its table as how many cells it holds and the most', async () => {
      const levels = gridOfValues(2, 2, [10.5, 20, 30.5, null]);
      const widget: Widget = { type: 'raisedSurface', title: 'Ground', surface: { kind: 'value', property: 'levels' }, format: 'decimal1', unit: 'm' };

      expect(await readWidget(widget, holding({ levels }, 'de'))).toEqual({
        type: 'raisedSurface', title: 'Ground', slots: [{ kind: 'value', result: levels }],
        cells: 4, tabled: true, range: { lowest: 10.5, highest: 30.5 },
        worded: { cells: '4', most: '10.000', range: { lowest: '10,5 m', highest: '30,5 m' } },
      });
      expect(await readWidget(widget, holding({ levels: gridOfValues(2, 5_001, Array.from({ length: 10_002 }, (_, at) => at)) }, 'de'))).toMatchObject({
        cells: 10_002, tabled: false, range: { lowest: 0, highest: 10_001 },
        worded: { cells: '10.002', most: '10.000', range: { lowest: '0,0 m', highest: '10.001,0 m' } },
      });
    });

    it('reads a raised surface of one row as how many cells it holds, with no range', async () => {
      const widget: Widget = { type: 'raisedSurface', title: 'Ground', surface: { kind: 'value', property: 'levels' } };

      expect(await readWidget(widget, holding({ levels: gridOfValues(1, 3, [1, 2, 3]) }, 'en'))).toMatchObject({
        cells: 3, tabled: true, range: null, worded: { cells: '3', most: '10,000', range: null },
      });
    });
  });
});

describe('a widget written without a part its kind requires, read out for a reader with no screen', () => {
  it.each(['verdict', 'working'] as const)('reads a %s written without rows as nothing resolved, naming the missing part', async (type) => {
    const widget = { type, title: 'Wrongly written' } as unknown as Widget;

    expect(await readWidget(widget, context('en'))).toEqual({ type, title: 'Wrongly written', slots: [], missingParts: ['rows'] });
  });

  it('reads a line chart written without series the same way', async () => {
    const widget = { type: 'lineSeries' } as unknown as Widget;

    expect(await readWidget(widget, context('en'))).toEqual({ type: 'lineSeries', slots: [], missingParts: ['series'] });
  });

  it('reads a line chart whose series hold an empty entry as nothing resolved, naming the series', async () => {
    const widget = { type: 'lineSeries', title: 'Rain', series: [null] } as unknown as Widget;

    expect(await readWidget(widget, context('en'))).toEqual({ type: 'lineSeries', title: 'Rain', slots: [], missingParts: ['series'] });
  });
});

describe('a widget holding a value binding, read out for a reader with no screen', () => {
  const shoreline = { type: 'Polygon', coordinates: [[[0, 0], [1, 0], [1, 1], [0, 0]]] };
  const holdingAShape: ResolveContext = {
    index: buildModelIndex([unwrapThing(thing('r1', 'Spring reservoir', { Properties: { shoreline: { typeInfo: 'vos.GeoJson', value: JSON.stringify(shoreline) } } }))], []),
    scopeId: 'r1',
    reads: {} as ModelReads,
    language: 'en',
  };

  it('reads a shape a widget draws as the object the model holds, with no sentence', async () => {
    const widget = {
      type: 'densityGrid',
      title: 'Level against inflow',
      cells: { kind: 'const', value: 0 },
      across: {},
      up: {},
      outlines: [{ shape: { kind: 'value', thing: '$scope', property: 'shoreline' } }],
    } as unknown as Widget;

    expect(await readWidget(widget, holdingAShape)).toEqual({
      type: 'densityGrid',
      title: 'Level against inflow',
      slots: [{ kind: 'const', result: 0 }, { kind: 'value', result: shoreline }],
    });
  });

  it('gives a figure slot holding an object no wording of its own', async () => {
    const widget: Widget = { type: 'kpi', title: 'Shoreline', value: { kind: 'value', thing: '$scope', property: 'shoreline' } };

    expect(await readWidget(widget, holdingAShape)).toMatchObject({ type: 'kpi', worded: '—', value: shoreline, origin: [] });
  });

  it('reads a figure whose history question the platform refuses as holding nothing, and does not fail', async () => {
    const refused: ResolveContext = {
      ...holdingAShape,
      reads: { reduce: () => Promise.reject(new Error('429: the request budget is spent')) } as unknown as ModelReads,
    };
    const widget: Widget = {
      type: 'kpi', title: 'Daily high',
      value: { kind: 'history', property: 'temperatureCelsius', windowSeconds: 86400, steps: [{ fold: 'day', function: 'Max' }] },
    };

    expect(await readWidget(widget, refused)).toMatchObject({ type: 'kpi', title: 'Daily high', value: null });
  });
});

// The platform gives a name two kinds each declare no value, so a card that showed one kind's value,
// and said it came from that kind, would state what the platform will not.
describe('a figure two kinds of its Thing each declare, read out for a reader with no screen', () => {
  const twoKinds: ResolveContext = {
    index: buildModelIndex(
      [
        thing('is', 'is'),
        thing('has', 'has'),
        thing('zone', 'Zone', { IsArchetype: true, Properties: { householdSize: 2 } }),
        thing('field', 'Åker', { IsArchetype: true, Properties: { householdSize: 3 } }),
        thing('census', 'Census 2021'),
        thing('lot', 'Lot 4'),
      ],
      [edge('lot', 'is', 'zone'), edge('lot', 'is', 'field'), edge('lot', 'has', 'census')],
    ),
    scopeId: 'lot',
    reads: {} as ModelReads,
    language: 'en',
  };

  it('shows no value, with the words the page gives any value nothing records, naming neither kind', async () => {
    const widget: Widget = {
      type: 'kpi',
      title: 'Household size',
      value: { kind: 'property', thing: '$scope', property: 'householdSize' },
      origin: {
        kind: 'origin',
        thing: '$scope',
        property: 'householdSize',
        reads: { assumed: 'assumed from {source}', stated: 'stated by {source}', unknown: 'not recorded' },
      },
    };

    expect(await readWidget(widget, twoKinds)).toEqual({
      type: 'kpi',
      title: 'Household size',
      value: null,
      worded: '—',
      origin: [{ origin: 'unknown', sentence: 'not recorded' }],
    });
  });
});
