import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ResolveContext } from '../api/dashboardApi';
import { LEAST_TIME_BETWEEN_READS, useChangesSincePromotion } from './useChangesSincePromotion';

const asked = vi.fn();
const contextAt = (serverRefresh: number) => ({ serverRefresh, reads: { changesSincePromotion: asked } }) as unknown as ResolveContext;
const answerWith = (records: string[]) => ({ records: records.map((record) => ({ record, comparedWith: null, comparedAt: null, error: null, changes: [] })) });

const reading = () => renderHook(
  ({ records, serverRefresh }: { records: string[] | undefined; serverRefresh: number }) =>
    useChangesSincePromotion(records, ['p-has'], contextAt(serverRefresh)),
  { initialProps: { records: ['s1'] as string[] | undefined, serverRefresh: 0 } },
);

const passing = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));

describe('reading what changed since the last promotion', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    asked.mockReset().mockImplementation(({ RecordIds }: { RecordIds: string[] }) => Promise.resolve(answerWith(RecordIds)));
  });
  afterEach(() => vi.useRealTimers());

  it('asks at once for the rows listed, and again at once when other rows are listed', async () => {
    const { result, rerender } = reading();
    await passing(0);
    expect([...result.current.byRecord.keys()]).toEqual(['s1']);

    rerender({ records: ['s1', 's2'], serverRefresh: 0 });
    await passing(0);
    expect([...result.current.byRecord.keys()]).toEqual(['s1', 's2']);
  });

  it('asks nothing until the rows are known, nor where no row is listed', async () => {
    const { result, rerender } = reading();
    asked.mockClear();
    rerender({ records: undefined, serverRefresh: 1 });
    await passing(LEAST_TIME_BETWEEN_READS);
    rerender({ records: [], serverRefresh: 2 });
    await passing(LEAST_TIME_BETWEEN_READS);

    expect(asked).not.toHaveBeenCalled();
    expect(result.current.byRecord.size).toBe(0);
  });

  // The model announces every write, and each read costs the server one folder for each Thing with an input.
  it('asks again for the same rows once in each span however often the model changes', async () => {
    const { rerender } = reading();
    await passing(0);
    for (let refresh = 1; refresh <= 5; refresh += 1) {
      rerender({ records: ['s1'], serverRefresh: refresh });
      await passing(1000);
    }
    expect(asked).toHaveBeenCalledTimes(1);

    await passing(LEAST_TIME_BETWEEN_READS);
    expect(asked).toHaveBeenCalledTimes(2);
  });

  it('takes an answer that arrives after the model changed again', async () => {
    let answer: (response: unknown) => void = () => {};
    asked.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const { result, rerender } = reading();
    await passing(0);
    rerender({ records: ['s1'], serverRefresh: 1 });
    await act(async () => answer(answerWith(['s1'])));

    expect(result.current.byRecord.has('s1')).toBe(true);
  });

  it('drops an answer for rows no longer listed', async () => {
    const answers: ((response: unknown) => void)[] = [];
    asked.mockImplementation(() => new Promise((resolve) => answers.push(resolve)));
    const { result, rerender } = reading();
    await passing(0);
    rerender({ records: ['s2'], serverRefresh: 0 });
    await passing(0);
    await act(async () => answers[1](answerWith(['s2'])));
    await act(async () => answers[0](answerWith(['s1'])));

    expect([...result.current.byRecord.keys()]).toEqual(['s2']);
  });

  it('says why it could not be read', async () => {
    asked.mockRejectedValue(new Error('Forbidden'));
    const { result } = reading();
    await passing(0);

    expect(result.current).toEqual({ byRecord: new Map(), failure: 'Forbidden' });
  });
});
