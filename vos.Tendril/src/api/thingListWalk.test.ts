import { describe, it, expect } from 'vitest';
import type { Binding } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import type { ModelReads } from './modelReads';
import { buildModelIndex, resolveBinding, type ResolveContext } from './dashboardApi';

const thing = (Id: string, Name: string, IsArchetype = false): VosThing =>
  ({ Id, Name, IsArchetype, Properties: {} }) as unknown as VosThing;
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;

const index = () => buildModelIndex(
  [
    thing('is', 'is'),
    thing('studies', 'studies'),
    thing('has', 'has'),
    thing('wind-kind', 'MonthlyPrevailingWind', true),
    thing('ridge', 'Ridge site'),
    thing('valley', 'Valley site'),
    thing('ridge-study', 'Ridge study'),
    thing('valley-study', 'Valley study'),
    thing('ridge-january', 'Ridge January wind'),
    thing('valley-january', 'Valley January wind'),
  ],
  [
    edge('ridge-study', 'studies', 'ridge'),
    edge('valley-study', 'studies', 'valley'),
    edge('ridge-study', 'has', 'ridge-january'),
    edge('valley-study', 'has', 'valley-january'),
    edge('ridge-january', 'is', 'wind-kind'),
    edge('valley-january', 'is', 'wind-kind'),
  ],
);

const context = (scopeId: string | null): ResolveContext => ({ index: index(), scopeId, reads: {} as ModelReads });

const winds: Binding = {
  kind: 'thingList',
  archetype: 'wind-kind',
  via: [{ predicate: 'studies', direction: 'in' }, { predicate: 'has' }],
};

const names = (rows: unknown) => (rows as { name: string }[]).map((row) => row.name);

describe('a list walked to from the page\'s scope', () => {
  it('lists only the Things the walk reaches from the chosen scope Thing', async () => {
    expect(names(await resolveBinding(winds, context('ridge')))).toEqual(['Ridge January wind']);
  });

  it('lists every Thing of its kind while no scope Thing is chosen, as a scoped list does', async () => {
    expect(names(await resolveBinding(winds, context(null)))).toEqual(['Ridge January wind', 'Valley January wind']);
  });

  it('lists nothing where the walk reaches no Thing of its kind', async () => {
    expect(names(await resolveBinding({ ...winds, via: [{ predicate: 'has' }] } as Binding, context('ridge')))).toEqual([]);
  });

  it('answers a value a Thing only inherits from its kind, and its own where it holds one', async () => {
    const held = index();
    const stated: Record<string, Record<string, unknown>> = { 'wind-kind': { gusts: 1 }, 'valley-january': { gusts: 0 } };
    const things = [...held.byId.values()].map((one) => ({ ...one, Properties: stated[one.Id] ?? {} }) as VosThing);
    const rows = await resolveBinding(winds, { ...context(null), index: buildModelIndex(things, held.relationships) });

    expect((rows as { id: string; gusts: number }[]).map(({ id, gusts }) => [id, gusts])).toEqual([['ridge-january', 1], ['valley-january', 0]]);
  });

  it.each([
    ['=', true, 'Ridge January wind'],
    ['!=', false, 'Ridge January wind'],
    ['=', false, 'Valley January wind'],
  ] as const)('filters on a yes or no a Thing only inherits from its kind: %s %s', async (operator, value, listed) => {
    const held = index();
    const states = (isCurrent: boolean) => ({ SourceId: 'wind-kind', SourceName: 'MonthlyPrevailingWind', Properties: { isCurrent } });
    const things = [...held.byId.values()].map((one) => {
      if (one.Id === 'wind-kind') return { ...one, Properties: { isCurrent: true } } as VosThing;
      if (one.Id === 'valley-january') return { ...one, InheritedOverrides: { 'wind-kind': states(false) } } as VosThing;
      return one;
    });
    const current = { ...winds, where: [{ property: '{wind-kind}.isCurrent', operator, value }] } as Binding;

    expect(names(await resolveBinding(current, { ...context(null), index: buildModelIndex(things, held.relationships) }))).toEqual([listed]);
  });
});

describe('a list held in a column of another', () => {
  const studies = (value: Binding): Binding =>
    ({ kind: 'thingList', archetype: 'study-kind', computed: [{ key: 'winds', value }] });
  const withStudies = () => buildModelIndex(
    [thing('is', 'is'), thing('has', 'has'), thing('study-kind', 'Study', true), thing('wind-kind', 'MonthlyPrevailingWind', true),
      thing('ridge-study', 'Ridge study'), thing('ridge-january', 'Ridge January wind')],
    [edge('ridge-study', 'is', 'study-kind'), edge('ridge-january', 'is', 'wind-kind'), edge('ridge-study', 'has', 'ridge-january')],
  );
  const columnOf = async (value: Binding) => {
    const rows = await resolveBinding(studies(value), { index: withStudies(), scopeId: null, reads: {} as ModelReads });
    return (rows as { winds: unknown }[])[0].winds;
  };

  it('keeps its rows, for a widget that draws rows under a row', async () => {
    const held = await columnOf({ kind: 'thingList', archetype: 'wind-kind', via: [{ predicate: 'has' }] });

    expect(names(held)).toEqual(['Ridge January wind']);
  });

  it('leaves empty a column whose binding answers rows of another kind', async () => {
    expect(await columnOf({ kind: 'working', property: 'speed' })).toBeNull();
  });
});
