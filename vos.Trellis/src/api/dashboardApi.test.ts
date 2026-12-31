import { describe, it, expect, vi, beforeEach } from 'vitest';
import type {
  VosThing,
  VosRelationship,
  RangeDto,
  ThingRangesResponse,
  CriteriaComparisonDto,
} from '@tendril-ui/tendril';
import type { Binding } from '@tendril-ui/tendril';
import type { ModelReads } from '@tendril-ui/tendril';
import type { StateNarrowing } from '@tendril-ui/tendril';

vi.mock('./stateApi', () => ({ stateApi: { getThingsInState: vi.fn() } }));

vi.mock('./client', () => ({
  apiClient: { post: vi.fn() },
}));

vi.mock('./rangeApi', () => ({
  rangeApi: { getAll: vi.fn() },
}));

vi.mock('./temporalApi', () => ({
  temporalApi: { getPropertyVersions: vi.fn(), aggregate: vi.fn(), reduce: vi.fn() },
}));

import { stateApi } from './stateApi';
import { apiClient } from './client';
import { rangeApi } from './rangeApi';
import { temporalApi } from './temporalApi';
// The real one, over the mocked modules above: a stub would prove nothing about what the running
// application asks the broker, and the sharing within a refresh lives in this object.
import { brokerModelReads } from './brokerModelReads';
import { PAGE_ROLE_ID } from '@tendril-ui/tendril';
import { PROPERTY_NAME_ROLE } from '@tendril-ui/tendril';
import {
  discoverDashboards,
  scopeEntities,
  buildModelIndex,
  thingsOfArchetype,
  thingIdsOfArchetype,
  resolveBinding,
  filterRows,
  asNumber,
  scaledRows,
  unwrapThing,
  type ResolveContext,
  type Row,
} from '@tendril-ui/tendril';

/** Stamps the declaration a real model carries, as `vos.SeedValidate --fix` does, on every Thing something
 *  `is`. A type with no members is not found that way, so its test declares it by hand. */
function declared(things: VosThing[], relationships: VosRelationship[]): VosThing[] {
  const isId = things.find((x) => x.Name === 'is')?.Id;
  const targets = new Set(
    relationships.filter((r) => r.PredicateId === isId).map((r) => r.TargetId),
  );
  return things.map((x) => (targets.has(x.Id) ? { ...x, IsArchetype: true } : x));
}

const SPECIFICATION = {
  title: 'Ops',
  compare: { label: 'site', archetype: 'arch-vil' },
  sections: [{ widgets: [] }],
};

function model(): { things: VosThing[]; relationships: VosRelationship[] } {
  const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({
    Id,
    Name,
    Properties,
  });
  const things: VosThing[] = [
    t('is', 'is'),
    t('binds', 'binds'),
    t(PAGE_ROLE_ID, 'Page'),
    t('arch-dash', 'Dashboard'),
    t('arch-vil', 'Village'),
    t('dash1', 'Operations Dashboard', { specification: JSON.stringify(SPECIFICATION) }),
    t('vil1', 'V-1', { self_sufficiency_rate: 98.9, land_utilization: 0.81 }),
    t('vil2', 'V-2', { self_sufficiency_rate: 94.1, land_utilization: 0.93 }),
  ];
  const r = (SubjectId: string, TargetId: string): VosRelationship => ({
    Id: `${SubjectId}-is-${TargetId}`,
    Name: `${SubjectId} is ${TargetId}`,
    SubjectId,
    PredicateId: 'is',
    TargetId,
    Properties: {},
  });
  const relationships: VosRelationship[] = [
    pageRoleBinds('arch-dash'), r('dash1', 'arch-dash'), r('vil1', 'arch-vil'), r('vil2', 'arch-vil'),
  ];
  return { things, relationships };
}

function pageRoleBinds(archetypeId: string): VosRelationship {
  return { Id: `page-binds-${archetypeId}`, Name: '', SubjectId: PAGE_ROLE_ID, PredicateId: 'binds', TargetId: archetypeId, Properties: {} };
}

function contextFor(scopeId: string | null): ResolveContext {
  const { things, relationships } = model();
  return { index: buildModelIndex(declared(things, relationships), relationships), scopeId, compareArchetype: 'arch-vil', reads: brokerModelReads() };
}

async function rowsOf(binding: Binding, context: ResolveContext): Promise<Record<string, unknown>[]> {
  return (await resolveBinding(binding, context)) as Record<string, unknown>[];
}

describe('discovery', () => {
  it('finds Dashboard config Things and parses their specification', () => {
    const { things, relationships } = model();
    const found = discoverDashboards(things, relationships);
    expect(found).toHaveLength(1);
    expect(found[0].specification?.title).toBe('Ops');
    expect(found[0].name).toBe('Operations Dashboard');
  });

  it('lists compare entities from the compare archetype', () => {
    const { things, relationships } = model();
    const index = buildModelIndex(declared(things, relationships), relationships);
    const entities = scopeEntities(discoverDashboards(things, relationships)[0].specification!, index);
    expect(entities.map((e) => e.name)).toEqual(['V-1', 'V-2']);
  });

  // A wrongly written specification is still listed, so its author can be told what is wrong, and it
  // sorts by name like any other rather than to the end.
  it('lists a Dashboard Thing whose specification could not be read, carrying no specification', () => {
    const { things, relationships } = model();
    things.push({ Id: 'dash2', Name: 'Half a specification', Properties: { specification: '{ "title": "Ops"' } });
    relationships.push({
      Id: 'dash2-is', Name: 'dash2 is arch-dash',
      SubjectId: 'dash2', PredicateId: 'is', TargetId: 'arch-dash', Properties: {},
    });

    const found = discoverDashboards(declared(things, relationships), relationships);

    expect(found.map((d) => [d.name, d.specification === null])).toEqual([
      ['Half a specification', true],
      ['Operations Dashboard', false],
    ]);
  });

  it('resolves archetype membership via is-edges', () => {
    const { things, relationships } = model();
    const index = buildModelIndex(declared(things, relationships), relationships);
    expect(thingsOfArchetype('arch-vil', index).map((x) => x.Name).sort()).toEqual(['V-1', 'V-2']);
  });
});

function dashboardModel(names: string[]): { things: VosThing[]; relationships: VosRelationship[] } {
  const specification = JSON.stringify({ title: 'T', sections: [] });
  const things: VosThing[] = [
    { Id: 'is', Name: 'is', Properties: {} },
    { Id: 'binds', Name: 'binds', Properties: {} },
    { Id: PAGE_ROLE_ID, Name: 'Page', Properties: {} },
    { Id: 'arch-dash', Name: 'Dashboard', Properties: {} },
    ...names.map((Name, i) => ({ Id: `dash-${i}`, Name, Properties: { specification } })),
  ];
  const relationships: VosRelationship[] = [
    pageRoleBinds('arch-dash'),
    ...names.map((_, i) => ({
      Id: `dash-${i}-is`,
      Name: `dash-${i} is Dashboard`,
      SubjectId: `dash-${i}`,
      PredicateId: 'is',
      TargetId: 'arch-dash',
      Properties: {},
    })),
  ];
  return { things: declared(things, relationships), relationships };
}

function routeKeys(names: string[]): string[] {
  const { things, relationships } = dashboardModel(names);
  return discoverDashboards(things, relationships).map((d) => d.routeKey);
}

describe('dashboard order and addresses', () => {
  it('orders dashboards by name, whatever order the archetype walk answered in', () => {
    const { things, relationships } = dashboardModel(['Reserves', 'Arrays', 'Springs']);

    expect(discoverDashboards(things, relationships).map((d) => d.name)).toEqual([
      'Arrays',
      'Reserves',
      'Springs',
    ]);
  });

  it('derives an address from the name, running the words together', () => {
    expect(routeKeys(['Site catchments'])).toEqual(['site-catchments']);
  });

  it('folds accents onto their base letters rather than dropping the word', () => {
    expect(routeKeys(['Réservoirs'])).toEqual(['reservoirs']);
  });

  it('keeps a distinct address for each of two names that reduce to the same one', () => {
    expect(routeKeys(['Spring flow', 'Spring-flow']).sort()).toEqual(['dash-0', 'dash-1']);
  });

  it('falls back to the Thing id where a name leaves nothing an address can carry', () => {
    expect(routeKeys(['المصادر'])).toEqual(['dash-0']);
  });

  it.each([
    ['in the order the model lists them', (things: VosThing[]) => things],
    ['in the opposite order', (things: VosThing[]) => [...things].reverse()],
  ])('lists only the pages under the kind the page role binds, not under a namesake, %s', (_, ordered) => {
    const { things, relationships } = dashboardModel(['Site submission']);
    const namesake: VosThing[] = [
      { Id: 'arch-dash-site', Name: 'Dashboard', IsArchetype: true, Properties: {} },
      { Id: 'dash-site', Name: 'Site operations', Properties: { specification: JSON.stringify({ title: 'T', sections: [] }) } },
    ];
    relationships.push({
      Id: 'dash-site-is', Name: 'dash-site is Dashboard',
      SubjectId: 'dash-site', PredicateId: 'is', TargetId: 'arch-dash-site', Properties: {},
    });

    const found = discoverDashboards(ordered([...things, ...namesake]), relationships);

    expect(found.map((d) => [d.name, d.routeKey])).toEqual([['Site submission', 'site-submission']]);
  });

  it('lists no page where no role binds a page kind, whatever an archetype is called', () => {
    const { things, relationships } = dashboardModel(['Site submission']);
    const unbound = relationships.filter((r) => r.PredicateId !== 'binds');

    expect(discoverDashboards(things, unbound)).toEqual([]);
  });
});

// Archetypes are subtyped, so membership follows the `is` chain and counts instances only.
describe('thingIdsOfArchetype (transitive, instances-only)', () => {
  const t = (Id: string, Name: string): VosThing => ({ Id, Name, Properties: {} });
  const relationship = (SubjectId: string, TargetId: string): VosRelationship => ({
    Id: `${SubjectId}-is-${TargetId}`, Name: `${SubjectId} is ${TargetId}`,
    SubjectId, PredicateId: 'is', TargetId, Properties: {},
  });
  // Party <- Resident(sub-archetype) <- ROWAN(instance); Village(leaf) <- V-1;
  // AssetClass <- ASC-SOLAR <- PANEL-1, and PANEL-1 also is-a Asset (multi-parent).
  const chainThings = [
    t('is', 'is'), t('Party', 'Party'), t('Resident', 'Resident'), t('c1', 'ROWAN'),
    t('Village', 'Village'), t('vil1', 'V-1'),
    t('AssetClass', 'AssetClass'), t('ASC', 'ASC-SOLAR'), t('Asset', 'Asset'), t('panel', 'PANEL-1'),
  ];
  const chainRelationships = [
    relationship('Resident', 'Party'), relationship('c1', 'Resident'), relationship('vil1', 'Village'),
    relationship('ASC', 'AssetClass'), relationship('panel', 'ASC'), relationship('panel', 'Asset'),
  ];
  const index = buildModelIndex(declared(chainThings, chainRelationships), chainRelationships);

  it('includes instances under a sub-archetype and excludes the sub-archetype node', () => {
    expect(thingIdsOfArchetype('Party', index)).toEqual(new Set(['c1']));
  });

  it('resolves a directly-typed instance', () => {
    expect(thingIdsOfArchetype('Resident', index)).toEqual(new Set(['c1']));
  });

  it('leaves a leaf archetype unchanged (transitive == direct)', () => {
    expect(thingIdsOfArchetype('Village', index)).toEqual(new Set(['vil1']));
  });

  it('descends multi-level and multi-parent chains to the instance', () => {
    expect(thingIdsOfArchetype('AssetClass', index)).toEqual(new Set(['panel']));
    expect(thingIdsOfArchetype('Asset', index)).toEqual(new Set(['panel']));
  });

  it('terminates on an is-cycle without hanging', () => {
    const cycleRelationships = [relationship('A', 'B'), relationship('B', 'A')];
    const cyc = buildModelIndex(
      declared([t('is', 'is'), t('A', 'A'), t('B', 'B')], cycleRelationships),
      cycleRelationships,
    );
    expect(thingIdsOfArchetype('A', cyc)).toEqual(new Set());
  });

  it('excludes a declared archetype that has no members', () => {
    const rosterThings = [
      t('is', 'is'), t('Machine', 'Machine'),
      { ...t('Sorter', 'Sorter'), IsArchetype: true },
      t('tractor1', 'TRACTOR-1'),
    ];
    const rosterRelationships = [relationship('Sorter', 'Machine'), relationship('tractor1', 'Machine')];

    const roster = buildModelIndex(declared(rosterThings, rosterRelationships), rosterRelationships);

    expect(thingIdsOfArchetype('Machine', roster)).toEqual(new Set(['tractor1']));
  });

  it.each([
    ['in the order the model lists them', (things: VosThing[]) => things],
    ['in the opposite order', (things: VosThing[]) => [...things].reverse()],
  ])('reaches only the members of the kind its identifier names, never another kind of the same name, %s', (_, ordered) => {
    const springThings = [
      t('is', 'is'), t('spring-a', 'Spring'), t('spring-b', 'Spring'), t('spring-c', 'Spring'),
      t('s1', 'SPRING-1'), t('s2', 'SPRING-2'), t('s3', 'SPRING-3'),
    ];
    const springRelationships = [
      relationship('s1', 'spring-a'), relationship('s2', 'spring-b'), relationship('s3', 'spring-c'),
    ];

    const sameNamed = buildModelIndex(ordered(declared(springThings, springRelationships)), springRelationships);

    expect(thingIdsOfArchetype('spring-b', sameNamed)).toEqual(new Set(['s2']));
    expect(thingIdsOfArchetype('Spring', sameNamed)).toEqual(new Set());
  });
});

describe('resolveBinding', () => {
  beforeEach(() => vi.clearAllMocks());

  it('const', async () => {
    expect(await resolveBinding({ kind: 'const', value: 7 }, contextFor(null))).toBe(7);
  });

  it('property $scope reads the selected entity', async () => {
    const v = await resolveBinding({ kind: 'property', thing: '$scope', property: 'self_sufficiency_rate' }, contextFor('vil1'));
    expect(v).toBeCloseTo(98.9);
  });

  it('property $scope averages across entities when scope is All', async () => {
    const v = await resolveBinding({ kind: 'property', thing: '$scope', property: 'self_sufficiency_rate' }, contextFor(null));
    expect(v).toBeCloseTo((98.9 + 94.1) / 2);
  });

  // An overridden value lives in InheritedOverrides, not Properties, so a binding reads effective properties.
  it('property $scope resolves a value inherited from an archetype', async () => {
    const child: VosThing = {
      Id: 'vil3',
      Name: 'V-3',
      Properties: {},
      InheritedOverrides: {
        Village: {
          SourceId: 'arch-vil',
          SourceName: 'Village',
          Properties: { self_sufficiency_rate: 88.5 },
        },
      },
    };
    const context: ResolveContext = {
      index: buildModelIndex([child], []), scopeId: 'vil3', compareArchetype: 'arch-vil', reads: brokerModelReads(),
    };
    const v = await resolveBinding({ kind: 'property', thing: '$scope', property: 'self_sufficiency_rate' }, context);
    expect(v).toBeCloseTo(88.5);
  });

  it('aggregate count over an archetype', async () => {
    const v = await resolveBinding({ kind: 'aggregate', archetype: 'arch-vil', reduction: 'count' }, contextFor(null));
    expect(v).toBe(2);
  });

  it('aggregate avg over a property', async () => {
    const v = await resolveBinding(
      { kind: 'aggregate', archetype: 'arch-vil', reduction: 'average', property: 'land_utilization' },
      contextFor(null),
    );
    expect(v).toBeCloseTo((0.81 + 0.93) / 2);
  });

  it('compareEntities emits one row per entity with requested props', async () => {
    const rows = (await resolveBinding(
      { kind: 'compareEntities', properties: ['self_sufficiency_rate'] },
      contextFor(null),
    )) as Record<string, unknown>[];
    expect(rows).toHaveLength(2);
    expect(rows[0]).toMatchObject({ name: 'V-1', self_sufficiency_rate: 98.9 });
  });

  it('stateCount answers with the count the state endpoint gave', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({ StateName: 'overflowing', Count: 3 });
    const v = await resolveBinding({ kind: 'stateCount', state: 'overflowing' }, contextFor(null));
    expect(v).toBe(3);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('overflowing', expect.objectContaining({ countOnly: true }));
  });

  it('stateList lays out the columns the platform sent beside each id', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({
      StateName: 'below_target',
      Things: [{ Id: 'vil1', Name: 'V-1', Properties: { self_sufficiency_rate: 98.9 } }],
    });
    const rows = (await resolveBinding(
      { kind: 'stateList', state: 'below_target', properties: ['self_sufficiency_rate'] },
      contextFor(null),
    )) as Record<string, unknown>[];
    expect(rows[0]).toMatchObject({ id: 'vil1', name: 'V-1', self_sufficiency_rate: 98.9 });
  });

  // A state can hold Things of several archetypes.
  describe('archetype narrowing', () => {
    // Model: 2 Reservoirs + 1 Spring, all is-typed; state "open" holds all three.
    function reservoirContext(): ResolveContext {
      const t = (Id: string, Name: string): VosThing => ({ Id, Name, Properties: {} });
      const things: VosThing[] = [
        t('is', 'is'), t('arch-reservoir', 'Reservoir'), t('arch-spring', 'Spring'),
        t('res1', 'RES-1'), t('res2', 'RES-2'), t('spr1', 'SPR-1'),
      ];
      const relationship = (SubjectId: string, TargetId: string): VosRelationship => ({
        Id: `${SubjectId}-is-${TargetId}`, Name: `${SubjectId} is ${TargetId}`,
        SubjectId, PredicateId: 'is', TargetId, Properties: {},
      });
      const relationships = [relationship('res1', 'arch-reservoir'), relationship('res2', 'arch-reservoir'), relationship('spr1', 'arch-spring')];
      return {
        index: buildModelIndex(declared(things, relationships), relationships),
        scopeId: null, compareArchetype: 'arch-reservoir', reads: brokerModelReads(),
      };
    }

    // Answers as the endpoint does, so these show the narrowing arriving rather than the browser
    // discarding what it asked for.
    beforeEach(() => {
      vi.mocked(stateApi.getThingsInState).mockImplementation(async (_state, narrowing) => {
        const Things = narrowing?.type === 'arch-reservoir'
          ? [{ Id: 'res1', Name: 'RES-1' }, { Id: 'res2', Name: 'RES-2' }]
          : [{ Id: 'res1', Name: 'RES-1' }, { Id: 'res2', Name: 'RES-2' }, { Id: 'spr1', Name: 'SPR-1' }];
        return narrowing?.countOnly ? { StateName: 'open', Count: Things.length } : { StateName: 'open', Things };
      });
    });

    it('stateCount counts only Things of the given archetype', async () => {
      const v = await resolveBinding({ kind: 'stateCount', state: 'open', archetype: 'arch-reservoir' }, reservoirContext());
      expect(v).toBe(2);
    });

    it('stateList returns only Things of the given archetype', async () => {
      const rows = (await resolveBinding(
        { kind: 'stateList', state: 'open', archetype: 'arch-reservoir' },
        reservoirContext(),
      )) as Record<string, unknown>[];
      expect(rows.map((r) => r.id)).toEqual(['res1', 'res2']);
    });

    it('without an archetype counts every Thing in the state', async () => {
      const v = await resolveBinding({ kind: 'stateCount', state: 'open' }, reservoirContext());
      expect(v).toBe(3);
    });
  });

  // A scope can nest, so the walk goes past the first step, or every widget counting the bottom level
  // reads nought; a direct link is the one-step case of the same walk.
  describe('scope narrowing', () => {
    // root1 contains mid1 contains {leaf1, leaf2}; root2 contains mid2 contains leaf3.
    // root1 links direct1; root2 links direct2. Leaves are two hops from their root.
    function scopeContext(scopeId: string | null): ResolveContext {
      const t = (Id: string, Name: string): VosThing => ({ Id, Name, Properties: {} });
      const things: VosThing[] = [
        t('contains', 'contains'), t('links', 'links'), t('is', 'is'), t('arch-node', 'Node'),
        t('root1', 'ROOT-1'), t('root2', 'ROOT-2'),
        t('mid1', 'MID-1'), t('mid2', 'MID-2'),
        t('leaf1', 'LEAF-1'), t('leaf2', 'LEAF-2'), t('leaf3', 'LEAF-3'),
        t('direct1', 'DIRECT-1'), t('direct2', 'DIRECT-2'),
      ];
      const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
        Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`,
        SubjectId, PredicateId, TargetId, Properties: {},
      });
      const relationships = [
        relationship('root1', 'contains', 'mid1'), relationship('mid1', 'contains', 'leaf1'), relationship('mid1', 'contains', 'leaf2'),
        relationship('root2', 'contains', 'mid2'), relationship('mid2', 'contains', 'leaf3'),
        relationship('root1', 'links', 'direct1'), relationship('root2', 'links', 'direct2'),
        ...['root1', 'root2', 'mid1', 'mid2', 'leaf1', 'leaf2', 'leaf3', 'direct1', 'direct2']
          .map((id) => relationship(id, 'is', 'arch-node')),
      ];
      return {
        index: buildModelIndex(declared(things, relationships), relationships),
        scopeId, compareArchetype: 'Root', reads: brokerModelReads(),
      };
    }

    it('reaches Things nested more than one hop below the scope entity', async () => {
      const rows = await rowsOf(
        { kind: 'thingList', archetype: 'arch-node', scope: { viaPredicate: 'contains', direction: 'out' } },
        scopeContext('root1'),
      );
      // leaf3 is under root2.
      expect(rows.map((r) => r.name)).toEqual(['LEAF-1', 'LEAF-2', 'MID-1']);
    });

    it('narrows a directly-linked predicate to the selected scope entity', async () => {
      const rows = await rowsOf(
        { kind: 'thingList', archetype: 'arch-node', scope: { viaPredicate: 'links', direction: 'out' } },
        scopeContext('root1'),
      );
      expect(rows.map((r) => r.name)).toEqual(['DIRECT-1']);
    });

    it('counts across every entity when no scope is selected', async () => {
      vi.mocked(stateApi.getThingsInState).mockResolvedValue({ StateName: 'flagged', Count: 2 });
      const v = await resolveBinding(
        { kind: 'stateCount', state: 'flagged', scope: { viaPredicate: 'links', direction: 'out' } },
        scopeContext(null),
      );
      expect(v).toBe(2);
    });

    // A cycle is a data error, and must not hang the dashboard.
    it('terminates on a cyclic scope graph without counting the scope entity itself', async () => {
      const context = scopeContext('root1');
      const cycle = { Id: 'leaf1-contains-root1', Name: 'leaf1 contains root1',
        SubjectId: 'leaf1', PredicateId: 'contains', TargetId: 'root1', Properties: {} };
      context.index = buildModelIndex(
        [...context.index.byId.values()],
        [...context.index.relationships, cycle],
      );
      const rows = await rowsOf(
        { kind: 'thingList', archetype: 'arch-node', scope: { viaPredicate: 'contains', direction: 'out' } },
        context,
      );
      expect(rows.map((r) => r.name)).toEqual(['LEAF-1', 'LEAF-2', 'MID-1']);
    });
  });

  // A roster lists every Thing of an archetype, because a healthy idle machine is in no state and no
  // state list reaches it.
  describe('thingList', () => {
    // Machine <- Robot(sub-archetype) <- RBT-1, RBT-2; Machine <- PMP-1 directly.
    // SITE-1 contains RBT-1 and PMP-1; SITE-2 contains RBT-2.
    function fleetContext(scopeId: string | null): ResolveContext {
      const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({
        Id, Name, Properties,
      });
      const things: VosThing[] = [
        t('is', 'is'), t('contains', 'contains'),
        t('arch-machine', 'Machine'), t('arch-robot', 'Robot'),
        t('site1', 'SITE-1'), t('site2', 'SITE-2'),
        t('rbt1', 'RBT-1', { duty_cycle: 0.62 }), t('rbt2', 'RBT-2', { duty_cycle: 0.41 }),
        t('pmp1', 'PMP-1', { duty_cycle: 0.88 }),
      ];
      const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
        Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`,
        SubjectId, PredicateId, TargetId, Properties: {},
      });
      const relationships = [
        relationship('arch-robot', 'is', 'arch-machine'),
        relationship('rbt1', 'is', 'arch-robot'), relationship('rbt2', 'is', 'arch-robot'), relationship('pmp1', 'is', 'arch-machine'),
        relationship('site1', 'contains', 'rbt1'), relationship('site1', 'contains', 'pmp1'), relationship('site2', 'contains', 'rbt2'),
      ];
      return {
        index: buildModelIndex(declared(things, relationships), relationships),
        scopeId, compareArchetype: 'Site', reads: brokerModelReads(),
      };
    }

    it('lists every Thing of the archetype, in no state and with no scope selected', async () => {
      const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine' }, fleetContext(null));
      expect(rows.map((r) => r.name)).toEqual(['PMP-1', 'RBT-1', 'RBT-2']);
      expect(stateApi.getThingsInState).not.toHaveBeenCalled();
    });

    it('carries each Thing effective properties into the row', async () => {
      const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine' }, fleetContext(null));
      expect(rows.find((r) => r.name === 'PMP-1')).toMatchObject({ id: 'pmp1', duty_cycle: 0.88 });
    });

    // An archetype with nothing under it answers `is` exactly as an instance does; the index tells them
    // apart by structure, not by convention.
    it('returns instances only — a sub-archetype is descended into, never listed', async () => {
      const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine' }, fleetContext(null));
      expect(rows.map((r) => r.id)).not.toContain('arch-robot');
    });

    it('narrows to the Things reachable from the selected scope entity', async () => {
      const rows = await rowsOf(
        { kind: 'thingList', archetype: 'arch-machine', scope: { viaPredicate: 'contains', direction: 'out' } },
        fleetContext('site1'),
      );
      expect(rows.map((r) => r.name)).toEqual(['PMP-1', 'RBT-1']);
    });

    // By name, so a capped list is the same list every time.
    it('caps the row count at limit, taking the first by name', async () => {
      const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine', limit: 2 }, fleetContext(null));
      expect(rows.map((r) => r.name)).toEqual(['PMP-1', 'RBT-1']);
    });

    it('resolves an unknown archetype to an empty list', async () => {
      const rows = await rowsOf({ kind: 'thingList', archetype: 'Spaceship' }, fleetContext(null));
      expect(rows).toEqual([]);
    });

    describe('narrowed', () => {
      beforeEach(() => {
        vi.mocked(stateApi.getThingsInState).mockResolvedValue({
          StateName: 'busy', Things: [{ Id: 'rbt1', Name: 'RBT-1' }, { Id: 'pmp1', Name: 'PMP-1' }],
        });
      });

      it('keeps the rows whose property satisfies the comparison and no other', async () => {
        const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine', where: [{ property: 'duty_cycle', operator: '>', value: 0.5 }] }, fleetContext(null));
        expect(rows.map((r) => r.name)).toEqual(['PMP-1', 'RBT-1']);
      });

      it('keeps the rows the platform lists for the state and no other, asking once for the state', async () => {
        const rows = await rowsOf({ kind: 'thingList', archetype: 'arch-machine', inState: 'busy' }, fleetContext(null));
        expect(rows.map((r) => r.name)).toEqual(['PMP-1', 'RBT-1']);
        expect(stateApi.getThingsInState).toHaveBeenCalledTimes(1);
        expect(vi.mocked(stateApi.getThingsInState).mock.calls[0][1]).toMatchObject({ type: 'arch-machine' });
      });

      it('applies the state and the comparison together, and the cap after both', async () => {
        const rows = await rowsOf({
          kind: 'thingList', archetype: 'arch-machine', inState: 'busy', where: [{ property: 'duty_cycle', operator: '<', value: 0.7 }], limit: 5,
        }, fleetContext(null));
        expect(rows.map((r) => r.name)).toEqual(['RBT-1']);
      });
    });
  });

  describe('columns an edge or a derived state answers', () => {
    // Machine <- Robot <- RBT-1, RBT-2. RBT-1 is at LOC-A and operates_in ZN-1; RBT-2 is at LOC-B.
    // MOVE-1 targets RBT-1 and references LOC-C and ZN-1; MOVE-0 targets RBT-1 and references LOC-D.
    // Only MOVE-1 is in the 'open' state, so only its destination is the one still being moved to.
    function fleet(scopeId: string | null): ResolveContext {
      const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({
        Id, Name, Properties,
      });
      const things: VosThing[] = [
        t('is', 'is'), t('at', 'at'), t('operates_in', 'operates_in'),
        t('targets', 'targets'), t('references', 'references'),
        t('arch-machine', 'Machine'), t('arch-robot', 'Robot'),
        t('arch-loc', 'Location'), t('arch-zone', 'Zone'), t('arch-cmd', 'Command'),
        t('rbt1', 'RBT-1'), t('rbt2', 'RBT-2'),
        t('locA', 'LOC-A', { bay_count: 12 }), t('locB', 'LOC-B'), t('locC', 'LOC-C'), t('locD', 'LOC-D'),
        t('zn1', 'ZN-1'), t('cmd1', 'MOVE-1'), t('cmd0', 'MOVE-0'),
      ];
      const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
        Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`,
        SubjectId, PredicateId, TargetId, Properties: {},
      });
      const relationships = [
        relationship('arch-robot', 'is', 'arch-machine'),
        relationship('rbt1', 'is', 'arch-robot'), relationship('rbt2', 'is', 'arch-robot'),
        relationship('locA', 'is', 'arch-loc'), relationship('locB', 'is', 'arch-loc'),
        relationship('locC', 'is', 'arch-loc'), relationship('locD', 'is', 'arch-loc'),
        relationship('zn1', 'is', 'arch-zone'), relationship('cmd1', 'is', 'arch-cmd'), relationship('cmd0', 'is', 'arch-cmd'),
        relationship('rbt1', 'at', 'locA'), relationship('rbt2', 'at', 'locB'),
        relationship('rbt1', 'operates_in', 'zn1'),
        relationship('cmd1', 'targets', 'rbt1'), relationship('cmd1', 'references', 'locC'), relationship('cmd1', 'references', 'zn1'),
        relationship('cmd0', 'targets', 'rbt1'), relationship('cmd0', 'references', 'locD'),
      ];
      return {
        index: buildModelIndex(declared(things, relationships), relationships),
        scopeId, compareArchetype: 'arch-machine', reads: brokerModelReads(),
      };
    }

    const MEMBERS: Record<string, string[]> = {
      open: ['cmd1'],
      blocked: ['rbt1'],
      reachable: ['rbt1', 'rbt2'],
      offline: [],
    };

    beforeEach(() => {
      vi.mocked(stateApi.getThingsInState).mockImplementation(async (state: string) => ({
        StateName: state,
        Things: (MEMBERS[state] ?? []).map((id) => ({ Id: id, Name: id })),
      }));
    });

    const DESTINATION_OF_OPEN_COMMAND: Binding = {
      kind: 'related',
      via: [
        { predicate: 'targets', direction: 'in', inState: 'open' },
        { predicate: 'references', archetype: 'arch-loc' },
      ],
    };

    describe('related', () => {
      it('names the Thing one step out', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'at' }] }, fleet('rbt1'))).toBe('LOC-A');
      });

      it('answers the identifier of the Thing it reaches where the binding asks for it', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'at' }], identifier: true }, fleet('rbt1'))).toBe('locA');
      });

      // The sub-archetype a Thing was typed with is the word an operator reads.
      it('names the archetype a Thing is, not the archetype it was listed under', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'is' }] }, fleet('rbt1'))).toBe('Robot');
      });

      it('follows an inbound step and then an outbound one to reach a value two edges away', async () => {
        expect(await resolveBinding(DESTINATION_OF_OPEN_COMMAND, fleet('rbt1'))).toBe('LOC-C');
      });

      // Without the state filter the walk reaches every command ever issued, and names a destination
      // reached and left long ago.
      it('keeps only the neighbour still in the given state', async () => {
        const everyCommand: Binding = {
          kind: 'related',
          via: [{ predicate: 'targets', direction: 'in' }, { predicate: 'references', archetype: 'arch-loc' }],
        };
        expect(await resolveBinding(everyCommand, fleet('rbt1'))).toBe('LOC-C, LOC-D');
      });

      it('drops the neighbour that is in the given state', async () => {
        const notOpen: Binding = {
          kind: 'related',
          via: [
            { predicate: 'targets', direction: 'in', notInState: 'open' },
            { predicate: 'references', archetype: 'arch-loc' },
          ],
        };
        expect(await resolveBinding(notOpen, fleet('rbt1'))).toBe('LOC-D');
      });

      it('narrows a predicate that reaches several archetypes to the one asked for', async () => {
        const zoneOfCommand: Binding = {
          kind: 'related', thing: 'cmd1', via: [{ predicate: 'references', archetype: 'arch-zone' }],
        };
        expect(await resolveBinding(zoneOfCommand, fleet(null))).toBe('ZN-1');
      });

      // Alphabetical, so a cell naming several Things reads the same on every refresh.
      it('joins several matches in a stable order, starting from a Thing named in the binding', async () => {
        const references: Binding = { kind: 'related', thing: 'cmd1', via: [{ predicate: 'references' }] };
        expect(await resolveBinding(references, fleet(null))).toBe('LOC-C, ZN-1');
      });

      it('reads a property of the reached Thing, keeping a lone number a number', async () => {
        const bays: Binding = { kind: 'related', via: [{ predicate: 'at' }], property: 'bay_count' };
        expect(await resolveBinding(bays, fleet('rbt1'))).toBe(12);
      });

      it('resolves to null when the reached Thing does not carry the property', async () => {
        const bays: Binding = { kind: 'related', via: [{ predicate: 'at' }], property: 'bay_count' };
        expect(await resolveBinding(bays, fleet('rbt2'))).toBeNull();
      });

      // A relationship can name an identifier the loaded model has no Thing for; the cell drops it rather
      // than show a gap among the names.
      it('skips an edge pointing at a Thing the model does not hold', async () => {
        const context = fleet('rbt1');
        context.index = buildModelIndex(
          [...context.index.byId.values()],
          [...context.index.relationships, { Id: 'rbt1-at-ghost', Name: 'rbt1 at ghost',
            SubjectId: 'rbt1', PredicateId: 'at', TargetId: 'ghost', Properties: {} }],
        );
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'at' }] }, context)).toBe('LOC-A');
      });

      it('resolves to null when the path reaches nothing', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'operates_in' }] }, fleet('rbt2'))).toBeNull();
      });

      it('resolves to null when the model has no such predicate', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'orbits' }] }, fleet('rbt1'))).toBeNull();
      });

      it('resolves to null with nothing selected to start from', async () => {
        expect(await resolveBinding({ kind: 'related', via: [{ predicate: 'at' }] }, fleet(null))).toBeNull();
      });
    });

    describe('stateOf', () => {
      // Derived states nest, so a Thing usually holds several at once; the listed order is what
      // decides which one the cell shows.
      it('returns the first listed state the Thing holds', async () => {
        const context = fleet('rbt1');
        expect(await resolveBinding({ kind: 'stateOf', states: ['blocked', 'reachable'] }, context)).toBe('blocked');
        expect(await resolveBinding({ kind: 'stateOf', states: ['reachable', 'blocked'] }, context)).toBe('reachable');
      });

      it('returns null when the Thing holds none of them', async () => {
        expect(await resolveBinding({ kind: 'stateOf', states: ['blocked'] }, fleet('rbt2'))).toBeNull();
      });

      it('resolves to null with nothing selected to read the states of', async () => {
        expect(await resolveBinding({ kind: 'stateOf', states: ['blocked'] }, fleet(null))).toBeNull();
        expect(stateApi.getThingsInState).not.toHaveBeenCalled();
      });

      it('reads the states of a Thing named in the binding', async () => {
        const context = fleet(null);
        expect(await resolveBinding({ kind: 'stateOf', states: ['blocked'], thing: 'rbt1' }, context)).toBe('blocked');
      });
    });

    // Every widget resolves its own bindings, so a funnel stage and a table column wanting one state
    // would otherwise ask for it twice a refresh.
    describe('state reads shared across a refresh generation', () => {
      it('asks once for a state that several bindings of one generation want', async () => {
        const context: ResolveContext = { ...fleet(null), reads: brokerModelReads() };
        await Promise.all([
          resolveBinding({ kind: 'stateList', state: 'reachable' }, context),
          resolveBinding({ kind: 'thingList', archetype: 'arch-machine',
            computed: [{ key: 'condition', value: { kind: 'stateOf', states: ['reachable'] } }] }, context),
        ]);
        expect(stateApi.getThingsInState).toHaveBeenCalledTimes(1);
      });

      it('retries a state read that failed instead of sharing the failure', async () => {
        const context: ResolveContext = { ...fleet(null), reads: brokerModelReads() };
        vi.mocked(stateApi.getThingsInState)
          .mockRejectedValueOnce(new Error('broker unreachable'))
          .mockResolvedValueOnce({ StateName: 'reachable', Count: 1 });
        await expect(resolveBinding({ kind: 'stateCount', state: 'reachable' }, context)).rejects.toThrow();
        expect(await resolveBinding({ kind: 'stateCount', state: 'reachable' }, context)).toBe(1);
      });
    });

    describe('computed columns on a row-producing binding', () => {
      const roster: Binding = {
        kind: 'thingList',
        archetype: 'arch-machine',
        computed: [
          { key: 'machine_class', value: { kind: 'related', via: [{ predicate: 'is' }] } },
          { key: 'current_location', value: { kind: 'related', via: [{ predicate: 'at' }] } },
          { key: 'destination', value: DESTINATION_OF_OPEN_COMMAND },
          { key: 'condition', value: { kind: 'stateOf', states: ['blocked', 'reachable'] } },
        ],
      };

      it('fills each row from that row own Thing', async () => {
        const rows = await rowsOf(roster, fleet(null));
        expect(rows.find((r) => r.name === 'RBT-1')).toMatchObject({
          machine_class: 'Robot', current_location: 'LOC-A', destination: 'LOC-C', condition: 'blocked',
        });
        expect(rows.find((r) => r.name === 'RBT-2')).toMatchObject({
          machine_class: 'Robot', current_location: 'LOC-B', destination: null, condition: 'reachable',
        });
      });

      it('keeps a text value as text', async () => {
        const rows = await rowsOf(roster, fleet(null));
        expect(rows.every((r) => typeof r.current_location === 'string')).toBe(true);
      });

      it('leaves a column empty when its binding resolves to something no cell can hold', async () => {
        const rows = await rowsOf(
          {
            kind: 'thingList',
            archetype: 'arch-machine',
            computed: [{ key: 'nested', value: { kind: 'stateList', state: 'reachable' } }],
          },
          fleet(null),
        );
        expect(rows.map((r) => r.nested)).toEqual([null, null]);
      });

      it('keeps the rows of a list of Things, for a widget that draws rows under a row', async () => {
        const rows = await rowsOf(
          {
            kind: 'thingList',
            archetype: 'arch-machine',
            computed: [{ key: 'nested', value: { kind: 'thingList', archetype: 'arch-loc' } }],
          },
          fleet(null),
        );
        expect(rows.map((r) => (r.nested as Row[]).map((nested) => nested.name))).toEqual([
          ['LOC-A', 'LOC-B', 'LOC-C', 'LOC-D'], ['LOC-A', 'LOC-B', 'LOC-C', 'LOC-D'],
        ]);
      });

      // A binding on every row would otherwise ask once per row per refresh.
      it('asks each state once for the whole table, not once per row', async () => {
        await rowsOf(
          {
            kind: 'thingList',
            archetype: 'arch-machine',
            computed: [{ key: 'condition', value: { kind: 'stateOf', states: ['offline', 'reachable'] } }],
          },
          fleet(null),
        );
        expect(vi.mocked(stateApi.getThingsInState).mock.calls.map((c) => c[0]).sort()).toEqual([
          'offline',
          'reachable',
        ]);
      });

      it('adds the same columns to a state-driven list', async () => {
        const rows = await rowsOf(
          {
            kind: 'stateList',
            state: 'blocked',
            computed: [{ key: 'current_location', value: { kind: 'related', via: [{ predicate: 'at' }] } }],
          },
          fleet(null),
        );
        expect(rows).toEqual([expect.objectContaining({ id: 'rbt1', current_location: 'LOC-A' })]);
      });
    });
  });

  // A ratio of sums, because averaging each location's ratio weighs a nearly empty plot the same as a full one.
  describe('ratio', () => {
    // V-A contains 2 locations (80 of 200 filled); V-B contains 1 (90 of 100).
    function siteContext(scopeId: string | null): ResolveContext {
      const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({
        Id, Name, Properties,
      });
      const things: VosThing[] = [
        t('is', 'is'), t('contains', 'contains'),
        t('arch-vil', 'Village'), t('arch-loc', 'Location'),
        t('vilA', 'V-A'), t('vilB', 'V-B'),
        t('znA', 'ZN-A'), t('znB', 'ZN-B'),
        t('locA1', 'LOC-A1', { contained_units: 60, capacity_units: 100 }),
        t('locA2', 'LOC-A2', { contained_units: 20, capacity_units: 100 }),
        t('locB1', 'LOC-B1', { contained_units: 90, capacity_units: 100 }),
      ];
      const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
        Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`,
        SubjectId, PredicateId, TargetId, Properties: {},
      });
      const relationships = [
        relationship('vilA', 'is', 'arch-vil'), relationship('vilB', 'is', 'arch-vil'),
        relationship('locA1', 'is', 'arch-loc'), relationship('locA2', 'is', 'arch-loc'), relationship('locB1', 'is', 'arch-loc'),
        relationship('vilA', 'contains', 'znA'), relationship('znA', 'contains', 'locA1'), relationship('znA', 'contains', 'locA2'),
        relationship('vilB', 'contains', 'znB'), relationship('znB', 'contains', 'locB1'),
      ];
      return { index: buildModelIndex(declared(things, relationships), relationships), scopeId, compareArchetype: 'arch-vil', reads: brokerModelReads() };
    }

    const LOCATION_SCOPE = { viaPredicate: 'contains', direction: 'out' as const };
    const utilization = {
      kind: 'ratio' as const,
      numerator: { kind: 'aggregate' as const, archetype: 'arch-loc', reduction: 'sum' as const,
        property: 'contained_units', scope: LOCATION_SCOPE },
      denominator: { kind: 'aggregate' as const, archetype: 'arch-loc', reduction: 'sum' as const,
        property: 'capacity_units', scope: LOCATION_SCOPE },
    };

    it('divides the scoped sums for the selected Thing', async () => {
      expect(await resolveBinding(utilization, siteContext('vilA'))).toBeCloseTo(80 / 200);
      expect(await resolveBinding(utilization, siteContext('vilB'))).toBeCloseTo(90 / 100);
    });

    it('sums across every Thing before dividing when scope is All', async () => {
      const v = await resolveBinding(utilization, siteContext(null));
      expect(v).toBeCloseTo(170 / 300);
      expect(v).not.toBeCloseTo((0.4 + 0.9) / 2);
    });

    it('resolves to null rather than Infinity when the denominator is zero', async () => {
      const v = await resolveBinding(
        { kind: 'ratio', numerator: { kind: 'const', value: 5 }, denominator: { kind: 'const', value: 0 } },
        siteContext(null),
      );
      expect(v).toBeNull();
    });

    // A missing property must read as no value rather than spread into the result.
    it('resolves to null when a side is not numeric', async () => {
      const v = await resolveBinding(
        {
          kind: 'ratio',
          numerator: { kind: 'property', thing: 'vilA', property: 'missing' },
          denominator: { kind: 'const', value: 10 },
        },
        siteContext(null),
      );
      expect(v).toBeNull();
    });

    it('gives each compared Thing its own value in a computed column', async () => {
      const rows = (await resolveBinding(
        { kind: 'compareEntities', properties: [], computed: [{ key: 'utilization', value: utilization }] },
        siteContext(null),
      )) as Record<string, unknown>[];
      expect(rows).toHaveLength(2);
      expect(rows.find((r) => r.name === 'V-A')!.utilization).toBeCloseTo(0.4);
      expect(rows.find((r) => r.name === 'V-B')!.utilization).toBeCloseTo(0.9);
    });

    it('leaves a computed column null for a Thing with no members to measure', async () => {
      const context = siteContext(null);
      const empty: VosThing = { Id: 'vilC', Name: 'V-C', Properties: {} };
      context.index = buildModelIndex(
        [...context.index.byId.values(), empty],
        [...context.index.relationships, { Id: 'vilC-is', Name: 'vilC is arch-vil',
          SubjectId: 'vilC', PredicateId: 'is', TargetId: 'arch-vil', Properties: {} }],
      );
      const rows = (await resolveBinding(
        { kind: 'compareEntities', properties: [], computed: [{ key: 'utilization', value: utilization }] },
        context,
      )) as Record<string, unknown>[];
      expect(rows.find((r) => r.name === 'V-C')!.utilization).toBeNull();
    });
  });

  describe('filterRows', () => {
    const rows = [
      { id: 'a1', name: 'THING-1001', grouping: 'alpha', rank: 3 },
      { id: 'a2', name: 'THING-2002', grouping: 'beta', rank: 1 },
    ];

    it('returns rows unchanged for an empty query', () => {
      expect(filterRows(rows, '')).toBe(rows);
      expect(filterRows(rows, '   ')).toBe(rows);
    });

    it('matches case-insensitively across all values by default', () => {
      expect(filterRows(rows, 'alpha').map((r) => r.id)).toEqual(['a1']);
      expect(filterRows(rows, 'thing-2002').map((r) => r.id)).toEqual(['a2']);
      expect(filterRows(rows, '1').map((r) => r.id)).toEqual(['a1', 'a2']); // matches rank 1 and THING-1001
    });

    it('restricts matching to the given keys', () => {
      // "1" is in a name, and the name is not a search key here.
      expect(filterRows(rows, '1', ['grouping'])).toEqual([]);
      expect(filterRows(rows, 'bet', ['grouping']).map((r) => r.id)).toEqual(['a2']);
    });
  });
});

// An identifier stored as text, such as a door number, must not be summed or ranked as a measurement;
// the platform already sends a text property as text and every numeric type as a number.
describe('a text property is not a number', () => {
  // GATE-3 stores its door number as text; GATE-7 has a real reading.
  function gateContext(): ResolveContext {
    const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({
      Id, Name, Properties,
    });
    const things: VosThing[] = [
      t('is', 'is'), t('arch-gate', 'Gate'),
      t('gate3', 'GATE-3', { door_number: '4711', open_ratio: 0.25, powered: true }),
      t('gate7', 'GATE-7', { door_number: '0815', open_ratio: 0.75, powered: false }),
    ];
    const relationship = (SubjectId: string, TargetId: string): VosRelationship => ({
      Id: `${SubjectId}-is-${TargetId}`, Name: `${SubjectId} is ${TargetId}`,
      SubjectId, PredicateId: 'is', TargetId, Properties: {},
    });
    return {
      index: buildModelIndex(things, [relationship('gate3', 'arch-gate'), relationship('gate7', 'arch-gate')]),
      scopeId: null,
      compareArchetype: 'arch-gate',
      reads: brokerModelReads(),
    };
  }

  it('a property binding on a text property gives a widget no number to show', async () => {
    const context = { ...gateContext(), scopeId: 'gate3' };
    const v = await resolveBinding({ kind: 'property', thing: '$scope', property: 'door_number' }, context);
    expect(asNumber(v)).toBeNull();
  });

  it('a property binding hands over a text property as the text it holds', async () => {
    const chosen = await resolveBinding({ kind: 'property', thing: '$scope', property: 'door_number' }, { ...gateContext(), scopeId: 'gate3' });
    const named = await resolveBinding({ kind: 'property', thing: 'gate7', property: 'door_number' }, gateContext());

    expect([chosen, named]).toEqual(['4711', '0815']);
  });

  it('a property binding still reads true and false as 1 and 0', async () => {
    const powered = await resolveBinding({ kind: 'property', thing: 'gate3', property: 'powered' }, gateContext());
    const unpowered = await resolveBinding({ kind: 'property', thing: '$scope', property: 'powered' }, { ...gateContext(), scopeId: 'gate7' });

    expect([powered, unpowered]).toEqual([1, 0]);
  });

  it('a property binding over every compared Thing averages the numbers and leaves out the Things holding text', async () => {
    const ratio = await resolveBinding({ kind: 'property', thing: '$scope', property: 'open_ratio' }, gateContext());
    const doorNumber = await resolveBinding({ kind: 'property', thing: '$scope', property: 'door_number' }, gateContext());

    expect(ratio).toBeCloseTo(0.5);
    expect(doorNumber).toBeNull();
  });

  it('an aggregate over a text property averages nothing, not the parsed codes', async () => {
    const v = await resolveBinding(
      { kind: 'aggregate', archetype: 'arch-gate', reduction: 'average', property: 'door_number' },
      gateContext(),
    );
    expect(v).toBe(0);
  });

  it('a compareEntities column over a text property holds no number', async () => {
    const rows = (await resolveBinding(
      { kind: 'compareEntities', properties: ['door_number'] },
      gateContext(),
    )) as Record<string, unknown>[];
    expect(rows.every((r) => Number.isNaN(r.door_number))).toBe(true);
  });

  it('an ordered filter on a text property matches nothing', async () => {
    const v = await resolveBinding(
      { kind: 'aggregate', archetype: 'arch-gate', reduction: 'count', where: [{ property: 'door_number', operator: '>', value: 1000 }] },
      gateContext(),
    );
    expect(v).toBe(0);
  });

  it('still reads a number, and still counts a boolean as one or nothing', async () => {
    const average = await resolveBinding(
      { kind: 'aggregate', archetype: 'arch-gate', reduction: 'average', property: 'open_ratio' },
      gateContext(),
    );
    expect(average).toBeCloseTo(0.5);
    const powered = await resolveBinding(
      { kind: 'aggregate', archetype: 'arch-gate', reduction: 'sum', property: 'powered' },
      gateContext(),
    );
    expect(powered).toBe(1);
  });
});

describe('service bindings carry the selected scope', () => {
  beforeEach(() => vi.clearAllMocks());

  const binding = {
    kind: 'service' as const,
    endpoint: '/api/endpoints/metrics',
    body: { view: 'yield-series', scope: '$scope' },
    select: 'series',
  };

  it('replaces $scope with the selected entity id', async () => {
    vi.mocked(apiClient.post).mockResolvedValue({ series: [1, 2, 3] });

    const v = await resolveBinding(binding, contextFor('vil1'));

    expect(apiClient.post).toHaveBeenCalledWith('/api/endpoints/metrics', {
      view: 'yield-series',
      scope: 'vil1',
    });
    expect(v).toEqual([1, 2, 3]);
  });

  it('reads through the read function, never through the application’s press', async () => {
    vi.mocked(apiClient.post).mockResolvedValue({ series: [4] });
    const press = vi.fn();
    const context = contextFor('vil1');

    const value = await resolveBinding(binding, { ...context, reads: { ...context.reads, press } });

    expect(value).toEqual([4]);
    expect(press).not.toHaveBeenCalled();
  });

  it('sends a null scope when All is selected, so the service answers for everything', async () => {
    vi.mocked(apiClient.post).mockResolvedValue({ series: [] });

    await resolveBinding(binding, contextFor(null));

    expect(apiClient.post).toHaveBeenCalledWith('/api/endpoints/metrics', {
      view: 'yield-series',
      scope: null,
    });
  });

  it('leaves a body with no placeholder untouched', async () => {
    vi.mocked(apiClient.post).mockResolvedValue({ rows: [] });

    await resolveBinding({ ...binding, body: { view: 'visit-schedule' }, select: 'rows' }, contextFor('vil1'));

    expect(apiClient.post).toHaveBeenCalledWith('/api/endpoints/metrics', { view: 'visit-schedule' });
  });
});

// The target comes from the range that judges the balance, never from the specification, which would be
// wrong the day the range moves.
describe('verdict binding', () => {
  const ENERGY_STATES = [
    { state: 'EnergyNetPositive', reads: '{value} of assumed consumption — meets the {target} target' },
    { state: 'EnergyShortOfTarget', reads: '{value} of assumed consumption — short of the {target} target' },
    { state: 'EnergyNotAssessed', reads: 'not assessed' },
  ];

  function range(Name: string, Criteria: string, comparisons: CriteriaComparisonDto[]): RangeDto {
    return { Name, Criteria, IsInherited: true, ActiveBindings: 0, Bindings: [], Comparisons: comparisons };
  }

  const ENERGY_RANGES: RangeDto[] = [
    range('EnergyNetPositive', 'percentOfConsumption IS KNOWN AND percentOfConsumption >= 100',
      [{ PropertyName: 'percentOfConsumption', Operator: '>=', Value: 100 }]),
    range('EnergyShortOfTarget', 'percentOfConsumption IS KNOWN AND percentOfConsumption < 100',
      [{ PropertyName: 'percentOfConsumption', Operator: '<', Value: 100 }]),
    range('EnergyNotAssessed', 'percentOfConsumption IS UNKNOWN', []),
  ];

  /** The ranges sit on the SiteStudy archetype, so every study reads them as inherited. */
  function rangesResponse(ranges: RangeDto[]): ThingRangesResponse {
    return {
      ThingId: 'study1',
      ThingName: 'Site Study',
      OwnRanges: [],
      InheritedRanges: [{ SourceId: 'arch-study', SourceName: 'SiteStudy', Ranges: ranges, Inherited: [] }],
    };
  }

  function studyContext(properties: Record<string, unknown>): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'arch-study', Name: 'SiteStudy', Properties: {}, IsArchetype: true },
      { Id: 'study1', Name: 'Site Study', Properties: properties },
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: 'study1 is arch-study', SubjectId: 'study1', PredicateId: 'is', TargetId: 'arch-study', Properties: {} },
    ];
    return { index: buildModelIndex(things, relationships), scopeId: 'study1', reads: brokerModelReads() };
  }

  function holding(...states: string[]) {
    vi.mocked(stateApi.getThingsInState).mockImplementation(async (state: string) =>
      ({ Things: states.includes(state) ? [{ Id: 'study1', Name: 'Site Study', Properties: {} }] : [] }) as never,
    );
  }

  const binding = { kind: 'verdict', thing: 'study1', states: ENERGY_STATES } as Binding;

  beforeEach(() => {
    vi.mocked(rangeApi.getAll).mockReset().mockResolvedValue(rangesResponse(ENERGY_RANGES));
  });

  it('names the target a clearing value was judged against', async () => {
    holding('EnergyNetPositive');

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 112 })) as Row[];

    expect(rows).toEqual([{
      state: 'EnergyNetPositive',
      reads: ENERGY_STATES[0].reads,
      property: 'percentOfConsumption',
      operator: '>=',
      target: 100,
      value: 112,
    }]);
  });

  it('names the target a value that fell short was judged against', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 73 })) as Row[];

    expect(rows).toEqual([{
      state: 'EnergyShortOfTarget',
      reads: ENERGY_STATES[1].reads,
      property: 'percentOfConsumption',
      operator: '<',
      target: 100,
      value: 73,
    }]);
  });

  // The states exist so a site nobody assessed is not read as a site that failed.
  it('reports a withheld verdict as withheld, with no target and no value', async () => {
    holding('EnergyNotAssessed');

    const rows = await resolveBinding(binding, studyContext({})) as Row[];

    expect(rows).toEqual([{
      state: 'EnergyNotAssessed',
      reads: ENERGY_STATES[2].reads,
      property: null,
      operator: null,
      target: null,
      value: null,
    }]);
  });

  it('reports no verdict at all when the study holds none of the candidates', async () => {
    holding();

    expect(await resolveBinding(binding, studyContext({ percentOfConsumption: 73 }))).toEqual([]);
  });

  // Ranges are independent criteria, so several can hold together.
  it('reports every verdict the study holds, not the first', async () => {
    holding('EnergyNetPositive', 'EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 100 })) as Row[];

    expect(rows.map((r) => r.state)).toEqual(['EnergyNetPositive', 'EnergyShortOfTarget']);
  });

  // The side a borderline value falls on is the range's answer, never one the view recomputes.
  it('takes the verdict from the state the study holds, not from comparing the value itself', async () => {
    holding('EnergyNetPositive');

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 100 })) as Row[];

    expect(rows).toHaveLength(1);
    expect(rows[0].state).toBe('EnergyNetPositive');
  });

  it('names the moved target when the range moves, with no change to the specification', async () => {
    holding('EnergyShortOfTarget');
    vi.mocked(rangeApi.getAll).mockResolvedValue(rangesResponse([
      range('EnergyShortOfTarget', 'percentOfConsumption IS KNOWN AND percentOfConsumption < 90',
        [{ PropertyName: 'percentOfConsumption', Operator: '<', Value: 90 }]),
    ]));

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 73 })) as Row[];

    expect(rows[0].target).toBe(90);
  });

  // The verdict is the model's answer and the target only goes with it, so a failed range read must not
  // cost the reader the verdict as well.
  it('still reads every verdict when the range read fails outright', async () => {
    holding('EnergyShortOfTarget');
    vi.mocked(rangeApi.getAll).mockRejectedValue(new Error('broker unreachable'));

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 73 })) as Row[];

    expect(rows).toEqual([{
      state: 'EnergyShortOfTarget',
      reads: ENERGY_STATES[1].reads,
      property: null,
      operator: null,
      target: null,
      value: null,
    }]);
  });

  // Not the same as the withheld verdict: here a range did judge the balance, and the value it
  // judged is not on the study to show.
  it('names the target but no value when the study carries no value for the judged property', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({})) as Row[];

    expect(rows[0]).toMatchObject({ property: 'percentOfConsumption', target: 100, value: null });
  });

  describe('figures the wording names by their property', () => {
    const naming = (reads: string) => ({ kind: 'verdict', thing: 'study1', states: [{ state: 'EnergyNotAssessed', reads }] }) as Binding;

    it('answers each from the judged Thing, also where the range compares nothing', async () => {
      holding('EnergyNotAssessed');

      const rows = await resolveBinding(
        naming('{panels:integer} panels on {hectares} hectares'), studyContext({ panels: 40, hectares: 1.5, springs: 3 }),
      ) as Row[];

      expect(rows[0]).toMatchObject({ value: null, target: null, figures: { panels: 40, hectares: 1.5 } });
    });

    it('answers a text as the model holds it, and an empty text as no value', async () => {
      holding('EnergyNotAssessed');
      const wording = '{"en": "the northern basin", "de": "das nördliche Becken"}';

      const rows = await resolveBinding(
        naming('{basin}, {spring} and {reservoir}'), studyContext({ basin: wording, spring: 'Upper spring', reservoir: '' }),
      ) as Row[];

      expect(rows[0].figures).toEqual({ basin: wording, spring: 'Upper spring', reservoir: null });
    });

    it('answers no figure for a property that has no value yet, and leaves out a name no property has', async () => {
      holding('EnergyNotAssessed');

      const rows = await resolveBinding(naming('{panels} and {pannels}'), studyContext({ panels: null })) as Row[];

      expect(rows[0].figures).toEqual({ panels: null });
    });

    it('knows a figure the kind of the judged Thing works out before it has a value', async () => {
      holding('EnergyNotAssessed');
      const context = studyContext({});
      const kind = context.index.byId.get('arch-study')!;
      kind.DerivedProperties = { panels: { Expression: 'hectares * 4' } } as VosThing['DerivedProperties'];

      const rows = await resolveBinding(naming('{panels}'), context) as Row[];

      expect(rows[0].figures).toEqual({ panels: null });
    });
  });

  it('reports no verdict when the specification names a thing the model does not hold', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(
      { kind: 'verdict', thing: 'no-such-study', states: ENERGY_STATES } as Binding,
      studyContext({ percentOfConsumption: 73 }),
    );

    expect(rows).toEqual([]);
  });

  it('names no target when the range that judged the study cannot be read', async () => {
    holding('EnergyShortOfTarget');
    vi.mocked(rangeApi.getAll).mockResolvedValue(rangesResponse([]));

    const rows = await resolveBinding(binding, studyContext({ percentOfConsumption: 73 })) as Row[];

    expect(rows[0]).toMatchObject({ state: 'EnergyShortOfTarget', target: null, value: null });
  });

  // A results page reads several balances of one study, whose ranges all sit on its archetype.
  it('asks for one study\'s ranges once however many balances a refresh reads', async () => {
    holding('EnergyShortOfTarget');
    const shared: ResolveContext = {
      ...studyContext({ percentOfConsumption: 73 }),
      reads: brokerModelReads(),
    };

    await resolveBinding(binding, shared);
    await resolveBinding(binding, shared);

    expect(vi.mocked(rangeApi.getAll)).toHaveBeenCalledTimes(1);
  });

  it('reads the ranges of the selected scope entity when the specification names no thing', async () => {
    holding('EnergyShortOfTarget');

    await resolveBinding({ kind: 'verdict', states: ENERGY_STATES } as Binding, studyContext({ percentOfConsumption: 73 }));

    expect(rangeApi.getAll).toHaveBeenCalledWith('study1');
  });

  describe('a study the scope reaches rather than the scope itself', () => {
    /** Scoped to the site, as a page per submission must be: the programmes and hazards it lists are
     *  related to the site, and the ranges judging its balances sit on the study one relationship away. */
    function siteContext(studies: { name: string; properties: Record<string, unknown> }[]): ResolveContext {
      const things: VosThing[] = [
        { Id: 'is', Name: 'is', Properties: {} },
        { Id: 'studies', Name: 'studies', Properties: {} },
        { Id: 'arch-study', Name: 'SiteStudy', Properties: {}, IsArchetype: true },
        { Id: 'arch-site', Name: 'Site', Properties: {}, IsArchetype: true },
        { Id: 'site1', Name: 'Submitted site', Properties: {} },
        ...studies.map((s) => ({ Id: s.name, Name: s.name, Properties: s.properties })),
      ];
      const relationships: VosRelationship[] = [
        { Id: 'r-site', Name: 'site1 is arch-site', SubjectId: 'site1', PredicateId: 'is', TargetId: 'arch-site', Properties: {} },
        ...studies.flatMap((s) => [
          { Id: `${s.name}-is`, Name: `${s.name} is arch-study`, SubjectId: s.name, PredicateId: 'is', TargetId: 'arch-study', Properties: {} },
          { Id: `${s.name}-studies`, Name: `${s.name} studies site1`, SubjectId: s.name, PredicateId: 'studies', TargetId: 'site1', Properties: {} },
        ]),
      ];
      return { index: buildModelIndex(things, relationships), scopeId: 'site1', reads: brokerModelReads() };
    }

    /** The outer `holding` speaks for the study alone; a walk asks about the site and about more
     *  than one study, so these tests say who is in the state instead. */
    function membersOf(state: string, ...names: string[]) {
      vi.mocked(stateApi.getThingsInState).mockImplementation(async (asked: string) =>
        ({ Things: asked === state ? names.map((name) => ({ Id: name, Name: name, Properties: {} })) : [] }) as never,
      );
    }

    const toTheStudy = [{ predicate: 'studies', direction: 'in' as const }];

    it('judges the study that studies the scoped site', async () => {
      membersOf('EnergyShortOfTarget', 'study1');

      const rows = await resolveBinding(
        { kind: 'verdict', states: ENERGY_STATES, via: toTheStudy } as Binding,
        siteContext([{ name: 'study1', properties: { percentOfConsumption: 73 } }]),
      ) as Row[];

      expect(rows).toEqual([{
        state: 'EnergyShortOfTarget',
        reads: ENERGY_STATES[1].reads,
        property: 'percentOfConsumption',
        operator: '<',
        target: 100,
        value: 73,
      }]);
    });

    // The site holds the state here, so a walk that fell back to where it started would report a verdict.
    it('reports nothing when the walk reaches no Thing', async () => {
      membersOf('EnergyShortOfTarget', 'site1');

      const rows = await resolveBinding(
        { kind: 'verdict', states: ENERGY_STATES, via: [{ predicate: 'surveys', direction: 'in' }] } as Binding,
        siteContext([{ name: 'study1', properties: { percentOfConsumption: 73 } }]),
      );

      expect(rows).toEqual([]);
    });

    // Asserted in the reverse of the order they are judged in, so the reading is the model's
    // rather than the relationship list's.
    it('judges every study the walk reaches, in name order', async () => {
      membersOf('EnergyShortOfTarget', 'study1', 'study2');

      const rows = await resolveBinding(
        { kind: 'verdict', states: ENERGY_STATES, via: toTheStudy } as Binding,
        siteContext([
          { name: 'study2', properties: { percentOfConsumption: 61 } },
          { name: 'study1', properties: { percentOfConsumption: 73 } },
        ]),
      ) as Row[];

      expect(rows.map((r) => r.value)).toEqual([73, 61]);
    });
  });
});

describe('a Thing reference resolves the same way whichever binding reads it', () => {
  const AMBIGUOUS = 'shared-key';

  /** One Thing's name is another Thing's identifier — the only model that tells the two lookup
   *  orders apart. */
  function ambiguous(): ResolveContext {
    const things: VosThing[] = [
      { Id: AMBIGUOUS, Name: 'Identified plot', Properties: { area: 10 } },
      { Id: 'named-plot', Name: AMBIGUOUS, Properties: { area: 20 } },
    ];
    return { index: buildModelIndex(things, []), scopeId: null, reads: brokerModelReads() };
  }

  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('reads the Thing the identifier names, not the Thing of that name', async () => {
    const value = await resolveBinding({ kind: 'property', thing: AMBIGUOUS, property: 'area' }, ambiguous());

    expect(value).toBe(10);
  });

  it('reads the selected scope entity for a binding that names $scope', async () => {
    const value = await resolveBinding(
      { kind: 'property', thing: '$scope', property: 'area' },
      { ...ambiguous(), scopeId: 'named-plot' },
    );

    expect(value).toBe(20);
  });
});

// The platform narrows a state's answer itself, so the browser does not read every Thing in a state and
// discard most of them.
describe('state bindings ask the server to narrow', () => {
  beforeEach(() => vi.clearAllMocks());

  const BUILDING_SCOPE = { viaPredicate: 'contains', direction: 'out' as const };
  const SPRING_SCOPE = { viaPredicate: 'feeds', direction: 'in' as const };

  function estateContext(scopeId: string | null): ResolveContext {
    const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing =>
      ({ Id, Name, Properties });
    const things: VosThing[] = [
      t('is', 'is'), t('contains', 'contains'), t('feeds', 'feeds'),
      t('arch-building', 'Building', { storeys: 5 }),
      t('arch-reading', 'Reading'),
      t('site1', 'SITE-1'), t('site2', 'SITE-2'), t('spring1', 'SPRING-1'), t('spring2', 'SPRING-2'),
      t('b1', 'BLD-1', { area: 3 }), t('b2', 'BLD-2', { area: 7 }), t('b3', 'BLD-3', { area: 1 }),
      t('r1', 'RDG-1'), t('r2', 'RDG-2'),
    ];
    const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
      Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: `${SubjectId} ${PredicateId} ${TargetId}`,
      SubjectId, PredicateId, TargetId, Properties: {},
    });
    const relationships = [
      relationship('b1', 'is', 'arch-building'), relationship('b2', 'is', 'arch-building'), relationship('b3', 'is', 'arch-building'),
      relationship('r1', 'is', 'arch-reading'), relationship('r2', 'is', 'arch-reading'),
      relationship('site1', 'contains', 'b1'), relationship('site1', 'contains', 'b2'), relationship('site2', 'contains', 'b3'),
      relationship('r1', 'feeds', 'spring1'), relationship('r2', 'feeds', 'spring2'),
    ];
    return {
      index: buildModelIndex(declared(things, relationships), relationships),
      scopeId,
      compareArchetype: 'Site',
      reads: brokerModelReads(),
    };
  }

  const answered = (Things: { Id: string; Name: string }[]) => ({ StateName: 'flagged', Things });
  const counted = (Count: number) => ({ StateName: 'flagged', Count });

  it('names the archetype as a type rather than filtering the answer', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(counted(1));
    const count = await resolveBinding(
      { kind: 'stateCount', state: 'flagged', archetype: 'arch-building' },
      estateContext(null),
    );
    expect(count).toBe(1);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.objectContaining({ type: 'arch-building' }));
  });

  // The server walks the containment, so counting again here would walk it twice, and the second walk
  // would disagree whenever the browser's copy of the model is behind.
  it('sends an outgoing scope as a container and shows the number that arrives', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(counted(1));
    const count = await resolveBinding(
      { kind: 'stateCount', state: 'flagged', scope: BUILDING_SCOPE },
      estateContext('site1'),
    );
    expect(count).toBe(1);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.objectContaining({ within: 'site1' }));
    expect(vi.mocked(stateApi.getThingsInState).mock.calls[0][1]).not.toHaveProperty('withinPredicate');
  });

  it('sends no container when every compare entity is selected', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(counted(2));
    const count = await resolveBinding(
      { kind: 'stateCount', state: 'flagged', scope: BUILDING_SCOPE },
      estateContext(null),
    );
    expect(count).toBe(2);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.not.objectContaining({ within: 'site1' }));
  });

  // The endpoint walks outward from a container only, so a scope pointing inward is still walked here.
  it('keeps an inbound scope narrowing here', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(answered([{ Id: 'r1', Name: 'RDG-1' }, { Id: 'r2', Name: 'RDG-2' }]));
    const count = await resolveBinding(
      { kind: 'stateCount', state: 'flagged', scope: SPRING_SCOPE },
      estateContext('spring1'),
    );
    expect(count).toBe(1);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.not.objectContaining({ within: 'spring1' }));
  });

  it('asks for the state a funnel stage excludes as one that disqualifies, in the same request', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(answered([{ Id: 'b1', Name: 'BLD-1' }]));
    const rows = await rowsOf(
      { kind: 'stateList', state: 'flagged', excludeState: 'cleared', archetype: 'arch-building' },
      estateContext(null),
    );
    expect(rows.map((r) => r.id)).toEqual(['b1']);
    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(1);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.objectContaining({ notIn: ['cleared'] }));
  });

  it('asks the server for the rows a limited list shows', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(answered([{ Id: 'b1', Name: 'BLD-1' }, { Id: 'b2', Name: 'BLD-2' }]));
    const rows = await rowsOf(
      { kind: 'stateList', state: 'flagged', archetype: 'arch-building', limit: 2, scope: BUILDING_SCOPE },
      estateContext('site1'),
    );
    expect(rows).toHaveLength(2);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.objectContaining({ limit: 2 }));
  });

  // A cap the server applies takes the first rows of its answer, which is the wrong two when the
  // scope is still narrowed here afterwards.
  it('caps an inbound-scoped list only after narrowing it here', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(
      answered([{ Id: 'r2', Name: 'RDG-2' }, { Id: 'r1', Name: 'RDG-1' }]),
    );
    const rows = await rowsOf(
      { kind: 'stateList', state: 'flagged', limit: 1, scope: SPRING_SCOPE },
      estateContext('spring1'),
    );
    expect(rows.map((r) => r.id)).toEqual(['r1']);
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('flagged', expect.not.objectContaining({ limit: 1 }));
  });

  it('gives two widgets narrowing one state differently their own answers', async () => {
    vi.mocked(stateApi.getThingsInState).mockImplementation(async (_state: string, narrowing?: { type?: string }) =>
      counted(narrowing?.type === 'arch-building' ? 1 : 2),
    );
    const context = estateContext(null);
    const [orders, everything] = await Promise.all([
      resolveBinding({ kind: 'stateCount', state: 'flagged', archetype: 'arch-building' }, context),
      resolveBinding({ kind: 'stateCount', state: 'flagged' }, context),
    ]);
    expect(orders).toBe(1);
    expect(everything).toBe(2);
    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(2);
  });

  // The binding names its columns so the platform can send each row complete. A value inherited up the
  // `is` chain arrives like an owned one, which the platform's own tests check; this checks the layout.
  it('asks for the columns its rows carry, and lays out what comes back', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({
      StateName: 'flagged',
      Things: [{ Id: 'b1', Name: 'BLD-1', Properties: { area: 3, storeys: 5 } }],
    });

    const rows = await rowsOf(
      { kind: 'stateList', state: 'flagged', archetype: 'arch-building', properties: ['area', 'storeys'] },
      estateContext(null),
    );

    expect(stateApi.getThingsInState)
      .toHaveBeenCalledWith('flagged', expect.objectContaining({ properties: ['area', 'storeys'] }));
    expect(rows[0]).toMatchObject({ id: 'b1', name: 'BLD-1', area: 3, storeys: 5 });
  });

  it('carries only what arrived, never what the index still holds', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({
      StateName: 'flagged',
      Things: [{ Id: 'b1', Name: 'BLD-1', Properties: { area: 3 } }],
    });

    const rows = await rowsOf(
      { kind: 'stateList', state: 'flagged', archetype: 'arch-building', properties: ['area'] },
      estateContext(null), // where b1 also holds `storeys`, inherited from its archetype
    );

    expect(rows[0]).toEqual({ id: 'b1', name: 'BLD-1', area: 3 });
  });

  it('asks for no properties when the binding names none', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue(answered([{ Id: 'b1', Name: 'BLD-1' }]));

    const rows = await rowsOf({ kind: 'stateList', state: 'flagged', archetype: 'arch-building' }, estateContext(null));

    expect(stateApi.getThingsInState)
      .toHaveBeenCalledWith('flagged', expect.not.objectContaining({ properties: expect.anything() }));
    expect(rows[0]).toEqual({ id: 'b1', name: 'BLD-1' });
  });

  // A computed column walks relationships from the row's Thing, which the state endpoint does not
  // answer, so it still resolves here.
  it('derives a computed column beside the columns that arrived', async () => {
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({
      StateName: 'flagged',
      Things: [{ Id: 'b1', Name: 'BLD-1', Properties: { area: 3 } }],
    });

    const rows = await rowsOf({
      kind: 'stateList',
      state: 'flagged',
      archetype: 'arch-building',
      properties: ['area'],
      computed: [{ key: 'site', value: { kind: 'related', via: [{ predicate: 'contains', direction: 'in' }] } }],
    }, estateContext(null));

    expect(rows[0]).toMatchObject({ id: 'b1', area: 3, site: 'SITE-1' });
  });

  describe('a count asks for the number', () => {
    function countingReads(count: number): ModelReads & { asked: StateNarrowing[] } {
      const asked: StateNarrowing[] = [];
      return {
        asked,
        thingsInState: async (state, narrowing) => {
          asked.push(narrowing ?? {});
          return { StateName: state, Count: count };
        },
        thingRanges: async () => null,
        aggregate: () => Promise.reject(new Error('not read here')),
        fromService: async () => null,
        reduce: () => Promise.reject(new Error('not read here')),
      };
    }

    it('answers with the count the platform gave, not the length of a list', async () => {
      const reads = countingReads(403);
      const count = await resolveBinding(
        { kind: 'stateCount', state: 'flagged', archetype: 'arch-building' },
        { ...estateContext(null), reads },
      );
      expect(count).toBe(403);
      expect(reads.asked).toEqual([expect.objectContaining({ countOnly: true, type: 'arch-building' })]);
      expect(reads.asked[0]).not.toHaveProperty('limit');
    });

    it('sends an outward scope as the container of the counting request', async () => {
      const reads = countingReads(2);
      const count = await resolveBinding(
        { kind: 'stateCount', state: 'flagged', scope: BUILDING_SCOPE },
        { ...estateContext('site1'), reads },
      );
      expect(count).toBe(2);
      expect(reads.asked[0]).toMatchObject({ countOnly: true, within: 'site1' });
      expect(reads.asked[0]).not.toHaveProperty('withinPredicate');
    });

    // Nought is how an empty state reads, and a read that answered no number is not that.
    it('refuses an answer carrying no count rather than reading it as nought', async () => {
      const reads: ModelReads = {
        ...countingReads(0),
        thingsInState: async (state) => ({ StateName: state }),
      };
      await expect(resolveBinding({ kind: 'stateCount', state: 'flagged' }, { ...estateContext(null), reads }))
        .rejects.toThrow('could not be read');
    });

    it('names the state a funnel stage excludes as one that disqualifies', async () => {
      const reads = countingReads(5);
      await resolveBinding(
        { kind: 'stateCount', state: 'flagged', excludeState: 'cleared' },
        { ...estateContext(null), reads },
      );
      expect(reads.asked[0]).toMatchObject({ countOnly: true, notIn: ['cleared'] });
    });

    it('keeps reading members for an inward scope and counts what the scope reaches', async () => {
      const asked: StateNarrowing[] = [];
      const reads: ModelReads = {
        ...countingReads(0),
        thingsInState: async (state, narrowing) => {
          asked.push(narrowing ?? {});
          return { StateName: state, Things: [{ Id: 'r1', Name: 'RDG-1' }, { Id: 'r2', Name: 'RDG-2' }] };
        },
      };
      const count = await resolveBinding(
        { kind: 'stateCount', state: 'flagged', scope: SPRING_SCOPE },
        { ...estateContext('spring1'), reads },
      );
      expect(count).toBe(1);
      expect(asked[0]).not.toHaveProperty('countOnly');
    });

    it('asks once for two counts narrowed the same way, and twice for a count beside a list', async () => {
      vi.mocked(stateApi.getThingsInState).mockImplementation(async (state, narrowing) =>
        narrowing?.countOnly ? { StateName: state, Count: 1 } : answered([{ Id: 'b1', Name: 'BLD-1' }]),
      );
      const context = estateContext(null);
      await Promise.all([
        resolveBinding({ kind: 'stateCount', state: 'flagged', archetype: 'arch-building' }, context),
        resolveBinding({ kind: 'stateCount', state: 'flagged', archetype: 'arch-building' }, context),
      ]);
      expect(stateApi.getThingsInState).toHaveBeenCalledTimes(1);

      await Promise.all([
        resolveBinding({ kind: 'stateCount', state: 'flagged' }, context),
        resolveBinding({ kind: 'stateList', state: 'flagged' }, context),
      ]);
      expect(stateApi.getThingsInState).toHaveBeenCalledTimes(3);
    });
  });
});

// A dashboard's series is the platform's reduction into time buckets, at the bucket size the widget asks for.
describe('timeseries reads the platform bucketed aggregate', () => {
  const SITE_SCOPE = { viaPredicate: 'contains', direction: 'out' as const };

  function seriesContext(scopeId: string | null): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'contains', Name: 'contains', Properties: {} },
      { Id: 'arch-building', Name: 'Building', Properties: {} },
      { Id: 'site1', Name: 'SITE-1', Properties: {} },
    ];
    const relationships: VosRelationship[] = [{
      Id: 'site1-contains-o1', Name: 'site1 contains o1',
      SubjectId: 'site1', PredicateId: 'contains', TargetId: 'b1', Properties: {},
    }];
    return { index: buildModelIndex(declared(things, relationships), relationships), scopeId, reads: brokerModelReads() };
  }

  const QUARTER_HOUR = 900;
  const trace: Binding = {
    kind: 'timeseries', archetype: 'arch-building', happenedAt: 'recorded_at', property: 'volume',
    reduction: 'sum', bucketSeconds: QUARTER_HOUR, buckets: 32,
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(temporalApi.aggregate).mockResolvedValue({
      Buckets: [1, 2, 3], FirstBucketStart: '2026-08-23T00:00:00Z', BucketSeconds: QUARTER_HOUR, UnusableMembers: 0,
    });
  });

  it('reduces the named measure over the named instant', async () => {
    await resolveBinding(trace, seriesContext(null));
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({
      function: 'Sum', memberType: 'arch-building', timestampProperty: 'recorded_at', measureProperty: 'volume',
    }));
  });

  // A count reduces members, so naming a measure would ask the platform to reduce a value the
  // question is not about.
  it('names no measure when it is counting members', async () => {
    await resolveBinding({ ...trace, reduction: 'count', property: 'volume' } as Binding, seriesContext(null));
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({ function: 'Count' }));
    expect(vi.mocked(temporalApi.aggregate).mock.calls[0][0].measureProperty).toBeUndefined();
  });

  it('asks for a window as wide as the buckets it wants', async () => {
    await resolveBinding(trace, seriesContext(null));
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({
      windowSeconds: QUARTER_HOUR * 32, bucketSeconds: QUARTER_HOUR,
    }));
  });

  it('keeps the platform order, oldest bucket first', async () => {
    expect(await resolveBinding(trace, seriesContext(null))).toEqual([1, 2, 3]);
  });

  // A window equal to its bucket is the trailing-window figure a tile shows, and it comes from the
  // same question the trace above it asks.
  it('resolves a single bucket as the number a tile shows', async () => {
    vi.mocked(temporalApi.aggregate).mockResolvedValue({
      Buckets: [42], FirstBucketStart: '2026-08-23T00:00:00Z', BucketSeconds: 3600, UnusableMembers: 0,
    });
    const value = await resolveBinding(
      { ...trace, bucketSeconds: 3600, buckets: 1 } as Binding,
      seriesContext(null),
    );
    expect(value).toBe(42);
  });

  it('sends the selected compare entity as the container', async () => {
    await resolveBinding({ ...trace, scope: SITE_SCOPE } as Binding, seriesContext('site1'));
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({ within: 'site1' }));
    expect(vi.mocked(temporalApi.aggregate).mock.calls[0][0]).not.toHaveProperty('withinPredicate');
  });

  it('sends no container when every compare entity is selected', async () => {
    await resolveBinding({ ...trace, scope: SITE_SCOPE } as Binding, seriesContext(null));
    expect(vi.mocked(temporalApi.aggregate).mock.calls[0][0].within).toBeUndefined();
  });

  // The endpoint walks outward from a container only, and answering as though the scope had been
  // applied would put another site's numbers on this site's page.
  it('refuses an inbound scope rather than ignoring it', async () => {
    const value = await resolveBinding(
      { ...trace, scope: { viaPredicate: 'feeds', direction: 'in' } } as Binding,
      seriesContext('site1'),
    );
    expect(value).toBeNull();
    expect(temporalApi.aggregate).not.toHaveBeenCalled();
  });

  it('resolves to nothing when the platform refuses the question', async () => {
    vi.mocked(temporalApi.aggregate).mockRejectedValue(new Error('unknown reduction'));
    expect(await resolveBinding(trace, seriesContext(null))).toBeNull();
  });
});

// Every input says where it came from, read off the model rather than off
// the property's name.
describe('the working behind a figure', () => {
  const study = (definitions: Record<string, unknown>, own: Record<string, unknown> = {}) => {
    const things = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'studies', Name: 'studies', Properties: {} },
      { Id: 'arch-study', Name: 'SiteStudy', IsArchetype: true, Properties: {}, DerivedProperties: definitions },
      { Id: 'study1', Name: 'A study', Properties: own },
      { Id: 'site1', Name: 'A site', Properties: {} },
    ] as unknown as VosThing[];
    const relationships = [
      { Id: 'r1', Name: 'r1', SubjectId: 'study1', PredicateId: 'is', TargetId: 'arch-study', Properties: {} },
      { Id: 'r2', Name: 'r2', SubjectId: 'study1', PredicateId: 'studies', TargetId: 'site1', Properties: {} },
    ] as unknown as VosRelationship[];
    return { index: buildModelIndex(things, relationships), scopeId: 'study1', reads: brokerModelReads() };
  };

  const working = (property: string, extra: Record<string, unknown> = {}) =>
    ({ kind: 'working', property, ...extra }) as Binding;

  it('reads the formula off the archetype and each input off the Thing computing it', async () => {
    const context = study(
      { percentOfConsumption: { Expression: 'generated / consumed * 100', Reads: ['generated', 'consumed'] } },
      { generated: 4420, consumed: 4000 },
    );

    expect(await resolveBinding(working('percentOfConsumption'), context as never)).toEqual([
      { formula: 'generated / consumed * 100', term: 'generated', value: 4420 },
      { formula: 'generated / consumed * 100', term: 'consumed', value: 4000 },
    ]);
  });

  // A figure a service asserts has no definition, so the page shows its value and no account of it.
  it('resolves to nothing for a figure the model does not derive', async () => {
    const context = study({}, { peopleFed: 120 });

    expect(await resolveBinding(working('peopleFed'), context as never)).toEqual([]);
  });

  // An input the study has not been given reads as absent, never as nought — the same distinction the
  // withheld verdict rests on.
  it('reports an input the Thing does not carry as absent rather than nought', async () => {
    const context = study(
      { percentOfConsumption: { Expression: 'generated / consumed * 100', Reads: ['generated', 'consumed'] } },
      { generated: 4420 },
    );

    expect(await resolveBinding(working('percentOfConsumption'), context as never)).toEqual([
      { formula: 'generated / consumed * 100', term: 'generated', value: 4420 },
      { formula: 'generated / consumed * 100', term: 'consumed', value: null },
    ]);
  });

  // The formula is not named, because putting a function over a set into words would be the client saying
  // what a figure means. The row names the members' archetype and no value, because the computing Thing
  // holds none, and a value read off it would be another property of the same name.
  it('names a reduction\'s inputs, the archetype they are read off, and no formula', async () => {
    const context = study(
      { solarPvAreaM2: { Function: 'Sum', RelatedType: 'SolarArray', PropertyPath: 'areaM2', Reads: ['areaM2'] } },
    );

    expect(await resolveBinding(working('solarPvAreaM2'), context as never)).toEqual([
      { formula: null, term: 'areaM2', memberArchetype: 'SolarArray' },
    ]);
  });

  // A reader could not tell that number from the input's real value.
  it('does not report a same-named property of the computing Thing as a reduction\'s input', async () => {
    const context = study(
      { solarPvAreaM2: { Function: 'Sum', RelatedType: 'SolarArray', PropertyPath: 'areaM2', Reads: ['areaM2'] } },
      { areaM2: 7 },
    );

    expect(await resolveBinding(working('solarPvAreaM2'), context as never)).toEqual([
      { formula: null, term: 'areaM2', memberArchetype: 'SolarArray' },
    ]);
  });
});

// A shortfall names what would close the gap. The definition says which way each input moves the result,
// and the held state's comparison says which way the result must move, so a formula change in the compute
// service changes the levers with no client change.
describe('levers under a shortfall', () => {
  const SHORT_WITH_LEVERS = [
    { state: 'EnergyNetPositive', reads: 'clear' },
    {
      state: 'EnergyShortOfTarget',
      reads: 'short',
      levers: { raise: 'more {term}', lower: 'less {term}' },
    },
    { state: 'EnergyNotAssessed', reads: 'not assessed' },
  ];

  function range(Name: string, comparisons: CriteriaComparisonDto[]): RangeDto {
    return { Name, Criteria: '', IsInherited: true, ActiveBindings: 0, Bindings: [], Comparisons: comparisons };
  }

  function rangesResponse(ranges: RangeDto[]): ThingRangesResponse {
    return {
      ThingId: 'study1',
      ThingName: 'Site Study',
      OwnRanges: [],
      InheritedRanges: [{ SourceId: 'arch-study', SourceName: 'SiteStudy', Ranges: ranges, Inherited: [] }],
    };
  }

  // The energy chain the analysis template declares, cut down: the judged percentage stands on the
  // total, the total on a reduction and a plain input, and the consumption divides.
  const DEFINITIONS = {
    percentOfConsumption: {
      Expression: 'totalGeneration / consumed * 100',
      Reads: ['totalGeneration', 'consumed'],
      RisesWith: ['totalGeneration'],
      FallsWith: ['consumed'],
    },
    totalGeneration: {
      Expression: 'solarGeneration + otherGeneration',
      Reads: ['solarGeneration', 'otherGeneration'],
      RisesWith: ['solarGeneration', 'otherGeneration'],
    },
    solarGeneration: {
      Function: 'Sum', Path: '*', RelatedType: 'SolarArray', PropertyPath: 'panelAreaM2',
      Reads: ['panelAreaM2'], RisesWith: ['panelAreaM2'],
    },
  };

  function studyContext(
    definitions: Record<string, unknown>,
    named: { things: unknown[]; relationships: VosRelationship[] } = { things: [], relationships: [] },
  ): ResolveContext {
    const things = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'arch-study', Name: 'SiteStudy', Properties: {}, IsArchetype: true, DerivedProperties: definitions },
      { Id: 'study1', Name: 'Site Study', Properties: {} },
      ...named.things,
    ] as unknown as VosThing[];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: 'study1 is arch-study', SubjectId: 'study1', PredicateId: 'is', TargetId: 'arch-study', Properties: {} },
      ...named.relationships,
    ];
    return { index: buildModelIndex(things, relationships), scopeId: 'study1', reads: brokerModelReads() };
  }

  const PANEL_AREA_WORDS = { en: 'panel area', de: 'Modulfläche' };
  const CONSUMPTION_WORDS = { en: 'consumption', de: 'Verbrauch' };

  function edge(Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship {
    return { Id, Name: Id, SubjectId, PredicateId, TargetId, Properties: {} };
  }

  /** The archetypes the levers name, and one property name per [property, words, archetype id]. The
   *  property-name archetype is the one the role binds, under a name no template uses. */
  function namedInputs(...names: [string, Record<string, string>, string][]) {
    return {
      things: [
        { Id: 'arch-generator', Name: 'Generator', Properties: {}, IsArchetype: true },
        { Id: 'arch-solar', Name: 'SolarArray', Properties: {}, IsArchetype: true },
        { Id: 'arch-tank', Name: 'Tank', Properties: {}, IsArchetype: true },
        { Id: 'arch-name', Name: 'Label', Properties: {}, IsArchetype: true },
        { Id: PROPERTY_NAME_ROLE, Name: 'propertyName', Properties: {} },
        { Id: 'binds', Name: 'binds', Properties: {} },
        { Id: 'names-property-of', Name: 'namesPropertyOf', Properties: {} },
        ...names.map(([property, words], i) => ({
          Id: `name-${i}`,
          Name: `${property} name`,
          Properties: { namedProperty: property, wording: JSON.stringify(words) },
        })),
      ],
      relationships: [
        edge('name-role-binds', PROPERTY_NAME_ROLE, 'binds', 'arch-name'),
        edge('solar-is-generator', 'arch-solar', 'is', 'arch-generator'),
        ...names.flatMap(([, , archetype], i) => [
          edge(`name-${i}-is`, `name-${i}`, 'is', 'arch-name'),
          edge(`name-${i}-names`, `name-${i}`, 'names-property-of', archetype),
        ]),
      ],
    };
  }

  it('carries the name the model declares for an input on the archetype of the members holding it', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS,
      namedInputs(['panelAreaM2', PANEL_AREA_WORDS, 'arch-solar']))) as Row[];

    expect(rows[0].levers).toContainEqual(
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise', words: PANEL_AREA_WORDS });
  });

  it('carries the name of an input the judged Thing holds itself, declared on its own archetype', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS,
      namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']))) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower', words: CONSUMPTION_WORDS });
  });

  it('finds a name declared on an archetype above the one the members are of', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS,
      namedInputs(['panelAreaM2', PANEL_AREA_WORDS, 'arch-generator']))) as Row[];

    expect(rows[0].levers).toContainEqual(
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise', words: PANEL_AREA_WORDS });
  });

  it('prefers the name on the nearest archetype when one above names the property too', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, namedInputs(
      ['panelAreaM2', { en: 'generator area' }, 'arch-generator'],
      ['panelAreaM2', PANEL_AREA_WORDS, 'arch-solar'],
    ))) as Row[];

    expect(rows[0].levers).toContainEqual(
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise', words: PANEL_AREA_WORDS });
  });

  // One property can mean different things on different archetypes, so another archetype's name for it does not apply.
  it('leaves an input with the model\'s own name when only another archetype names that property', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS,
      namedInputs(['panelAreaM2', PANEL_AREA_WORDS, 'arch-tank']))) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise' });
  });

  it('finds a name a model files under an archetype of its own below the marked one', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    named.things.push({ Id: 'arch-study-names', Name: 'StudyName', Properties: {}, IsArchetype: true });
    named.relationships = named.relationships.map((relationship) =>
      relationship.Id === 'name-0-is' ? { ...relationship, TargetId: 'arch-study-names' } : relationship);
    named.relationships.push(edge('study-names-is-names', 'arch-study-names', 'is', 'arch-name'));

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower', words: CONSUMPTION_WORDS });
  });

  it('ignores a name that names a property of no archetype', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study'], ['panelAreaM2', PANEL_AREA_WORDS, 'arch-solar']);
    named.relationships = named.relationships.filter((relationship) => relationship.Id !== 'name-0-names');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower' });
    expect(rows[0].levers).toContainEqual(
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise', words: PANEL_AREA_WORDS });
  });

  it('ignores a name that does not say which property it names', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    delete (named.things.at(-1) as { Properties: Record<string, unknown> }).Properties.namedProperty;

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower' });
  });

  it('survives an `is` chain that loops back on itself', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    named.relationships.push(edge('generator-is-solar', 'arch-generator', 'is', 'arch-solar'));

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise' });
  });

  it('offers its levers when an `is` relationship names a Thing the page has not loaded', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    named.relationships.push(edge('unloaded-is-name', 'unloaded', 'is', 'arch-name'));

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower', words: CONSUMPTION_WORDS });
  });

  // A value written under a name the archetype declares is stored as an override, not as an own property.
  it('reads a name whose values the model holds as overrides', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    const name = named.things.at(-1) as { Properties: Record<string, unknown>; InheritedOverrides?: unknown };
    name.InheritedOverrides = {
      'arch-name': { SourceId: 'arch-name', SourceName: 'PropertyName', Properties: name.Properties },
    };
    name.Properties = {};

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower', words: CONSUMPTION_WORDS });
  });

  it('leaves an input with the model\'s own name when its declared words are not words by language', async () => {
    holding('EnergyShortOfTarget');
    const named = namedInputs(['consumed', CONSUMPTION_WORDS, 'arch-study']);
    (named.things.at(-1) as { Properties: Record<string, unknown> }).Properties.wording = 'consumption';

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS, named)) as Row[];

    expect(rows[0].levers).toContainEqual({ term: 'consumed', direction: 'lower' });
  });

  function holding(...states: string[]) {
    vi.mocked(stateApi.getThingsInState).mockImplementation(async (state: string) =>
      ({ Things: states.includes(state) ? [{ Id: 'study1', Name: 'Site Study', Properties: {} }] : [] }) as never,
    );
  }

  const binding = { kind: 'verdict', thing: 'study1', states: SHORT_WITH_LEVERS } as Binding;

  beforeEach(() => {
    vi.mocked(rangeApi.getAll).mockReset().mockResolvedValue(rangesResponse([
      range('EnergyNetPositive', [{ PropertyName: 'percentOfConsumption', Operator: '>=', Value: 100 }]),
      range('EnergyShortOfTarget', [{ PropertyName: 'percentOfConsumption', Operator: '<', Value: 100 }]),
      range('EnergyNotAssessed', []),
    ]));
  });

  it('expands the shortfall to the leaves of the derivation, each with its direction', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS)) as Row[];

    expect(rows[0].levers).toEqual([
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'raise' },
      { term: 'otherGeneration', direction: 'raise' },
      { term: 'consumed', direction: 'lower' },
    ]);
  });

  // The author marks where levers appear; the arithmetic decides what and which way. A state left
  // unmarked gets none, however it was judged.
  it('offers no levers on a state the specification does not mark', async () => {
    holding('EnergyNetPositive');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS)) as Row[];

    expect(rows[0].levers).toBeUndefined();
  });

  it('offers no levers for a figure the model does not derive', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({})) as Row[];

    expect(rows[0].levers).toBeUndefined();
  });

  // A withheld verdict has no comparison, so there is no gap to close and nothing to reason from.
  it('offers no levers on a verdict the model withheld', async () => {
    holding('EnergyNotAssessed');

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS)) as Row[];

    expect(rows[0].levers).toBeUndefined();
  });

  // A wrong direction under a shortfall deepens the gap, so a term the definition declares no
  // direction for is offered nothing rather than a guess, and neither is anything under it.
  it('drops a term whose direction the definition does not settle', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({
      percentOfConsumption: {
        Expression: 'totalGeneration / consumed * 100',
        Reads: ['totalGeneration', 'consumed'],
        FallsWith: ['consumed'],
      },
      totalGeneration: DEFINITIONS.totalGeneration,
    })) as Row[];

    expect(rows[0].levers).toEqual([{ term: 'consumed', direction: 'lower' }]);
  });

  // The formula belongs to the compute service, and the offers follow it. An input that service
  // stops reading stops being offered, with nothing changed in the client.
  it('stops offering an input the derivation no longer reads', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({
      ...DEFINITIONS,
      percentOfConsumption: {
        Expression: 'totalGeneration * 100',
        Reads: ['totalGeneration'],
        RisesWith: ['totalGeneration'],
      },
    })) as Row[];

    expect((rows[0].levers as Row[]).map((lever) => lever.term))
      .toEqual(['panelAreaM2', 'otherGeneration']);
  });

  // A boundary the range admits with equality still says which side the value sits on.
  it('reads an at-most comparison the same way as a below one', async () => {
    holding('EnergyShortOfTarget');
    vi.mocked(rangeApi.getAll).mockResolvedValue(rangesResponse([
      range('EnergyShortOfTarget', [{ PropertyName: 'percentOfConsumption', Operator: '<=', Value: 99 }]),
    ]));

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS)) as Row[];

    expect((rows[0].levers as Row[]).map((lever) => lever.direction))
      .toEqual(['raise', 'raise', 'lower']);
  });

  // A shortfall the other way round: the state holds because the value sits above the target, so
  // every direction flips with the comparison and no client wording decides which way is better.
  it('flips every direction when the held state sits above its target', async () => {
    holding('EnergyShortOfTarget');
    vi.mocked(rangeApi.getAll).mockResolvedValue(rangesResponse([
      range('EnergyShortOfTarget', [{ PropertyName: 'percentOfConsumption', Operator: '>', Value: 100 }]),
    ]));

    const rows = await resolveBinding(binding, studyContext(DEFINITIONS)) as Row[];

    expect(rows[0].levers).toEqual([
      { term: 'panelAreaM2', memberArchetype: 'SolarArray', direction: 'lower' },
      { term: 'otherGeneration', direction: 'lower' },
      { term: 'consumed', direction: 'raise' },
    ]);
  });

  // One input can reach the result along two routes. Agreeing routes are one lever named once;
  // disagreeing routes cancel, and offering either direction would be the client taking a side.
  it('names a leaf reached twice once, and drops one whose routes disagree', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({
      percentOfConsumption: {
        Expression: 'generated + boost - losses',
        Reads: ['generated', 'boost', 'losses'],
        RisesWith: ['generated', 'boost'],
        FallsWith: ['losses'],
      },
      boost: {
        Expression: 'generated * factor',
        Reads: ['generated', 'factor'],
        RisesWith: ['generated', 'factor'],
      },
      losses: {
        Expression: 'factor * area',
        Reads: ['factor', 'area'],
        RisesWith: ['factor', 'area'],
      },
    })) as Row[];

    // `generated` arrives directly and through `boost`, rising both ways — one lever. `factor`
    // raises `boost` and raises `losses`, which falls — the routes disagree, so it is dropped.
    expect(rows[0].levers).toEqual([
      { term: 'generated', direction: 'raise' },
      { term: 'area', direction: 'lower' },
    ]);
  });

  // A definition may name a term whose own definition names it back. A broken model must not hang
  // the page that renders it.
  it('survives a cycle between two definitions', async () => {
    holding('EnergyShortOfTarget');

    const rows = await resolveBinding(binding, studyContext({
      percentOfConsumption: {
        Expression: 'stored / 2', Reads: ['stored'], RisesWith: ['stored'],
      },
      stored: { Expression: 'held * 2', Reads: ['held'], RisesWith: ['held'] },
      held: { Expression: 'stored / 3', Reads: ['stored'], RisesWith: ['stored'] },
    })) as Row[];

    expect(rows[0].levers).toEqual([{ term: 'stored', direction: 'raise' }]);
  });
});

describe('origin binding', () => {
  const READS = {
    stated: 'as submitted',
    measured: 'resolved {resolvedAt} from {source}',
    assumed: 'assumed from {source}',
    unknown: 'origin not recorded',
  };

  /** A site whose archetype declares which properties are asserted and which fetched, with a data source
   *  related to it and a parcel whose boundary says how it was obtained. */
  function siteContext(alsoReaching: string[] = []): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'has', Name: 'has', Properties: {} },
      { Id: 'obtainedBy', Name: 'obtainedBy', Properties: {} },
      {
        Id: 'arch-site', Name: 'Site', IsArchetype: true,
        Properties: { latitude: null, rainfallMillimetresPerYear: null, householdSize: 2.4 },
        PropertyWriteKinds: {
          latitude: 'FactOnly',
          rainfallMillimetresPerYear: 'ObservationOnly',
          householdSize: 'FactOnly',
        },
      },
      { Id: 'arch-source', Name: 'DataSource', IsArchetype: true, Properties: {} },
      { Id: 'arch-parcel', Name: 'Parcel', IsArchetype: true, Properties: { measuredAreaHectares: null }, PropertyWriteKinds: { measuredAreaHectares: 'FactOnly' } },
      { Id: 'arch-boundary', Name: 'BoundarySource', IsArchetype: true, Properties: {} },
      {
        Id: 'site1', Name: 'Willow Bend', Properties: { untracked: 5 },
        InheritedOverrides: {
          Site: {
            SourceId: 'arch-site', SourceName: 'Site',
            Properties: { latitude: 39.5, rainfallMillimetresPerYear: 700 },
            PropertyWriteKinds: { latitude: 'FactOnly', rainfallMillimetresPerYear: 'ObservationOnly' },
          },
        },
      },
      { Id: 'source1', Name: 'Open rainfall archive', Properties: { lastResolvedAt: '2026-08-19T09:12:00Z' } },
      { Id: 'source2', Name: 'Another archive', Properties: { lastResolvedAt: '2020-01-01T00:00:00Z' } },
      { Id: 'parcel1', Name: 'Parcel-01', Properties: { measuredAreaHectares: 23.4 } },
      { Id: 'generated', Name: 'generated-from-stated-area', Properties: {} },
    ];
    const edge = (Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
      ({ Id, Name: Id, SubjectId, PredicateId, TargetId, Properties: {} });
    const relationships: VosRelationship[] = [
      edge('site-is', 'site1', 'is', 'arch-site'),
      edge('parcel-is', 'parcel1', 'is', 'arch-parcel'),
      edge('source1-is', 'source1', 'is', 'arch-source'),
      edge('source2-is', 'source2', 'is', 'arch-source'),
      edge('generated-is', 'generated', 'is', 'arch-boundary'),
      edge('site-has-source', 'site1', 'has', 'source1'),
      edge('site-has-parcel', 'site1', 'has', 'parcel1'),
      edge('parcel-obtained', 'parcel1', 'obtainedBy', 'generated'),
      ...alsoReaching.map((id) => edge(`site-has-${id}`, 'site1', 'has', id)),
    ];
    return { index: buildModelIndex(things, relationships), scopeId: 'site1', reads: brokerModelReads() };
  }

  const origin = (property: string, extra: Record<string, unknown> = {}) =>
    ({ kind: 'origin', property, reads: READS, ...extra }) as Binding;

  it('reads a figure the submitter asserted as stated', async () => {
    const rows = await resolveBinding(origin('latitude'), siteContext()) as Row[];
    expect(rows).toEqual([{ origin: 'stated', reads: READS.stated, source: null, resolvedAt: null }]);
  });

  it('names the source a fetched figure came from and when it was resolved', async () => {
    const binding = origin('rainfallMillimetresPerYear', {
      source: { via: [{ predicate: 'has', archetype: 'arch-source' }], resolvedAt: 'lastResolvedAt' },
    });
    const rows = await resolveBinding(binding, siteContext()) as Row[];
    expect(rows).toEqual([{
      origin: 'measured',
      reads: READS.measured,
      source: 'Open rainfall archive',
      resolvedAt: '2026-08-19T09:12:00Z',
    }]);
  });

  it('names the archetype an assumption came from without being told where to look', async () => {
    const rows = await resolveBinding(origin('householdSize'), siteContext()) as Row[];
    expect(rows).toEqual([{ origin: 'assumed', reads: READS.assumed, source: 'Site', resolvedAt: null }]);
  });

  it('reads a value the model declares nothing about as unknown', async () => {
    const rows = await resolveBinding(origin('untracked'), siteContext()) as Row[];
    expect(rows).toEqual([{ origin: 'unknown', reads: READS.unknown, source: null, resolvedAt: null }]);
  });

  // The area a generated boundary encloses is not a survey, and this relationship is the only record of it.
  it('says how a boundary was obtained wherever the area it encloses is shown', async () => {
    const binding = origin('measuredAreaHectares', {
      via: [{ predicate: 'has', archetype: 'arch-parcel' }],
      source: { via: [{ predicate: 'obtainedBy' }] },
    });
    const rows = await resolveBinding(binding, siteContext()) as Row[];
    expect(rows).toEqual([{
      origin: 'stated',
      reads: READS.stated,
      source: 'generated-from-stated-area',
      resolvedAt: null,
    }]);
  });

  it('reports no instant when the walk reaches several sources', async () => {
    const binding = origin('rainfallMillimetresPerYear', {
      source: { via: [{ predicate: 'has', archetype: 'arch-source' }], resolvedAt: 'lastResolvedAt' },
    });
    const rows = await resolveBinding(binding, siteContext(['source2'])) as Row[];
    expect(rows).toEqual([{
      origin: 'measured',
      reads: READS.measured,
      source: 'Another archive, Open rainfall archive',
      resolvedAt: null,
    }]);
  });

  it('leaves an origin the specification gave no wording without any', async () => {
    const binding = { kind: 'origin', property: 'untracked', reads: { stated: 'as submitted' } } as Binding;
    const rows = await resolveBinding(binding, siteContext()) as Row[];
    expect(rows).toEqual([{ origin: 'unknown', reads: null, source: null, resolvedAt: null }]);
  });

  it('resolves to nothing when the walk reaches no Thing holding the value', async () => {
    const binding = origin('latitude', { via: [{ predicate: 'has', archetype: 'Nothing' }] });
    expect(await resolveBinding(binding, siteContext())).toEqual([]);
  });

  // The figure above such a tile is an average over several Things, and no single origin is true
  // of it — so the tile says nothing rather than speaking for one of them.
  it('reports nothing when every compare entity is selected', async () => {
    expect(await resolveBinding(origin('latitude'), { ...siteContext(), scopeId: null })).toEqual([]);
  });
});

const QUARTER_HOUR = 900;

/** A reduction narrows by type alone here, so the model needs no more than the archetype it names. */
function seriesContext(): ResolveContext {
  const things: VosThing[] = [
    { Id: 'is', Name: 'is', Properties: {} },
    { Id: 'arch-building', Name: 'Building', Properties: {} },
  ];
  return { index: buildModelIndex(declared(things, []), []), scopeId: null, reads: brokerModelReads() };
}

// The platform reduces into fixed buckets, so a specification wanting an hourly figure plotted every quarter
// hour asks for quarter-hour buckets and says how many of them each point covers.
describe('a series whose points cover several buckets', () => {
  const trace: Binding = {
    kind: 'timeseries', archetype: 'arch-building', happenedAt: 'recorded_at', property: 'volume',
    reduction: 'sum', bucketSeconds: QUARTER_HOUR, buckets: 3, bucketsPerPoint: 2,
  };

  function answers(buckets: number[]) {
    vi.mocked(temporalApi.aggregate).mockResolvedValue({
      Buckets: buckets, FirstBucketStart: '2026-08-23T00:00:00Z',
      BucketSeconds: QUARTER_HOUR, UnusableMembers: 0,
    });
  }

  beforeEach(() => { vi.clearAllMocks(); answers([1, 2, 3, 4]); });

  // The oldest point covers buckets that start before the first point does, so the window runs back
  // further than the points do. Asking only for the points would draw the oldest one short.
  it('asks for the buckets before the oldest point that the oldest point covers', async () => {
    await resolveBinding(trace, seriesContext());
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({
      windowSeconds: QUARTER_HOUR * 4, bucketSeconds: QUARTER_HOUR,
    }));
  });

  // Points overlap: each covers `bucketsPerPoint` buckets and steps one bucket on.
  it('adds each point up from the buckets it covers', async () => {
    expect(await resolveBinding(trace, seriesContext())).toEqual([3, 5, 7]);
  });

  it('takes the least of the buckets a point covers when the reduction is a minimum', async () => {
    expect(await resolveBinding({ ...trace, reduction: 'min' } as Binding, seriesContext())).toEqual([1, 2, 3]);
  });

  it('takes the greatest of the buckets a point covers when the reduction is a maximum', async () => {
    expect(await resolveBinding({ ...trace, reduction: 'max' } as Binding, seriesContext())).toEqual([2, 3, 4]);
  });

  it('counts the same way it sums, because counts add', async () => {
    expect(await resolveBinding({ ...trace, reduction: 'count' } as Binding, seriesContext())).toEqual([3, 5, 7]);
  });

  // The average of the buckets is not the average of what went into them unless every bucket holds
  // the same number of members, which nothing here knows.
  it('refuses an average spread over several buckets rather than approximating it', async () => {
    const value = await resolveBinding({ ...trace, reduction: 'average' } as Binding, seriesContext());
    expect(value).toBeNull();
    expect(temporalApi.aggregate).not.toHaveBeenCalled();
  });

  // A point of one bucket is that bucket, whatever the reduction — an average included.
  it('averages a point covering one bucket, which is that bucket', async () => {
    answers([5, 6, 7]);
    const value = await resolveBinding(
      { ...trace, reduction: 'average', buckets: 3, bucketsPerPoint: 1 } as Binding, seriesContext());
    expect(value).toEqual([5, 6, 7]);
  });

  it('draws the same series as before when a point covers no more than one bucket', async () => {
    answers([5, 6, 7]);
    expect(await resolveBinding({ ...trace, bucketsPerPoint: undefined } as Binding, seriesContext()))
      .toEqual([5, 6, 7]);
  });
});

// The tile above a line reads the line's newest point, so the two ask the platform one question and
// cannot disagree.
describe('the newest point of a series', () => {
  const series = {
    kind: 'timeseries', archetype: 'arch-building', happenedAt: 'recorded_at', property: 'volume',
    reduction: 'sum', bucketSeconds: QUARTER_HOUR, buckets: 3, bucketsPerPoint: 2,
  } as const;

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(temporalApi.aggregate).mockResolvedValue({
      Buckets: [1, 2, 3, 4], FirstBucketStart: '2026-08-23T00:00:00Z',
      BucketSeconds: QUARTER_HOUR, UnusableMembers: 0,
    });
  });

  it('resolves to the last point its series draws', async () => {
    expect(await resolveBinding({ kind: 'latest', series } as Binding, seriesContext())).toBe(7);
  });

  it('asks the same question the series asks, once', async () => {
    await resolveBinding({ kind: 'latest', series } as Binding, seriesContext());
    expect(temporalApi.aggregate).toHaveBeenCalledTimes(1);
    expect(temporalApi.aggregate).toHaveBeenCalledWith(expect.objectContaining({
      function: 'Sum', memberType: 'arch-building', windowSeconds: QUARTER_HOUR * 4,
    }));
  });

  it('resolves to nothing when its series is refused', async () => {
    const refused = { ...series, reduction: 'average' } as const;
    expect(await resolveBinding({ kind: 'latest', series: refused } as Binding, seriesContext())).toBeNull();
  });

  it('resolves to nothing when the window holds no bucket at all', async () => {
    vi.mocked(temporalApi.aggregate).mockResolvedValue({
      Buckets: [], FirstBucketStart: '2026-08-23T00:00:00Z',
      BucketSeconds: QUARTER_HOUR, UnusableMembers: 0,
    });
    expect(await resolveBinding({ kind: 'latest', series } as Binding, seriesContext())).toBeNull();
  });
});

// The history reduction is the platform's, over one property's readings on the page's scope entity; the
// client computes none of it.
describe('history reads the platform reduction over a property series', () => {
  const UTC_OFFSET_PROPERTY = 'utcOffsetSeconds';

  function siteContext(scopeId: string | null, siteProperties: Record<string, unknown> = {}): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'site1', Name: 'SITE-1', Properties: siteProperties },
    ];
    return { index: buildModelIndex(things, []), scopeId, reads: brokerModelReads() };
  }

  const A_YEAR = 31_536_000;
  const monthlyHigh: Binding = {
    kind: 'history', property: 'temperature', windowSeconds: A_YEAR,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(temporalApi.reduce).mockResolvedValue({
      Groups: [{ Key: '1', Value: 27.4 }, { Key: '2', Value: 26.9 }], Samples: 8760, UnusableSamples: 0,
    });
  });

  it('asks about the scope entity, in its own clock offset, with the steps as the specification wrote them', async () => {
    await resolveBinding(monthlyHigh, siteContext('site1', { [UTC_OFFSET_PROPERTY]: 7200 }));

    expect(temporalApi.reduce).toHaveBeenCalledWith({
      thingId: 'site1', property: 'temperature', windowSeconds: A_YEAR, utcOffsetSeconds: 7200,
      steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
    });
  });

  it('names no offset where the entity states none, so the platform folds in its own', async () => {
    await resolveBinding(monthlyHigh, siteContext('site1'));

    expect(vi.mocked(temporalApi.reduce).mock.calls[0][0].utcOffsetSeconds).toBeUndefined();
  });

  it('answers the groups as rows keyed as the platform keyed them, in the platform order', async () => {
    expect(await resolveBinding(monthlyHigh, siteContext('site1'))).toEqual([
      { key: '1', value: 27.4 }, { key: '2', value: 26.9 },
    ]);
  });

  // "All" names no property series to reduce, and a series read for nobody would be a figure for
  // nobody.
  it('resolves to nothing where no scope entity is selected, and asks nothing', async () => {
    expect(await resolveBinding(monthlyHigh, siteContext(null))).toBeNull();
    expect(temporalApi.reduce).not.toHaveBeenCalled();
  });

  it('resolves to nothing rather than an empty series when the platform refuses the question', async () => {
    vi.mocked(temporalApi.reduce).mockRejectedValue(new Error('400: too many groups'));

    expect(await resolveBinding(monthlyHigh, siteContext('site1'))).toBeNull();
  });

  it('resolves a ratio of two refused questions to nothing, and does not fail', async () => {
    vi.mocked(temporalApi.reduce).mockRejectedValue(new Error('429: the request budget is spent'));

    expect(await resolveBinding({ kind: 'ratio', numerator: monthlyHigh, denominator: monthlyHigh }, siteContext('site1'))).toBeNull();
  });

  it('asks one question once however many widgets bind to it in a refresh', async () => {
    const context = siteContext('site1');

    await Promise.all([resolveBinding(monthlyHigh, context), resolveBinding({ ...monthlyHigh }, context)]);

    expect(temporalApi.reduce).toHaveBeenCalledTimes(1);
  });

  const overCalendarYears = (calendarYears: number): Extract<Binding, { kind: 'history' }> => ({
    kind: 'history', property: 'temperature', calendarYears, minimumDaysPerYear: 365,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
  });

  it('asks a calendar window as whole years with the days a year needs, and names no trailing window', async () => {
    await resolveBinding(overCalendarYears(10), siteContext('site1', { [UTC_OFFSET_PROPERTY]: 7200 }));

    const asked = vi.mocked(temporalApi.reduce).mock.calls[0][0];
    expect(asked).toMatchObject({ thingId: 'site1', property: 'temperature', calendarYears: 10, minimumDaysPerYear: 365, utcOffsetSeconds: 7200 });
    expect(asked).not.toHaveProperty('windowSeconds');
  });

  it('names no calendar window on a question over a trailing one', async () => {
    await resolveBinding(monthlyHigh, siteContext('site1'));

    const asked = vi.mocked(temporalApi.reduce).mock.calls[0][0];
    expect(asked).not.toHaveProperty('calendarYears');
    expect(asked).not.toHaveProperty('minimumDaysPerYear');
  });

  it('asks one calendar question once, and the same question over another count of years again', async () => {
    const context = siteContext('site1', { [UTC_OFFSET_PROPERTY]: 0 });

    await Promise.all([
      resolveBinding(overCalendarYears(10), context),
      resolveBinding(overCalendarYears(10), context),
      resolveBinding(overCalendarYears(1), context),
    ]);

    const years = vi.mocked(temporalApi.reduce).mock.calls.map(([asked]) => asked.calendarYears);
    expect(years.sort()).toEqual([1, 10]);
  });

  // A threshold or a band's bound is the model's — a setpoint the study declares, a bound a class
  // Thing carries — so a step may bind it rather than write the number, and the question the platform
  // is asked carries the number the model holds.
  it('resolves a bound parameter to the number the model holds before it asks', async () => {
    const degreeDays: Binding = {
      kind: 'history', property: 'temperature', windowSeconds: A_YEAR,
      steps: [
        { fold: 'day', function: 'Average' },
        { fold: 'monthOfYear', function: 'SumAbove', threshold: { kind: 'property', thing: '$scope', property: 'coolingSetpoint' } },
      ],
    };

    await resolveBinding(degreeDays, siteContext('site1', { coolingSetpoint: 18 }));

    expect(vi.mocked(temporalApi.reduce).mock.calls[0][0].steps).toEqual([
      { fold: 'day', function: 'Average' }, { fold: 'monthOfYear', function: 'SumAbove', threshold: 18 },
    ]);
  });

  it('answers nothing rather than asking with nought where a bound parameter resolves to nothing', async () => {
    const share: Binding = {
      kind: 'history', property: 'temperature', windowSeconds: A_YEAR,
      steps: [{ fold: 'all', function: 'ShareWithin', from: { kind: 'property', thing: '$scope', property: 'comfortLow' } }],
    };

    expect(await resolveBinding(share, siteContext('site1'))).toBeNull();
    expect(temporalApi.reduce).not.toHaveBeenCalled();
  });

  const cellsOfTwoReadings: Binding = {
    kind: 'history', property: 'temperature', windowSeconds: A_YEAR,
    steps: [{ fold: 'cell', function: 'Count' }],
    bins: { width: 1 }, pairedWith: { property: 'humidityRatio', bins: { width: 1, upTo: 30 } },
  };

  it('asks a paired read with both properties and their bins', async () => {
    await resolveBinding(cellsOfTwoReadings, siteContext('site1'));

    expect(temporalApi.reduce).toHaveBeenCalledWith({
      thingId: 'site1', property: 'temperature', windowSeconds: A_YEAR,
      steps: [{ fold: 'cell', function: 'Count' }],
      bins: { width: 1 }, pairedWith: { property: 'humidityRatio', bins: { width: 1, upTo: 30 } },
    });
  });

  it('answers how many readings the question read as one row when the binding asks for its coverage', async () => {
    vi.mocked(temporalApi.reduce).mockResolvedValue({
      Groups: [{ Key: '21,14', Value: 3 }], Samples: 3, UnusableSamples: 1, UnpairedSamples: 2,
    });

    expect(await resolveBinding({ ...cellsOfTwoReadings, answer: 'coverage' }, siteContext('site1'))).toEqual([
      { samples: 3, unpairedSamples: 2, unusableSamples: 1 },
    ]);
  });

  it('asks the same question once for its groups and its coverage', async () => {
    const context = siteContext('site1');

    await Promise.all([
      resolveBinding(cellsOfTwoReadings, context),
      resolveBinding({ ...cellsOfTwoReadings, answer: 'coverage' }, context),
    ]);

    expect(temporalApi.reduce).toHaveBeenCalledTimes(1);
  });

  it('answers the calendar years the question counted when the binding asks for them, in one question with its groups', async () => {
    vi.mocked(temporalApi.reduce).mockResolvedValue({
      Groups: [{ Key: '1', Value: 27.4 }], Samples: 17520, UnusableSamples: 0, CountedYears: [2024, 2025],
    });
    const context = siteContext('site1', { [UTC_OFFSET_PROPERTY]: 0 });

    const [groups, years] = await Promise.all([
      resolveBinding(overCalendarYears(10), context),
      resolveBinding({ ...overCalendarYears(10), answer: 'countedYears' }, context),
    ]);

    expect(groups).toEqual([{ key: '1', value: 27.4 }]);
    expect(years).toEqual([2024, 2025]);
    expect(temporalApi.reduce).toHaveBeenCalledTimes(1);
  });

  it('answers no counted years where the platform states none', async () => {
    expect(await resolveBinding({ ...monthlyHigh, answer: 'countedYears' }, siteContext('site1'))).toBeNull();
  });
});

describe('value reads one Thing\'s property as it is held', () => {
  const polygon = { type: 'Polygon', coordinates: [[[20, 40], [24, 40], [24, 60], [20, 40]]] };
  const heights = {
    originLatitude: 25.1, originLongitude: 55.3, cellSizeMetres: 30, latitudeStepDegrees: 0.0003,
    longitudeStepDegrees: 0.0003, rows: 2, columns: 2, values: [84.5, null, 91, 112.25],
  };

  function siteAndStudy(): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'studies', Name: 'studies', Properties: {} },
      { Id: 'site1', Name: 'Submitted site', Properties: { heights, elevation: 100 } },
      unwrapThing({ Id: 'study1', Name: 'Study', Properties: { surveyedGround: { typeInfo: 'vos.GeoJson', value: JSON.stringify(polygon) } } }),
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: 'study1 studies site1', SubjectId: 'study1', PredicateId: 'studies', TargetId: 'site1', Properties: {} },
    ];
    return { index: buildModelIndex(things, relationships), scopeId: 'site1', reads: brokerModelReads() };
  }

  it('unwraps a GeoJson value reached along a relationship to its geometry', async () => {
    const binding: Binding = { kind: 'value', via: [{ predicate: 'studies', direction: 'in' }], property: 'surveyedGround' };

    expect(await resolveBinding(binding, siteAndStudy())).toEqual(polygon);
  });

  it('hands over a grid on the scope Thing as it is held', async () => {
    expect(await resolveBinding({ kind: 'value', property: 'heights' }, siteAndStudy())).toEqual(heights);
  });

  const boundaryTakenFromTheParcel = (PassedType: string) => ({
    Function: 'Single', Path: 'has', RelatedType: 'Parcel', PropertyPath: 'boundary', PassedType, Scope: 'PerInstance',
  });

  function siteWithItsBoundaryAsTheBrokerWritesIt(typeInfo: string, held = JSON.stringify(polygon), passedType = 'vos.GeoJson'): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'Site', Name: 'Site', IsArchetype: true, Properties: {}, DerivedProperties: { boundary: boundaryTakenFromTheParcel(passedType) } },
      { Id: 'site1', Name: 'Submitted site', Properties: { boundary: { typeInfo, value: held } } },
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: 'site1 is Site', SubjectId: 'site1', PredicateId: 'is', TargetId: 'Site', Properties: {} },
    ];
    return { index: buildModelIndex(things.map(unwrapThing), relationships), scopeId: 'site1', reads: brokerModelReads() };
  }

  it('reads a GeoJson value the broker sends as its text as its geometry', async () => {
    const context = siteWithItsBoundaryAsTheBrokerWritesIt('vos.GeoJson');

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toEqual(polygon);
  });

  it('reads a derived value that passes on a GeoJson boundary, sent as its text, as its geometry', async () => {
    const context = siteWithItsBoundaryAsTheBrokerWritesIt('vos.DerivedValue');

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toEqual(polygon);
  });

  it('reads nothing for a GeoJson value whose text is not a shape', async () => {
    for (const held of ['not a shape', '[1, 2]', 'null']) {
      const context = siteWithItsBoundaryAsTheBrokerWritesIt('vos.GeoJson', held);

      expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toBeNull();
    }
  });

  it('hands over a derived value that passes on text as its text', async () => {
    const context = siteWithItsBoundaryAsTheBrokerWritesIt('vos.DerivedValue', JSON.stringify(polygon), 'vos.String');

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toBe(JSON.stringify(polygon));
  });

  it('hands over text that only looks like a shape as its text', async () => {
    const context = siteWithItsBoundaryAsTheBrokerWritesIt('vos.String');

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toBe(JSON.stringify(polygon));
  });

  const siteKindDeriving: VosThing = {
    Id: 'Site', Name: 'Site', IsArchetype: true,
    Properties: { boundary: { typeInfo: 'vos.DerivedValue', value: null } },
    DerivedProperties: { boundary: boundaryTakenFromTheParcel('vos.GeoJson') },
  };

  const siteKindHolding = (boundary: unknown): VosThing => ({ Id: 'Site', Name: 'Site', IsArchetype: true, Properties: { boundary } });

  // The platform keeps a value a member computes from its kind's definition among the member's overrides, under the kind.
  const heldForTheKind = (boundary: unknown) => ({ Site: { SourceId: 'Site', SourceName: 'Site', Properties: { boundary } } });

  function siteOfTheKind(site: Pick<VosThing, 'Properties' | 'InheritedOverrides'>, kind = siteKindDeriving): ResolveContext {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      kind,
      { Id: 'site1', Name: 'Submitted site', ...site },
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: 'site1 is Site', SubjectId: 'site1', PredicateId: 'is', TargetId: 'Site', Properties: {} },
    ];
    return { index: buildModelIndex(things.map(unwrapThing), relationships), scopeId: 'site1', reads: brokerModelReads() };
  }

  it('reads a boundary the site computes from its kind\'s definition, held among its overrides, as its geometry', async () => {
    const context = siteOfTheKind({
      Properties: {},
      InheritedOverrides: heldForTheKind({ typeInfo: 'vos.DerivedValue', value: JSON.stringify(polygon) }),
    });

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toEqual(polygon);
  });

  it('reads a GeoJson value held among the site\'s overrides as its geometry', async () => {
    const context = siteOfTheKind({ Properties: {}, InheritedOverrides: heldForTheKind({ typeInfo: 'vos.GeoJson', value: JSON.stringify(polygon) }) });

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toEqual(polygon);
  });

  it('reads a GeoJson value the site takes from its kind as its geometry', async () => {
    const context = siteOfTheKind({ Properties: {} }, siteKindHolding({ typeInfo: 'vos.GeoJson', value: JSON.stringify(polygon) }));

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toEqual(polygon);
  });

  it('hands over the site\'s own text as its text, over a shape held among its overrides', async () => {
    const context = siteOfTheKind({
      Properties: { boundary: { typeInfo: 'vos.String', value: JSON.stringify(polygon) } },
      InheritedOverrides: heldForTheKind({ typeInfo: 'vos.GeoJson', value: JSON.stringify(polygon) }),
    });

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toBe(JSON.stringify(polygon));
  });

  it('hands over an own value that arrives with no type as it is, over a shape held among its overrides', async () => {
    const context = siteOfTheKind({
      Properties: { boundary: JSON.stringify(polygon) },
      InheritedOverrides: heldForTheKind({ typeInfo: 'vos.GeoJson', value: JSON.stringify(polygon) }),
    });

    expect(await resolveBinding({ kind: 'value', property: 'boundary' }, context)).toBe(JSON.stringify(polygon));
  });

  it('hands over a number as a number, and nothing for a property the Thing does not hold', async () => {
    const context = siteAndStudy();

    expect(await resolveBinding({ kind: 'value', property: 'elevation' }, context)).toBe(100);
    expect(await resolveBinding({ kind: 'value', property: 'slope' }, context)).toBeNull();
  });
});

describe('the rows of a series converted for display', () => {
  const metresASecond = [{ key: '1', value: 2 }, { key: '2', value: 4.5 }];

  it('multiplies every value by the scale and keeps each key', () => {
    expect(scaledRows(metresASecond, 3.6)).toEqual([{ key: '1', value: 7.2 }, { key: '2', value: 16.2 }]);
  });

  it('leaves the rows as they were answered where no scale is stated', () => {
    expect(scaledRows(metresASecond, undefined)).toBe(metresASecond);
  });

  it('leaves a row that carries no number without one, never nought', () => {
    expect(scaledRows([{ key: '1', value: null }, { key: '2', value: 4 }], 0.5))
      .toEqual([{ key: '1', value: null }, { key: '2', value: 2 }]);
  });

  it('answers nothing for a series the platform answered nothing for', () => {
    expect(scaledRows(null, 3.6)).toBeNull();
  });
});
