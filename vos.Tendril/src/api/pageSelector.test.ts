import { describe, it, expect } from 'vitest';
import {
  NAVIGATION_AND_SETTINGS, bindingsOf, missingPartsOf, selectionReadOnce, slotsDrawnInAChat, slotsOf, subscriptionForSpecification, type TraverseRule,
} from './pageSelector';
import type { Binding, DashboardSpecification, Widget } from '../types/dashboard';
import { NAMES_PROPERTY_OF_PREDICATE, PROPERTY_NAME_ROLE } from './propertyNames';
import { BINDS_PREDICATE_NAME, DISPLAY_SETTINGS_ROLE_ID, PAGE_ROLE_ID, PREDICATE_ROLE_ID } from './platformRoles';
import {
  ADJUSTABLE_BY_ROLE, FALLS_BACK_TO_ROLE, HIGHEST_HELD_BY_ROLE, MEASURED_IN_ROLE, NUMBER_WITHOUT_UNIT_ROLE, RESTS_ON_ROLE, SOURCE_STATUS_ROLE,
  SUBMITTER_ROLE, UNSOURCED_ROLE, YES_OR_NO_ROLE,
} from './studyInputs';

const SCOPE_ID = '11111111-2222-3333-4444-555555555555';

/** An identifier spelled from a word, so a test still shows which kind or relationship type it names. */
function identifierOf(word: string): string {
  const hex = [...word].map((letter) => letter.charCodeAt(0).toString(16).padStart(2, '0')).join('').padEnd(32, '0').slice(0, 32);
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

function specificationWith(over: Partial<DashboardSpecification>): DashboardSpecification {
  return { title: 'Ops', sections: [], ...over };
}

/** A specification whose one widget carries the binding under test. */
function specificationDrawing(value: DashboardSpecification['sections'][number]['widgets'][number]): DashboardSpecification {
  return specificationWith({ sections: [{ widgets: [value] }] });
}

describe('slotsDrawnInAChat', () => {
  const outline: Binding = { kind: 'value', property: 'boundary' };
  const places: Binding = { kind: 'thingList', archetype: identifierOf('spring') };
  const flow: Binding = { kind: 'property', thing: SCOPE_ID, property: 'flow' };
  const placesMap: Widget = {
    type: 'placesMap', title: 'Springs', outline,
    places: [{ label: 'Spring', colour: '#2563eb', rows: places, latitudeKey: 'latitude', longitudeKey: 'longitude' }],
    figures: [{ key: 'flow', value: flow }],
  };

  it('keeps of a widget shown only in the console what its words are made from', () => {
    expect(slotsOf(placesMap)).toEqual([outline, places, flow]);
    expect(slotsDrawnInAChat(placesMap)).toEqual([flow]);
  });

  it('keeps every slot of a widget a chat draws', () => {
    const card: Widget = { type: 'kpi', title: 'Flow', value: flow };

    expect(slotsDrawnInAChat(card)).toEqual(slotsOf(card));
  });
});

describe('selectionReadOnce', () => {
  const site = identifierOf('Site');
  const reservoir = identifierOf('Reservoir');
  const comparingSites = (...values: Binding[]) => specificationWith({
    compare: { label: 'site', archetype: site },
    sections: [{ widgets: values.map((value): Widget => ({ type: 'kpi', title: 'Figure', value })) }],
  });
  const elevation: Binding = { kind: 'property', thing: '$scope', property: 'elevationMetres' };

  it('names each Thing asked for and leaves out the other Things the page compares', () => {
    const selector = selectionReadOnce(comparingSites(elevation), [SCOPE_ID]);

    expect(selector.ids).toContain(SCOPE_ID);
    expect(selector.typeIds).toEqual([]);
  });

  it('asks for every Thing the page compares where it is read for no one of them, alone or beside a named one', () => {
    for (const scopes of [[], [null], [null, SCOPE_ID]]) expect(selectionReadOnce(comparingSites(elevation), scopes).typeIds).toEqual([site]);
  });

  it('keeps the Things compared where a widget lists them beside the one asked for', () => {
    const listed: Binding = { kind: 'compareEntities', properties: ['elevationMetres'] };

    expect(selectionReadOnce(comparingSites(listed), [SCOPE_ID]).typeIds).toEqual([site]);
  });

  it('keeps a type drawn whole and leaves out one narrowed to the Thing asked for', () => {
    const every: Binding = { kind: 'aggregate', archetype: reservoir, reduction: 'count' };
    const ofTheSite: Binding = { ...every, archetype: identifierOf('Spring'), scope: { viaPredicate: identifierOf('has') } };

    expect(selectionReadOnce(comparingSites(every, ofTheSite), [SCOPE_ID]).typeIds).toEqual([reservoir]);
  });

  it('asks for nothing to be kept up to date', () => {
    expect(selectionReadOnce(comparingSites(elevation), [SCOPE_ID])).toMatchObject({ includeLaterMatches: false, includeObservations: false });
  });
});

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
    expect(NAVIGATION_AND_SETTINGS.typeIds).toBeUndefined();

    const selector = subscriptionForSpecification(specificationWith({}), null);
    expect(selector.typeIds).not.toEqual(expect.arrayContaining(['Dashboard']));
    expect(selector.typeIds).not.toEqual(expect.arrayContaining(['GUI_Settings']));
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
    const selector = subscriptionForSpecification(specificationWith({ compare: { label: 'site', archetype: identifierOf('Site') } }), null);

    expect(selector.typeIds).toContain(identifierOf('Site'));
  });

  it('names the selected entity as an identifier', () => {
    const selector = subscriptionForSpecification(specificationWith({ compare: { label: 'site', archetype: identifierOf('Site') } }), SCOPE_ID);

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
            { type: 'kpi', title: 'open', value: { kind: 'stateCount', state: 'open', archetype: identifierOf('Delivery') } },
            {
              type: 'kpi',
              title: 'flow',
              value: {
                kind: 'timeseries',
                archetype: identifierOf('Reading'),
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

    expect(selector.typeIds).not.toContain(identifierOf('Delivery'));
    expect(selector.typeIds).not.toContain(identifierOf('Reading'));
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
          archetype: identifierOf('Delivery'),
          properties: ['reference'],
          computed: [{ key: 'via', value: { kind: 'related', via: [{ predicate: identifierOf('references') }] } }],
        },
      }),
      null,
    );

    expect(selector.typeIds).toContain(identifierOf('Delivery'));
  });

  it('asks for the type a roster draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'table', columns: [], rows: { kind: 'thingList', archetype: identifierOf('Parcel') } }),
      null,
    );

    expect(selector.typeIds).toContain(identifierOf('Parcel'));
  });

  it('asks for the rows a writing widget lists and the rosters its fields are chosen from', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'thingList', archetype: identifierOf('Spring') },
        asks: [{ key: 'reader', label: 'Reader', kind: 'choice', options: { kind: 'thingList', archetype: identifierOf('Person') } }],
        writes: { via: 'readings', choices: [{ label: 'Assign', act: 'assign' }] },
      }),
      null,
    );
    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Spring'), identifierOf('Person')]));

    const form = subscriptionForSpecification(
      specificationDrawing({
        type: 'form',
        fields: [{ key: 'catchment', label: 'Catchment', kind: 'multichoice', options: { kind: 'thingList', archetype: identifierOf('Catchment') } }],
        submit: 'Book',
        writes: { via: 'readings', act: 'book', archetype: identifierOf('Reading') },
      }),
      null,
    );
    expect(form.typeIds).toContain(identifierOf('Catchment'));
  });

  it('asks for the choices the model offers, the rows already decided, a choice\'s own roster and the predicate a press relates along', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'stateList', state: 'sampled', archetype: identifierOf('Spring') },
        writes: {
          choicesFrom: { from: { kind: 'thingList', archetype: identifierOf('Verdict') }, predicate: identifierOf('judgedAs') },
          choices: [{ label: 'Close', via: '/api/springs/close', asks: [{ key: 'by', label: 'By', kind: 'choice', options: { kind: 'thingList', archetype: identifierOf('Person') } }] }],
        },
        decided: { rows: { kind: 'thingList', archetype: identifierOf('Catchment') }, decision: 'verdict' },
      }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Verdict'), identifierOf('Person'), identifierOf('Catchment')]));
    expect(selector.ids).toContain(identifierOf('judgedAs'));
  });

  it('asks for the predicates a promotion follows where an action list shows what changed since one', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'stateList', state: 'sampled', archetype: identifierOf('Spring') },
        writes: { choices: [] },
        changesSincePromotion: { follows: { kind: 'thingList', archetype: identifierOf('FollowedPredicate') } },
      }),
      null,
    );

    expect(selector.typeIds).toContain(identifierOf('FollowedPredicate'));
  });

  it('follows the predicate a choice reaches its states along, one hop', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'stateList', state: 'sampled', archetype: identifierOf('Spring') },
        writes: {
          choicesFrom: { from: { kind: 'thingList', archetype: identifierOf('Verdict') }, predicate: identifierOf('judgedAs'), offeredIn: identifierOf('offeredIn') },
          choices: [],
        },
      }),
      null,
    );

    expect(selector.traverse).toContainEqual({ predicate: identifierOf('offeredIn'), direction: 'outgoing', depth: 1 });
    expect(selector.ids).toContain(identifierOf('offeredIn'));
  });

  it('asks for the Thing a listed choice names only where a press sends it by name', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'action',
        rows: { kind: 'thingList', archetype: identifierOf('Spring') },
        writes: { via: 'verdicts', choices: [{ label: 'Potable', target: identifierOf('Potable') }, { label: 'Close', act: 'close' }, { label: 'Promote', target: identifierOf('Promoted'), via: '/api/model/promote' }] },
      }),
      null,
    );

    expect(selector.ids).toContain(identifierOf('Potable'));
    expect(selector.ids).not.toContain(identifierOf('Promoted'));
  });

  // A binding narrowed to the selected entity reaches its rows along that entity's relationships, so asking
  // for its type as well would pull in every other entity's rows for a page showing one.
  it('leaves out a scoped binding\'s type once an entity is selected, and follows its edge instead', () => {
    const scoped = specificationDrawing({
      type: 'table',
      columns: [],
      rows: { kind: 'thingList', archetype: identifierOf('Parcel'), scope: { viaPredicate: identifierOf('has') } },
    });

    expect(subscriptionForSpecification(scoped, SCOPE_ID).typeIds).not.toContain(identifierOf('Parcel'));
    expect(subscriptionForSpecification(scoped, SCOPE_ID).traverse)
      .toContainEqual({ predicate: identifierOf('has'), direction: 'outgoing', depth: expect.any(Number) });
  });

  it('leaves out a walked list\'s type once an entity is selected, and follows each step of its walk one hop', () => {
    const walked = specificationDrawing({
      type: 'table',
      columns: [],
      rows: { kind: 'thingList', archetype: identifierOf('Parcel'), via: [{ predicate: identifierOf('studies'), direction: 'in' }, { predicate: identifierOf('has') }] },
    });

    const selector = subscriptionForSpecification(walked, SCOPE_ID);
    expect(selector.typeIds).not.toContain(identifierOf('Parcel'));
    expect(selector.traverse).toEqual(expect.arrayContaining([
      { predicate: identifierOf('studies'), direction: 'incoming', depth: 1 },
      { predicate: identifierOf('has'), direction: 'outgoing', depth: 1 },
    ]));
    expect(subscriptionForSpecification(walked, null).typeIds).toContain(identifierOf('Parcel'));
  });

  it('follows the walk of a column only after the walk that reaches the rows it is worked out for', () => {
    const springsWithTheirCatchment = specificationDrawing({
      type: 'table',
      columns: [],
      rows: {
        kind: 'thingList',
        archetype: identifierOf('Spring'),
        via: [{ predicate: identifierOf('studies'), direction: 'in' }, { predicate: identifierOf('has') }],
        computed: [
          { key: 'catchment', value: { kind: 'related', via: [{ predicate: identifierOf('drains') }], property: 'name' } },
          {
            key: 'share',
            value: {
              kind: 'ratio',
              numerator: { kind: 'property', thing: SCOPE_ID, property: 'flow' },
              denominator: { kind: 'related', via: [{ predicate: identifierOf('feeds') }], property: 'flow' },
            },
          },
        ],
      },
    });

    expect(subscriptionForSpecification(springsWithTheirCatchment, SCOPE_ID).traverse!.map((rule) => rule.predicate))
      .toEqual([...['studies', 'has', 'drains', 'feeds'].map(identifierOf), BINDS_PREDICATE_NAME]);
  });

  it('follows the walk to the Things a list\'s detail lists only after the walk that reaches the list\'s rows', () => {
    const springsWithTheirKeepers = specificationDrawing({
      type: 'listDetail',
      rows: { kind: 'thingList', archetype: identifierOf('Spring'), via: [{ predicate: identifierOf('studies'), direction: 'in' }, { predicate: identifierOf('has') }] },
      label: { key: 'name' },
      detail: [{ rows: { kind: 'thingList', archetype: identifierOf('Keeper'), via: [{ predicate: identifierOf('keptBy') }] }, nameKey: 'name', lines: [] }],
    });

    expect(subscriptionForSpecification(springsWithTheirKeepers, SCOPE_ID).traverse!.map((rule) => rule.predicate))
      .toEqual([...['studies', 'has', 'keptBy'].map(identifierOf), BINDS_PREDICATE_NAME]);
  });

  it('follows the walk of a column that names its own Thing from that Thing', () => {
    const springsBesideOneReservoir = specificationDrawing({
      type: 'table',
      columns: [],
      rows: {
        kind: 'thingList',
        archetype: identifierOf('Spring'),
        via: [{ predicate: identifierOf('has') }],
        computed: [{ key: 'reservoir', value: { kind: 'related', thing: identifierOf('reservoir'), via: [{ predicate: identifierOf('feeds') }] } }],
      },
    });

    expect(subscriptionForSpecification(springsBesideOneReservoir, SCOPE_ID).traverse!.map((rule) => rule.predicate))
      .toEqual([...['has', 'feeds'].map(identifierOf), BINDS_PREDICATE_NAME]);
  });

  // With no entity selected the binding does run over every member of the type, so the page holds
  // them all — the same answer the resolver gives.
  it('asks for a scoped binding\'s type while every entity is being shown', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'table',
        columns: [],
        rows: { kind: 'thingList', archetype: identifierOf('Parcel'), scope: { viaPredicate: identifierOf('has') } },
      }),
      null,
    );

    expect(selector.typeIds).toContain(identifierOf('Parcel'));
  });

  // A scope walk is transitive: the entity relates to Things that in turn relate to the rows.
  it('follows a scope predicate as far as it reaches, and a binding\'s step one hop', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'a', value: { kind: 'aggregate', archetype: identifierOf('Parcel'), reduction: 'count', scope: { viaPredicate: identifierOf('contains') } } },
            { type: 'kpi', title: 'b', value: { kind: 'related', via: [{ predicate: identifierOf('studies'), direction: 'in' }] } },
          ],
        }],
      }),
      SCOPE_ID,
    );

    const contains = selector.traverse!.find((rule: TraverseRule) => rule.predicate === identifierOf('contains'))!;
    const studies = selector.traverse!.find((rule: TraverseRule) => rule.predicate === identifierOf('studies'))!;
    expect(contains.depth).toBeGreaterThan(1);
    expect(studies).toEqual({ predicate: identifierOf('studies'), direction: 'incoming', depth: 1 });
  });

  // The platform applies each rule to everything selected before it, and applies it once. A walk of
  // two steps is only reproduced if its first relationship is asked for before its second.
  it('asks for a walk\'s edges in the order the walk takes them', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'verdict',
        rows: [{
          label: 'Water',
          verdicts: { kind: 'verdict', states: [], via: [{ predicate: identifierOf('studies'), direction: 'in' }, { predicate: identifierOf('has') }] },
        }],
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed.indexOf(identifierOf('studies'))).toBeLessThan(followed.indexOf(identifierOf('has')));
  });

  // A tile saying where its figure came from is useless if the Thing that says so was
  // never sent. The line then drops the source it names, which reads exactly like a figure whose
  // source nobody recorded — the one reading the origin vocabulary exists to refuse.
  it('follows an origin binding to the Thing holding the value and on to what says so', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'kpi',
        title: 'Drawn area',
        value: { kind: 'related', via: [{ predicate: identifierOf('has'), archetype: identifierOf('Parcel') }], property: 'measuredAreaHectares' },
        origin: {
          kind: 'origin',
          property: 'measuredAreaHectares',
          reads: { stated: 'from a boundary {source}' },
          via: [{ predicate: identifierOf('has'), archetype: identifierOf('Parcel') }],
          source: { via: [{ predicate: identifierOf('obtainedBy') }] },
        },
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain(identifierOf('obtainedBy'));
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
          via: [{ predicate: identifierOf('studies'), direction: 'in' }],
          source: { via: [{ predicate: identifierOf('has') }], resolvedAt: 'lastResolvedAt' },
        },
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed.indexOf(identifierOf('studies'))).toBeLessThan(followed.indexOf(identifierOf('has')));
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
          source: { via: [{ predicate: identifierOf('has'), archetype: identifierOf('DataSource') }], resolvedAt: 'lastResolvedAt' },
        },
      }),
      SCOPE_ID,
    );

    // The relationship is what brings the sources in; the step's archetype narrows what it reached, the way
    // it does for every other walking binding, so it is not asked for as a type of its own.
    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain(identifierOf('has'));
  });

  // A detail window walks the same way a binding does, and it opens on a row of a page that has
  // already narrowed — so what it reaches has to be in the page's own set.
  it('follows the edges a detail card walks, root first', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        detail: { relations: [{ predicate: identifierOf('has'), relations: [{ predicate: identifierOf('categorizedAs') }] }] },
      }),
      SCOPE_ID,
    );

    const followed = selector.traverse!.map((rule: TraverseRule) => rule.predicate);
    expect(followed).toEqual([identifierOf('has'), identifierOf('categorizedAs'), BINDS_PREDICATE_NAME]);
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
                numerator: { kind: 'aggregate', archetype: identifierOf('Harvest'), reduction: 'sum', property: 'volume' },
                denominator: { kind: 'aggregate', archetype: identifierOf('Parcel'), reduction: 'count' },
              },
            },
            {
              type: 'table',
              columns: [],
              rows: {
                kind: 'thingList',
                archetype: identifierOf('Site'),
                computed: [{ key: 'reach', value: { kind: 'related', via: [{ predicate: identifierOf('supplies') }] } }],
              },
            },
          ],
        }],
      }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Harvest'), identifierOf('Parcel'), identifierOf('Site')]));
    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain(identifierOf('supplies'));
  });

  it('asks for a Thing a page refers to by identifier, and for nothing a page refers to by name', () => {
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'a', value: { kind: 'property', thing: identifierOf('Reservoir'), property: 'volume' } },
            { type: 'kpi', title: 'b', value: { kind: 'property', thing: SCOPE_ID, property: 'volume' } },
            { type: 'kpi', title: 'c', value: { kind: 'property', thing: '$scope', property: 'volume' } },
            { type: 'kpi', title: 'd', value: { kind: 'property', thing: 'Basin', property: 'volume' } },
          ],
        }],
      }),
      null,
    );

    expect(selector.ids).toEqual([...NAVIGATION_AND_SETTINGS.ids!, identifierOf('Reservoir'), SCOPE_ID]);
    expect(selector.names).toEqual(NAVIGATION_AND_SETTINGS.names);
  });
});

// A tile reading the newest point of a series holds that series as a nested binding, so what the
// series narrows by is only reachable through it.
describe('a tile reading the newest point of a series', () => {
  const series = {
    kind: 'timeseries',
    archetype: identifierOf('Reading'),
    happenedAt: 'happenedAt',
    reduction: 'sum',
    property: 'volume',
    bucketSeconds: 900,
    buckets: 32,
    bucketsPerPoint: 4,
    scope: { viaPredicate: identifierOf('contains'), direction: 'out' as const },
  } as const;

  it('follows the edge its nested series narrows by', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'kpi', title: 'flow', value: { kind: 'latest', series } }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain(identifierOf('contains'));
  });

  // The platform answers the reduction, so the members would arrive only to be reduced again and
  // thrown away — the same reason the series itself is left out.
  it('leaves out the type its nested series reduces', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'kpi', title: 'flow', value: { kind: 'latest', series } }),
      null,
    );

    expect(selector.typeIds).not.toContain(identifierOf('Reading'));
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
            threshold: { kind: 'related', via: [{ predicate: identifierOf('studies'), direction: 'in' }], property: 'coolingSetpointCelsius' },
          }],
        },
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.map((rule: TraverseRule) => rule.predicate)).toContain(identifierOf('studies'));
  });

  it('names the class Thing a stacked share colours by', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'stackedShares', title: 'stress',
        classes: [{
          label: 'no stress',
          colour: { kind: 'property', thing: identifierOf('No thermal stress'), property: 'colour' },
          share: { kind: 'history', property: 'apparentTemperatureCelsius', windowSeconds: 31536000, steps: [{ fold: 'monthOfYear', function: 'ShareWithin', from: 9, to: 26 }] },
        }],
      }),
      SCOPE_ID,
    );

    expect(selector.ids).toContain(identifierOf('No thermal stress'));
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
                recordedHigh: { kind: 'aggregate', archetype: identifierOf('RecordedHigh'), reduction: 'count' }, designHigh: { kind: 'aggregate', archetype: identifierOf('DesignHigh'), reduction: 'count' },
                averageHigh: { kind: 'aggregate', archetype: identifierOf('AverageHigh'), reduction: 'count' }, mean: { kind: 'aggregate', archetype: identifierOf('Mean'), reduction: 'count' },
                averageLow: { kind: 'aggregate', archetype: identifierOf('AverageLow'), reduction: 'count' }, designLow: { kind: 'aggregate', archetype: identifierOf('DesignLow'), reduction: 'count' },
                recordedLow: { kind: 'aggregate', archetype: identifierOf('RecordedLow'), reduction: 'count' },
              },
              bands: [{ label: 'Comfort', from: { kind: 'aggregate', archetype: identifierOf('BandFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('BandTo'), reduction: 'count' }, colour: '#0f0' }],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('RecordedHigh'), identifierOf('DesignHigh'), identifierOf('AverageHigh'), identifierOf('Mean'), identifierOf('AverageLow'), identifierOf('DesignLow'), identifierOf('RecordedLow'), identifierOf('BandFrom'), identifierOf('BandTo')]));
  });
});

describe('subscriptionForSpec over a boxPlot widget', () => {
  it('asks for every binding the widget holds', () => {
    const part = (kind: string) => ({ kind: 'aggregate', archetype: identifierOf(kind), reduction: 'count' }) as const;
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

    expect(selector.typeIds).toEqual(expect.arrayContaining([
      'Low', 'BoxLow', 'Median', 'BoxHigh', 'High', 'YearLow', 'YearBoxLow', 'YearMedian', 'YearBoxHigh', 'YearHigh', 'DangerFrom', 'DangerTo',
    ].map(identifierOf)));
  });
});

describe('subscriptionForSpec over a polarShares widget', () => {
  it('asks for the counts and the cells it draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'polarShares',
              title: 'Rose',
              counts: { kind: 'aggregate', archetype: identifierOf('Counted'), reduction: 'count' },
              cells: { kind: 'aggregate', archetype: identifierOf('Cells'), reduction: 'count' },
              bearingKey: 'centreDegrees', classOrderKey: 'order', classLabelKey: 'name', classColourKey: 'colour',
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Counted'), identifierOf('Cells')]));
  });
});

describe('subscriptionForSpec over a pie widget', () => {
  it('asks for the parts it draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'pie',
        rows: { kind: 'aggregate', archetype: identifierOf('Parts'), reduction: 'count' },
        shareKey: 'percent', labelKey: 'name', colourKey: 'colour',
      }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Parts')]));
  });
});

describe('subscriptionForSpec over a checkList widget', () => {
  it('asks for the items it lists', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'checkList', rows: { kind: 'thingList', archetype: identifierOf('Items') },
        property: 'chosen', inForceKey: 'included', labelKey: 'name', groupKey: 'group', groups: [],
      }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Items')]));
  });
});

describe('subscriptionForSpec over a criteriaList widget', () => {
  it('asks for the criteria, for what answers each, and for the Thing they judge', () => {
    const answers: Binding = {
      kind: 'thingList', archetype: identifierOf('Answers'), via: [{ predicate: identifierOf('answersTo'), direction: 'in' }],
      computed: [{ key: 'result', value: { kind: 'related', via: [{ predicate: identifierOf('gives') }], property: 'wording' } }],
    };
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'criteriaList',
        rows: { kind: 'thingList', archetype: identifierOf('Criteria'), computed: [{ key: 'answers', value: answers }] },
        judged: { kind: 'related', via: [{ predicate: identifierOf('judges'), direction: 'in' }], identifier: true },
        labelKey: 'name', answersKey: 'answers', resultKey: 'result',
      }),
      SCOPE_ID,
    );

    expect(selector.typeIds).toContain(identifierOf('Criteria'));
    expect(selector.traverse?.map((rule) => rule.predicate)).toEqual(
      expect.arrayContaining([identifierOf('answersTo'), identifierOf('gives'), identifierOf('judges')]),
    );
  });
});

describe('subscriptionForSpec over a depthProfile widget', () => {
  it('asks for the rows it draws', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'depthProfile',
              title: 'Soil',
              rows: { kind: 'aggregate', archetype: identifierOf('Layers'), reduction: 'count' },
              labelKey: 'name',
              parts: [{ label: 'Sand', key: 'sand', colour: '#e0b973' }],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Layers')]));
  });
});

describe('subscriptionForSpec over a lineSeries widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'lineSeries',
              title: 'Rain',
              series: [{ label: 'This year', value: { kind: 'aggregate', archetype: identifierOf('ThisYear'), reduction: 'count' } }, { label: 'Last year', value: { kind: 'aggregate', archetype: identifierOf('LastYear'), reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('ThisYear'), identifierOf('LastYear')]));
  });
});

describe('subscriptionForSpec over a heatmap widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'heatmap',
              title: 'Sun',
              value: { kind: 'aggregate', archetype: identifierOf('Reading'), reduction: 'count' },
              sun: { rows: { kind: 'thingList', archetype: identifierOf('MonthlySun') }, monthKey: 'month', sunriseKey: 'rises', sunsetKey: 'sets' },
              classes: [{ label: 'warm', colour: '#f00', from: { kind: 'aggregate', archetype: identifierOf('WarmFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('WarmTo'), reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Reading'), identifierOf('MonthlySun'), identifierOf('WarmFrom'), identifierOf('WarmTo')]));
  });
});

describe('subscriptionForSpec over a gridMap widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'gridMap',
              title: 'Elevation',
              grid: { kind: 'aggregate', archetype: identifierOf('Heights'), reduction: 'count' },
              outline: { kind: 'aggregate', archetype: identifierOf('Boundary'), reduction: 'count' },
              over: {
                grid: { kind: 'aggregate', archetype: identifierOf('Hollows'), reduction: 'count' },
                atLeast: { kind: 'aggregate', archetype: identifierOf('LeastDepth'), reduction: 'count' },
                label: 'Hollows', colour: '#7b3294',
              },
              point: {
                latitude: { kind: 'aggregate', archetype: identifierOf('LowestLatitude'), reduction: 'count' },
                longitude: { kind: 'aggregate', archetype: identifierOf('LowestLongitude'), reduction: 'count' },
                label: 'Lowest point',
              },
              classes: [{ label: 'steep', colour: '#f00', from: { kind: 'aggregate', archetype: identifierOf('SteepFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('SteepTo'), reduction: 'count' } }],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining(
      ['Heights', 'Boundary', 'Hollows', 'LeastDepth', 'LowestLatitude', 'LowestLongitude', 'SteepFrom', 'SteepTo'].map(identifierOf),
    ));
  });
});

describe('subscriptionForSpec over a profileLine widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'profileLine',
              title: 'West to east',
              profile: { kind: 'aggregate', archetype: identifierOf('Levels'), reduction: 'count' },
              span: { from: { kind: 'aggregate', archetype: identifierOf('SpanFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('SpanTo'), reduction: 'count' } },
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Levels'), identifierOf('SpanFrom'), identifierOf('SpanTo')]));
  });
});

describe('subscriptionForSpec over a raisedSurface widget', () => {
  it('asks for the binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'raisedSurface',
              title: 'Levels in 3D',
              surface: { kind: 'aggregate', archetype: identifierOf('Levels'), reduction: 'count' },
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Levels')]));
  });
});

describe('subscriptionForSpec over a stackedShares widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'stackedShares',
              title: 'Cover',
              classes: [
                { label: 'Trees', colour: '#080', share: { kind: 'aggregate', archetype: identifierOf('Trees'), reduction: 'count' } },
                { label: 'Grass', colour: { kind: 'aggregate', archetype: identifierOf('GrassColour'), reduction: 'count' }, share: { kind: 'aggregate', archetype: identifierOf('Grass'), reduction: 'count' }, annual: { kind: 'aggregate', archetype: identifierOf('GrassAllYear'), reduction: 'count' } },
              ],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Trees'), identifierOf('GrassColour'), identifierOf('Grass'), identifierOf('GrassAllYear')]));
  });

  it('asks for the counts and the group Things of a chart counted from the model', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'stackedShares',
              title: 'Strategies',
              classes: [],
              counted: {
                counts: { kind: 'aggregate', archetype: identifierOf('ByMonth'), reduction: 'count' },
                annual: { kind: 'aggregate', archetype: identifierOf('WholeWindow'), reduction: 'count' },
                groups: { kind: 'aggregate', archetype: identifierOf('Groups'), reduction: 'count' },
                orderKey: 'order', labelKey: 'wording', colourKey: 'colour',
              },
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('ByMonth'), identifierOf('WholeWindow'), identifierOf('Groups')]));
  });
});

describe('subscriptionForSpec over a divergingBar widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'divergingBar',
              title: 'Balance',
              up: { label: 'Gain', value: { kind: 'aggregate', archetype: identifierOf('Gain'), reduction: 'count' }, threshold: { kind: 'aggregate', archetype: identifierOf('GainLine'), reduction: 'count' } },
              down: { label: 'Loss', value: { kind: 'aggregate', archetype: identifierOf('Loss'), reduction: 'count' }, threshold: { kind: 'aggregate', archetype: identifierOf('LossLine'), reduction: 'count' } },
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Gain'), identifierOf('GainLine'), identifierOf('Loss'), identifierOf('LossLine')]));
  });
});

describe('subscriptionForSpec over a smallMultiples widget', () => {
  it('asks for every binding the widget holds', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({
              type: 'smallMultiples',
              title: 'Months',
              bars: { label: 'Rain', value: { kind: 'aggregate', archetype: identifierOf('Rain'), reduction: 'count' } },
              line: { label: 'Heat', value: { kind: 'aggregate', archetype: identifierOf('Heat'), reduction: 'count' } },
              band: { label: 'Comfort', from: { kind: 'aggregate', archetype: identifierOf('BandFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('BandTo'), reduction: 'count' }, colour: '#0f0' },
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Rain'), identifierOf('Heat'), identifierOf('BandFrom'), identifierOf('BandTo')]));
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
          thing: identifierOf('Study'),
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

describe('a page that takes edits', () => {
  const rows: Binding = { kind: 'thingList', archetype: identifierOf('Home') };
  const form: Widget = { type: 'inputs', fields: [{ property: 'foodShare' }] };
  const followed = [ADJUSTABLE_BY_ROLE, HIGHEST_HELD_BY_ROLE, FALLS_BACK_TO_ROLE, SOURCE_STATUS_ROLE, RESTS_ON_ROLE, MEASURED_IN_ROLE];
  const recognised = [SUBMITTER_ROLE, UNSOURCED_ROLE, NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE];

  it.each<[string, Widget]>([
    ['a form', form],
    ['a table with an editable column', { type: 'table', rows, columns: [{ key: 'count', label: 'Homes', editable: true }] }],
    ['boxes of shares', { type: 'shareBoxes', rows, property: 'share', labelKey: 'name', colourKey: 'colour' }],
    ['a check list', { type: 'checkList', rows, property: 'chosen', inForceKey: 'included', labelKey: 'name', groupKey: 'group', groups: [] }],
  ])('asks who may set each input, what bounds it and where its value comes from, for %s', (_, widget) => {
    const selector = subscriptionForSpecification(specificationDrawing(widget), null);

    expect(selector.boundTypes).toEqual([PAGE_ROLE_ID, PROPERTY_NAME_ROLE]);
    expect(selector.names).toContain(NAMES_PROPERTY_OF_PREDICATE);
    expect(selector.ids).toEqual(expect.arrayContaining([...followed, ...recognised]));
    for (const predicateRole of followed)
      expect(selector.traverse).toContainEqual({ predicateRole, direction: 'outgoing', depth: 1 });
    expect(selector.traverse?.at(-1)).toEqual({ predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 });
  });

  it('asks for nothing about inputs where its tables only show figures', () => {
    const figures: Widget = { type: 'table', rows, columns: [{ key: 'count', label: 'Homes' }] };
    const selector = subscriptionForSpecification(specificationDrawing(figures), null);

    expect(selector.ids).not.toContain(ADJUSTABLE_BY_ROLE);
    expect(selector.boundTypes).toEqual([PAGE_ROLE_ID]);
  });

  it('walks to the Thing each field is about, and from there along each choice', () => {
    const via = [{ predicate: identifierOf('holds') }];
    const choice: Widget = {
      type: 'inputs',
      fields: [
        { thing: identifierOf('Plan'), property: 'foodShare' },
        { via, predicate: identifierOf('chosen'), label: 'Diet', choicesFrom: { kind: 'thingList', archetype: identifierOf('Diet') } },
      ],
    };
    const selector = subscriptionForSpecification(specificationDrawing(choice), SCOPE_ID);
    const along = selector.traverse?.map((rule) => rule.predicate) ?? [];

    expect(selector.ids).toEqual(expect.arrayContaining([identifierOf('Plan'), identifierOf('holds'), identifierOf('chosen')]));
    expect(selector.typeIds).toContain(identifierOf('Diet'));
    expect(along.indexOf(identifierOf('chosen'))).toBeGreaterThan(along.indexOf(identifierOf('holds')));
    expect(along).toContain(identifierOf('holds'));
  });
});

describe('a page whose widgets change the model', () => {
  const fields = { reader: { predicate: identifierOf('readBy') }, flow: { property: 'flow', type: 'vos.Double' } };

  it('is sent the relationship a correction replaces, with the Thing at its end', () => {
    const correcting: Widget = {
      type: 'action',
      rows: { kind: 'thingList', archetype: identifierOf('Spring') },
      writes: { choices: [{ label: 'Correct', changes: { fields } }] },
    };
    const selector = subscriptionForSpecification(specificationDrawing(correcting), null);

    expect(selector.traverse).toContainEqual({ predicate: identifierOf('readBy'), direction: 'outgoing', depth: 1 });
    expect(selector.ids).toContain(identifierOf('readBy'));
  });

  it('is sent every kind of relationship a form relates its Thing along', () => {
    const adding: Widget = {
      type: 'form',
      fields: [],
      submit: 'Add',
      writes: { adds: { archetype: identifierOf('Spring'), nameFrom: 'name', fields, relates: [{ predicate: identifierOf('risesIn'), target: '$scope' }] } },
    };
    const selector = subscriptionForSpecification(specificationDrawing(adding), null);

    expect(selector.ids).toEqual(expect.arrayContaining([identifierOf('readBy'), identifierOf('risesIn')]));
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
              series: [{ label: 'Daily high', value: { kind: 'aggregate', archetype: identifierOf('DailyHigh'), reduction: 'count' } }],
              bands: [
                { label: 'Comfortable', from: { kind: 'aggregate', archetype: identifierOf('BandFrom'), reduction: 'count' }, to: { kind: 'aggregate', archetype: identifierOf('BandTo'), reduction: 'count' }, colour: '#0f0' },
                { label: 'Above the limit', from: { kind: 'aggregate', archetype: identifierOf('LimitFrom'), reduction: 'count' }, colour: '#f00' },
              ],
            }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('DailyHigh'), identifierOf('BandFrom'), identifierOf('BandTo'), identifierOf('LimitFrom')]));
  });
});

describe('subscriptionForSpec over a bulletin\'s overlay map and its pages\' tags', () => {
  const counted = (kind: string): Binding => ({ kind: 'aggregate', archetype: identifierOf(kind), reduction: 'count' });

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
              bearing: { rows: { kind: 'thingList', archetype: identifierOf('BearingRow') }, monthKey: 'month', bearingKey: 'degrees', wordingKey: 'wording' },
              straightAt: 30,
            },
            leaningDrops: { value: counted('Dropped'), fullLeanAt: 25 },
            arcDisc: {
              value: counted('Disc'),
              arc: { rows: { kind: 'thingList', archetype: identifierOf('ArcRow') }, monthKey: 'month', startBearingKey: 'start', endBearingKey: 'end', topHeightKey: 'top' },
            },
            monthWords: { rows: { kind: 'thingList', archetype: identifierOf('MonthWord') }, orderKey: 'order', wordingKey: 'wording' },
          },
          widgets: [{
            type: 'columns',
            series: [{ label: 'Columns', value: counted('Columns') }],
            overlayTag: [{ wordingKey: '{amount}', figures: [{ key: 'amount', value: counted('Tagged') }] }],
          }],
        }],
      },
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining(
      ['Outline', 'Tinted', 'HighFrom', 'Speed', 'BearingRow', 'Dropped', 'Disc', 'ArcRow', 'MonthWord', 'Columns', 'Tagged'].map(identifierOf),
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

    expect(selector.typeIds).toEqual([identifierOf('Outline')]);
  });
});

describe('subscriptionForSpec over a columns widget', () => {
  it('asks for the binding of every part and the bindings nested in their steps', () => {
    const daysPast = (limit: string): Binding => ({
      kind: 'history', property: 'temperature', calendarYears: 10, minimumDaysPerYear: 365,
      steps: [
        { fold: 'day', function: 'Max' },
        { fold: 'year', function: 'CountAbove', threshold: { kind: 'aggregate', archetype: identifierOf(limit), reduction: 'count' } },
      ],
    });
    const selector = subscriptionForSpecification(
      specificationDrawing({
        type: 'columns',
        title: 'Days above the limit',
        series: [{ label: 'High', value: daysPast('Limit') }, { label: 'Extreme', value: daysPast('SecondLimit') }],
      }),
      null,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('Limit'), identifierOf('SecondLimit')]));
  });
});

describe('a widget written without a part its kind requires', () => {
  const beside: Widget = {
    type: 'table',
    columns: [{ key: 'reference', label: 'Reference' }],
    rows: { kind: 'stateList', state: 'open', archetype: identifierOf('Delivery'), properties: ['reference'] },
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
    ['columns', ['series']],
    ['historyTable', ['series']],
    ['stackedShares', ['classes']],
    ['divergingBar', ['up', 'down']],
    ['smallMultiples', ['bars', 'line']],
    ['action', ['writes']],
    ['form', ['fields']],
  ])('asks nothing for a %s written without %j, and still asks for the widget beside it', (type, parts) => {
    const wrong = written({ type, title: 'Wrongly written' });
    let selector: ReturnType<typeof subscriptionForSpecification> | undefined;

    expect(() => { selector = subscriptionForSpecification(specificationWith({ sections: [{ widgets: [beside, wrong] }] }), null); }).not.toThrow();

    expect(selector!.typeIds).toContain(identifierOf('Delivery'));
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

  it('asks for the Things a field of a list with detail lists, and follows the way to them', () => {
    const keepers: Binding = { kind: 'thingList', archetype: identifierOf('Keeper'), via: [{ predicate: identifierOf('keptBy') }] };
    const whole = written({
      type: 'listDetail', rows: asked, label: { key: 'name' },
      detail: [{ key: 'level', label: 'Level' }, { label: 'Keepers', rows: keepers, nameKey: 'name', lines: [{ key: 'webAddress', link: 'web' }] }],
    });

    expect(missingPartsOf(whole)).toEqual([]);
    expect(bindingsOf(whole)).toEqual([asked, keepers]);
    expect(JSON.stringify(subscriptionForSpecification(specificationWith({ sections: [{ widgets: [whole] }] }), null))).toContain(identifierOf('keptBy'));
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

    expect(selector?.typeIds).toContain(identifierOf('Delivery'));
    expect(missingPartsOf(wrong)).toEqual([part]);
    expect(bindingsOf(wrong)).toEqual([]);
  });
});

describe('a topic section carrying a card', () => {
  const widget: Widget = { type: 'kpi', title: 'Rain', value: { kind: 'aggregate', archetype: identifierOf('RainGauge'), reduction: 'count' } };
  const reading: Binding = { kind: 'related', via: [{ predicate: identifierOf('studiedBy'), direction: 'in' }], property: 'annualRainfallMillimetres' };
  const detail = {
    wordingKey: 'card.rain.detail',
    figures: [
      { key: 'wettest', value: { kind: 'aggregate', archetype: identifierOf('WettestMonth'), reduction: 'count' } as Binding },
      { key: 'driest', value: { kind: 'property', thing: identifierOf('RainfallAssumptions'), property: 'driestMonth' } as Binding, format: 'integer' as const },
    ],
  };
  const tick: Binding = { kind: 'verdict', states: [{ state: 'RainDataFound', reads: 'found' }], via: [{ predicate: identifierOf('judgedAbout'), direction: 'in' }] };
  const predicatesOf = (selector: ReturnType<typeof subscriptionForSpecification>) => (selector.traverse ?? []).map((rule: TraverseRule) => rule.predicate);

  it('asks for the reading and each detail figure the card binds, beside the section\'s widgets', () => {
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading, format: 'integer', unit: 'mm', detail } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain(identifierOf('studiedBy'));
    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('RainGauge'), identifierOf('WettestMonth')]));
    expect(selector.ids).toContain(identifierOf('RainfallAssumptions'));
  });

  it('asks for each figure of the card\'s second detail line', () => {
    const secondDetail = {
      wordingKey: 'card.rain.gauges',
      figures: [{ key: 'working', value: { kind: 'aggregate', archetype: identifierOf('WorkingGauge'), reduction: 'count' } as Binding }],
    };
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading, secondDetail } }] }),
      SCOPE_ID,
    );

    expect(selector.typeIds).toContain(identifierOf('WorkingGauge'));
  });

  it('asks for the verdict the card ticks on', () => {
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { tick } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain(identifierOf('judgedAbout'));
  });

  it('asks for the verdict the card waits on', () => {
    const waiting: Binding = { kind: 'verdict', states: [{ state: 'RainBeingWorkedOut' }], via: [{ predicate: identifierOf('workedOutFor'), direction: 'in' }] };
    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading, waiting } }] }),
      SCOPE_ID,
    );

    expect(predicatesOf(selector)).toContain(identifierOf('workedOutFor'));
  });

  it('asks for the bindings nested inside a card\'s reading', () => {
    const share: Binding = {
      kind: 'ratio',
      numerator: { kind: 'aggregate', archetype: identifierOf('WetDay'), reduction: 'count' },
      denominator: { kind: 'aggregate', archetype: identifierOf('RecordedDay'), reduction: 'count' },
    };

    const selector = subscriptionForSpecification(
      specificationWith({ sections: [{ theme: 'Rain', widgets: [widget], card: { reading: share } }] }),
      SCOPE_ID,
    );

    expect(selector.typeIds).toEqual(expect.arrayContaining([identifierOf('WetDay'), identifierOf('RecordedDay')]));
  });

  it('asks nothing more than the widgets of a section with no card', () => {
    const selector = subscriptionForSpecification(specificationWith({ sections: [{ theme: 'Rain', widgets: [widget] }] }), SCOPE_ID);

    expect(selector.typeIds).toEqual([identifierOf('RainGauge')]);
    expect(predicatesOf(selector)).not.toContain(identifierOf('studiedBy'));
    expect(predicatesOf(selector)).not.toContain(identifierOf('judgedAbout'));
  });

  it.each([
    ['a reading and no detail or tick', { reading }, identifierOf('studiedBy')],
    ['a tick and no reading', { tick, detail }, identifierOf('judgedAbout')],
    ['a detail whose figures were not written', { reading, detail: { wordingKey: 'card.rain.detail' } }, identifierOf('studiedBy')],
    ['a detail holding an empty figure', { reading, detail: { wordingKey: 'card.rain.detail', figures: [null] } }, identifierOf('studiedBy')],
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
    value: { kind: 'related', via: [{ predicate: identifierOf('feeds'), direction: 'in' }] },
  });

  it("asks for the subject's coverages, their sources, what those provide and their licences, each step by its role, after the walks and before the bindings", () => {
    const selector = subscriptionForSpecification({ ...walking, sources }, SCOPE_ID);

    expect(selector.ids).toEqual(expect.arrayContaining([COVERAGE_ROLE, SOURCE_ROLE, VARIABLE_ROLE, LICENCE_ROLE]));
    expect(selector.traverse).toEqual([
      { predicate: identifierOf('feeds'), direction: 'incoming', depth: 1 },
      { predicateRole: COVERAGE_ROLE, direction: 'incoming', depth: 1 },
      { predicateRole: SOURCE_ROLE, direction: 'outgoing', depth: 1 },
      { predicateRole: VARIABLE_ROLE, direction: 'outgoing', depth: 1 },
      { predicateRole: LICENCE_ROLE, direction: 'outgoing', depth: 1 },
      { predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 },
    ]);
    expect(selector.names).toEqual(['is', 'binds']);
    expect(selector.ids).toContain(identifierOf('feeds'));
  });

  it('asks for nothing more where the page writes no sources part', () => {
    const selector = subscriptionForSpecification(walking, SCOPE_ID);

    expect(selector.ids).toEqual([...NAVIGATION_AND_SETTINGS.ids!, SCOPE_ID, identifierOf('feeds')]);
    expect(selector.traverse?.some((rule) => rule.predicateRole !== undefined)).toBe(false);
  });
});

describe('a month strip and the figures a widget words', () => {
  const line = (property: string): Binding => ({ kind: 'related', via: [{ predicate: identifierOf('studies'), direction: 'in' }], property });
  const monthly = (property: string): Binding => ({
    kind: 'history', property, calendarYears: 10,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
  });
  const prevailing: Binding = { kind: 'thingList', archetype: identifierOf('MonthlyPrevailingWind') };
  const months: Binding = { kind: 'thingList', archetype: identifierOf('MonthOfTheYear') };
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
      sections: [{ layout: 'bulletin', widgets: [{ type: 'columns', series: [{ label: 'Deliveries', value: { kind: 'thingList', archetype: identifierOf('Delivery') } }] }] }],
    }), null);

    expect(selector.typeIds).toContain(identifierOf('Delivery'));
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
    const beside = written({ type: 'table', rows: { kind: 'thingList', archetype: identifierOf('Reservoir') } });

    expect(bindingsOf(unknown)).toEqual([]);
    expect(subscriptionForSpecification(specificationWith({ sections: [{ widgets: [unknown, beside] }] }), null).typeIds)
      .toEqual([identifierOf('Reservoir')]);
  });

  it('reads a computed column written without its value, or no columns at all, as asking nothing more', () => {
    const unwritten = { kind: 'thingList', archetype: identifierOf('Site'), computed: [null] };
    const none = { kind: 'thingList', archetype: identifierOf('Site'), computed: undefined };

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
        value: { kind: 'property', thing: identifierOf('Weather station'), property: 'rainfallMillimetres' },
        origin: { kind: 'origin', property: 'rainfallMillimetres', thing: identifierOf('Weather station'), reads: { stated: 'from {source}' } },
      }),
      null,
    );

    expect(selector.traverse).toEqual([{ predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 }]);
    expect(selector.ids).toContain(identifierOf('Weather station'));
  });

  it('follows a scope predicate once however many bindings narrow by it', () => {
    const scope = { viaPredicate: identifierOf('contains') };
    const selector = subscriptionForSpecification(
      specificationWith({
        sections: [{
          widgets: [
            { type: 'kpi', title: 'Reservoirs', value: { kind: 'aggregate', archetype: identifierOf('Reservoir'), reduction: 'count', scope } },
            { type: 'kpi', title: 'Springs', value: { kind: 'aggregate', archetype: identifierOf('Spring'), reduction: 'count', scope } },
          ],
        }],
      }),
      SCOPE_ID,
    );

    expect(selector.traverse!.filter((rule: TraverseRule) => rule.predicate === identifierOf('contains'))).toHaveLength(1);
  });

  it('asks for no type for a state list that names none', () => {
    const selector = subscriptionForSpecification(
      specificationDrawing({ type: 'table', columns: [], rows: { kind: 'stateList', state: 'open' } }),
      null,
    );

    expect(selector.typeIds).toEqual([]);
  });
});
