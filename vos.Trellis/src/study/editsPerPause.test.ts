import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { sendingOncePerPause, type StudyEdit } from './editsPerPause';

const PAUSE = 1000;
const food = (value: number): StudyEdit => ({ thingId: 'food', inputId: 'share', value });
const water = (value: number): StudyEdit => ({ thingId: 'water', inputId: 'share', value });

describe('sending the edits of a page once in each pause', () => {
  const send = vi.fn<(edits: StudyEdit[]) => Promise<void>>();
  const refused = vi.fn();
  beforeEach(() => {
    vi.useFakeTimers();
    send.mockReset().mockResolvedValue(undefined);
    refused.mockReset();
  });
  afterEach(() => vi.useRealTimers());

  it('sends one request when the edits stop, with the latest value of each input', async () => {
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(food(61));
    await vi.advanceTimersByTimeAsync(PAUSE - 1);
    edits.add(water(12));
    edits.add(food(62));
    await vi.advanceTimersByTimeAsync(PAUSE - 1);
    expect(send).not.toHaveBeenCalled();

    await vi.advanceTimersByTimeAsync(1);
    expect(send.mock.calls).toEqual([[[water(12), food(62)]]]);
  });

  it('holds the next request until the one being answered is done', async () => {
    let answer = () => {};
    send.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(food(61));
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.add(food(62));
    await vi.advanceTimersByTimeAsync(5 * PAUSE);
    expect(send).toHaveBeenCalledTimes(1);

    answer();
    await vi.advanceTimersByTimeAsync(0);
    expect(send).toHaveBeenLastCalledWith([food(62)]);
  });

  it('keeps an edit unsent for a whole pause of its own though a request was answered meanwhile', async () => {
    let answer = () => {};
    send.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(food(61));
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.add(food(62));
    answer();
    await vi.advanceTimersByTimeAsync(PAUSE - 1);
    expect(send).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(1);
    expect(send).toHaveBeenCalledTimes(2);
  });

  it('hands back the edits of a refused request, and sends the later ones', async () => {
    const reason = new Error('Too much land');
    send.mockRejectedValueOnce(reason);
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(food(99));
    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(refused.mock.calls).toEqual([[[food(99)], reason]]);

    edits.add(water(12));
    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(send).toHaveBeenLastCalledWith([water(12)]);
  });

  it('sends an edit that takes shared room only after the one that gives it is answered', async () => {
    let answer = () => {};
    send.mockImplementationOnce(() => new Promise((resolve) => (answer = resolve)));
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(water(5), 'given');
    edits.add(food(75), 'taken');
    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(send.mock.calls).toEqual([[[water(5)]]]);

    answer();
    await vi.advanceTimersByTimeAsync(0);
    expect(send).toHaveBeenLastCalledWith([food(75)]);
  });

  it('sends two edits that take shared room one after the other, each with the edits that take none', async () => {
    const edits = sendingOncePerPause(PAUSE, send, refused);
    const homes: StudyEdit = { thingId: 'study', inputId: 'homes', value: 40 };
    edits.add(food(61), 'taken');
    edits.add(homes);
    edits.add(water(11), 'taken');
    await vi.advanceTimersByTimeAsync(PAUSE);

    expect(send.mock.calls).toEqual([[[food(61), homes]], [[water(11)]]]);
  });

  it('sends what is waiting at once when the page is left', async () => {
    const edits = sendingOncePerPause(PAUSE, send, refused);
    edits.add(food(61));
    edits.sendNow();
    expect(send.mock.calls).toEqual([[[food(61)]]]);

    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(send).toHaveBeenCalledTimes(1);
  });
});
