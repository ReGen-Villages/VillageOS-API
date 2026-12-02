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

function openTheTopic() {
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
}

const chart = () => screen.getByRole('img', { name: 'Monthly precipitation', hidden: true });
const tableButton = () => screen.getByRole('button', { name: 'Table' });

describe('a chart opened full width', () => {
  it('shows its table in place of the chart on its table button, and the chart again on the next press', () => {
    openTheTopic();
    fireEvent.click(screen.getByRole('button', { name: 'Open Monthly precipitation' }));
    expect(chart()).toBeVisible();
    expect(tableButton()).toHaveAttribute('aria-pressed', 'false');

    fireEvent.click(tableButton());

    expect(chart()).not.toBeVisible();
    expect(screen.getByRole('table')).toBeVisible();
    expect(tableButton()).toBeVisible();
    expect(tableButton()).toHaveAttribute('aria-pressed', 'true');

    fireEvent.click(tableButton());

    expect(chart()).toBeVisible();
    expect(tableButton()).toHaveAttribute('aria-pressed', 'false');
  });
});

describe('a chart in an opened topic\'s list of charts', () => {
  it('keeps the chart drawn when its table is shown under it', () => {
    openTheTopic();

    fireEvent.click(tableButton());

    expect(chart()).toBeVisible();
    expect(tableButton()).toHaveAttribute('aria-pressed', 'true');
  });
});
