import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { readingAfterEachWrite, type Reading } from './readsAfterAWrite';

describe('the reads after a change of the study is written', () => {
  const read = vi.fn<() => Promise<boolean>>();
  const said: Reading[] = [];
  const after = (milliseconds: number) => vi.advanceTimersByTimeAsync(milliseconds);
  const reading = () => {
    const reads = readingAfterEachWrite(read, (now) => said.push(now));
    reads.start();
    return reads;
  };

  beforeEach(() => {
    vi.useFakeTimers();
    read.mockReset().mockResolvedValue(true);
    said.length = 0;
  });
  afterEach(() => vi.useRealTimers());

  it('reads at once, and again two, four and eight seconds after the write', async () => {
    reading().written();

    const readsSoFar: number[] = [];
    for (const wait of [0, 1999, 1, 1999, 1, 3999, 1, 60_000]) {
      await after(wait);
      readsSoFar.push(read.mock.calls.length);
    }

    expect(readsSoFar).toEqual([1, 1, 2, 2, 3, 3, 4, 4]);
  });

  it('says the figures are being worked out until a read brings nothing new', async () => {
    read.mockResolvedValueOnce(true).mockResolvedValue(false);
    reading().written();
    await after(0);
    expect(said.at(-1)).toBe('workingOut');

    await after(2000);

    expect(said.at(-1)).toBe('settled');
  });

  it('says so again when a later read brings a figure after all', async () => {
    read.mockResolvedValueOnce(true).mockResolvedValueOnce(false).mockResolvedValue(true);
    reading().written();

    await after(4000);

    expect(said.at(-1)).toBe('workingOut');
  });

  it('stops saying so after the last read', async () => {
    reading().written();

    await after(8000);

    expect(said.at(-1)).toBe('settled');
  });

  it('says that a read failed until a later one is answered', async () => {
    read.mockRejectedValueOnce(new Error('no answer'));
    reading().written();
    await after(0);
    expect(said.at(-1)).toBe('refused');

    await after(2000);

    expect(said.at(-1)).toBe('workingOut');
  });

  it('starts again at a second write and takes no answer asked for before it', async () => {
    let answerTheFirst: (isNew: boolean) => void = () => {};
    read.mockReturnValueOnce(new Promise((resolve) => (answerTheFirst = resolve)));
    const reads = reading();
    reads.written();
    await after(1000);
    reads.written();
    await after(0);

    answerTheFirst(false);
    await after(0);

    expect(said.at(-1)).toBe('workingOut');
    await after(8000);
    expect(read).toHaveBeenCalledTimes(5);
  });

  it('reads no more once it is stopped', async () => {
    const reads = reading();
    reads.written();
    await after(0);

    reads.stop();
    await after(8000);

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
