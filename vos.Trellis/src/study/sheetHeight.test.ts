import { describe, expect, it } from 'vitest';
import { storedSheetHeight, storeSheetHeight } from './sheetHeight';

function memoryStorage(): Storage {
  const held = new Map<string, string>();
  return {
    get length() {
      return held.size;
    },
    clear: () => held.clear(),
    getItem: (key) => held.get(key) ?? null,
    key: (index) => [...held.keys()][index] ?? null,
    removeItem: (key) => void held.delete(key),
    setItem: (key, value) => void held.set(key, value),
  };
}

const refused = (): Storage => {
  throw new DOMException('The storage is blocked', 'SecurityError');
};

describe("the bottom sheet's height", () => {
  it('reads back the height it stored, and nothing once it is reset', () => {
    const storage = memoryStorage();
    expect(storedSheetHeight(() => storage)).toBeNull();

    storeSheetHeight(() => storage, 320);
    expect(storedSheetHeight(() => storage)).toBe(320);

    storeSheetHeight(() => storage, null);
    expect(storedSheetHeight(() => storage)).toBeNull();
  });

  it('reads no height from a value that is not one', () => {
    const storage = memoryStorage();
    storeSheetHeight(() => storage, 320);
    storage.setItem(storage.key(0)!, 'tall');
    expect(storedSheetHeight(() => storage)).toBeNull();
  });

  it('keeps working where the browser refuses its storage', () => {
    expect(storedSheetHeight(refused)).toBeNull();
    expect(() => storeSheetHeight(refused, 320)).not.toThrow();
  });
});
