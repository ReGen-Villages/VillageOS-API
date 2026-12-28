import type { ReactElement } from 'react';
import { expect } from 'vitest';
import { fireEvent, render } from '@testing-library/react';
import { SmallPicture } from './components/dashboard/widgets/smallPicture';

export function expectASmallPictureOf(chart: ReactElement) {
  const { container } = render(
    <SmallPicture.Provider value={{ answers: 'arrived', report: () => {}, drawsNothing: false, reportDrawsNothing: () => {} }}>{chart}</SmallPicture.Provider>,
  );

  expect(container.querySelector('svg, canvas')).not.toBeNull();
  expect([...container.querySelectorAll('text')].map((label) => label.textContent)).toEqual([]);
  expect(container.querySelector('ul')).toBeNull();
  expect(container.querySelector('button')).toBeNull();
  expect(container.querySelector('table')).toBeNull();

  for (const mark of container.querySelectorAll('[tabindex], svg, canvas')) {
    fireEvent.focus(mark);
    fireEvent.mouseEnter(mark);
    fireEvent.mouseMove(mark, { clientX: 100, clientY: 100 });
  }
  expect(container.querySelector('[role="tooltip"]')).toBeNull();
}
