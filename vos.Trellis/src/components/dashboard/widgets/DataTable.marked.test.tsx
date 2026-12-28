import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { ResolveContext, TableWidget } from '@tendril-ui/tendril';

const answered = vi.hoisted(() => ({
  loading: false, error: false,
  value: [{ id: 'half', share: 50, isChosen: 0 }, { id: 'most', share: 80, isChosen: 1 }, { id: 'unknown', share: 90 }],
}));
vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: () => answered,
}));

const { WidgetRenderer } = await import('./WidgetRenderer');

const widget: TableWidget = {
  type: 'table',
  rows: { kind: 'thingList', archetype: 'level' },
  columns: [{ key: 'share', label: 'Share', numeric: true }],
  sortKey: 'share',
  sortDirection: 'ascending',
};
const draw = (over: Partial<TableWidget>) =>
  render(<WidgetRenderer widget={{ ...widget, ...over }} context={{} as ResolveContext} />);
const marks = () => screen.getAllByRole('row').slice(1).map((row) => [row.textContent, row.getAttribute('aria-current')]);

describe('a table that names what marks a row', () => {
  it('marks the rows whose cell holds that value, and no row that holds none', () => {
    draw({ markedWhere: { key: 'isChosen', equals: 1 } });

    expect(marks()).toEqual([['50', null], ['80', 'true'], ['90', null]]);
  });

  it('marks no row where it names nothing', () => {
    draw({});

    expect(marks()).toEqual([['50', null], ['80', null], ['90', null]]);
  });
});
