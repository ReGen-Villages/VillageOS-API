import { describe, it, expect, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { ResizablePanel } from './ResizablePanel';
import { useUiStore } from '../../stores/uiStore';

const OPENED_AT = 400;

function dragTheHandle(from: number, to: number): number {
  render(
    <ResizablePanel>
      <p>what it holds</p>
    </ResizablePanel>,
  );
  const parent = screen.getByText('what it holds').parentElement!.parentElement!.parentElement!;
  Object.defineProperty(parent, 'clientWidth', { value: 2000 });
  const handle = screen.getByText('what it holds').parentElement!.previousElementSibling!;

  fireEvent.pointerDown(handle, { clientX: from });
  fireEvent.pointerMove(handle, { clientX: to });
  fireEvent.pointerUp(handle);
  return useUiStore.getState().detailPanelWidth;
}

describe('ResizablePanel', () => {
  beforeEach(() => {
    Element.prototype.setPointerCapture = () => {};
    useUiStore.getState().setDetailPanelWidth(OPENED_AT);
  });
  afterEach(() => document.documentElement.removeAttribute('dir'));

  it('widens when its handle is pulled to the left on a page read from left to right', () => {
    expect(dragTheHandle(500, 450)).toBe(OPENED_AT + 50);
  });

  it('Bug 10885: widens when its handle is pulled to the right on a page read from right to left', () => {
    document.documentElement.setAttribute('dir', 'rtl');

    expect(dragTheHandle(500, 550)).toBe(OPENED_AT + 50);
  });
});
