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
  archetype: 'MonthlyPrevailingWind',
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
});
