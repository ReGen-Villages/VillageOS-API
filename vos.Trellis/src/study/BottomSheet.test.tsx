import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import i18n from '../i18n';
import { BottomSheet } from './BottomSheet';
import { storedSheetHeight, storeSheetHeight } from './sheetHeight';

const held = new Map<string, string>();
const storage = (): Storage =>
  ({
    getItem: (key: string) => held.get(key) ?? null,
    setItem: (key: string, value: string) => void held.set(key, value),
    removeItem: (key: string) => void held.delete(key),
  }) as Storage;

const onSourcesOpen = vi.fn();
const sheet = () => screen.getByRole('region', { name: 'Step details' });

function draw() {
  render(
    <BottomSheet onSourcesOpen={onSourcesOpen} storage={storage}>
      <p>What the step shows</p>
    </BottomSheet>,
  );
}

beforeEach(async () => {
  held.clear();
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
});

describe('the bottom sheet', () => {
  it("holds the step's content, with the Sources and credits button", () => {
    draw();
    expect(screen.getByText('What the step shows')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Sources and credits' }));
    expect(onSourcesOpen).toHaveBeenCalledTimes(1);
  });

  it('opens at the height it was left at, and a double-click on its edge resets it', () => {
    storeSheetHeight(storage, 320);
    draw();
    expect(sheet().style.height).toBe('320px');

    fireEvent.doubleClick(screen.getByRole('separator', { name: 'Resize the panel. Double-click to reset it.' }));
    expect(sheet().style.height).toBe('');
    expect(storedSheetHeight(storage)).toBeNull();
  });

  it('keeps the height it is dragged to', () => {
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 800 });
    draw();
    const edge = screen.getByRole('separator', { name: 'Resize the panel. Double-click to reset it.' });

    fireEvent.pointerDown(edge, { clientY: 600 });
    fireEvent.pointerMove(window, { clientY: 500 });
    fireEvent.pointerUp(window, { clientY: 500 });

    expect(sheet().style.height).toBe('300px');
    expect(storedSheetHeight(storage)).toBe(300);
  });
});
