import { expect } from 'vitest';

/** jsdom lays nothing out, so this reads the markup; a margin on the bdi itself would follow its text's direction, not the page's. */
export function expectKeptApart(text: HTMLElement) {
  expect(text.tagName).toBe('BDI');
  expect(text.className).not.toMatch(/\bm[a-z]?-/);
  expect(text.parentElement?.className).toMatch(/\bms-/);
}
