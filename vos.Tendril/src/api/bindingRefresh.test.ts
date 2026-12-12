import { describe, it, expect } from 'vitest';
import { statesRead } from './bindingRefresh';

describe('the states a binding reads', () => {
  it('include the state a step of a walked thing list keeps', () => {
    expect(statesRead({
      kind: 'thingList',
      archetype: 'Reservoir',
      via: [{ predicate: 'feeds', direction: 'in', inState: 'flowing' }, { predicate: 'supplies' }],
    })).toContain('flowing');
  });
});
