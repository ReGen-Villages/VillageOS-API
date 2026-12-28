import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import type { Binding, PieWidget, ResolveContext } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import { values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { Pie } = await import('./Pie');

const rows: Binding = { kind: 'thingList', archetype: 'Allocation' };
const widget: PieWidget = {
  type: 'pie', title: 'The land', rows, shareKey: 'percent', labelKey: 'use', wordingKey: 'words', colourKey: 'colour',
  orderKey: 'order', laidOverKey: 'over', amountKey: 'hectares', wholeKey: 'parcel', format: 'decimal1', unit: 'ha',
};
const use = (name: string, order: number, percent: number | null, over = 0) => ({
  id: name, use: name, order, percent, over, colour: '#3b7dd8', hectares: percent === null ? null : percent / 2, parcel: 50,
  words: JSON.stringify({ en: name, de: `${name} (de)` }),
});

function draw(...uses: ReturnType<typeof use>[]) {
  values.set(JSON.stringify(rows), uses);
  return render(<Pie widget={widget} context={{} as ResolveContext} />);
}
const slices = (container: HTMLElement) =>
  [...container.querySelectorAll('[data-slice]')].map((slice) => [slice.getAttribute('data-slice'), slice.getAttribute('stroke-dasharray')]);

afterEach(async () => {
  await act(() => i18n.changeLanguage('en'));
});

describe('a pie of the parts of a whole', () => {
  it('draws each part as wide as its share, in order, and leaves the rest of the whole empty', () => {
    const { container } = draw(use('Water', 2, 10), use('Food', 1, 60));

    expect(slices(container)).toEqual([['Food', '60 100'], ['Water', '10 100']]);
    expect(screen.getByText('Not used 30.0%')).toBeInTheDocument();
  });

  it('lists a part laid over the others and draws no slice for it', () => {
    const { container } = draw(use('Food', 1, 60), use('Energy', 2, 25, 1));

    expect(slices(container)).toEqual([['Food', '60 100']]);
    expect(screen.getByText('Energy 25.0%, laid over the others')).toBeInTheDocument();
    expect(screen.getByText('Not used 40.0%')).toBeInTheDocument();
  });

  it('says of the part under the pointer how much of the whole it is', () => {
    const { container } = draw(use('Food', 1, 60));

    fireEvent.mouseEnter(container.querySelector('[data-slice="Food"]')!);

    expect(screen.getByRole('tooltip')).toHaveTextContent('30.0 ha of 50.0 ha (60.0%)');
  });

  it('tells two parts of one name apart under the pointer', () => {
    const { container } = draw(use('Food', 1, 60), { ...use('Food', 2, 20), id: 'other food' });

    fireEvent.mouseEnter(container.querySelectorAll('[data-slice="Food"]')[1]);

    expect(screen.getByRole('tooltip')).toHaveTextContent('10.0 ha of 50.0 ha (20.0%)');
  });

  it('draws no slice for a share that is not known, and does not say how much is left', () => {
    const { container } = draw(use('Food', 1, 60), use('Water', 2, null));

    expect(slices(container)).toEqual([['Food', '60 100']]);
    expect(screen.getByText('Water —')).toBeInTheDocument();
    expect(screen.queryByText(/Not used/)).not.toBeInTheDocument();
  });

  it('names each part in the page language', async () => {
    await act(() => i18n.changeLanguage('de'));
    const { container } = draw(use('Food', 1, 60));

    expect(slices(container)[0][0]).toBe('Food (de)');
  });
});
