import { describe, it, expect, vi } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';
import { buildModelIndex, type ModelIndex, type ResolveContext } from '../api/dashboardApi';
import type { ModelReads } from '../api/modelReads';
import type { Binding } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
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

describe('a judged sentence that names figures by their property', () => {
  const dryArray = (panels: number) => buildModelIndex(
    [{ Id: 'north', Name: 'North array', IsArchetype: false, Properties: { panels } } as unknown as VosThing], [],
  );
  const judged: Binding = { kind: 'verdict', thing: 'north', states: [{ state: 'dry', reads: '{panels} panels' }] };

  it('shows them as the loaded model gives them, without asking for the states again', async () => {
    const thingsInState = vi.fn(() => Promise.resolve({ Things: [{ Id: 'north', Name: 'North array' }] }));
    const reads = { thingsInState, thingRanges: () => Promise.resolve(null) } as unknown as ModelReads;
    const context = (index: ModelIndex): ResolveContext => ({ index, scopeId: null, reads });
    const { result, rerender } = renderHook((given: ResolveContext) => useBindings([judged], given), { initialProps: context(dryArray(40)) });
    await act(async () => {});
    expect(result.current[0].value).toEqual([expect.objectContaining({ figures: { panels: 40 } })]);

    rerender(context(dryArray(44)));
    await act(async () => {});

    expect(result.current[0].value).toEqual([expect.objectContaining({ figures: { panels: 44 } })]);
    expect(thingsInState).toHaveBeenCalledTimes(1);
  });
});

describe('a table narrowed to a state', () => {
  const spring = { Id: 'spring', Name: 'spring', IsArchetype: true, Properties: {} } as unknown as VosThing;
  const is = { Id: 'is', Name: 'is', IsArchetype: false, Properties: {} } as unknown as VosThing;
  const springs = (flowPerSecond: number) => buildModelIndex(
    [spring, is, { Id: 'north', Name: 'North spring', IsArchetype: false, Properties: { flowPerSecond } } as unknown as VosThing],
    [{ Id: 'north-is-spring', Name: '', SubjectId: 'north', PredicateId: 'is', TargetId: 'spring', Properties: {} } as VosRelationship],
  );
  const flowingSprings: Binding = { kind: 'thingList', archetype: 'spring', inState: 'flowing' };

  function drawn(binding: Binding) {
    let flowing: string[] = [];
    const thingsInState = vi.fn(() => Promise.resolve({ Things: flowing.map((Id) => ({ Id, Name: Id })) }));
    const reads = { thingsInState } as unknown as ModelReads;
    const context = (index: ModelIndex, stateVersions: Record<string, number>, serverRefresh = 0): ResolveContext =>
      ({ index, scopeId: null, stateVersions, serverRefresh, reads });
    const index = springs(4);
    const table = renderHook((given: ResolveContext) => useBinding(binding, given), { initialProps: context(index, {}) });
    const settled = () => act(async () => {});
    return { ...table, context, index, settled, thingsInState, nowFlowing: (ids: string[]) => { flowing = ids; } };
  }

  it('is asked again when a Thing enters or leaves the state, with the loaded model unchanged', async () => {
    const { result, rerender, context, index, settled, nowFlowing } = drawn(flowingSprings);
    await settled();
    expect(result.current.value).toEqual([]);

    nowFlowing(['north']);
    rerender(context(index, { flowing: 1 }));
    await settled();
    expect(result.current.value).toEqual([expect.objectContaining({ id: 'north' })]);

    nowFlowing([]);
    rerender(context(index, { flowing: 2 }));
    await settled();
    expect(result.current.value).toEqual([]);
  });

  it('is asked again when the page refreshes, and not when another state changes', async () => {
    const { rerender, context, index, settled, thingsInState } = drawn(flowingSprings);
    await settled();

    rerender(context(index, { dry: 1 }));
    await settled();
    expect(thingsInState).toHaveBeenCalledTimes(1);

    rerender(context(index, { dry: 1 }, 1));
    await settled();
    expect(thingsInState).toHaveBeenCalledTimes(2);
  });

  it('still follows the values the loaded model gives its rows', async () => {
    const { result, rerender, context, settled, nowFlowing } = drawn(flowingSprings);
    nowFlowing(['north']);
    await settled();

    rerender(context(springs(9), {}));
    await settled();

    expect(result.current.value).toEqual([expect.objectContaining({ id: 'north', flowPerSecond: 9 })]);
  });

  it('is not asked again on each change of the loaded model when a column is asked of the platform', async () => {
    const { rerender, context, settled, thingsInState } = drawn({
      ...flowingSprings, computed: [{ key: 'state', value: { kind: 'stateOf', states: ['flowing'] } }],
    } as Binding);
    await settled();

    rerender(context(springs(9), {}));
    await settled();

    expect(thingsInState).toHaveBeenCalledTimes(1);
  });
});

describe('a history question counted by a limit the model holds', () => {
  const thing = (Id: string, Properties: Record<string, unknown> = {}) => ({ Id, Name: Id, IsArchetype: false, Properties }) as unknown as VosThing;
  const survey = { Id: 'surveys', Name: '', SubjectId: 'survey', PredicateId: 'surveys', TargetId: 'site-1', Properties: {} } as VosRelationship;
  const limitOnTheSurvey: Binding = { kind: 'related', via: [{ predicate: 'surveys', direction: 'in' }], property: 'hotFromCelsius' };
  const limitOnTheSite: Binding = { kind: 'property', thing: '$scope', property: 'hotFromCelsius' };
  const hotDays = (threshold: Binding): Binding => ({
    kind: 'history', property: 'temperatureCelsius', windowSeconds: 86400,
    steps: [{ fold: 'day', function: 'Max' }, { fold: 'year', function: 'CountAtOrAbove', threshold }],
  });

  const answers: ModelReads['reduce'] = () => Promise.resolve({ Groups: [{ Key: '1', Value: 4 }], Samples: 24, UnusableSamples: 0 });

  function drawnWith(bindings: Binding[], reduce = vi.fn(answers)) {
    const holding = (onTheSurvey: number, onTheSite: number, windSpeed = 0): ResolveContext => ({
      index: buildModelIndex(
        [thing('site-1', { hotFromCelsius: onTheSite, windSpeed }), thing('survey', { hotFromCelsius: onTheSurvey }), thing('surveys')], [survey],
      ),
      scopeId: 'site-1',
      reads: { reduce } as unknown as ModelReads,
    });
    const drawn = renderHook((context: ResolveContext) => useBindings(bindings, context), { initialProps: holding(30, 30) });
    const settled = () => act(async () => {});
    const thresholdsAsked = () => reduce.mock.calls.map(([question]) => question.steps[1]?.threshold);
    return { ...drawn, reduce, holding, settled, thresholdsAsked };
  }

  it.each([
    ['a Thing related to the site', limitOnTheSurvey, [35, 30]],
    ['the site itself', limitOnTheSite, [30, 35]],
  ] as const)('is asked again with the new limit when it changes on %s', async (_, limit, [onTheSurvey, onTheSite]) => {
    const { rerender, holding, settled, thresholdsAsked } = drawnWith([hotDays(limit)]);
    await settled();

    rerender(holding(onTheSurvey, onTheSite));
    await settled();

    expect(thresholdsAsked()).toEqual([30, 35]);
  });

  it('asks nothing again for the questions beside it, which keep their answers', async () => {
    const { rerender, holding, settled, thresholdsAsked, result } = drawnWith([dailyHigh, hotDays(limitOnTheSurvey)]);
    await settled();

    rerender(holding(35, 30));
    await settled();

    expect(thresholdsAsked()).toEqual([undefined, 30, 35]);
    expect(result.current.map((state) => state.value)).toEqual([[{ key: '1', value: 4 }], [{ key: '1', value: 4 }]]);
  });

  it('asks nothing again when something else in the model changes', async () => {
    const { rerender, holding, settled, reduce } = drawnWith([hotDays(limitOnTheSurvey)]);
    await settled();

    rerender(holding(30, 30, 12));
    await settled();

    expect(reduce).toHaveBeenCalledTimes(1);
  });

  it('asks a refused question again when a question beside it is asked again', async () => {
    let isBudgetSpent = true;
    const { rerender, holding, settled, result } = drawnWith([dailyHigh, hotDays(limitOnTheSurvey)], vi.fn<ModelReads['reduce']>((question) =>
      isBudgetSpent && question.steps.length === 1 ? Promise.reject(new Error('429: the request budget is spent')) : answers(question)));
    await settled();
    isBudgetSpent = false;
    expect(result.current[0].error).toBe(true);

    rerender(holding(35, 30));
    await settled();

    expect(result.current[0]).toEqual({ loading: false, value: [{ key: '1', value: 4 }], error: false });
  });
});
