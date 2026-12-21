import { describe, it, expect } from 'vitest';
import { buildModelIndex, type VosRelationship, type VosThing } from '@tendril-ui/tendril';
import { kindReachedBy, offersFor } from './designOffers';
import { catchmentOffers } from './testOffers';

describe('kindReachedBy', () => {
  const offers = catchmentOffers();

  it('follows each hop through the links the model holds from the kind reached so far', () => {
    expect(kindReachedBy('spring-kind', [{ predicate: 'feeds-type' }], offers)).toBe('reservoir-kind');
    expect(kindReachedBy('spring-kind', [{ predicate: 'feeds-type' }, { predicate: 'supplies-type' }], offers)).toBe('village-kind');
  });

  it('takes the kind a step states over what the links say, and reaches nothing where a hop is unknown', () => {
    expect(kindReachedBy('spring-kind', [{ predicate: 'anything', archetype: 'village-kind' }], offers)).toBe('village-kind');
    expect(kindReachedBy('spring-kind', [{ predicate: 'drains-type' }], offers)).toBeUndefined();
    expect(kindReachedBy(undefined, [{ predicate: 'feeds-type' }], offers)).toBeUndefined();
  });

  it('walks a link backwards when the step says so', () => {
    expect(kindReachedBy('reservoir-kind', [{ predicate: 'feeds-type', direction: 'in' }], offers)).toBe('spring-kind');
    expect(kindReachedBy('reservoir-kind', [{ predicate: 'feeds-type' }], offers)).toBeUndefined();
  });

  it('reaches nothing by a link named rather than identified', () => {
    expect(kindReachedBy('spring-kind', [{ predicate: 'feeds' }], offers)).toBeUndefined();
  });
});

describe('the members of a kind', () => {
  const thing = (Id: string, Name: string): VosThing => ({ Id, Name, Properties: {} });
  const is = (SubjectId: string, TargetId: string): VosRelationship =>
    ({ Id: `${SubjectId}-is`, Name: '', SubjectId, PredicateId: 'is', TargetId, Properties: {} });
  const index = buildModelIndex(
    [thing('is', 'is'), { ...thing('decision-kind', 'Decision'), IsArchetype: true }, thing('d-tapped', 'tapped'), thing('d-capped', 'capped'), thing('d-other', 'tapped')],
    [is('d-tapped', 'decision-kind'), is('d-capped', 'decision-kind')],
  );

  it('are the Things directly of it by identifier and name, in the order of their names', () => {
    expect(offersFor(index).membersOf('decision-kind')).toEqual([{ id: 'd-capped', name: 'capped' }, { id: 'd-tapped', name: 'tapped' }]);
    expect(offersFor(index).membersOf('d-tapped')).toEqual([]);
  });
});
