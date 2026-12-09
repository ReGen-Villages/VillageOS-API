import { describe, it, expect, vi, beforeEach } from 'vitest';
import { renderHook, waitFor } from '@testing-library/react';
import { buildModelIndex, type VosThing } from '@tendril-ui/tendril';
import { useStatesByKind } from './useStatesByKind';

const mockGetAll = vi.fn();

vi.mock('../api/rangeApi', () => ({
  rangeApi: {
    getAll: (thingId: string) => mockGetAll(thingId),
  },
}));

const thing = (Id: string, Name: string, IsArchetype = false): VosThing => ({ Id, Name, Properties: {}, IsArchetype });
const binds = { Id: 'b1', SubjectId: 'spring-role', PredicateId: 'binds', TargetId: 'spring', Properties: {} };

describe('useStatesByKind', () => {
  beforeEach(() => {
    mockGetAll.mockReset();
    mockGetAll.mockResolvedValue({ OwnRanges: [{ Name: 'flowing' }], InheritedRanges: [] });
  });

  it('reads the states of the kind, not of a role of the same name that comes first', async () => {
    const modelIndex = buildModelIndex([thing('binds', 'binds'), thing('spring-role', 'Spring'), thing('spring', 'Spring', true)], [binds]);
    const { result } = renderHook(() => useStatesByKind(modelIndex));

    expect(result.current('Spring')).toBeUndefined();
    await waitFor(() => expect(result.current('Spring')).toEqual(['flowing']));
    expect(mockGetAll.mock.calls).toEqual([['spring']]);
  });

  it('asks for no states for a name only a role carries', () => {
    const modelIndex = buildModelIndex([thing('spring-role', 'Spring')], []);
    const { result } = renderHook(() => useStatesByKind(modelIndex));

    expect(result.current('Spring')).toBeUndefined();
    expect(mockGetAll).not.toHaveBeenCalled();
  });
});
