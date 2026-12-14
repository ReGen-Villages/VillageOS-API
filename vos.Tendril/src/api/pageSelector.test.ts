import { describe, it, expect } from 'vitest';
import { NAVIGATION_AND_SETTINGS, bindingsOf, missingPartsOf, subscriptionForSpecification, type TraverseRule } from './pageSelector';
import type { Binding, DashboardSpecification, Widget } from '../types/dashboard';
import { NAMES_PROPERTY_OF_PREDICATE, PROPERTY_NAME_ROLE } from './propertyNames';
import { BINDS_PREDICATE_NAME, DISPLAY_SETTINGS_ROLE_ID, PAGE_ROLE_ID, PREDICATE_ROLE_ID } from './platformRoles';

const SCOPE_ID = '11111111-2222-3333-4444-555555555555';

function specificationWith(over: Partial<DashboardSpecification>): DashboardSpecification {
  return { title: 'Ops', sections: [], ...over };
}

/** A specification whose one widget carries the binding under test. */
function specificationDrawing(value: DashboardSpecification['sections'][number]['widgets'][number]): DashboardSpecification {
  return specificationWith({ sections: [{ widgets: [value] }] });
}

describe('subscriptionForSpec', () => {
  it('keeps asking for what the navigation and the display settings are read from', () => {
    const selector = subscriptionForSpecification(specificationWith({}), null);

    expect(selector.boundTypes).toEqual(NAVIGATION_AND_SETTINGS.boundTypes);
    expect(selector.boundArchetypes).toEqual(NAVIGATION_AND_SETTINGS.boundArchetypes);
    expect(selector.ids).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.ids!));
    expect(selector.names).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.names!));
  });

  it('asks for the role that binds the predicate root, so a press can relate along a predicate nothing uses yet', () => {
    expect(subscriptionForSpecification(specificationWith({}), null).ids).toContain(PREDICATE_ROLE_ID);
  });

  // The role Things travel with what they bind, so a reader can tell the settings Thing from the rest.
  it('asks for the page kind and the settings through their roles and never by a type name', () => {
    expect(NAVIGATION_AND_SETTINGS.boundTypes).toEqual([PAGE_ROLE_ID]);
    expect(NAVIGATION_AND_SETTINGS.boundArchetypes).toEqual([DISPLAY_SETTINGS_ROLE_ID]);
    expect(NAVIGATION_AND_SETTINGS.ids).toEqual([PAGE_ROLE_ID, DISPLAY_SETTINGS_ROLE_ID, PREDICATE_ROLE_ID]);
    expect(NAVIGATION_AND_SETTINGS.names).toEqual(['is', 'binds']);
    expect(NAVIGATION_AND_SETTINGS.types).toBeUndefined();

    const selector = subscriptionForSpecification(specificationWith({}), null);
    expect(selector.types).not.toEqual(expect.arrayContaining(['Dashboard']));
    expect(selector.types).not.toEqual(expect.arrayContaining(['GUI_Settings']));
  });

  it('asks to keep following the types it names, as the navigation does', () => {
    expect(subscriptionForSpecification(specificationWith({}), null).includeLaterMatches).toBe(true);
  });

  // A reading is written as an observation, which the platform delivers only to a subscription
  // that asked; the navigation reads no readings and asks for none.
  it('asks for observations, so a figure bound to a reading moves without a reload', () => {
    expect(subscriptionForSpecification(specificationWith({}), null).includeObservations).toBe(true);
    expect(NAVIGATION_AND_SETTINGS.includeObservations).toBeUndefined();
    expect(NAVIGATION_AND_SETTINGS.includeLaterMatches).toBe(true);
  });

  it('asks for the entities the scope switcher offers', () => {
    const selector = subscriptionForSpecification(specificationWith({ compare: { label: 'site', archetype: 'Site' } }), null);

    expect(selector.types).toContain('Site');
  });

  it('names the selected entity as an identifier', () => {
    const selector = subscriptionForSpecification(specificationWith({ compare: { label: 'site', archetype: 'Site' } }), SCOPE_ID);

    expect(selector.ids!.slice(0, NAVIGATION_AND_SETTINGS.ids!.length + 1)).toEqual([...NAVIGATION_AND_SETTINGS.ids!, SCOPE_ID]);
  });

  // The platform answers a count from the state endpoint and a series from its reduction, so their
  // members would arrive only to be counted again and thrown away — and a type with a member per
  // event is exactly where that is worst.
  it('leaves out the type of a binding the platform answers', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'open', value: { kind: 'stateCount', state: 'open', archetype: 'Delivery' } },
            {
              type: 'kpi',
              title: 'flow',
              value: {
                kind: 'timeseries',
                archetype: 'Reading',
                happenedAt: 'happenedAt',
                reduction: 'count',
                bucketSeconds: 3600,
                buckets: 8,
              },
            },
          ],
        }],
      }),
      null,
    );

    expect(selector.types).not.toContain('Delivery');
    expect(selector.types).not.toContain('Reading');
  });

  // Its rows arrive complete, which makes the type look droppable. It is not: dropping it
  // leaves every computed column on the table empty and every detail card opened from it titled
  // with a bare identifier — quietly, with nothing on screen to say why.
  it('keeps the type of a state-driven table, which its rows are still read against', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'table',
        columns: [{ key: 'reference', label: 'Reference' }],
        rows: {
          kind: 'stateList',
          state: 'open',
          archetype: 'Delivery',
          properties: ['reference'],
          computed: [{ key: 'via', value: { kind: 'related', via: [{ predicate: 'references' }] } }],
        },
      }),
      null,
    );

    expect(selector.types).toContain('Delivery');
  });

  it('asks for the type a roster draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'table', columns: [], rows: { kind: 'thingList', archetype: 'Parcel' } }),
      null,
    );

    expect(selector.types).toContain('Parcel');
  });

  it('asks for the rows a writing widget lists and the rosters its fields are chosen from', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'thingList', archetype: 'Spring' },
        asks: [{ key: 'reader', label: 'Reader', kind: 'choice', options: { kind: 'thingList', archetype: 'Person' } }],
        writes: { via: 'readings', choices: [{ label: 'Assign', act: 'assign' }] },
      }),
      null,
    );
    expect(selector.types).toEqual(expect.arrayContaining(['Spring', 'Person']));

    const form = subscriptionForSpecification(
      specificationDrawing({
        type: 'form',
        fields: [{ key: 'catchment', label: 'Catchment', kind: 'multichoice', options: { kind: 'thingList', archetype: 'Catchment' } }],
        submit: 'Book',
        writes: { via: 'readings', act: 'book', archetype: 'Reading' },
      }),
      null,
    );
    expect(form.types).toContain('Catchment');
  });

  it('asks for the choices the model offers, the rows already decided, a choice\'s own roster and the predicate a press relates along', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'stateList', state: 'sampled', archetype: 'Spring' },
        writes: {
          choicesFrom: { from: { kind: 'thingList', archetype: 'Verdict' }, predicate: 'judgedAs' },
          choices: [{ label: 'Close', via: '/api/springs/close', asks: [{ key: 'by', label: 'By', kind: 'choice', options: { kind: 'thingList', archetype: 'Person' } }] }],
        },
        decided: { rows: { kind: 'thingList', archetype: 'Catchment' }, decision: 'verdict' },
      }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Verdict', 'Person', 'Catchment']));
    expect(selector.names).toContain('judgedAs');
  });

  // A binding narrowed to the selected entity reaches its rows along that entity's relationships, so asking
  // for its type as well would pull in every other entity's rows for a page showing one.
  it('leaves out a scoped binding\'s type once an entity is selected, and follows its edge instead', () => {
    const scoped = specificationDrawing({
      type: 'table',
      columns: [],
      rows: { kind: 'thingList', archetype: 'Parcel', scope: { viaPredicate: 'has' } },
    });

    expect(subscriptionForSpecification(scoped, SCOPE_ID).types).not.toContain('Parcel');
    expect(subscriptionForSpecification(scoped, SCOPE_ID).traverse)
      .toContainEqual({ predicate: 'has', direction: 'outgoing', depth: expect.any(Number) });
  });

  it('leaves out a walked list\'s type once an entity is selected, and follows each step of its walk one hop', () => {
    const walked = specificationDrawing({
      type: 'table',
      columns: [],
      rows: { kind: 'thingList', archetype: 'Parcel', via: [{ predicate: 'studies', direction: 'in' }, { predicate: 'has' }] },
    });

    const selector = subscriptionForSpecification(walked, SCOPE_ID);
    expect(selector.types).not.toContain('Parcel');
    expect(selector.traverse).toEqual(expect.arrayContaining([
      { predicate: 'studies', direction: 'incoming', depth: 1 },
      { predicate: 'has', direction: 'outgoing', depth: 1 },
    ]));
    expect(subscriptionForSpecification(walked, null).types).toContain('Parcel');
  });

  // With no entity selected the binding does run over every member of the type, so the page holds
  // them all — the same answer the resolver gives.
  it('asks for a scoped binding\'s type while every entity is being shown', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'table',
        columns: [],
        rows: { kind: 'thingList', archetype: 'Parcel', scope: { viaPredicate: 'has' } },
      }),
      null,
    );

    expect(selector.types).toContain('Parcel');
  });

  // A scope walk is transitive: the entity relates to Things that in turn relate to the rows.
  it('follows a scope predicate as far as it reaches, and a binding\'s step one hop', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'a', value: { kind: 'aggregate', archetype: 'Parcel', reduction: 'count', scope: { viaPredicate: 'contains' } } },
            { type: 'kpi', title: 'b', value: { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }] } },
          ],
        }],
      }),
      SCOPE_ID,
    );

    const contains = selector.traverse!.find((rule: TraverseRule) => rule.predicate === 'contains')!;
    const studies = selector.traverse!.find((rule: TraverseRule) => rule.predicate === 'studies')!;
    expect(contains.depth).toBeGreaterThan(1);
    expect(studies).toEqual({ predicate: 'studies', direction: 'incoming', depth: 1 });
  });

  // The platform applies each rule to everything selected before it, and applies it once. A walk of
  // two steps is only reproduced if its first relationship is asked for before its second.
  it('asks for a walk\'s edges in the order the walk takes them', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'verdict',
        rows: [{
          label: 'Water',
          verdicts: { kind: 'verdict', states: [], via: [{ predicate: 'studies', direction: 'in' }, { predicate: 'has' }] },
        }],
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed.indexOf('studies')).toBeLessThan(followed.indexOf('has'));
  });

  // A tile saying where its figure came from is useless if the Thing that says so was
  // never sent. The line then drops the source it names, which reads exactly like a figure whose
  // source nobody recorded — the one reading the origin vocabulary exists to refuse.
  it('follows an origin binding to the Thing holding the value and on to what says so', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi',
        title: 'Drawn area',
        value: { kind: 'related', via: [{ predicate: 'has', archetype: 'Parcel' }], property: 'measuredAreaHectares' },
        origin: {
          kind: 'origin',
          property: 'measuredAreaHectares',
          reads: { stated: 'from a boundary {source}' },
          via: [{ predicate: 'has', archetype: 'Parcel' }],
          source: { via: [{ predicate: 'obtainedBy' }] },
        },
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain('obtainedBy');
  });

  // The source walk starts from what `via` reached, not from the scope. Asked for first it would be
  // applied to the scope entity, reach nothing, and select nothing.
  it('asks for the source edge after the edge that reaches the Thing holding the value', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi',
        title: 'Rainfall',
        value: { kind: 'property', thing: '$scope', property: 'rainfallMillimetresPerYear' },
        origin: {
          kind: 'origin',
          property: 'rainfallMillimetresPerYear',
          reads: { measured: 'resolved {resolvedAt} from {source}' },
          via: [{ predicate: 'studies', direction: 'in' }],
          source: { via: [{ predicate: 'has' }], resolvedAt: 'lastResolvedAt' },
        },
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed.indexOf('studies')).toBeLessThan(followed.indexOf('has'));
  });

  it('follows a source walk taken straight from the scope entity', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi',
        title: 'Rainfall',
        value: { kind: 'property', thing: '$scope', property: 'rainfallMillimetresPerYear' },
        origin: {
          kind: 'origin',
          property: 'rainfallMillimetresPerYear',
          reads: { measured: 'resolved {resolvedAt} from {source}' },
          source: { via: [{ predicate: 'has', archetype: 'DataSource' }], resolvedAt: 'lastResolvedAt' },
        },
      }),
      SCOPE_ID,
    );

    // The relationship is what brings the sources in; the step's archetype narrows what it reached, the way
    // it does for every other walking binding, so it is not asked for as a type of its own.
    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain('has');
  });

  // A detail window walks the same way a binding does, and it opens on a row of a page that has
  // already narrowed — so what it reaches has to be in the page's own set.
  it('follows the edges a detail card walks, root first', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        detail: { relations: [{ predicate: 'has', relations: [{ predicate: 'categorizedAs' }] }] },
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed).toEqual(['has', 'categorizedAs', BINDS_PREDICATE_NAME]);
  });

  it('finds the bindings nested inside a ratio and a computed column', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            {
              type: 'kpi',
              title: 'rate',
              value: {
                kind: 'ratio',
                numerator: { kind: 'aggregate', archetype: 'Harvest', reduction: 'sum', property: 'volume' },
                denominator: { kind: 'aggregate', archetype: 'Parcel', reduction: 'count' },
              },
            },
            {
              type: 'table',
              columns: [],
              rows: {
                kind: 'thingList',
                archetype: 'Site',
                computed: [{ key: 'reach', value: { kind: 'related', via: [{ predicate: 'supplies' }] } }],
              },
            },
          ],
        }],
      }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Harvest', 'Parcel', 'Site']));
    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain('supplies');
  });

  // A specification's Thing reference is an id or a name, and the platform reads the two as different
  // questions: a name sent as an id is refused rather than looked up.
  it('tells a named Thing apart from one referred to by identifier', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'a', value: { kind: 'property', thing: 'Reservoir', property: 'volume' } },
            { type: 'kpi', title: 'b', value: { kind: 'property', thing: SCOPE_ID, property: 'volume' } },
            { type: 'kpi', title: 'c', value: { kind: 'property', thing: '$scope', property: 'volume' } },
          ],
        }],
      }),
      null,
    );

    expect(selector.names).toContain('Reservoir');
    expect(selector.ids!.slice(0, NAVIGATION_AND_SETTINGS.ids!.length + 1)).toEqual([...NAVIGATION_AND_SETTINGS.ids!, SCOPE_ID]);
    expect(selector.names).not.toContain('$scope');
  });
});

// A tile reading the newest point of a series holds that series as a nested binding, so what the
// series narrows by is only reachable through it.
describe('a tile reading the newest point of a series', () => {
  const series = {
    kind: 'timeseries',
    archetype: 'Reading',
    happenedAt: 'happenedAt',
    reduction: 'sum',
    property: 'volume',
    bucketSeconds: 900,
    buckets: 32,
    bucketsPerPoint: 4,
    scope: { viaPredicate: 'contains', direction: 'out' as const },
  } as const;

  it('follows the edge its nested series narrows by', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'kpi', title: 'flow', value: { kind: 'latest', series } }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain('contains');
  });

  // The platform answers the reduction, so the members would arrive only to be reduced again and
  // thrown away — the same reason the series itself is left out.
  it('leaves out the type its nested series reduces', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'kpi', title: 'flow', value: { kind: 'latest', series } }),
      null,
    );

    expect(selector.types).not.toContain('Reading');
  });
});

// A step's parameter bound to the model — a setpoint the study declares, a bound a class Thing carries
// — is read like the series it shapes, so the Thing it names is in the subscription and a change to it
// re-asks the question.
describe('a history binding whose step parameter is bound', () => {
  it('follows the edge the bound parameter walks and names the Thing it reads', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi', title: 'degree days',
        value: {
          kind: 'history', property: 'temperatureCelsius', windowSeconds: 31536000,
          steps: [{ fold: 'day', function: 'Average' }, {
            fold: 'month', function: 'SumAbove',
            threshold: { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], property: 'coolingSetpointCelsius' },
          }],
        },
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain('studies');
  });

  it('names the class Thing a stacked share colours by', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'stackedShares', title: 'stress',
        classes: [{
          label: 'no stress',
          colour: { kind: 'property', thing: 'No thermal stress', property: 'colour' },
          share: { kind: 'history', property: 'apparentTemperatureCelsius', windowSeconds: 31536000, steps: [{ fold: 'monthOfYear', function: 'ShareWithin', from: 9, to: 26 }] },
        }],
      }),
      SCOPE_ID,
    );

    expect(selector.names).toContain('No thermal stress');
  });
});

// A binding the widget holds and the subscription does not name is a figure that never arrives on a
// live page, so every one of the widget's bindings has to reach the selector.
describe('subscriptionForSpec over a rangeBar widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'rangeBar',
              title: 'Temperature',
              hint: 'by month',
              unit: 'degrees',
              months: {
                recordedHigh: { kind: 'aggregate', archetype: 'RecordedHigh', reduction: 'count' }, designHigh: { kind: 'aggregate', archetype: 'DesignHigh', reduction: 'count' },
                averageHigh: { kind: 'aggregate', archetype: 'AverageHigh', reduction: 'count' }, mean: { kind: 'aggregate', archetype: 'Mean', reduction: 'count' },
                averageLow: { kind: 'aggregate', archetype: 'AverageLow', reduction: 'count' }, designLow: { kind: 'aggregate', archetype: 'DesignLow', reduction: 'count' },
                recordedLow: { kind: 'aggregate', archetype: 'RecordedLow', reduction: 'count' },
              },
              bands: [{ label: 'Comfort', from: { kind: 'aggregate', archetype: 'BandFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'BandTo', reduction: 'count' }, colour: '#0f0' }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['RecordedHigh', 'DesignHigh', 'AverageHigh', 'Mean', 'AverageLow', 'DesignLow', 'RecordedLow', 'BandFrom', 'BandTo']));
  });
});

describe('subscriptionForSpec over a boxPlot widget', () => {
  it('asks for every binding the widget holds', () => {
    const part = (archetype: string) => ({ kind: 'aggregate', archetype, reduction: 'count' }) as const;
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'boxPlot',
              title: 'Wet bulb',
              months: { whiskerLow: part('Low'), boxLow: part('BoxLow'), median: part('Median'), boxHigh: part('BoxHigh'), whiskerHigh: part('High') },
              annual: { whiskerLow: part('YearLow'), boxLow: part('YearBoxLow'), median: part('YearMedian'), boxHigh: part('YearBoxHigh'), whiskerHigh: part('YearHigh') },
              bands: [{ label: 'Danger', from: part('DangerFrom'), to: part('DangerTo'), colour: '#f00' }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining([
      'Low', 'BoxLow', 'Median', 'BoxHigh', 'High', 'YearLow', 'YearBoxLow', 'YearMedian', 'YearBoxHigh', 'YearHigh', 'DangerFrom', 'DangerTo',
    ]));
  });
});

describe('subscriptionForSpec over a polarShares widget', () => {
  it('asks for the counts and the cells it draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'polarShares',
              title: 'Rose',
              counts: { kind: 'aggregate', archetype: 'Counted', reduction: 'count' },
              cells: { kind: 'aggregate', archetype: 'Cells', reduction: 'count' },
              bearingKey: 'centreDegrees', classOrderKey: 'order', classLabelKey: 'name', classColourKey: 'colour',
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Counted', 'Cells']));
  });
});

describe('subscriptionForSpec over a depthProfile widget', () => {
  it('asks for the rows it draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'depthProfile',
              title: 'Soil',
              rows: { kind: 'aggregate', archetype: 'Layers', reduction: 'count' },
              labelKey: 'name',
              parts: [{ label: 'Sand', key: 'sand', colour: '#e0b973' }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Layers']));
  });
});

describe('subscriptionForSpec over a lineSeries widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'lineSeries',
              title: 'Rain',
              series: [{ label: 'This year', value: { kind: 'aggregate', archetype: 'ThisYear', reduction: 'count' } }, { label: 'Last year', value: { kind: 'aggregate', archetype: 'LastYear', reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['ThisYear', 'LastYear']));
  });
});

describe('subscriptionForSpec over a heatmap widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'heatmap',
              title: 'Sun',
              value: { kind: 'aggregate', archetype: 'Reading', reduction: 'count' },
              sun: { latitude: { kind: 'aggregate', archetype: 'Latitude', reduction: 'count' }, longitude: { kind: 'aggregate', archetype: 'Longitude', reduction: 'count' }, utcOffsetSeconds: { kind: 'aggregate', archetype: 'Offset', reduction: 'count' } },
              classes: [{ label: 'warm', colour: '#f00', from: { kind: 'aggregate', archetype: 'WarmFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'WarmTo', reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Reading', 'Latitude', 'Longitude', 'Offset', 'WarmFrom', 'WarmTo']));
  });
});

describe('subscriptionForSpec over a gridMap widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'gridMap',
              title: 'Elevation',
              grid: { kind: 'aggregate', archetype: 'Heights', reduction: 'count' },
              outline: { kind: 'aggregate', archetype: 'Boundary', reduction: 'count' },
              classes: [{ label: 'steep', colour: '#f00', from: { kind: 'aggregate', archetype: 'SteepFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'SteepTo', reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Heights', 'Boundary', 'SteepFrom', 'SteepTo']));
  });
});

describe('subscriptionForSpec over a profileLine widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'profileLine',
              title: 'West to east',
              profile: { kind: 'aggregate', archetype: 'Levels', reduction: 'count' },
              span: { from: { kind: 'aggregate', archetype: 'SpanFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'SpanTo', reduction: 'count' } },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Levels', 'SpanFrom', 'SpanTo']));
  });
});

describe('subscriptionForSpec over a raisedSurface widget', () => {
  it('asks for the binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'raisedSurface',
              title: 'Levels in 3D',
              surface: { kind: 'aggregate', archetype: 'Levels', reduction: 'count' },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Levels']));
  });
});

describe('subscriptionForSpec over a stackedShares widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'stackedShares',
              title: 'Cover',
              classes: [
                { label: 'Trees', colour: '#080', share: { kind: 'aggregate', archetype: 'Trees', reduction: 'count' } },
                { label: 'Grass', colour: { kind: 'aggregate', archetype: 'GrassColour', reduction: 'count' }, share: { kind: 'aggregate', archetype: 'Grass', reduction: 'count' }, annual: { kind: 'aggregate', archetype: 'GrassAllYear', reduction: 'count' } },
              ],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Trees', 'GrassColour', 'Grass', 'GrassAllYear']));
  });

  it('asks for the counts and the group Things of a chart counted from the model', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'stackedShares',
              title: 'Strategies',
              classes: [],
              counted: {
                counts: { kind: 'aggregate', archetype: 'ByMonth', reduction: 'count' },
                annual: { kind: 'aggregate', archetype: 'WholeWindow', reduction: 'count' },
                groups: { kind: 'aggregate', archetype: 'Groups', reduction: 'count' },
                orderKey: 'order', labelKey: 'wording', colourKey: 'colour',
              },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['ByMonth', 'WholeWindow', 'Groups']));
  });
});

describe('subscriptionForSpec over a divergingBar widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'divergingBar',
              title: 'Balance',
              up: { label: 'Gain', value: { kind: 'aggregate', archetype: 'Gain', reduction: 'count' }, threshold: { kind: 'aggregate', archetype: 'GainLine', reduction: 'count' } },
              down: { label: 'Loss', value: { kind: 'aggregate', archetype: 'Loss', reduction: 'count' }, threshold: { kind: 'aggregate', archetype: 'LossLine', reduction: 'count' } },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Gain', 'GainLine', 'Loss', 'LossLine']));
  });
});

describe('subscriptionForSpec over a smallMultiples widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'smallMultiples',
              title: 'Months',
              bars: { label: 'Rain', value: { kind: 'aggregate', archetype: 'Rain', reduction: 'count' } },
              line: { label: 'Heat', value: { kind: 'aggregate', archetype: 'Heat', reduction: 'count' } },
              band: { label: 'Comfort', from: { kind: 'aggregate', archetype: 'BandFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'BandTo', reduction: 'count' }, colour: '#0f0' },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Rain', 'Heat', 'BandFrom', 'BandTo']));
  });
});

describe('a verdict that offers levers', () => {
  function verdictWidget(levers: boolean): DashboardSpecification {
    return specificationDrawing({
      type: 'verdict',
      title: 'Balances',
      rows: [{
        label: 'Balance',
        verdicts: {
          kind: 'verdict',
          thing: 'Study',
          states: [{ state: 'Short', reads: 'short', ...(levers ? { levers: { raise: 'More {term}', lower: 'Less {term}' } } : {}) }],
        },
      }],
    });
  }

  // The names come through the role that binds their archetype, with the role Thing and its binding so the
  // page can tell that archetype from the others it loaded, and the binding followed last of all.
  it('asks for the names a model declares for its inputs, and the archetypes they name', () => {
    const selector = subscriptionForSpecification(verdictWidget(true), null);

    expect(selector.boundTypes).toEqual([PAGE_ROLE_ID, PROPERTY_NAME_ROLE]);
    expect(selector.ids).toContain(PROPERTY_NAME_ROLE);
    expect(selector.traverse?.at(-2)).toEqual({ predicate: NAMES_PROPERTY_OF_PREDICATE, direction: 'outgoing', depth: 1 });
    expect(selector.traverse?.at(-1)).toEqual({ predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 });
    expect(selector.names).toContain(NAMES_PROPERTY_OF_PREDICATE);
    expect(selector.names).toContain(BINDS_PREDICATE_NAME);
  });

  it('asks for no names when no verdict offers a lever', () => {
    const selector = subscriptionForSpecification(verdictWidget(false), null);

    expect(selector.boundTypes).toEqual([PAGE_ROLE_ID]);
    expect(selector.ids ?? []).not.toContain(PROPERTY_NAME_ROLE);
    expect(selector.names).not.toContain(NAMES_PROPERTY_OF_PREDICATE);
  });
});

describe('what an application reads beside the page', () => {
  const ROLE_A = 'aaaaaaaa-0000-4000-8000-000000000001';
  const ROLE_B = 'aaaaaaaa-0000-4000-8000-000000000002';

  it('asks for the Things the application names by identifier, and follows what they bind last', () => {
    const selector = subscriptionForSpecification(specificationWith({}), null, [ROLE_A, ROLE_B]);

    expect(selector.ids).toEqual(expect.arrayContaining([ROLE_A, ROLE_B]));
    expect(selector.traverse?.at(-1)).toEqual({ predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 });
    expect(selector.names).toContain(BINDS_PREDICATE_NAME);
  });

  it('asks for nothing beside the page where the application names nothing', () => {
    const selector = subscriptionForSpecification(specificationWith({}), null);

    expect(selector.ids).toEqual(NAVIGATION_AND_SETTINGS.ids);
  });
});

describe('subscriptionForSpec over a lineSeries widget with bands', () => {
  it('asks for each band\'s bounds beside the lines', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'lineSeries',
              title: 'Temperature',
              series: [{ label: 'Daily high', value: { kind: 'aggregate', archetype: 'DailyHigh', reduction: 'count' } }],
              bands: [
                { label: 'Comfortable', from: { kind: 'aggregate', archetype: 'BandFrom', reduction: 'count' }, to: { kind: 'aggregate', archetype: 'BandTo', reduction: 'count' }, colour: '#0f0' },
                { label: 'Above the limit', from: { kind: 'aggregate', archetype: 'LimitFrom', reduction: 'count' }, colour: '#f00' },
              ],
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['DailyHigh', 'BandFrom', 'BandTo', 'LimitFrom']));
  });
});

describe('subscriptionForSpec over a bulletin\'s overlay map and its pages\' tags', () => {
  const counted = (archetype: string): Binding => ({ kind: 'aggregate', archetype, reduction: 'count' });

  it('asks for every binding the backdrop holds and every figure a page\'s tag reads', () => {
    const selector = subscriptionForSpecification(
      {
        title: 'Analysis',
        sections: [{
          layout: 'bulletin',
          backdrop: {
            type: 'overlayMap',
            outline: counted('Outline'),
            classTint: { value: counted('Tinted'), classes: [{ label: 'high', colour: '#f00', from: counted('HighFrom') }] },
            bearingLines: {
              speed: counted('Speed'),
              bearing: { rows: { kind: 'thingList', archetype: 'BearingRow' }, monthKey: 'month', bearingKey: 'degrees', wordingKey: 'wording' },
              straightAt: 30,
            },
            leaningDrops: { value: counted('Dropped'), fullLeanAt: 25 },
            arcDisc: { value: counted('Disc') },
            monthWords: { rows: { kind: 'thingList', archetype: 'MonthWord' }, orderKey: 'order', wordingKey: 'wording' },
          },
          widgets: [{
            type: 'columns',
            value: counted('Columns'),
            overlayTag: [{ wordingKey: '{amount}', figures: [{ key: 'amount', value: counted('Tagged') }] }],
          }],
        }],
      },
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(
      ['Outline', 'Tinted', 'HighFrom', 'Speed', 'BearingRow', 'Dropped', 'Disc', 'MonthWord', 'Columns', 'Tagged'],
    ));
  });

  it('asks for the outline alone of a backdrop that tints no class', () => {
    const selector = subscriptionForSpecification(
      {
        title: 'Analysis',
        sections: [{
          layout: 'bulletin',
          backdrop: { type: 'overlayMap', outline: counted('Outline') },
          widgets: [],
        }],
      },
      null,
    );

    expect(selector.types).toEqual(['Outline']);
  });
});

describe('subscriptionForSpec over a columns widget', () => {
  it('asks for the binding the widget holds and the bindings nested in its steps', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'columns',
              title: 'Days above the limit',
              value: {
                kind: 'history', property: 'temperature', calendarYears: 10, minimumDaysPerYear: 365,
                steps: [
                  { fold: 'day', function: 'Max' },
                  { fold: 'year', function: 'CountAbove', threshold: { kind: 'aggregate', archetype: 'Limit', reduction: 'count' } },
                ],
              },
            }),
      null,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['Limit']));
  });
});

describe('a widget written without a part its kind requires', () => {
  const beside: Widget = {
    type: 'table',
    columns: [{ key: 'reference', label: 'Reference' }],
    rows: { kind: 'stateList', state: 'open', archetype: 'Delivery', properties: ['reference'] },
  };
  const asked: Binding = { kind: 'property', thing: '$scope', property: 'asked' };
  const written = (widget: object) => widget as Widget;

  it.each([
    ['funnel', ['stages']],
    ['bullet', ['rows']],
    ['verdict', ['rows']],
    ['working', ['rows']],
    ['exceptionBar', ['buckets']],
    ['lineSeries', ['series']],
    ['stackedShares', ['classes']],
    ['divergingBar', ['up', 'down']],
    ['smallMultiples', ['bars', 'line']],
    ['action', ['writes']],
    ['form', ['fields']],
  ])('asks nothing for a %s written without %j, and still asks for the widget beside it', (type, parts) => {
    const wrong = written({ type, title: 'Wrongly written' });
    let selector: ReturnType<typeof subscriptionForSpecification> | undefined;

    expect(() => { selector = subscriptionForSpecification(specificationWith({ sections: [{ widgets: [beside, wrong] }] }), null); }).not.toThrow();

    expect(selector!.types).toContain('Delivery');
    expect(missingPartsOf(wrong)).toEqual(parts);
    expect(bindingsOf(wrong)).toEqual([]);
  });

  it('asks nothing for a widget holding one of its two required parts', () => {
    const wrong = written({ type: 'divergingBar', up: { label: 'Above', value: asked } });

    expect(missingPartsOf(wrong)).toEqual(['down']);
    expect(() => bindingsOf(wrong)).not.toThrow();
    expect(bindingsOf(wrong)).toEqual([]);
  });

  it('names the choices of an action that writes without any', () => {
    const wrong = written({ type: 'action', rows: asked, writes: { property: 'decision' } });

    expect(missingPartsOf(wrong)).toEqual(['writes.choices']);
    expect(() => bindingsOf(wrong)).not.toThrow();
    expect(bindingsOf(wrong)).toEqual([]);
  });

  it('reads a part written as null as missing', () => {
    const wrong = written({ type: 'lineSeries', series: null });

    expect(missingPartsOf(wrong)).toEqual(['series']);
    expect(() => bindingsOf(wrong)).not.toThrow();
  });

  it('finds no part missing from a widget written whole, and asks for its bindings', () => {
    const whole = written({ type: 'lineSeries', series: [{ label: 'Asked', value: asked }] });

    expect(missingPartsOf(whole)).toEqual([]);
    expect(bindingsOf(whole)).toEqual([asked]);
    expect(missingPartsOf(beside)).toEqual([]);
  });

  it.each([
    [['label', 'detail'], {}],
    [['detail'], { label: { key: 'name' } }],
    [['label'], { detail: [{ key: 'level', label: 'Level' }] }],
    [['detail'], { label: { key: 'name' }, detail: [{ key: 'level', label: 'Level' }, null] }],
  ])('asks nothing for a list with detail missing %j', (parts, held) => {
    const wrong = written({ type: 'listDetail', rows: asked, ...held });

    expect(missingPartsOf(wrong)).toEqual(parts);
    expect(bindingsOf(wrong)).toEqual([]);
  });

  it('asks for the rows of a list with detail written whole', () => {
    const whole = written({ type: 'listDetail', rows: asked, label: { key: 'name' }, detail: [{ key: 'level', label: 'Level' }] });

    expect(missingPartsOf(whole)).toEqual([]);
    expect(bindingsOf(whole)).toEqual([asked]);
  });

  it('asks for each figure of a figures field beside the rows of a list with detail', () => {
    const days: Binding = { kind: 'property', thing: '$scope', property: 'floodDaysPerYear' };
    const level: Binding = { kind: 'property', thing: '$scope', property: 'floodLevelMetres' };
    const whole = written({
      type: 'listDetail', rows: asked, label: { key: 'name' },
      detail: [{ key: 'level', label: 'Level' }, { wording: '{days} days at {level} m', figures: { days, level } }],
    });

    expect(missingPartsOf(whole)).toEqual([]);
    expect(bindingsOf(whole)).toEqual([asked, days, level]);
  });

  it.each([
    ['funnel', 'stages', { type: 'funnel', stages: [null] }],
    ['bullet', 'rows', { type: 'bullet', rows: [null] }],
    ['verdict', 'rows', { type: 'verdict', rows: [null] }],
    ['working', 'rows', { type: 'working', rows: [null] }],
    ['exceptionBar', 'buckets', { type: 'exceptionBar', buckets: [null] }],
    ['lineSeries', 'series', { type: 'lineSeries', series: [{ label: 'Asked', value: asked }, null] }],
    ['stackedShares', 'classes', { type: 'stackedShares', classes: [null] }],
    ['action', 'writes.choices', { type: 'action', rows: asked, writes: { property: 'decision', choices: [null] } }],
    ['form', 'fields', { type: 'form', fields: [undefined] }],
  ])('asks nothing for a %s whose %s hold an empty entry, and still asks for the widget beside it', (_type, part, widget) => {
    const wrong = written(widget);
    let selector: ReturnType<typeof subscriptionForSpecification> | undefined;

    expect(() => { selector = subscriptionForSpecification(specificationWith({ sections: [{ widgets: [beside, wrong] }] }), null); }).not.toThrow();

    expect(selector?.types).toContain('Delivery');
    expect(missingPartsOf(wrong)).toEqual([part]);
    expect(bindingsOf(wrong)).toEqual([]);
  });
});

describe('a topic section carrying a card', () => {
  const widget: Widget = { type: 'kpi', title: 'Rain', value: { kind: 'aggregate', archetype: 'RainGauge', reduction: 'count' } };
  const reading: Binding = { kind: 'related', via: [{ predicate: 'studiedBy', direction: 'in' }], property: 'annualRainfallMillimetres' };
  const detail = {
    wordingKey: 'card.rain.detail',
    figures: [
      { key: 'wettest', value: { kind: 'aggregate', archetype: 'WettestMonth', reduction: 'count' } as Binding },
      { key: 'driest', value: { kind: 'property', thing: 'RainfallAssumptions', property: 'driestMonth' } as Binding, format: 'integer' as const },
    ],
  };
  const tick: Binding = { kind: 'verdict', states: [{ state: 'RainDataFound', reads: 'found' }], via: [{ predicate: 'judgedAbout', direction: 'in' }] };
  const predicatesOf = (selector: ReturnType<typeof subscriptionForSpecification>) => (selector.traverse ?? []).map((rule: TraverseRule) => rule.predicate);

  it('asks for the reading and each detail figure the card binds, beside the section\'s widgets', () => {
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading, format: 'integer', unit: 'mm', detail } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain('studiedBy');
    expect(selector.types).toEqual(expect.arrayContaining(['RainGauge', 'WettestMonth']));
    expect(selector.names).toContain('RainfallAssumptions');
  });

  it('asks for the verdict the card ticks on', () => {
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { tick } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain('judgedAbout');
  });

  it('asks for the verdict the card waits on', () => {
    const waiting: Binding = { kind: 'verdict', states: [{ state: 'RainBeingWorkedOut' }], via: [{ predicate: 'workedOutFor', direction: 'in' }] };
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading, waiting } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain('workedOutFor');
  });

  it('asks for the bindings nested inside a card\'s reading', () => {
    const share: Binding = {
      kind: 'ratio',
      numerator: { kind: 'aggregate', archetype: 'WetDay', reduction: 'count' },
      denominator: { kind: 'aggregate', archetype: 'RecordedDay', reduction: 'count' },
    };

    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading: share } }] }),
      SCOPE_ID,
    );

    expect(selector.types).toEqual(expect.arrayContaining(['WetDay', 'RecordedDay']));
  });

  it('asks nothing more than the widgets of a section with no card', () => {
    const selector = subscriptionForSpecification(specificationWith({ sections: [{ theme: 'Rain', widgets: [widget] }] }), SCOPE_ID);

    expect(selector.types).toEqual(['RainGauge']);
    expect(predicatesOf(selector)).not.toContain('studiedBy');
    expect(predicatesOf(selector)).not.toContain('judgedAbout');
  });

  it.each([
    ['a reading and no detail or tick', { reading }, 'studiedBy'],
    ['a tick and no reading', { tick, detail }, 'judgedAbout'],
    ['a detail whose figures were not written', { reading, detail: { wordingKey: 'card.rain.detail' } }, 'studiedBy'],
    ['a detail holding an empty figure', { reading, detail: { wordingKey: 'card.rain.detail', figures: [null] } }, 'studiedBy'],
  ])('reads a card with %s without an error', (_what, card, predicate) => {
    let selector: ReturnType<typeof subscriptionForSpecification> | undefined;
    const specification = specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: card as never }] });

    expect(() => { selector = subscriptionForSpecification(specification, SCOPE_ID); }).not.toThrow();

    expect(predicatesOf(selector!)).toContain(predicate);
  });
});

describe('a page naming where its figures come from', () => {
  const COVERAGE_ROLE = 'bbbbbbbb-0000-4000-8000-000000000001';
  const SOURCE_ROLE = 'bbbbbbbb-0000-4000-8000-000000000002';
  const VARIABLE_ROLE = 'bbbbbbbb-0000-4000-8000-000000000003';
  const LICENCE_ROLE = 'bbbbbbbb-0000-4000-8000-000000000004';
  const sources = {
    coverage: COVERAGE_ROLE,
    source: SOURCE_ROLE,
    variable: VARIABLE_ROLE,
    licence: LICENCE_ROLE,
    resolvedAt: 'resolvedAt',
    name: 'wording',
    propertyName: 'propertyName',
    credit: 'creditLine',
  };
  const walking = specificationDrawing({
    type: 'kpi',
    title: 'Springs',
    value: { kind: 'related', via: [{ predicate: 'feeds', direction: 'in' }] },
  });

  it("asks for the subject's coverages, their sources, what those provide and their licences, each step by its role, after the walks and before the bindings", () => {
    const selector = subscriptionForSpecification({ ...walking, sources }, SCOPE_ID);

    expect(selector.ids).toEqual(expect.arrayContaining([COVERAGE_ROLE, SOURCE_ROLE, VARIABLE_ROLE, LICENCE_ROLE]));
    expect(selector.traverse).toEqual([
      { predicate: 'feeds', direction: 'incoming', depth: 1 },
      { predicateRole: COVERAGE_ROLE, direction: 'incoming', depth: 1 },
      { predicateRole: SOURCE_ROLE, direction: 'outgoing', depth: 1 },
      { predicateRole: VARIABLE_ROLE, direction: 'outgoing', depth: 1 },
      { predicateRole: LICENCE_ROLE, direction: 'outgoing', depth: 1 },
      { predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 },
    ]);
    expect(selector.names).toEqual(['is', 'binds', 'feeds']);
  });

  it('asks for nothing more where the page writes no sources part', () => {
    const selector = subscriptionForSpecification(walking, SCOPE_ID);

    expect(selector.ids).toEqual([...NAVIGATION_AND_SETTINGS.ids!, SCOPE_ID]);
    expect(selector.traverse?.some((rule) => rule.predicateRole !== undefined)).toBe(false);
  });
});

describe('a month strip and the figures a widget words', () => {
  const line = (property: string): Binding => ({ kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], property });
  const monthly = (property: string): Binding => ({
    kind: 'history', property, calendarYears: 10,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
  });
  const prevailing: Binding = { kind: 'thingList', archetype: 'MonthlyPrevailingWind' };
  const months: Binding = { kind: 'thingList', archetype: 'MonthOfTheYear' };
  const climate: Binding = { kind: 'verdict', states: [{ state: 'HotClimate' }] };

  const strip: Widget = {
    type: 'monthStrip',
    value: monthly('temperatureCelsius'),
    low: monthly('dewPointCelsius'),
    note: { value: monthly('precipitationMillimetres') },
    bearing: { rows: prevailing, monthKey: 'month', bearingKey: 'degrees' },
    monthWords: { rows: months, orderKey: 'order', wordingKey: 'wording' },
    classes: [{ label: 'warm', from: line('warmAfternoonCelsius'), to: line('hotAfternoonCelsius'), colour: '#dcc8a3' }],
    figures: [
      { key: 'climate', value: climate },
      { key: 'hotMonths', months: { atOrAbove: line('veryHotAfternoonCelsius') } },
      { key: 'pleasantMonths', months: { below: line('pleasantAfternoonCelsius') } },
    ],
  };

  it('asks for each figure the strip draws, its class bounds, its arrows, its month words and every figure its words name', () => {
    expect(bindingsOf(strip)).toEqual(expect.arrayContaining([
      monthly('temperatureCelsius'), monthly('dewPointCelsius'), monthly('precipitationMillimetres'),
      prevailing, months,
      line('warmAfternoonCelsius'), line('hotAfternoonCelsius'),
      climate, line('veryHotAfternoonCelsius'), line('pleasantAfternoonCelsius'),
    ]));
  });

  it('asks for the figure of a month strip that declares no classes', () => {
    const unclassed: Widget = { type: 'monthStrip', value: monthly('temperatureCelsius') };

    expect(bindingsOf(unclassed)).toEqual(expect.arrayContaining([monthly('temperatureCelsius')]));
  });

  it('asks for the figures any widget words, beside the figure it draws', () => {
    const drawn: Binding = { kind: 'property', thing: '$scope', property: 'rainfallMillimetresPerYear' };
    const headline: Widget = { type: 'kpi', title: 'Rain', value: drawn, figures: [{ key: 'rain', value: climate }] };

    expect(bindingsOf(headline)).toEqual(expect.arrayContaining([drawn, climate]));
  });

  it('asks nothing for a month strip written without its value', () => {
    const wrong = { type: 'monthStrip', title: 'Wrongly written' } as unknown as Widget;

    expect(missingPartsOf(wrong)).toEqual(['value']);
    expect(bindingsOf(wrong)).toEqual([]);
  });

  it('asks for each widget of a bulletin section as for any section', () => {
    const selector = subscriptionForSpecification(specificationWith({
      sections: [{ layout: 'bulletin', widgets: [{ type: 'columns', value: { kind: 'thingList', archetype: 'Delivery' } }] }],
    }), null);

    expect(selector.types).toContain('Delivery');
  });
});

describe('the bindings each kind of widget holds', () => {
  const reading = (property: string): Binding => ({ kind: 'property', thing: '$scope', property });
  const [first, second, third] = [reading('first'), reading('second'), reading('third')];
  const written = (widget: object) => widget as Widget;
  const seven = (prefix: string) => Object.fromEntries(
    ['recordedHigh', 'designHigh', 'averageHigh', 'mean', 'averageLow', 'designLow', 'recordedLow']
      .map((part) => [part, reading(`${prefix}.${part}`)]),
  );
  const five = (prefix: string) => Object.fromEntries(
    ['whiskerLow', 'boxLow', 'median', 'boxHigh', 'whiskerHigh'].map((part) => [part, reading(`${prefix}.${part}`)]),
  );

  it.each([
    ['funnel', { stages: [{ count: first, drill: second }, { count: third }] }, [first, second, third]],
    ['bullet', { rows: [{ value: first }, { value: second }] }, [first, second]],
    ['table', { rows: first }, [first]],
    ['gantt', { rows: first }, [first]],
    ['leaderboard', { entities: first }, [first]],
    ['verdict', { rows: [{ verdicts: first }, { verdicts: second }] }, [first, second]],
    ['working', { rows: [{ value: first, working: second }] }, [first, second]],
    ['exceptionBar', { buckets: [{ value: first }, { value: second }] }, [first, second]],
    ['densityGrid', { cells: first, coverage: second, outlines: [{ shape: third }] }, [first, second, third]],
    ['densityGrid', { cells: first, coverage: second }, [first, second]],
    ['gridMap', { grid: first, outline: second }, [first, second]],
    ['heatmap', { value: first }, [first]],
  ])('asks for what a %s draws', (type, parts, bindings) => {
    expect(bindingsOf(written({ type, ...parts }))).toEqual(bindings);
  });

  it('asks for the year of a range bar drawing no months and no bands', () => {
    expect(bindingsOf(written({ type: 'rangeBar', annual: seven('year') }))).toEqual(Object.values(seven('year')));
  });

  it('asks for the months of a box plot drawing no year and no bands', () => {
    expect(bindingsOf(written({ type: 'boxPlot', months: five('month') }))).toEqual(Object.values(five('month')));
  });

  it('asks nothing for a kind of widget this build does not know, and still asks for the widget beside it', () => {
    const unknown = written({ type: 'somethingNew', value: first });
    const beside = written({ type: 'table', rows: { kind: 'thingList', archetype: 'Reservoir' } });

    expect(bindingsOf(unknown)).toEqual([]);
    expect(subscriptionForSpecification(specificationWith({ sections: [{ widgets: [unknown, beside] }] }), null).types)
      .toEqual(['Reservoir']);
  });

  it('reads a computed column written without its value, or no columns at all, as asking nothing more', () => {
    const unwritten = { kind: 'thingList', archetype: 'Site', computed: [null] };
    const none = { kind: 'thingList', archetype: 'Site', computed: undefined };

    expect(bindingsOf(written({ type: 'table', rows: unwritten }))).toEqual([unwritten]);
    expect(bindingsOf(written({ type: 'table', rows: none }))).toEqual([none]);
  });
});

describe('what a page selection walks and reads', () => {
  it('walks nothing for an origin that reads its value from the Thing it names', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi',
        title: 'Rainfall',
        value: { kind: 'property', thing: 'Weather station', property: 'rainfallMillimetres' },
        origin: { kind: 'origin', property: 'rainfallMillimetres', thing: 'Weather station', reads: { stated: 'from {source}' } },
      }),
      null,
    );

    expect(selector.traverse).toEqual([{ predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 }]);
    expect(selector.names).toContain('Weather station');
  });

  it('follows a scope predicate once however many bindings narrow by it', () => {
    const scope = { viaPredicate: 'contains' };
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'Reservoirs', value: { kind: 'aggregate', archetype: 'Reservoir', reduction: 'count', scope } },
            { type: 'kpi', title: 'Springs', value: { kind: 'aggregate', archetype: 'Spring', reduction: 'count', scope } },
          ],
        }],
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.filter((rule: TraverseRule) => rule.predicate === 'contains')).toHaveLength(1);
  });

  it('asks for no type for a state list that names none', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'table', columns: [], rows: { kind: 'stateList', state: 'open' } }),
      null,
    );

    expect(selector.types).toEqual([]);
  });
});
