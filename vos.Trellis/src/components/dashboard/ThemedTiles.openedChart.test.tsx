import { describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import type { Binding, DashboardSection, ModelReads, ResolveContext } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';

import { values } from '../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../testBindingValues')).withAnsweredBindings(importOriginal));

const { ThemedTiles } = await import('./ThemedTiles');

const monthlyRain: Binding = {
  kind: 'history',
  property: 'precipitationMillimetres',
  calendarYears: 1,
  minimumDaysPerYear: 365,
  steps: [{ fold: 'monthOfYear', function: 'Sum' }],
};
values.set(JSON.stringify(monthlyRain), [12, 9, 14, 6, 2, 0, 1, 0, 3, 8, 16, 24].map((value, month) => ({ key: String(month + 1), value })));

const sections: DashboardSection[] = [
  {
    theme: 'Water',
    widgets: [{ type: 'columns', title: 'Monthly precipitation', unit: 'mm', format: 'integer', value: monthlyRain }],
  },
];

const context: ResolveContext = { index: buildModelIndex([], []), scopeId: null, reads: {} as ModelReads };

describe('a chart opened full width', () => {
  it('keeps its table button, which shows the table of the chart\'s figures', () => {
    render(
      <ThemedTiles
        sections={sections}
        themes={[{ name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 1 }]}
        wording={{}}
        context={context}
        translate={(text) => text}
      />,
    );
    fireEvent.click(screen.getByRole('button', { name: 'Water' }));
    fireEvent.click(screen.getByRole('button', { name: 'Open Monthly precipitation' }));

    const table = screen.getByRole('button', { name: 'Table' });
    expect(table).toHaveAttribute('aria-pressed', 'false');

    fireEvent.click(table);

    expect(table).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('table')).toBeVisible();
  });
});
