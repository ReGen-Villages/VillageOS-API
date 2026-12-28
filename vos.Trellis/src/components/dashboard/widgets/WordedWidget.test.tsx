import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import type { Binding, BindingResult, ResolveContext, Widget } from '@tendril-ui/tendril';

import { unanswered, values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { WidgetRenderer } = await import('./WidgetRenderer');

const climate: Binding = { kind: 'verdict', states: [{ state: 'HotClimate' }] };
const rain: Binding = { kind: 'verdict', states: [{ state: 'VeryDryClimate' }] };
const rainfall: Binding = {
  kind: 'history', property: 'precipitationMillimetres', calendarYears: 10, minimumDaysPerYear: 365,
  steps: [{ fold: 'day', function: 'Sum' }, { fold: 'monthOfYear', function: 'Average' }],
};

function holds(binding: Binding, state: string, reads: string) {
  values.set(JSON.stringify(binding), [{ state, reads, property: 'p', operator: 'atLeast', target: null, value: null }] as BindingResult);
}

const headline: Widget = {
  type: 'columns',
  title: '{climate} and {rain}',
  series: [{ label: 'Rain', value: rainfall }],
  figures: [{ key: 'climate', value: climate }, { key: 'rain', value: rain }],
  says: [{ reads: 'A {climate} year.' }],
};

function draw(widget: Widget) {
  return render(<WidgetRenderer widget={widget} context={{} as ResolveContext} />);
}

beforeEach(() => {
  values.clear();
  unanswered.clear();
});

describe('a widget carrying words with figures', () => {
  it('draws its title with each figure put in', () => {
    holds(climate, 'HotClimate', 'Hot');
    holds(rain, 'VeryDryClimate', 'very dry');

    draw(headline);

    expect(screen.getByRole('heading', { name: 'Hot and very dry' })).toBeInTheDocument();
  });

  it('draws each of its sentences under it', () => {
    holds(climate, 'HotClimate', 'Hot');
    holds(rain, 'VeryDryClimate', 'very dry');

    draw(headline);

    expect(screen.getByText('A Hot year.')).toBeInTheDocument();
  });

  it('draws the widget with no title where a figure the title names is unanswered', () => {
    holds(climate, 'HotClimate', 'Hot');

    draw(headline);

    expect(screen.queryByText(/Hot and|\{rain\}/)).toBeNull();
    expect(screen.getByText('A Hot year.')).toBeInTheDocument();
  });

  it('never draws a placeholder while a figure is awaited', () => {
    unanswered.add(JSON.stringify(climate));
    holds(rain, 'VeryDryClimate', 'very dry');

    const { container } = draw(headline);

    expect(container.textContent).not.toContain('{');
  });
});
