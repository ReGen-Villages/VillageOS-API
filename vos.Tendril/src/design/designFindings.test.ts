import { beforeAll, describe, it, expect } from 'vitest';
import i18next from 'i18next';
import type { Binding, DashboardSection, DashboardSpecification, OverlayDrawing, OverlayMapWidget, ThingAddition, ThingChange, Widget } from '../types/dashboard';
import { OVERLAY_DRAWINGS } from '../types/dashboard';
import { TENDRIL_NAMESPACE, TENDRIL_WORDS } from '../i18n/words';
import { DESIGN_FINDING_CODES, checkDesign, designFindingSentence, type DesignCheckContext, type DesignFindingCode } from './designFindings';

/** A catchment: springs (flow, a long note) and reservoirs (capacity), springs feed reservoirs. */
const context: DesignCheckContext = {
  isKind: (name) => ['Spring', 'Reservoir', 'Village'].includes(name),
  isPredicate: (name) => ['feeds', 'supplies'].includes(name),
  statesOf: (kind) => (kind === 'Spring' ? ['dry', 'flowing'] : kind === 'Reservoir' ? ['full'] : undefined),
  propertiesOf: (kind) =>
    kind === 'Spring'
      ? [{ name: 'flow', reference: '{Spring}.flow', declaredBy: 'Spring', example: 12.5, numeric: true }, { name: 'note', reference: '{Spring}.note', declaredBy: 'Spring', example: 'x'.repeat(120), numeric: false }, { name: 'region', reference: '{Spring}.region', declaredBy: 'Spring', example: 'North', numeric: false }]
      : kind === 'Reservoir'
        ? [{ name: 'capacity', reference: '{Reservoir}.capacity', declaredBy: 'Reservoir', example: 900, numeric: true }]
        : undefined,
  holdsProperty: (kind, property) =>
    kind === 'Spring' ? ['flow', 'note', 'region'].includes(property) : kind === 'Reservoir' ? property === 'capacity' : undefined,
  iconsTaken: new Set(['droplets']),
  compareKind: 'Reservoir',
};

const page = (...widgets: Widget[]): DashboardSpecification => ({ title: 'Springs', icon: 'waves', sections: [{ layout: 'grid', widgets }] });
const figure = (title: string, value: Binding): Widget => ({ type: 'kpi', title, value });
const codes = (specification: DashboardSpecification, name = 'Springs', checkedAgainst = context) => checkDesign(specification, name, checkedAgainst).map((finding) => `${finding.severity}:${finding.code}${finding.named ? ':' + finding.named : ''}`);

describe('the page', () => {
  it('is kept as it is when it breaks no rule', () => {
    expect(codes(page(figure('Flowing', { kind: 'stateCount', state: 'flowing', archetype: 'Spring', scope: { viaPredicate: 'feeds', direction: 'in' } })))).toEqual([]);
  });

  it('is refused without an icon, with an icon another page asks for, or with the word the navigation drops in its name', () => {
    expect(codes({ ...page(), icon: undefined })).toEqual(['refusal:pageWithoutAnIcon']);
    expect(codes({ ...page(), icon: 'droplets' })).toEqual(['refusal:iconAlreadyTaken:droplets']);
    expect(codes(page(), 'Springs Dashboard')).toEqual(['refusal:nameCarriesDashboard:Springs Dashboard']);
    expect(codes({ ...page(), compare: { label: 'Dam', archetype: 'Dam' } })).toEqual(['refusal:namesAnUnknownKind:Dam']);
  });

  it('is refused with a chooser that lacks its label or its kind, and only for the part that is missing', () => {
    expect(codes({ ...page(), compare: { label: 'Spring', archetype: 'Spring' } })).toEqual([]);
    expect(codes({ ...page(), compare: { label: '', archetype: 'Spring' } })).toEqual(['refusal:comparesWithoutALabel']);
    expect(codes({ ...page(), compare: { label: 'Spring', archetype: '' } })).toEqual(['refusal:comparesWithoutAKind']);
  });
});

describe('a widget', () => {
  const each = (code: DesignFindingCode, specification: DashboardSpecification) => expect(codes(specification).some((found) => found.includes(code)), code).toBe(true);

  it('checks a walked list against the kind it lists, not the walk\'s last step', () => {
    const walked = { kind: 'thingList' as const, archetype: 'Spring', via: [{ predicate: 'feeds', direction: 'in' as const }] };
    each('namesAnUnknownState', page({ type: 'table', title: 't', columns: [], visibleRows: 5, rows: { ...walked, inState: 'gushing' } }));
    expect(codes(page({ type: 'table', title: 't', columns: [{ key: 'flow', label: 'Flow' }], visibleRows: 5, rows: { ...walked, inState: 'flowing' } }))).toEqual([]);
  });

  it('is warned about when bound to nothing', () => {
    each('widgetBoundToNothing', page({ type: 'kpi', title: 'Empty', value: undefined as never }));
  });

  it('refuses a kind, a predicate or a state the model does not declare, at any depth', () => {
    each('namesAnUnknownKind', page(figure('a', { kind: 'stateCount', state: 'flowing', archetype: 'Dam' })));
    each('namesAnUnknownPredicate', page(figure('a', { kind: 'stateCount', state: 'flowing', archetype: 'Spring', scope: { viaPredicate: 'drains' } })));
    each('namesAnUnknownPredicate', page(figure('a', { kind: 'related', via: [{ predicate: 'drains' }], thing: '$scope' })));
    each('namesAnUnknownPredicate', page({
      type: 'action',
      rows: { kind: 'thingList', archetype: 'Spring' },
      writes: { choicesFrom: { from: { kind: 'thingList', archetype: 'Spring' }, predicate: 'drains' }, choices: [] },
    }));
    each('namesAnUnknownPredicate', page({
      type: 'action',
      rows: { kind: 'thingList', archetype: 'Spring' },
      writes: { choicesFrom: { from: { kind: 'thingList', archetype: 'Spring' }, predicate: 'feeds', offeredIn: 'drains' }, choices: [] },
    }));
    each('namesAnUnknownState', page(figure('a', { kind: 'stateCount', state: 'gushing', archetype: 'Spring' })));
    each('namesAnUnknownState', page(figure('a', { kind: 'stateOf', states: ['overflowing'], thing: '$scope' })));
    each('namesAnUnknownState', page({ type: 'table', title: 't', columns: [], visibleRows: 5, rows: { kind: 'thingList', archetype: 'Spring', computed: [{ key: 'c', value: { kind: 'stateOf', states: ['gushing'], thing: '$scope' } }] } }));
  });

  describe('that changes the model itself', () => {
    const asked = [{ key: 'name', label: 'Name' }, { key: 'flow', label: 'Flow' }];
    const adding = (adds: Partial<ThingAddition>): Widget => ({
      type: 'form', fields: asked, submit: 'Add',
      writes: { adds: { archetype: 'Spring', nameFrom: 'name', fields: { flow: { property: 'flow', type: 'vos.Double' } }, ...adds } },
    });
    const correcting = (changes: ThingChange): Widget => ({
      type: 'action',
      rows: { kind: 'thingList', archetype: 'Spring' },
      writes: { choices: [{ label: 'Correct', asks: asked, changes }] },
    });

    it('is kept where the model holds everything it names', () => {
      expect(codes(page(
        adding({ relates: [{ predicate: 'feeds', target: '$scope' }] }),
        correcting({ fields: { flow: { predicate: 'feeds' } }, sets: [{ property: 'region', type: 'vos.String', value: 'North' }] }),
      ))).toEqual([]);
    });

    it.each<[string, Partial<ThingAddition>, string]>([
      ['a kind', { archetype: 'Dam' }, 'namesAnUnknownKind:Dam'],
      ['a property', { fields: { flow: { property: 'depth', type: 'vos.Double' } } }, 'namesAnUnknownProperty:depth'],
      ['a predicate a field is written through', { fields: { flow: { predicate: 'drains' } } }, 'namesAnUnknownPredicate:drains'],
      ['a predicate every added Thing is related through', { relates: [{ predicate: 'drains', target: '$scope' }] }, 'namesAnUnknownPredicate:drains'],
      ['a field it does not ask', { fields: { depth: { property: 'flow', type: 'vos.Double' } } }, 'writesAFieldItDoesNotAsk:depth'],
      ['a name from a field it does not ask', { nameFrom: 'title' }, 'writesAFieldItDoesNotAsk:title'],
    ])('is refused where a form names %s the model or the form does not hold', (_, adds, found) => {
      expect(codes(page(adding(adds)))).toEqual([`refusal:${found}`]);
    });

    it.each<[string, ThingChange, string]>([
      ['a property', { fields: { flow: { property: 'depth', type: 'vos.Double' } } }, 'namesAnUnknownProperty:depth'],
      ['a predicate', { fields: { flow: { predicate: 'drains' } } }, 'namesAnUnknownPredicate:drains'],
      ['a property it sets itself', { sets: [{ property: 'depth', type: 'vos.Double', value: 1 }] }, 'namesAnUnknownProperty:depth'],
      ['a field it does not ask', { fields: { depth: { property: 'flow', type: 'vos.Double' } } }, 'writesAFieldItDoesNotAsk:depth'],
    ])('is refused where a choice names %s the row or the choice does not hold', (_, changes, found) => {
      expect(codes(page(correcting(changes)))).toEqual([`refusal:${found}`]);
    });
  });

  it('refuses nothing on a state until the kind holding it has been read', () => {
    expect(codes(page(figure('a', { kind: 'stateCount', state: 'anything', archetype: 'Village', scope: { viaPredicate: 'supplies' } })))).toEqual([]);
    const unread: DesignCheckContext = { ...context, statesOf: () => undefined };
    expect(checkDesign(page(figure('a', { kind: 'stateCount', state: 'gushing', archetype: 'Spring', scope: { viaPredicate: 'feeds' } })), 'Springs', unread)).toEqual([]);
  });

  it('asks for the states of a kind only where a binding names a state', () => {
    const asked: string[] = [];
    const noting: DesignCheckContext = {
      ...context,
      statesOf: (kind) => {
        asked.push(kind);
        return context.statesOf(kind);
      },
    };
    checkDesign(
      page(
        figure('Reservoirs', { kind: 'aggregate', archetype: 'Reservoir', reduction: 'count' }),
        figure('Flowing', { kind: 'stateCount', state: 'flowing', archetype: 'Spring', scope: { viaPredicate: 'feeds', direction: 'in' } }),
      ),
      'Springs',
      noting,
    );
    expect(asked).toEqual(['Spring']);
  });

  it('refuses a property the kind does not hold, and nothing where the kind is not known', () => {
    expect(codes(page(figure('a', { kind: 'property', thing: '$scope', property: 'depth' })))).toEqual(['refusal:namesAnUnknownProperty:depth']);
    expect(codes(page(figure('a', { kind: 'property', thing: '$scope', property: 'capacity' })))).toEqual([]);
    expect(codes(page(figure('a', { kind: 'aggregate', archetype: 'Village', reduction: 'sum', property: 'depth', scope: { viaPredicate: 'supplies' } })))).toEqual([]);
  });

  it('judges a binding with a path on the kind its last step names, not on the kind the page compares', () => {
    const fromTheSprings = (property: string): Binding => ({ kind: 'working', property, via: [{ predicate: 'supplies' }, { predicate: 'feeds', direction: 'in', archetype: 'Spring' }] });

    expect(codes(page(figure('a', fromTheSprings('flow'))))).toEqual([]);
    expect(codes(page(figure('a', fromTheSprings('capacity'))))).toEqual(['refusal:namesAnUnknownProperty:capacity']);
  });

  it('refuses nothing on a binding whose path ends at a step that names no kind', () => {
    expect(codes(page(figure('a', { kind: 'working', property: 'depth', via: [{ predicate: 'feeds', direction: 'in', archetype: 'Spring' }, { predicate: 'supplies' }] })))).toEqual([]);
  });

  it('refuses a paired property the kind does not hold, as it does the first', () => {
    const found = codes(page({
      type: 'densityGrid', title: 'g', across: { label: 'Capacity' }, up: { label: 'Depth' },
      cells: {
        kind: 'history', property: 'capacity', windowSeconds: 86_400, steps: [{ fold: 'cell', function: 'Count' }],
        bins: { width: 10 }, pairedWith: { property: 'depth', bins: { width: 1 } },
      },
    }));
    expect(found).toContain('refusal:namesAnUnknownProperty:depth');
    expect(found).not.toContain('refusal:namesAnUnknownProperty:capacity');
  });

  describe('a property two kinds above the kind each declare', () => {
    const plots: DesignCheckContext = {
      ...context,
      isKind: (kind) => kind === 'Plot',
      compareKind: 'Plot',
      propertiesOf: (kind) => (kind === 'Plot'
        ? [
          { name: 'depth', reference: '{Field}.depth', declaredBy: 'Field', example: 'x'.repeat(120), numeric: false },
          { name: 'depth', reference: '{Zone}.depth', declaredBy: 'Zone', example: 2, numeric: true },
        ]
        : undefined),
      holdsProperty: (kind, property) => (kind === 'Plot' ? ['depth', '{Field}.depth', '{Zone}.depth'].includes(property) : undefined),
    };
    const plotCodes = (widget: Widget) => codes(page(widget), 'Plots', plots);

    it('warns where a binding reads it by its name alone, and names the property', () => {
      expect(plotCodes(figure('a', { kind: 'property', thing: '$scope', property: 'depth' }))).toEqual(['warning:propertyTwoKindsDeclare:depth']);
    });

    it('warns of nothing where a binding reads it through one kind\'s full path', () => {
      expect(plotCodes(figure('a', { kind: 'property', thing: '$scope', property: '{Zone}.depth' }))).toEqual([]);
    });

    it('judges a column on the kind its full path names', () => {
      const table = (key: string): Widget => ({ type: 'table', title: 't', columns: [{ key, label: 'Depth' }], rows: { kind: 'thingList', archetype: 'Plot' }, visibleRows: 5 });
      expect(plotCodes(table('{Field}.depth'))).toEqual(['warning:columnOnAnUnboundedValue:depth']);
      expect(plotCodes(table('{Zone}.depth'))).toEqual([]);
    });

    it('takes a search key either kind carries under the name', () => {
      const table: Widget = { type: 'table', title: 't', columns: [], rows: { kind: 'thingList', archetype: 'Plot' }, visibleRows: 5, searchKeys: ['depth'] };
      expect(plotCodes(table)).toEqual([]);
    });
  });

  it('names the property alone where a full path names a kind that does not hold it', () => {
    expect(codes(page(figure('a', { kind: 'property', thing: '$scope', property: '{Spring}.depth' })), 'Springs', { ...context, compareKind: 'Spring' }))
      .toEqual(['refusal:namesAnUnknownProperty:depth']);
  });

  const shapesAcross: DesignCheckContext = {
    ...context,
    propertiesOf: (kind) => (kind === 'Spring'
      ? [
        { name: 'ground', reference: '{Spring}.ground', declaredBy: 'Spring', example: null, numeric: false, declaredType: 'vos.GeoJson' },
        { name: 'zone', reference: '{Spring}.zone', declaredBy: 'Spring', example: null, numeric: false, declaredType: 'vos.ChartShape' },
      ]
      : undefined),
  };
  const fromTheSpring = (property: string): Binding => ({ kind: 'value', via: [{ predicate: 'feeds', direction: 'in', archetype: 'Spring' }], property });

  it.each([
    ['gridMap', (outline: Binding) => page({ type: 'gridMap', title: 'm', grid: { kind: 'value', property: 'heights' }, outline })],
    ['placesMap', (outline: Binding) => page({ type: 'placesMap', title: 'm', outline })],
    ['overlayMap', (outline: Binding): DashboardSpecification =>
      ({ title: 'Springs', icon: 'waves', sections: [{ layout: 'bulletin', backdrop: { type: 'overlayMap', outline }, widgets: [] }] })],
  ])('refuses a %s whose outline is a shape in a chart\'s units, and takes a ground shape across a relationship', (_, drawing) => {
    expect(codes(drawing(fromTheSpring('zone')), 'Springs', shapesAcross)).toEqual(['refusal:mapReadsAChartShape:zone']);
    expect(codes(drawing(fromTheSpring('{Spring}.zone')), 'Springs', shapesAcross)).toEqual(['refusal:mapReadsAChartShape:zone']);
    expect(codes(drawing(fromTheSpring('ground')), 'Springs', shapesAcross)).toEqual([]);
  });

  it('takes a density grid whose outline is a shape in a chart\'s units', () => {
    const grid: Widget = {
      type: 'densityGrid', title: 'g', across: { label: 'Capacity' }, up: { label: 'Capacity' },
      cells: { kind: 'history', property: 'capacity', windowSeconds: 86_400, steps: [{ fold: 'cell', function: 'Count' }], bins: { width: 10 }, pairedWith: { property: 'capacity', bins: { width: 1 } } },
      outlines: [{ label: 'Zone', colour: '#4f9a6a', shape: fromTheSpring('zone') }],
    };

    expect(codes(page(grid), 'Springs', shapesAcross)).toEqual([]);
  });

  it('refuses a map whose outline is read as a property, since a map draws a shape only from a value binding', () => {
    const maps: ((outline: Binding) => Widget)[] = [
      (outline) => ({ type: 'gridMap', title: 'm', grid: { kind: 'value', property: 'heights' }, outline }),
      (outline) => ({ type: 'placesMap', title: 'm', outline }),
    ];

    for (const map of maps) {
      expect(codes(page(map({ kind: 'value', thing: '$scope', property: 'boundary' })))).not.toContain('refusal:mapOutlineIsNotAValue');
      expect(codes(page(map({ kind: 'property', thing: '$scope', property: 'boundary' })))).toContain('refusal:mapOutlineIsNotAValue');
    }
  });

  it('refuses a map of places that names a group it does not list, or puts the entrances in a group', () => {
    const rows: Binding = { kind: 'thingList', archetype: 'Spring' };
    const position = { latitudeKey: 'latitude', longitudeKey: 'longitude' };
    const map = (place: { group?: string; markedAsEntrances?: boolean }): Widget => ({
      type: 'placesMap', title: 'm', outline: { kind: 'value', thing: '$scope', property: 'boundary' },
      groups: [{ key: 'water', label: 'Water' }],
      places: [{ label: 'Spring', colour: '#2563eb', rows, ...position, ...place }],
    });
    const aboutGroups = (place: Parameters<typeof map>[0]) => codes(page(map(place))).filter((code) => /Group/.test(code));

    expect(aboutGroups({ group: 'water' })).toEqual([]);
    expect(aboutGroups({ markedAsEntrances: true })).toEqual([]);
    expect(aboutGroups({ group: 'fire' })).toEqual(['refusal:mapEntryNamesAnUnknownGroup:fire']);
    expect(aboutGroups({ group: 'water', markedAsEntrances: true })).toEqual(['refusal:entrancesInAMapGroup']);
  });

  it('warns about a map bound to a grid larger than a map draws, when a Thing of the kind holds one', () => {
    const gridOf = (rows: number, columns: number) => ({
      originLatitude: 25, originLongitude: 55, cellSizeMetres: 30, latitudeStepDegrees: 0.001, longitudeStepDegrees: 0.001,
      rows, columns, values: new Array(rows * columns).fill(1),
    });
    const holding = (example: unknown): DesignCheckContext => ({
      ...context,
      propertiesOf: (kind) => (kind === 'Reservoir' ? [{ name: 'heights', reference: '{Reservoir}.heights', declaredBy: 'Reservoir', example, numeric: false }] : undefined),
    });
    const map = page({ type: 'gridMap', title: 'm', grid: { kind: 'value', property: 'heights' } });
    const found = (example: unknown) => checkDesign(map, 'Springs', holding(example)).map((finding) => `${finding.code}:${finding.named ?? ''}`);

    expect(found(gridOf(1, 10_001))).toContain('gridOverTheMostAMapDraws:10001');
    expect(found(gridOf(100, 100))).not.toContain('gridOverTheMostAMapDraws:10000');
    expect(found(null).some((each) => each.startsWith('gridOverTheMostAMapDraws'))).toBe(false);
  });

  it('holds a table to a row cap, to a sort key a column carries, and to search keys a row carries', () => {
    const rows = { kind: 'thingList' as const, archetype: 'Spring' };
    each('tableWithoutARowCap', page({ type: 'table', title: 't', columns: [], rows }));
    each('sortKeyNoColumnCarries', page({ type: 'table', title: 't', columns: [{ key: 'flow', label: 'Flow' }], rows, visibleRows: 5, sortKey: 'capacity' }));
    each('searchKeyNoRowCarries', page({ type: 'table', title: 't', columns: [{ key: 'flow', label: 'Flow' }], rows, visibleRows: 5, searchKeys: ['depth'] }));
    expect(codes(page({ type: 'table', title: 't', columns: [{ key: 'flow', label: 'Flow' }], rows, visibleRows: 5, sortKey: 'flow', searchKeys: ['region'] }))).toEqual([]);
  });

  it('warns about a column on a value the model puts no bound on', () => {
    each('columnOnAnUnboundedValue', page({ type: 'table', title: 't', columns: [{ key: 'note', label: 'Note' }], rows: { kind: 'thingList', archetype: 'Spring' }, visibleRows: 5 }));
  });

  it('refuses a compared property a Thing holds as text, on a kind that declares no type for it, but only on a page that compares', () => {
    const text: DesignCheckContext = { ...context, propertiesOf: () => [{ name: 'name', reference: '{Reservoir}.name', declaredBy: 'Reservoir', example: 'RES-1', numeric: false }] };
    const board: Widget = { type: 'leaderboard', title: 'l', entities: { kind: 'compareEntities', properties: ['name'] }, metrics: [] };
    expect(checkDesign(page(board), 'Springs', text).map((finding) => finding.code)).toContain('comparedPropertyIsNotANumber');
    expect(checkDesign(page(board), 'Springs', { ...text, compareKind: undefined }).map((finding) => finding.code)).not.toContain('comparedPropertyIsNotANumber');
  });

  const rankedByOperator = page({ type: 'leaderboard', title: 'l', entities: { kind: 'compareEntities', properties: ['operator'] }, metrics: [] });
  const declaring = (declaredType: string, example: unknown = null, numeric = false): DesignCheckContext => ({
    ...context,
    propertiesOf: () => [{ name: 'operator', reference: '{Reservoir}.operator', declaredBy: 'Reservoir', example, numeric, declaredType }],
  });
  const comparedFindings = (checkedAgainst: DesignCheckContext) =>
    codes(rankedByOperator, 'Springs', checkedAgainst).filter((code) => code.includes('comparedProperty'));

  it.each(['vos.String', 'vos.DateTime', 'vos.Guid', 'vos.IfcGeometry', 'vos.GeoJson', 'vos.Grid', 'vos.DerivedSet'])(
    'refuses a compared property its kind declares %s, with no value in hand',
    (type) => {
      expect(comparedFindings(declaring(type))).toEqual(['refusal:comparedPropertyIsNotANumber:operator']);
    },
  );

  it.each([[null], [true], [false]])('accepts a compared property declared a yes or no, with %s in hand', (example) => {
    expect(comparedFindings(declaring('vos.Boolean', example))).toEqual([]);
  });

  it.each(['vos.Integer', 'vos.Double', 'vos.DerivedDecimal', 'vos.DecimalExpression'])('accepts a compared property declared %s, with no value in hand', (type) => {
    expect(comparedFindings(declaring(type, null, true))).toEqual([]);
  });

  it('warns about a state binding on a comparing page that names no scope, but not for a roster a field picks from', () => {
    each('stateBindingWithoutScope', page(figure('a', { kind: 'stateCount', state: 'flowing', archetype: 'Spring' })));
    const form: Widget = { type: 'form', title: 'f', fields: [{ key: 'to', label: 'To', kind: 'choice', options: { kind: 'stateList', state: 'flowing', archetype: 'Spring' } }], submit: 'Go', writes: { via: 'intake', act: 'move' } };
    expect(codes(page(form))).toEqual([]);
  });
});

describe('a bulletin\'s overlay map and the drawings its pages list', () => {
  const byMonth = (property: string): Binding => ({ kind: 'history', property, windowSeconds: 31_536_000, steps: [{ fold: 'monthOfYear', function: 'Average' }] });
  const backdrop = (value: Binding = byMonth('capacity')): OverlayMapWidget => ({
    type: 'overlayMap',
    outline: { kind: 'value', property: 'capacity' },
    classTint: { value, classes: [{ label: 'High', from: { kind: 'value', property: 'capacity' }, colour: '#333333' }] },
    bearingLines: {
      speed: byMonth('capacity'),
      scale: 3.6,
      bearing: { rows: { kind: 'thingList', archetype: 'Reservoir' }, monthKey: 'month', bearingKey: 'capacity', wordingKey: 'wording' },
      straightAt: 30,
    },
    leaningDrops: { value: byMonth('capacity'), fullLeanAt: 25 },
    arcDisc: {
      value: byMonth('capacity'),
      arc: { rows: { kind: 'thingList', archetype: 'Reservoir' }, monthKey: 'month', startBearingKey: 'start', endBearingKey: 'end', topHeightKey: 'top' },
    },
  });
  const strip = (overlays: string[]): Widget => ({
    type: 'monthStrip',
    title: 'Capacity',
    value: byMonth('capacity'),
    overlays: overlays as OverlayDrawing[],
    overlayTag: [{ wordingKey: '{amount} in {month}', figures: [{ key: 'amount', value: byMonth('capacity'), format: 'integer', unit: 'm³' }] }],
  });
  const bulletin = (section: Partial<DashboardSection>): DashboardSpecification =>
    ({ title: 'Springs', icon: 'waves', sections: [{ layout: 'bulletin', widgets: [], ...section }] });

  it('accepts an overlay map declared as the backdrop, pages listing each drawing, and their tags', () => {
    expect(codes(bulletin({ backdrop: backdrop(), widgets: [strip([...OVERLAY_DRAWINGS]), strip([])] }))).toEqual([]);
  });

  it('refuses a page listing a drawing an overlay map does not draw, naming the page and the word', () => {
    const found = checkDesign(bulletin({ backdrop: backdrop(), widgets: [strip(['classTint']), strip(['bearingLines', 'sparkles'])] }), 'Springs', context);

    expect(found).toEqual([{ severity: 'refusal', code: 'overlayNamesAnUnknownDrawing', section: 0, widget: 1, named: 'sparkles' }]);
  });

  it('checks the backdrop\'s bindings as it checks a widget\'s, naming the section', () => {
    const found = checkDesign(bulletin({ backdrop: backdrop(byMonth('depth')), widgets: [strip(['classTint'])] }), 'Springs', context);

    expect(found).toEqual([{ severity: 'refusal', code: 'namesAnUnknownProperty', section: 0, named: 'depth' }]);
  });

  it('refuses a backdrop whose outline is read as a property, as a map widget\'s is', () => {
    const asAProperty: Binding = { kind: 'property', thing: '$scope', property: 'capacity' };

    expect(codes(bulletin({ backdrop: backdrop(), widgets: [] }))).not.toContain('refusal:mapOutlineIsNotAValue');
    expect(codes(bulletin({ backdrop: { ...backdrop(), outline: asAProperty }, widgets: [] }))).toContain('refusal:mapOutlineIsNotAValue');
  });

  it('checks a tag\'s figures as it checks the page\'s other bindings', () => {
    const tagged: Widget = { ...strip(['classTint']), overlayTag: [{ wordingKey: '{amount}', figures: [{ key: 'amount', value: byMonth('depth') }] }] };

    expect(codes(bulletin({ backdrop: backdrop(), widgets: [tagged] }))).toContain('refusal:namesAnUnknownProperty:depth');
  });
});

describe('the sentence of a finding', () => {
  beforeAll(() => {
    for (const [language, words] of Object.entries(TENDRIL_WORDS)) i18next.addResourceBundle(language, TENDRIL_NAMESPACE, words);
  });

  it('holds the name it is about, written as it was sent', () => {
    expect(designFindingSentence({ code: 'namesAnUnknownKind', named: 'Pump & <valve>' })).toBe('Names the kind “Pump & <valve>”, which the model does not declare.');
  });

  it.each([
    ['en', 'Compares on “operator”, which is not a number; a compared property is asked only for numbers.'],
    ['de', 'Vergleicht nach „operator“, das keine Zahl ist; eine verglichene Eigenschaft wird nur nach Zahlen gefragt.'],
    ['es', 'Compara por «operator», que no es un número; a una propiedad comparada solo se le piden números.'],
    ['fr', 'Compare sur « operator », qui n’est pas un nombre ; une propriété comparée n’est demandée qu’en nombres.'],
    ['it', 'Confronta su “operator”, che non è un numero; a una proprietà confrontata si chiedono solo numeri.'],
    ['nl', 'Vergelijkt op “operator”, dat geen getal is; aan een vergeleken eigenschap worden alleen getallen gevraagd.'],
    ['ar', 'يقارن على «operator» الذي ليس رقمًا؛ ولا يُطلب من خاصية مقارنة إلا الأرقام.'],
  ])('says in %s that a compared property is not a number', (language, sentence) => {
    expect(designFindingSentence({ code: 'comparedPropertyIsNotANumber', named: 'operator' }, language)).toBe(sentence);
  });

  it('is answered in the base language where the language asked has no words', () => {
    expect(designFindingSentence({ code: 'pageWithoutAnIcon' }, 'tlh')).toBe('The page names no icon.');
  });

  it('names the drawing a page lists that an overlay map does not draw', () => {
    expect(designFindingSentence({ code: 'overlayNamesAnUnknownDrawing', named: 'sparkles' })).toBe('Lists the drawing “sparkles”, which an overlay map does not draw.');
  });

  it('names the page that holds a name or a title, and the seed’s page that is not replaced', () => {
    expect(designFindingSentence({ code: 'nameOrTitleHeldByAPage', named: 'Reservoir watch' })).toBe('The page “Reservoir watch” already carries this name or title.');
    expect(designFindingSentence({ code: 'replacesAPageTheSeedPublished', named: 'Catchments' })).toBe('The page “Catchments” is the seed’s and is not replaced; publish under a new name.');
  });

  it('is held for every finding in every language, and keeps the name where the base sentence has one', () => {
    for (const [language, words] of Object.entries(TENDRIL_WORDS)) {
      for (const code of DESIGN_FINDING_CODES) {
        expect(words.designFinding[code], `${language} ${code}`).toBeTruthy();
        expect(words.designFinding[code].includes('{{named}}'), `${language} ${code}`).toBe(TENDRIL_WORDS.en.designFinding[code].includes('{{named}}'));
      }
    }
  });
});
