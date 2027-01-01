import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { GanttWidget, ResolveContext } from '@tendril-ui/tendril';

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: () => ({ loading: false, value: [{ row: 'Pump', bars: [{ label: 'Service', start: 0.25, end: 0.75 }] }] }),
}));

const { Gantt } = await import('./Gantt');

describe('Gantt', () => {
  it('Bug 10884: runs its time from left to right in every language, the ticks and the bars alike', () => {
    const widget = { type: 'gantt', title: 'Maintenance', ticks: ['January', 'December'], now: 0.5 } as unknown as GanttWidget;

    render(<Gantt widget={widget} context={{} as ResolveContext} />);

    expect(screen.getByText('January').parentElement).toHaveAttribute('dir', 'ltr');
    expect(screen.getByTitle('Service').parentElement).toHaveAttribute('dir', 'ltr');
    expect(screen.getByText('Pump').closest('[dir]')).toBeNull();
  });
});
