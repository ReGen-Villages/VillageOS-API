import { describe, it, expect } from 'vitest';
import { kindReachedBy } from './designOffers';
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
