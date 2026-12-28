import { describe, it, expect } from 'vitest';
import { EditorHistory, MAX_HISTORY } from './history';

type Snap = { v: number };

describe('EditorHistory', () => {
  it('starts empty — nothing to undo', () => {
    const h = new EditorHistory<Snap>();
    expect(h.canUndo()).toBe(false);
    expect(h.size).toBe(0);
    expect(h.undo()).toBeNull();
  });

  it('undo returns the state recorded before the last change', () => {
    const h = new EditorHistory<Snap>();
    h.record({ v: 1 }); // state before change 1
    expect(h.canUndo()).toBe(true);
    expect(h.undo()).toEqual({ v: 1 });
    expect(h.canUndo()).toBe(false);
  });

  it('undoes multiple changes in LIFO order', () => {
    const h = new EditorHistory<Snap>();
    h.record({ v: 1 });
    h.record({ v: 2 });
    h.record({ v: 3 });
    expect(h.undo()).toEqual({ v: 3 });
    expect(h.undo()).toEqual({ v: 2 });
    expect(h.undo()).toEqual({ v: 1 });
    expect(h.undo()).toBeNull();
  });

  it('caps the history at MAX_HISTORY, dropping the oldest', () => {
    const h = new EditorHistory<Snap>();
    for (let i = 0; i < MAX_HISTORY + 5; i++) h.record({ v: i });
    expect(h.size).toBe(MAX_HISTORY);
    // The 5 oldest were dropped; the newest is on top.
    expect(h.undo()).toEqual({ v: MAX_HISTORY + 4 });
  });

  it('forgets every earlier change, so undo goes no further back than a save or a load', () => {
    const h = new EditorHistory<Snap>();
    h.record({ v: 1 });
    h.record({ v: 2 });
    h.forget();
    expect(h.canUndo()).toBe(false);
    expect(h.size).toBe(0);
    expect(h.undo()).toBeNull();
  });
});
