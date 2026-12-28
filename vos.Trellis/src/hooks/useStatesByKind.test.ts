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

  it('reads the states of the kind its identifier names', async () => {
    const modelIndex = buildModelIndex([thing('binds', 'binds'), thing('spring-role', 'Spring'), thing('spring', 'Spring', true)], [binds]);
    const { result } = renderHook(() => useStatesByKind(modelIndex));

    expect(result.current('spring')).toBeUndefined();
    await waitFor(() => expect(result.current('spring')).toEqual(['flowing']));
    expect(mockGetAll.mock.calls).toEqual([['spring']]);
  });

  it('asks for no states for an identifier that names no kind', () => {
    const modelIndex = buildModelIndex([thing('binds', 'binds'), thing('spring-role', 'Spring'), thing('spring', 'Spring', true)], [binds]);
    const { result } = renderHook(() => useStatesByKind(modelIndex));

    expect(result.current('spring-role')).toBeUndefined();
    expect(result.current('Spring')).toBeUndefined();
    expect(mockGetAll).not.toHaveBeenCalled();
  });
});
