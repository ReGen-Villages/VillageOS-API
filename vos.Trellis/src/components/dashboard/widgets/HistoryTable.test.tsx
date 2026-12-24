import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest';
import { act, render, screen, within } from '@testing-library/react';
import type { Binding, BindingResult, HistoryStepBinding, HistoryTableWidget, ResolveContext } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import { failed, unanswered, values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { HistoryTable } = await import('./HistoryTable');

type Fold = HistoryStepBinding['fold'];

function question(property: string, fold: Fold): Binding {
  return {
    kind: 'history', property, calendarYears: 10, minimumDaysPerYear: 365,
    steps: [{ fold: 'day', function: 'Average' }, { fold, function: 'Average' }],
  };
}

function answer(binding: Binding, rows: BindingResult): Binding {
  values.set(JSON.stringify(binding), rows);
  return binding;
}

const depth = (fold: Fold, rows: BindingResult) =>
  ({ label: 'Depth', unit: 'm', format: 'decimal1' as const, value: answer(question('depthMetres', fold), rows) });
const flow = (fold: Fold, rows: BindingResult) =>
  ({ label: 'Hours flowing', format: 'percent' as const, value: answer(question('isFlowing', fold), rows) });

const draw = (series: HistoryTableWidget['series']) =>
  render(<HistoryTable widget={{ type: 'historyTable', title: 'Per year', series }} context={{} as ResolveContext} />);

const rowsShown = () => within(screen.getByRole('table', { name: 'Per year' })).getAllByRole('row').slice(1)
  .map((row) => [...row.children].map((cell) => cell.textContent));

beforeEach(() => {
  values.clear();
  failed.clear();
  unanswered.clear();
});
afterEach(async () => {
  await act(() => i18n.changeLanguage('en'));
});

describe('a table of history questions', () => {
  it('shows a row for each period, oldest first, and each column in its own format and unit', () => {
    draw([
      depth('year', [{ key: '2023', value: 2.04 }, { key: '2024', value: 3 }]),
      flow('year', [{ key: '2023', value: 0.5 }, { key: '2024', value: 0.625 }]),
    ]);

    expect(screen.getAllByRole('columnheader').map((header) => header.textContent)).toEqual(['', 'Depth (m)', 'Hours flowing']);
    expect(rowsShown()).toEqual([['2023', '2.0', '50%'], ['2024', '3.0', '63%']]);
  });

  it('leaves a period blank in the column that has no answer for it, never nought', () => {
    draw([depth('year', [{ key: '2024', value: 3 }]), flow('year', [{ key: '2023', value: 0 }, { key: '2024', value: 1 }])]);

    expect(rowsShown()).toEqual([['2023', '—', '0%'], ['2024', '3.0', '100%']]);
  });

  it.each([
    ['en', 'Jul 2024'],
    ['de', 'Juli 2024'],
  ])('names a month of one year in the page language %s', async (language, name) => {
    await act(() => i18n.changeLanguage(language));
    draw([depth('month', [{ key: '2024-07', value: 3 }])]);

    expect(rowsShown()[0][0]).toBe(name);
  });

  it('names the months of the year, January first', () => {
    draw([depth('monthOfYear', [{ key: '10', value: 1 }, { key: '2', value: 3 }])]);

    expect(rowsShown().map(([name]) => name)).toEqual(['Feb', 'Oct']);
  });

  it('says there is nothing to show where no question has an answer', () => {
    draw([depth('year', [])]);

    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByText('No rows.')).toBeInTheDocument();
  });

  it('says it is loading until its questions are answered', () => {
    const series = [depth('year', [])];
    unanswered.add(JSON.stringify(series[0].value));
    draw(series);

    expect(screen.getByText('Loading…')).toBeInTheDocument();
  });

  it('shows the words a question was refused in beside the columns that were answered', () => {
    const series = [depth('year', [{ key: '2024', value: 3 }]), flow('year', [])];
    failed.set(JSON.stringify(series[1].value), '429: the request budget is spent');
    draw(series);

    expect(rowsShown()).toEqual([['2024', '3.0', '—']]);
    expect(screen.getByRole('alert')).toHaveTextContent('429: the request budget is spent');
  });

  it('says a question could not be read where the refusal carries no words', () => {
    const series = [depth('year', [])];
    failed.set(JSON.stringify(series[0].value), undefined);
    draw(series);

    expect(screen.getByRole('alert')).toHaveTextContent('Some of these figures could not be read.');
    expect(screen.queryByText('No rows.')).not.toBeInTheDocument();
  });
});
