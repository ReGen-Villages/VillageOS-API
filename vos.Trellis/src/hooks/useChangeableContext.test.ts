import { beforeEach, describe, expect, it, vi } from 'vitest';
import { renderHook } from '@testing-library/react';
import type { ModelChange, ResolveContext } from '@tendril-ui/tendril';
import { ApiError } from '../api/client';
import { modelApi } from '../api/modelApi';
import { useChangeableContext } from './useChangeableContext';

vi.mock('../api/modelApi', () => ({ modelApi: { applyFragment: vi.fn() } }));
const applyFragment = vi.mocked(modelApi.applyFragment);

const CHANGE: ModelChange = { Name: 'Well 1', Things: [], Relationships: [] };
const context = { reads: {} } as unknown as ResolveContext;
const changeModelFor = (mayChange: boolean) =>
  renderHook(() => useChangeableContext(context, mayChange)).result.current.reads.changeModel;

describe('useChangeableContext', () => {
  beforeEach(() => {
    applyFragment.mockReset().mockResolvedValue({} as never);
  });

  it('gives no way to change the model to a person who may not', () => {
    expect(changeModelFor(false)).toBeUndefined();
  });

  it('sends the change as it was composed', async () => {
    expect(await changeModelFor(true)!(CHANGE)).toBe('written');
    expect(JSON.parse(applyFragment.mock.calls[0][0])).toEqual(CHANGE);
  });

  it('answers a change refused because somebody else wrote first as its own outcome', async () => {
    const refusal = { error: 'Read again.', type: '/problems/fragment/relied-on-has-changed' };
    applyFragment.mockRejectedValueOnce(new ApiError(409, JSON.stringify(refusal)));
    expect(await changeModelFor(true)!(CHANGE)).toBe('changedMeanwhile');
  });

  it('throws every other refusal with its words', async () => {
    const refusal = { error: 'The value is not a number.', type: '/problems/fragment/write-refused' };
    applyFragment.mockRejectedValueOnce(new ApiError(400, JSON.stringify(refusal)));
    await expect(changeModelFor(true)!(CHANGE)).rejects.toThrow('The value is not a number.');
  });
});
