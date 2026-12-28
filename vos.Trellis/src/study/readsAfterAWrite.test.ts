import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { readingAfterEachWrite, type Reading } from './readsAfterAWrite';

describe('the reads after a change of the study is written', () => {
  const read = vi.fn<() => Promise<void>>();
  const said: Reading[] = [];
  const after = (milliseconds: number) => vi.advanceTimersByTimeAsync(milliseconds);
  const noAnswer = () => Promise.reject(new Error('no answer'));
  const reading = () => {
    const reads = readingAfterEachWrite(read, (now) => said.push(now));
    reads.start();
    return reads;
  };

  beforeEach(() => {
    vi.useFakeTimers();
    read.mockReset().mockResolvedValue();
    said.length = 0;
  });
  afterEach(() => vi.useRealTimers());

  it('reads once, at once, and says the figures are being worked out until that read is answered', async () => {
    reading().written();
    expect(said).toEqual(['workingOut']);

    await after(60_000);

    expect(read).toHaveBeenCalledTimes(1);
    expect(said).toEqual(['workingOut', 'settled']);
  });

  it('reads again two, four and eight seconds after a read that failed, and then no more', async () => {
    read.mockImplementation(noAnswer);
    reading().written();

    const readsSoFar: number[] = [];
    for (const wait of [0, 1999, 1, 3999, 1, 7999, 1, 60_000]) {
      await after(wait);
      readsSoFar.push(read.mock.calls.length);
    }

    expect(readsSoFar).toEqual([1, 1, 2, 2, 3, 3, 4, 4]);
    expect(said.at(-1)).toBe('refused');
  });

  it('says that a read failed until a later one is answered, and then reads no more', async () => {
    read.mockImplementationOnce(noAnswer);
    reading().written();
    await after(0);
    expect(said.at(-1)).toBe('refused');

    await after(60_000);

    expect(said.at(-1)).toBe('settled');
    expect(read).toHaveBeenCalledTimes(2);
  });

  it('takes no answer asked for before the latest write', async () => {
    let answerTheFirst: () => void = () => {};
    read.mockReturnValueOnce(new Promise((resolve) => (answerTheFirst = resolve)));
    read.mockReturnValueOnce(new Promise(() => {}));
    const reads = reading();
    reads.written();
    reads.written();

    answerTheFirst();
    await after(0);

    expect(said.at(-1)).toBe('workingOut');
  });

  it('leaves the reads of a failed write when another is written', async () => {
    read.mockImplementationOnce(noAnswer);
    const reads = reading();
    reads.written();
    await after(1000);
    reads.written();

    await after(60_000);

    expect(read).toHaveBeenCalledTimes(2);
  });

  it.each(['before its read is answered', 'while it waits to read again'])('reads no more once it is stopped %s', async (moment) => {
    read.mockImplementation(noAnswer);
    const reads = reading();
    reads.written();
    if (moment === 'while it waits to read again') await after(0);

    reads.stop();
    await after(60_000);

    expect(read).toHaveBeenCalledTimes(1);
  });

  it('reads nothing for a write answered after it is stopped, and reads for one after it is started again', async () => {
    const reads = reading();
    reads.stop();

    reads.written();
    await after(8000);
    expect(read).not.toHaveBeenCalled();
    expect(said).toEqual([]);

    reads.start();
    reads.written();
    await after(0);

    expect(read).toHaveBeenCalledTimes(1);
  });
});
