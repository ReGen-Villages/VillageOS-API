import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { refusalIn } from '../api/refusals';
import type { StudyEdit } from './editsPerPause';
import { holdingEdits } from './heldEdits';

const PAUSE = 1000;
const food = (value: number): StudyEdit => ({ thingId: 'food', inputId: 'share', value });
const water = (value: number): StudyEdit => ({ thingId: 'water', inputId: 'share', value });
const refusing = (...changes: { index: number; error: string }[]) => refusalIn({ code: 'changesRefused', values: { changes } }, 400);

describe('the edits of a study a page holds until the model has them', () => {
  const send = vi.fn<(edits: StudyEdit[]) => Promise<void>>();
  const onWritten = vi.fn();
  const onChanged = vi.fn();
  const holding = () => holdingEdits({ pauseMilliseconds: PAUSE, send, onWritten, onChanged });

  beforeEach(() => {
    vi.useFakeTimers();
    send.mockReset().mockResolvedValue(undefined);
    onWritten.mockReset();
    onChanged.mockReset();
  });
  afterEach(() => vi.useRealTimers());

  it('holds an edit from the press until a read that began after the write is answered', async () => {
    const edits = holding();
    edits.edit(food(61));
    expect(edits.unsaved('food', 'share')).toEqual(food(61));
    const readBeforeTheWrite = edits.readStarted();
    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(onWritten).toHaveBeenCalledTimes(1);

    readBeforeTheWrite();
    expect(edits.unsaved('food', 'share')).toEqual(food(61));

    edits.readStarted()();
    expect(edits.unsaved('food', 'share')).toBeUndefined();
  });

  it('keeps a newer edit of the same input when a read brings the older one', async () => {
    const edits = holding();
    edits.edit(food(61));
    await vi.advanceTimersByTimeAsync(PAUSE);
    const read = edits.readStarted();
    edits.edit(food(62));

    read();

    expect(edits.unsaved('food', 'share')).toEqual(food(62));
  });

  it('gives each refused edit its reason, shows the model again for it, and sends the others once more', async () => {
    send.mockRejectedValueOnce(refusing({ index: 1, error: 'Water can take at most 12 percent.' }));
    const edits = holding();
    edits.edit(food(61));
    edits.edit(water(30));
    await vi.advanceTimersByTimeAsync(PAUSE);

    expect(edits.refusal('water', 'share')).toBe('Water can take at most 12 percent.');
    expect(edits.unsaved('water', 'share')).toBeUndefined();
    expect(edits.refusal('food', 'share')).toBeUndefined();
    expect(edits.unsaved('food', 'share')).toEqual(food(61));
    expect(onWritten).not.toHaveBeenCalled();

    await vi.advanceTimersByTimeAsync(PAUSE);
    expect(send).toHaveBeenLastCalledWith([food(61)]);
    expect(onWritten).toHaveBeenCalledTimes(1);
  });

  it('sends an edit a second time in its own request where it takes the room an edit before it gives', async () => {
    let refuse = (_reason: unknown) => {};
    send.mockImplementationOnce(() => new Promise((_, reject) => (refuse = reject)));
    const edits = holding();
    edits.edit({ thingId: 'study', inputId: 'homes', value: 1 });
    edits.edit(food(61), 'taken');
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.edit(water(9), 'given');

    refuse(refusing({ index: 0, error: 'Refused.' }));
    await vi.advanceTimersByTimeAsync(2 * PAUSE);

    expect(send.mock.calls.slice(1)).toEqual([[[water(9)]], [[food(61)]]]);
  });

  it('gives every edit the reason where the whole request failed, and sends none of them again', async () => {
    send.mockRejectedValueOnce(new Error('The service did not answer.'));
    const edits = holding();
    edits.edit(food(61));
    edits.edit(water(12));
    await vi.advanceTimersByTimeAsync(10 * PAUSE);

    expect([edits.refusal('food', 'share'), edits.refusal('water', 'share')]).toEqual([
      'The service did not answer.',
      'The service did not answer.',
    ]);
    expect(edits.unsaved('food', 'share')).toBeUndefined();
    expect(send).toHaveBeenCalledTimes(1);
  });

  it('takes the reason away when the person edits the input again', async () => {
    send.mockRejectedValueOnce(refusing({ index: 0, error: 'Refused.' }));
    const edits = holding();
    edits.edit(food(90));
    await vi.advanceTimersByTimeAsync(PAUSE);

    edits.edit(food(61));

    expect(edits.refusal('food', 'share')).toBeUndefined();
  });

  it('says nothing of a refused edit that a newer one has replaced', async () => {
    let refuse = (_reason: unknown) => {};
    send.mockImplementationOnce(() => new Promise((_, reject) => (refuse = reject)));
    const edits = holding();
    edits.edit(food(90));
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.edit(food(61));

    refuse(refusing({ index: 0, error: 'Refused.' }));
    await vi.advanceTimersByTimeAsync(PAUSE);

    expect(edits.refusal('food', 'share')).toBeUndefined();
    expect(send).toHaveBeenLastCalledWith([food(61)]);
  });

  it('says whether an edit still waits for the model', async () => {
    const edits = holding();
    expect(edits.isWaiting()).toBe(false);
    edits.edit(food(61));
    expect(edits.isWaiting()).toBe(true);
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.readStarted()();
    expect(edits.isWaiting()).toBe(false);
  });

  it('tells the page of every change it has to draw', async () => {
    const edits = holding();
    edits.edit(food(61));
    expect(onChanged).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(PAUSE);
    edits.readStarted()();
    expect(onChanged).toHaveBeenCalledTimes(2);
  });
});
