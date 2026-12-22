import { describe, expect, it, vi } from 'vitest';
import type { RecordChanges } from '../types/vos';
import type { ModelReads } from './modelReads';
import { changesSincePromotion } from './changesSincePromotion';

const unchanged = (record: string): RecordChanges => ({ record, comparedWith: 'promotion', comparedAt: '2026-03-02T12:00:00Z', error: null, changes: [] });

function readsAnswering() {
  const asked = vi.fn((request: { RecordIds: string[]; FollowedPredicateNames: string[] }) =>
    Promise.resolve({ records: request.RecordIds.map(unchanged) }));
  return { asked, reads: { changesSincePromotion: asked } as unknown as ModelReads };
}

const records = (count: number) => Array.from({ length: count }, (_, position) => `spring-${position}`);

describe('what changed in each record since its last promotion', () => {
  it('is asked once for every record, with the predicates a promotion follows, and answered by record', async () => {
    const { asked, reads } = readsAnswering();

    const changes = await changesSincePromotion(['s1', 's2'], ['p-has', 'p-feeds'], reads);

    expect(asked.mock.calls).toEqual([[{ RecordIds: ['s1', 's2'], FollowedPredicateNames: ['p-has', 'p-feeds'] }]]);
    expect([...changes]).toEqual([['s1', unchanged('s1')], ['s2', unchanged('s2')]]);
  });

  it.each([[100, [100]], [101, [100, 1]]])('is asked a hundred records at a time: %i', async (count, sizes) => {
    const { asked, reads } = readsAnswering();

    const changes = await changesSincePromotion(records(count), [], reads);

    expect(asked.mock.calls.map(([request]) => request.RecordIds.length)).toEqual(sizes);
    expect(changes.size).toBe(count);
  });

  it('is not asked where there is no record', async () => {
    const { asked, reads } = readsAnswering();

    expect((await changesSincePromotion([], ['p-has'], reads)).size).toBe(0);
    expect(asked).not.toHaveBeenCalled();
  });

  it('is refused where the page has no way to ask', async () => {
    await expect(changesSincePromotion(['s1'], [], {} as ModelReads)).rejects.toThrow('This page cannot read what changed.');
  });
});
