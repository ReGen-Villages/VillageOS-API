// Undo keeps the editor's state from before each change. The caller passes copies it will not change, and nothing
// here changes them.

export const MAX_HISTORY = 50;

export class EditorHistory<T> {
  private past: T[] = [];

  /** The oldest is dropped past MAX_HISTORY. */
  record(previous: T): void {
    this.past.push(previous);
    if (this.past.length > MAX_HISTORY) this.past.shift();
  }

  canUndo(): boolean {
    return this.past.length > 0;
  }

  undo(): T | null {
    return this.past.pop() ?? null;
  }

  forget(): void {
    this.past = [];
  }

  get size(): number {
    return this.past.length;
  }
}
