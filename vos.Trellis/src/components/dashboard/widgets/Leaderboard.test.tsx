import { describe, it, expect, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { Binding, LeaderMetric, LeaderboardWidget } from '@tendril-ui/tendril';
import type { ResolveContext, Row } from '@tendril-ui/tendril';

let rows: Row[] = [];

vi.mock('@tendril-ui/tendril', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@tendril-ui/tendril')>()),
  useBinding: () => ({ loading: false, error: false, value: rows }),
}));

const { Leaderboard } = await import('./Leaderboard');

const ENTITIES: Binding = { kind: 'compareEntities', properties: ['loss'] };

function renderRanking(metric: Omit<LeaderMetric, 'key' | 'label'>): void {
  rows = [
    { id: 'reservoir-a', name: 'Reservoir A', loss: 0 },
    { id: 'reservoir-b', name: 'Reservoir B', loss: 100 },
  ];
  const widget: LeaderboardWidget = {
    type: 'leaderboard',
    entities: ENTITIES,
    metrics: [{ key: 'loss', label: 'Loss', weight: 1, ...metric }],
  };
  render(<Leaderboard widget={widget} context={{} as ResolveContext} />);
}

function rankedNames(): string[] {
  return screen.getAllByRole('row').slice(1)
    .map((row) => row.querySelector('td')?.textContent?.replace('🏆', '').trim() ?? '');
}

function scoreBarWidth(name: string): number {
  const row = screen.getByText(name).closest('tr') as HTMLElement;
  return parseFloat((row.querySelector('i') as HTMLElement).style.width);
}

describe('a figure the model does not hold', () => {
  const cellsOf = (name: string) =>
    [...(screen.getByText(name).closest('tr') as HTMLElement).querySelectorAll('td')].slice(1).map((cell) => cell.textContent);

  function renderWithoutLoss(weight: number | undefined, held: Row[]) {
    rows = held;
    const metrics: LeaderMetric[] = [
      { key: 'yield', label: 'Yield', weight: 1 },
      { key: 'loss', label: 'Loss', weight, direction: 'down-good' },
    ];
    render(<Leaderboard widget={{ type: 'leaderboard', entities: ENTITIES, metrics }} context={{} as ResolveContext} />);
  }

  it('is drawn as a dash, and its row has no score and stands after the scored rows', () => {
    renderWithoutLoss(1, [
      { id: 'reservoir-a', name: 'Reservoir A', yield: 80, loss: null },
      { id: 'reservoir-b', name: 'Reservoir B', yield: 20, loss: 60 },
    ]);

    expect(rankedNames()).toEqual(['Reservoir B', 'Reservoir A']);
    expect(cellsOf('Reservoir A')).toEqual(['80', '—', '—']);
  });

  it('leaves the score as it is where its metric has no weight', () => {
    renderWithoutLoss(undefined, [{ id: 'reservoir-a', name: 'Reservoir A', yield: 80, loss: null }]);

    expect(cellsOf('Reservoir A')).toEqual(['80', '—', '80.0']);
  });

  it('wins no cup where no row has a score', () => {
    renderWithoutLoss(1, [{ id: 'reservoir-a', name: 'Reservoir A', yield: 80, loss: null }]);

    expect(screen.queryByText('🏆')).toBeNull();
  });
});

describe('Leaderboard scoring direction', () => {
  it('ranks the lowest value first for a low-is-good metric with stated bounds', () => {
    renderRanking({ direction: 'down-good', best: 0, worst: 100 });

    expect(rankedNames()).toEqual(['Reservoir A', 'Reservoir B']);
    expect(scoreBarWidth('Reservoir A')).toBe(100);
    expect(scoreBarWidth('Reservoir B')).toBe(0);
  });

  it('ranks the highest value first for a high-is-good metric with stated bounds', () => {
    renderRanking({ direction: 'up-good', best: 100, worst: 0 });

    expect(rankedNames()).toEqual(['Reservoir B', 'Reservoir A']);
    expect(scoreBarWidth('Reservoir B')).toBe(100);
    expect(scoreBarWidth('Reservoir A')).toBe(0);
  });

  it('fills in the bounds a low-is-good metric leaves out the low-is-good way round', () => {
    renderRanking({ direction: 'down-good' });

    expect(rankedNames()).toEqual(['Reservoir A', 'Reservoir B']);
    expect(scoreBarWidth('Reservoir A')).toBe(100);
  });

  it('scores a metric stating both bounds the same whichever direction it names', () => {
    renderRanking({ direction: 'up-good', best: 0, worst: 100 });

    expect(rankedNames()).toEqual(['Reservoir A', 'Reservoir B']);
    expect(scoreBarWidth('Reservoir A')).toBe(100);
  });
});
