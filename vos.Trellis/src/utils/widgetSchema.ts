import { BINDING_KINDS, type Binding, type NumberFormat, type Widget } from '@tendril-ui/tendril';
import type { HistoryFold, HistoryFunction } from '@tendril-ui/tendril';
import { en } from '../i18n/locales/en';

/**
 * Each kind's fields are stated once and the properties panel draws them, because a contract written both as
 * types and as controls drifts apart the day a key is added to one. The types hold this table to the union,
 * so a kind without a schema, or a field key no English word names, fails the build.
 */

const EVERY_NUMBER_FORMAT: Record<NumberFormat, true> = {
  integer: true, decimal1: true, decimal2: true, percent: true, percent1: true, percentOutOf100: true, hours: true,
  compact: true, bytes: true, money: true, latitude: true, longitude: true, utcOffset: true,
};
const NUMBER_FORMATS = Object.keys(EVERY_NUMBER_FORMAT) as NumberFormat[];
const DIRECTIONS = ['up-good', 'down-good', 'neither-good'] as const;
const BOUND_DIRECTIONS = ['up-good', 'down-good'] as const;
const RENDERS = ['text', 'badge', 'agebar', 'id', 'emphasis'] as const;
const SEVERITIES = ['good', 'warning', 'critical'] as const;
const SORT_DIRECTIONS = ['ascending', 'descending'] as const;
const REDUCTIONS = ['count', 'sum', 'average', 'min', 'max'] as const;
const FOLDS: readonly HistoryFold[] = ['hour', 'day', 'month', 'year', 'hourOfDay', 'dayOfYear', 'monthOfYear', 'hourOfDay,dayOfYear', 'monthOfYear,hourOfDay', 'all', 'value', 'monthOfYear,value', 'cell', 'monthOfYear,cell'];
const FUNCTIONS: readonly HistoryFunction[] = ['Min', 'Max', 'Average', 'Sum', 'Count', 'Percentile', 'ShareWithin', 'CountAtOrBelow', 'CountAbove', 'SumAbove', 'SumBelow', 'CountAtOrAbove'];
export const FILTER_OPERATORS = ['=', '!=', '>', '>=', '<', '<=', 'in'] as const;
export const STEP_DIRECTIONS = ['out', 'in'] as const;

export type WidgetFieldKey = keyof typeof en.design.widgetField;
export type BindingFieldKey = keyof typeof en.design.bindingField;

/** Which of the model's words a text field is filled from. */
export type Offering = 'kinds' | 'property' | 'state' | 'thing' | 'endpoint' | 'rowKey' | 'predicate';

/** What a slot expects a binding to resolve to, so the fitting kinds are offered first. */
export type BindingShape = 'number' | 'rows' | 'series' | 'verdicts' | 'shape';

interface FieldBase {
  key: WidgetFieldKey | BindingFieldKey;
  /** Worked out when the page is kept rather than written by hand; shown, never edited. */
  derived?: boolean;
}

export type FieldSpecification =
  | (FieldBase & { kind: 'text'; mono?: boolean; offers?: Offering })
  | (FieldBase & { kind: 'number' })
  | (FieldBase & { kind: 'boolean' })
  | (FieldBase & { kind: 'choice'; options: readonly string[] })
  | (FieldBase & { kind: 'binding'; shape: BindingShape })
  /** A number, or a binding onto the model's own value. */
  | (FieldBase & { kind: 'bound' })
  | (FieldBase & { kind: 'strings'; offers?: Offering })
  | (FieldBase & { kind: 'numberPair' })
  | (FieldBase & { kind: 'json' })
  | (FieldBase & { kind: 'columns' })
  | (FieldBase & { kind: 'list'; of: FieldSpecification[] })
  | (FieldBase & { kind: 'group'; of: FieldSpecification[] })
  | (FieldBase & { kind: 'detail' })
  | (FieldBase & { kind: 'scope' })
  | (FieldBase & { kind: 'steps' })
  | (FieldBase & { kind: 'filters' })
  | (FieldBase & { kind: 'computed' })
  | (FieldBase & { kind: 'asked' })
  | (FieldBase & { kind: 'actionWrites' })
  | (FieldBase & { kind: 'formWrites' })
  | (FieldBase & { kind: 'preview' });

const text = (key: FieldBase['key'], offers?: Offering, mono = false): FieldSpecification => ({ key, kind: 'text', offers, mono });
const number = (key: FieldBase['key']): FieldSpecification => ({ key, kind: 'number' });
const boolean = (key: FieldBase['key']): FieldSpecification => ({ key, kind: 'boolean' });
const choice = (key: FieldBase['key'], options: readonly string[]): FieldSpecification => ({ key, kind: 'choice', options });
const binding = (key: FieldBase['key'], shape: BindingShape): FieldSpecification => ({ key, kind: 'binding', shape });
const bound = (key: FieldBase['key']): FieldSpecification => ({ key, kind: 'bound' });
const strings = (key: FieldBase['key'], offers?: Offering): FieldSpecification => ({ key, kind: 'strings', offers });
const list = (key: FieldBase['key'], of: FieldSpecification[]): FieldSpecification => ({ key, kind: 'list', of });
const group = (key: FieldBase['key'], of: FieldSpecification[]): FieldSpecification => ({ key, kind: 'group', of });

const title = text('title');
const hint = text('hint');
const format = choice('format', NUMBER_FORMATS);
const unit = text('unit');
const floor = number('floor');
const ceiling = number('ceiling');
const scope: FieldSpecification = { key: 'scope', kind: 'scope' };
const archetype = text('archetype', 'kinds', true);
const state = text('state', 'state', true);
const thing = text('thing', 'thing', true);
const property = text('property', 'property', true);
const computed: FieldSpecification = { key: 'computed', kind: 'computed' };
const where: FieldSpecification = { key: 'where', kind: 'filters' };
const steps: FieldSpecification = { key: 'via', kind: 'steps' };

const rangeSeries = [
  binding('recordedHigh', 'number'), binding('designHigh', 'number'), binding('averageHigh', 'number'), binding('mean', 'number'),
  binding('averageLow', 'number'), binding('designLow', 'number'), binding('recordedLow', 'number'),
];
const rangeBand = [text('label'), binding('from', 'number'), binding('to', 'number'), text('colour', undefined, true)];
const GRID_SCALES = ['linear', 'logarithmic'] as const;
const boxSeries = [
  binding('whiskerLow', 'number'), binding('boxLow', 'number'), binding('median', 'number'), binding('boxHigh', 'number'),
  binding('whiskerHigh', 'number'),
];
const namedSeries = [text('label'), binding('value', 'number'), unit, format];
const side = [text('label'), binding('value', 'number'), binding('threshold', 'number')];

export const WIDGET_SCHEMAS: Record<Widget['type'], FieldSpecification[]> = {
  kpi: [
    title, binding('value', 'number'), format, unit, number('target'), text('targetLabel'), choice('direction', DIRECTIONS),
    binding('delta', 'number'), binding('spark', 'series'), binding('sparkBaseline', 'number'), text('sparkBaselineLabel'), text('footnote'),
    binding('origin', 'number'),
  ],
  funnel: [
    title, hint,
    list('stages', [text('label'), text('sublabel'), text('color', undefined, true), binding('count', 'number'), binding('drill', 'rows')]),
    { key: 'drillColumns', kind: 'columns' }, boolean('searchable'), strings('searchKeys', 'rowKey'), text('searchNoun'), boolean('rowDetail'),
  ],
  bullet: [
    title,
    list('rows', [text('label'), binding('value', 'number'), number('max'), number('target'), { key: 'band', kind: 'numberPair' }, choice('direction', BOUND_DIRECTIONS), format]),
  ],
  table: [
    title, hint, { key: 'columns', kind: 'columns' }, binding('rows', 'rows'), number('minWidth'), text('sortKey', 'rowKey', true),
    choice('sortDirection', SORT_DIRECTIONS), number('visibleRows'), boolean('searchable'), strings('searchKeys', 'rowKey'), boolean('rowDetail'),
  ],
  listDetail: [
    title, hint, binding('rows', 'rows'), group('label', [text('key', 'rowKey', true), text('wordingKey', 'rowKey', true)]),
    group('badge', [text('key', 'rowKey', true)]),
    { key: 'detail', kind: 'columns' },
  ],
  gantt: [title, hint, binding('rows', 'rows'), strings('ticks'), number('now')],
  leaderboard: [
    title, hint, binding('entities', 'rows'),
    list('metrics', [text('key', 'rowKey', true), text('label'), format, choice('direction', BOUND_DIRECTIONS), number('weight'), number('best'), number('worst')]),
    text('labelKey', 'rowKey', true), text('sublabelKey', 'rowKey', true),
  ],
  verdict: [title, hint, list('rows', [text('label'), binding('verdicts', 'verdicts'), format, unit])],
  working: [title, hint, list('rows', [text('label'), binding('value', 'number'), binding('working', 'number'), format, unit])],
  exceptionBar: [title, hint, list('buckets', [text('label'), binding('value', 'number'), choice('severity', SEVERITIES)]), text('note')],
  rangeBar: [title, hint, group('months', rangeSeries), group('annual', rangeSeries), list('bands', rangeBand), format, unit, floor, ceiling],
  boxPlot: [title, hint, group('months', boxSeries), group('annual', boxSeries), list('bands', rangeBand), format, unit, floor, ceiling],
  depthProfile: [
    title, hint, binding('rows', 'rows'), text('labelKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
    text('orderKey', 'rowKey', true), list('parts', [text('label'), text('key', 'rowKey', true), text('colour', undefined, true)]), format, unit, floor, ceiling,
  ],
  polarShares: [
    title, hint, binding('counts', 'series'), binding('cells', 'rows'), text('shareKey', 'rowKey', true), text('bearingKey', 'rowKey', true),
    text('classOrderKey', 'rowKey', true), text('classLabelKey', 'rowKey', true), text('classColourKey', 'rowKey', true),
    text('classWordingKey', 'rowKey', true),
  ],
  pie: [
    title, hint, binding('rows', 'rows'), text('shareKey', 'rowKey', true), text('labelKey', 'rowKey', true),
    text('wordingKey', 'rowKey', true), text('colourKey', 'rowKey', true), text('orderKey', 'rowKey', true),
    text('laidOverKey', 'rowKey', true), text('amountKey', 'rowKey', true), text('wholeKey', 'rowKey', true), format, unit,
  ],
  shareBoxes: [
    title, hint, binding('rows', 'rows'), property, text('labelKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
    text('colourKey', 'rowKey', true), text('orderKey', 'rowKey', true), text('laidOverKey', 'rowKey', true),
    text('amountKey', 'rowKey', true), format, unit, text('popUpKey', 'rowKey', true),
  ],
  checkList: [
    title, hint, binding('rows', 'rows'), property, text('inForceKey', 'rowKey', true), text('availableKey', 'rowKey', true),
    text('labelKey', 'rowKey', true), text('wordingKey', 'rowKey', true), text('groupKey', 'rowKey', true),
    strings('groups', 'thing'), strings('reasons', 'state'), format,
  ],
  criteriaList: [
    title, hint, binding('rows', 'rows'), binding('judged', 'rows'), text('labelKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
    text('orderKey', 'rowKey', true), text('answersKey', 'rowKey', true), text('resultKey', 'rowKey', true), format,
  ],
  densityGrid: [
    title, hint, binding('cells', 'series'), binding('coverage', 'rows'),
    group('across', [text('label'), unit]), group('up', [text('label'), unit]),
    list('outlines', [text('label'), number('percentAtEnd'), text('colour', undefined, true), binding('shape', 'shape')]),
  ],
  gridMap: [
    title, hint, binding('grid', 'shape'), binding('outline', 'shape'),
    group('over', [binding('grid', 'shape'), binding('atLeast', 'number'), text('label'), text('colour', undefined, true)]),
    group('point', [binding('latitude', 'number'), binding('longitude', 'number'), text('label')]),
    list('classes', rangeBand), floor, ceiling, choice('scale', GRID_SCALES), format, unit,
  ],
  placesMap: [
    title, hint, binding('outline', 'shape'),
    list('groups', [text('key', undefined, true), text('label'), boolean('startsOff')]),
    list('circles', [
      text('label'), text('colour', undefined, true), text('group', undefined, true), binding('rows', 'rows'),
      text('latitudeKey', 'rowKey', true), text('longitudeKey', 'rowKey', true), text('radiusKey', 'rowKey', true),
    ]),
    list('places', [
      text('label'), text('colour', undefined, true), text('group', undefined, true), binding('rows', 'rows'),
      text('latitudeKey', 'rowKey', true), text('longitudeKey', 'rowKey', true), text('numberKey', 'rowKey', true), text('filledKey', 'rowKey', true),
      boolean('markedAsEntrances'), text('mobilityHubKey', 'rowKey', true), text('mobilityHubLabel'),
    ]),
    list('outlines', [
      text('label'), text('colour', undefined, true), text('group', undefined, true), binding('rows', 'rows'), text('shapeKey', 'rowKey', true),
    ]),
    list('lines', [
      text('label'), text('colour', undefined, true), text('group', undefined, true), binding('rows', 'rows'),
      text('lineKey', 'rowKey', true), text('widthKey', 'rowKey', true), number('widthMetres'),
    ]),
    list('plots', [
      text('label'), text('colour', undefined, true), text('group', undefined, true), binding('rows', 'rows'),
      text('latitudeKey', 'rowKey', true), text('longitudeKey', 'rowKey', true), text('widthKey', 'rowKey', true), text('depthKey', 'rowKey', true),
      text('bearingKey', 'rowKey', true), text('colourKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
    ]),
    group('arrow', [text('label'), binding('fromDegrees', 'number')]),
    group('zones', [
      text('label'), text('colour', undefined, true), binding('rows', 'rows'), text('shapeKey', 'rowKey', true), text('layerKindKey', 'rowKey', true),
      text('layerKind', 'thing', true), text('usesNotAllowedKey', 'rowKey', true), text('sourceKey', 'rowKey', true), binding('uses', 'rows'),
      text('wordingKey', 'rowKey', true), binding('limitsStated', 'rows'), text('zoneKey', 'rowKey', true), text('limitKey', 'rowKey', true),
      text('figureKey', 'rowKey', true), text('limitSourceKey', 'rowKey', true), list('limits', [text('codeLimit', 'thing', true), text('label'), unit]),
    ]),
  ],
  profileLine: [title, hint, binding('profile', 'shape'), group('span', [binding('from', 'number'), binding('to', 'number')]), format, unit],
  raisedSurface: [title, hint, binding('surface', 'shape'), number('exaggeration'), format, unit],
  lineSeries: [
    title, hint, list('series', [text('label'), binding('value', 'number'), number('scale')]), list('bands', rangeBand),
    format, unit, floor, ceiling,
  ],
  columns: [title, hint, list('series', [text('label'), binding('value', 'number'), text('colour', undefined, true)]), format, unit],
  historyTable: [title, hint, list('series', [text('label'), binding('value', 'number'), format, unit])],
  monthStrip: [
    title, hint, binding('value', 'number'), binding('low', 'number'), number('scale'), list('classes', rangeBand),
    group('note', [binding('value', 'number'), format, unit]),
    group('bearing', [binding('rows', 'rows'), text('monthKey', 'rowKey', true), text('bearingKey', 'rowKey', true)]),
    group('monthWords', [binding('rows', 'rows'), text('orderKey', 'rowKey', true), text('wordingKey', 'rowKey', true)]),
    text('icon', undefined, true), format, unit,
  ],
  overlayMap: [
    title, hint, binding('outline', 'shape'),
    group('classTint', [binding('value', 'number'), number('scale'), list('classes', rangeBand)]),
    group('bearingLines', [
      binding('speed', 'number'), number('scale'),
      group('bearing', [
        binding('rows', 'rows'), text('monthKey', 'rowKey', true), text('bearingKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
      ]),
      number('straightAt'),
    ]),
    group('leaningDrops', [binding('value', 'number'), number('fullLeanAt')]),
    group('arcDisc', [
      binding('value', 'number'), number('scale'),
      group('arc', [
        binding('rows', 'rows'), text('monthKey', 'rowKey', true), text('startBearingKey', 'rowKey', true),
        text('endBearingKey', 'rowKey', true), text('topHeightKey', 'rowKey', true),
      ]),
    ]),
    group('monthWords', [binding('rows', 'rows'), text('orderKey', 'rowKey', true), text('wordingKey', 'rowKey', true)]),
  ],
  heatmap: [
    title, hint, binding('value', 'number'),
    group('sun', [
      binding('rows', 'rows'), text('monthKey', 'rowKey', true), text('sunriseKey', 'rowKey', true), text('sunsetKey', 'rowKey', true),
    ]),
    list('classes', rangeBand), format, unit, floor, ceiling,
  ],
  stackedShares: [
    title, hint, list('classes', [text('label'), text('colour', undefined, true), binding('share', 'number'), binding('annual', 'number')]),
    group('counted', [
      binding('counts', 'series'), binding('annual', 'series'), binding('groups', 'rows'), text('orderKey', 'rowKey', true),
      text('labelKey', 'rowKey', true), text('colourKey', 'rowKey', true), text('wordingKey', 'rowKey', true),
    ]),
  ],
  divergingBar: [title, hint, group('up', side), group('down', side), format, unit],
  smallMultiples: [title, hint, group('bars', namedSeries), group('line', namedSeries), group('band', rangeBand)],
  action: [
    title, hint, binding('rows', 'rows'), text('label', 'rowKey', true), strings('shows', 'rowKey'), { key: 'reads', kind: 'json' },
    { key: 'asks', kind: 'asked' }, number('visibleRows'), { key: 'writes', kind: 'actionWrites' },
  ],
  inputs: [
    title, hint,
    list('fields', [
      thing, steps, property, format, boolean('readOnly'), text('estimateLabel'), choice('shownAs', ['slider']),
      text('predicate', 'predicate', true), text('label'), binding('choicesFrom', 'rows'), text('orderKey', 'rowKey', true),
    ]),
  ],
  form: [title, hint, { key: 'fields', kind: 'asked' }, text('submit'), { key: 'preview', kind: 'preview' }, { key: 'writes', kind: 'formWrites' }],
};

const historyStep = [
  choice('fold', FOLDS), choice('function', FUNCTIONS), bound('percentile'), bound('from'), bound('to'), bound('threshold'), number('minimumCount'),
];
const historyBins = [number('width'), number('upTo')];
const HISTORY_ANSWERS = ['groups', 'coverage', 'countedYears'] as const;

export const BINDING_SCHEMAS: Record<Binding['kind'], FieldSpecification[]> = {
  const: [number('value')],
  stateCount: [state, text('excludeState', 'state', true), archetype, scope],
  stateList: [state, text('excludeState', 'state', true), archetype, scope, number('limit'), { ...strings('properties', 'property'), derived: true }, computed],
  thingList: [archetype, scope, steps, number('limit'), computed, text('inState', 'state', true), where],
  aggregate: [archetype, choice('reduction', REDUCTIONS), property, where, scope],
  property: [thing, property],
  related: [steps, thing, property],
  value: [steps, thing, property],
  stateOf: [strings('states', 'state'), thing],
  verdict: [list('states', [state, text('reads'), group('levers', [text('raise'), text('lower')])]), thing, steps],
  working: [property, thing, steps],
  origin: [property, thing, steps, { key: 'reads', kind: 'json' }, group('source', [steps, text('resolvedAt', 'property', true)])],
  ratio: [binding('numerator', 'number'), binding('denominator', 'number')],
  compareEntities: [strings('properties', 'property'), computed],
  timeseries: [archetype, text('happenedAt', 'property', true), property, choice('reduction', REDUCTIONS), number('bucketSeconds'), number('buckets'), number('bucketsPerPoint'), scope],
  latest: [binding('series', 'series')],
  service: [text('endpoint', 'endpoint', true), { key: 'body', kind: 'json' }, text('select', undefined, true)],
  history: [
    property, number('windowSeconds'), number('calendarYears'), number('minimumDaysPerYear'),
    list('steps', historyStep), group('bins', historyBins),
    group('pairedWith', [property, group('bins', historyBins)]), choice('answer', HISTORY_ANSWERS),
  ],
};

/** What each kind resolves to, so a slot can offer the kinds that fit it first. */
const SHAPES: Record<Binding['kind'], BindingShape[]> = {
  const: ['number'],
  stateCount: ['number'],
  stateList: ['rows'],
  thingList: ['rows'],
  aggregate: ['number'],
  property: ['number'],
  related: ['number'],
  value: ['shape'],
  stateOf: ['number'],
  verdict: ['verdicts'],
  working: ['number'],
  origin: ['number'],
  ratio: ['number'],
  compareEntities: ['rows'],
  timeseries: ['series'],
  latest: ['number'],
  service: ['number', 'rows', 'series'],
  history: ['series'],
};

/** The kinds that fit a slot first, then the rest — every kind stays reachable, since a slot's shape
 *  is what it usually wants and not a rule the resolver enforces. */
export function kindsForShape(shape: BindingShape): Binding['kind'][] {
  const fitting = BINDING_KINDS.filter((kind) => SHAPES[kind].includes(shape));
  return [...fitting, ...BINDING_KINDS.filter((kind) => !fitting.includes(kind))];
}

/** The column fields a table's columns and a funnel's drill columns are edited with. */
export const COLUMN_FIELDS: FieldSpecification[] = [
  text('key', 'rowKey', true), text('label'), boolean('numeric'), format, choice('render', RENDERS), text('wordingKey', 'rowKey', true),
  group('fill', [text('words'), text('key', 'rowKey', true)]), { key: 'reads', kind: 'json' }, { key: 'tones', kind: 'json' }, boolean('editable'),
];

/** Every key a schema names, at every depth, so the words for each can be held to exist. */
function keysAtEveryDepth(schemas: FieldSpecification[][]): string[] {
  const keys = new Set<string>();
  const walk = (fields: FieldSpecification[]) => {
    for (const field of fields) {
      keys.add(field.key);
      if (field.kind === 'list' || field.kind === 'group') walk(field.of);
    }
  };
  for (const fields of schemas) walk(fields);
  return [...keys].sort();
}

export const WIDGET_FIELD_KEYS = keysAtEveryDepth([...Object.values(WIDGET_SCHEMAS), COLUMN_FIELDS]);
export const BINDING_FIELD_KEYS = keysAtEveryDepth(Object.values(BINDING_SCHEMAS));
