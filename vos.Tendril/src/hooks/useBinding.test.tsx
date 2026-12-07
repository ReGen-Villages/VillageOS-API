import { describe, it, expect } from 'vitest';
import { renderHook, waitFor } from '@testing-library/react';
import { buildModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { ModelReads } from '../api/modelReads';
import type { Binding } from '../types/dashboard';
import type { VosThing } from '../types/vos';
import { useBinding, useBindings } from './useBinding';

const dailyHigh: Binding = {
  kind: 'history', property: 'temperatureCelsius', windowSeconds: 86400,
  steps: [{ fold: 'day', function: 'Max' }],
};

const asking = (reduce: ModelReads['reduce']): ResolveContext => ({
  index: buildModelIndex([{ Id: 'site-1', Name: 'North site', IsArchetype: false, Properties: {} } as unknown as VosThing], []),
  scopeId: 'site-1',
  reads: { reduce } as unknown as ModelReads,
});

const refusing = (words: string) => asking(() => Promise.reject(new Error(words)));
const answering = asking(() => Promise.resolve({ Groups: [{ Key: '1', Value: 31.5 }], Samples: 24, UnusableSamples: 0 }));

describe('useBinding', () => {
  it('reports a refused history question with the refusal in the service\'s words', async () => {
    const context = refusing('429: the request budget is spent');
    const { result } = renderHook(() => useBinding(dailyHigh, context));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current).toEqual({ loading: false, value: null, error: true, failure: '429: the request budget is spent' });
  });

  it('reports a refusal that carries no words as a failure with none', async () => {
    const context = refusing('');
    const { result } = renderHook(() => useBinding(dailyHigh, context));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.error).toBe(true);
    expect(result.current.failure).toBeUndefined();
  });

  it('reports no failure for a question that is answered', async () => {
    const { result } = renderHook(() => useBinding(dailyHigh, answering));

    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current).toEqual({ loading: false, value: [{ key: '1', value: 31.5 }], error: false });
  });
});

describe('useBindings', () => {
  it('reports each refused history question with its words, and nothing for a slot that asks nothing', async () => {
    const context = refusing('400: too many groups');
    const { result } = renderHook(() => useBindings([dailyHigh, undefined], context));

    await waitFor(() => expect(result.current[0].loading).toBe(false));
    expect(result.current).toEqual([
      { loading: false, value: null, error: true, failure: '400: too many groups' },
      { loading: false, value: null, error: false },
    ]);
  });
});
