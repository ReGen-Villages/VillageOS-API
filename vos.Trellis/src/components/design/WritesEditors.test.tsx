import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import type { ActionRecords, AskedValue, FormWidget } from '@tendril-ui/tendril';
import { ActionWritesEditor, AskedEditor, FormWritesEditor, PreviewEditor } from './WritesEditors';
import { catchmentContext } from './testOffers';

function commit(label: string, text: string) {
  const field = screen.getByLabelText(label);
  fireEvent.change(field, { target: { value: text } });
  fireEvent.blur(field);
}

describe('AskedEditor', () => {
  it('asks for another value, types it, offers a roster for a chosen one, and takes the last away', () => {
    let held: AskedValue[] | undefined;
    const onChange = vi.fn((next: AskedValue[] | undefined) => { held = next; });
    const draw = () => <AskedEditor label="Asks for" value={held} context={catchmentContext()} onChange={onChange} />;
    const { rerender } = render(draw());
    fireEvent.click(screen.getByRole('button', { name: 'Ask for another value' }));
    expect(held).toEqual([{ key: '', label: '' }]);
    rerender(draw());
    commit('Key', 'to');
    rerender(draw());
    fireEvent.change(screen.getByLabelText('Kind of value'), { target: { value: 'choice' } });
    expect(held).toEqual([{ key: 'to', label: '', kind: 'choice' }]);
    rerender(draw());
    fireEvent.change(screen.getByLabelText('Chosen from'), { target: { value: 'thingList' } });
    expect(held?.[0].options).toEqual({ kind: 'thingList' });
    rerender(draw());
    fireEvent.click(screen.getByLabelText('Optional'));
    expect(held?.[0].optional).toBe(true);
    rerender(draw());
    fireEvent.click(screen.getByRole('button', { name: 'Remove to' }));
    expect(held).toBeUndefined();
  });

  it('asks for a value taken as lines, offering no roster to choose from', () => {
    let held: AskedValue[] | undefined = [{ key: 'notes', label: '' }];
    const onChange = vi.fn((next: AskedValue[] | undefined) => { held = next; });
    const draw = () => <AskedEditor label="Asks for" value={held} context={catchmentContext()} onChange={onChange} />;
    const { rerender } = render(draw());
    fireEvent.change(screen.getByLabelText('Kind of value'), { target: { value: 'lines' } });
    expect(held).toEqual([{ key: 'notes', label: '', kind: 'lines' }]);
    rerender(draw());
    expect(screen.queryByLabelText('Chosen from')).toBeNull();
  });
});

describe('ActionWritesEditor', () => {
  it('offers the registered endpoints for the route, the kinds for the archetype, and adds a choice', () => {
    let held: ActionRecords = { via: '', choices: [] };
    const onChange = vi.fn((next: ActionRecords) => { held = next; });
    const draw = () => <ActionWritesEditor label="Writes" value={held} context={catchmentContext()} onChange={onChange} />;
    const { rerender } = render(draw());
    const offered = [...screen.getByLabelText('Posts to').parentElement!.querySelectorAll('datalist option')].map((option) => option.getAttribute('value'));
    expect(offered).toEqual(['/api/endpoints/intake']);
    commit('Posts to', '/api/endpoints/intake');
    expect(held.via).toBe('/api/endpoints/intake');
    rerender(draw());
    commit('Mints a Thing of kind', 'Reservoir');
    expect(held.archetype).toBe('reservoir-kind');
    rerender(draw());
    fireEvent.click(screen.getByLabelText('A row may be pressed again'));
    expect(held.repeatable).toBe(true);
    rerender(draw());
    fireEvent.click(screen.getByRole('button', { name: 'Add a choice' }));
    expect(held.choices).toEqual([{ label: '' }]);
    rerender(draw());
    commit('Act', 'fill');
    expect(held.choices[0]).toEqual({ label: '', act: 'fill' });
    rerender(draw());
    fireEvent.click(screen.getByRole('button', { name: 'Remove item 1' }));
    expect(held.choices).toEqual([]);
  });

  it('offers a choice the Things the widget draws its choices from, and writes the one picked by its identifier', () => {
    let held: ActionRecords = {
      choicesFrom: { from: { kind: 'thingList', archetype: 'reservoir-kind' }, predicate: 'supplies-type' },
      choices: [{ label: 'Promote' }],
    };
    const onChange = vi.fn((next: ActionRecords) => { held = next; });
    render(<ActionWritesEditor label="Writes" value={held} context={catchmentContext()} onChange={onChange} />);

    const offered = [...screen.getByLabelText('Names the Thing').parentElement!.querySelectorAll('datalist option')].map((option) => option.getAttribute('value'));
    expect(offered).toEqual(['North reservoir', 'South reservoir']);
    commit('Names the Thing', 'South reservoir');
    expect(held.choices[0]).toEqual({ label: 'Promote', target: 'reservoir-south' });
  });
});

describe('ActionWritesEditor carries', () => {
  const offeredBy = (label: string) =>
    [...screen.getByLabelText(label).parentElement!.querySelectorAll('datalist option')].map((option) => option.getAttribute('value'));

  it('carries a row value onto the minted Thing, offering the minted kind\'s properties and the row\'s keys', () => {
    let held: ActionRecords = { via: '/api/endpoints/intake', archetype: 'reservoir-kind', choices: [] };
    const onChange = vi.fn((next: ActionRecords) => { held = next; });
    const context = { ...catchmentContext(), rowKeys: [{ value: 'name' }, { value: 'volume' }] };
    const draw = () => <ActionWritesEditor label="Writes" value={held} context={context} onChange={onChange} />;
    const { rerender } = render(draw());

    fireEvent.click(screen.getByRole('button', { name: 'Carry another value' }));
    expect(held.carries).toEqual([{ property: '', reads: '' }]);
    rerender(draw());
    expect(offeredBy('Onto the minted Thing as')).toEqual(['capacity', 'level']);
    expect(offeredBy('Read from the row')).toEqual(['name', 'volume']);
    commit('Onto the minted Thing as', 'capacity');
    rerender(draw());
    commit('Read from the row', 'volume');
    expect(held.carries).toEqual([{ property: '{reservoir-kind}.capacity', reads: 'volume' }]);
    rerender(draw());

    fireEvent.click(screen.getByRole('button', { name: 'Remove capacity' }));
    expect(held.carries).toBeUndefined();
  });
});

describe('FormWritesEditor and PreviewEditor', () => {
  it('writes the route, the act and the kind minted, and a preview only once it has an act or a label', () => {
    let writes: FormWidget['writes'] = { via: '', act: '' };
    const onWrites = vi.fn((next: FormWidget['writes']) => { writes = next; });
    const { rerender } = render(<FormWritesEditor label="Writes" value={writes} context={catchmentContext()} onChange={onWrites} />);
    commit('Act', 'submit');
    expect(writes).toEqual({ via: '', act: 'submit' });
    rerender(<FormWritesEditor label="Writes" value={writes} context={catchmentContext()} onChange={onWrites} />);
    commit('Mints a Thing of kind', 'Village');
    expect(writes).toEqual({ via: '', act: 'submit', archetype: 'village-kind' });

    let preview: FormWidget['preview'];
    const onPreview = vi.fn((next: FormWidget['preview']) => { preview = next; });
    render(<PreviewEditor label="Preview" value={preview} onChange={onPreview} />);
    commit('Preview act', 'estimate');
    expect(preview).toEqual({ act: 'estimate', label: '' });
  });
});
