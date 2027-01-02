import { describe, it, expect } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import type { ActionRecords, FormWidget } from '@tendril-ui/tendril';
import { ActionWritesEditor, FormWritesEditor } from './WritesEditors';
import { catchmentContext } from './testOffers';

function commit(label: string, text: string) {
  const field = screen.getByLabelText(label);
  fireEvent.change(field, { target: { value: text } });
  fireEvent.blur(field);
}

const press = (name: string) => fireEvent.click(screen.getByRole('button', { name }));
const tick = (label: string) => fireEvent.click(screen.getByLabelText(label));

describe('a form that adds its Thing to the model', () => {
  function editing(initial: FormWidget['writes']) {
    const editor = { held: initial };
    const draw = () => (
      <FormWritesEditor
        label="Writes"
        value={editor.held}
        context={catchmentContext('village-kind')}
        onChange={(next) => { editor.held = next; rerender(draw()); }}
      />
    );
    const { rerender } = render(draw());
    return editor;
  }

  it('is turned into one and back, keeping the kind it makes', () => {
    const editor = editing({ via: '/api/endpoints/intake', act: 'submit', archetype: 'spring-kind' });

    tick('Adds the Thing to the model itself');
    expect(editor.held).toEqual({ adds: { archetype: 'spring-kind', nameFrom: '', fields: {} } });
    expect(screen.queryByLabelText('Posts to')).toBeNull();

    tick('Adds the Thing to the model itself');
    expect(editor.held).toEqual({ via: '', act: '', archetype: 'spring-kind' });
  });

  it('writes one field onto a property of the kind and another as a relationship', () => {
    const editor = editing({ adds: { archetype: 'spring-kind', nameFrom: '', fields: {} } });
    commit('Named by the field', 'title');

    press('Write another field');
    commit('Field', 'flow');
    commit('Onto the property', 'flow');
    fireEvent.change(screen.getByLabelText('Type'), { target: { value: 'vos.Double' } });
    expect(editor.held).toEqual({
      adds: { archetype: 'spring-kind', nameFrom: 'title', fields: { flow: { property: '{spring-kind}.flow', type: 'vos.Double' } } },
    });

    tick('Relates to the chosen Thing');
    commit('Related through', 'feeds');
    expect(editor.held).toMatchObject({ adds: { fields: { flow: { predicate: 'feeds-type' } } } });
  });

  it('keeps a field whose key another one is about to take', () => {
    const fields = { flow: { property: '{spring-kind}.flow', type: 'vos.Double' }, name: { property: '{spring-kind}.name', type: 'vos.String' } };
    const editor = editing({ adds: { archetype: 'spring-kind', nameFrom: 'name', fields } });

    const second = screen.getAllByLabelText('Field')[1];
    fireEvent.change(second, { target: { value: 'flow' } });
    fireEvent.blur(second);

    expect(editor.held).toMatchObject({ adds: { fields } });
  });

  it('relates every Thing it adds to the entity the page shows', () => {
    const editor = editing({ adds: { archetype: 'spring-kind', nameFrom: 'title', fields: {} } });

    press('Relate to another Thing');
    commit('Related through', 'supplies');
    commit('To the Thing', '$scope');
    expect(editor.held).toMatchObject({ adds: { relates: [{ predicate: 'supplies-type', target: '$scope' }] } });

    press('Remove supplies');
    expect(editor.held).toEqual({ adds: { archetype: 'spring-kind', nameFrom: 'title', fields: {} } });
  });
});

describe('a choice that corrects its row in the model', () => {
  function editing(initial: ActionRecords['choices'][number]) {
    const editor = { held: { choices: [initial] } as ActionRecords };
    const draw = () => (
      <ActionWritesEditor
        label="Writes"
        value={editor.held}
        context={{ ...catchmentContext(), rowKind: 'spring-kind' }}
        onChange={(next) => { editor.held = next; rerender(draw()); }}
      />
    );
    const { rerender } = render(draw());
    return editor;
  }

  it('asks for its own values and writes each onto a property of the row', () => {
    const editor = editing({ label: 'Correct' });

    tick('Corrects the row in the model itself');
    expect(editor.held.choices[0]).toEqual({ label: 'Correct', changes: {} });

    press('Ask for another value');
    commit('Key', 'flow');
    press('Write another field');
    commit('Field', 'flow');
    commit('Onto the property', 'flow');
    expect(editor.held.choices[0]).toEqual({
      label: 'Correct',
      asks: [{ key: 'flow', label: '' }],
      changes: { fields: { flow: { property: '{spring-kind}.flow', type: 'vos.String' } } },
    });
  });

  it.each([
    ['a yes or no', 'vos.Boolean', false],
    ['a number', 'vos.Double', 0],
    ['words', 'vos.String', ''],
  ])('states %s by itself, starting from a value of that type', (_, type, value) => {
    const editor = editing({ label: 'Close', changes: {} });

    press('Set another value');
    commit('Onto the property', 'flow');
    fireEvent.change(screen.getByLabelText('Type'), { target: { value: type } });

    expect(editor.held.choices[0].changes).toEqual({ sets: [{ property: '{spring-kind}.flow', type, value }] });
  });

  it('writes the value typed for a number as a number', () => {
    const editor = editing({ label: 'Close', changes: { sets: [{ property: '{spring-kind}.flow', type: 'vos.Double', value: 0 }] } });
    commit('Value', '4.5');
    expect(editor.held.choices[0].changes?.sets?.[0].value).toBe(4.5);
  });

  it('offers no act and no route of its own, because nothing is posted', () => {
    editing({ label: 'Correct', changes: {} });
    expect(screen.queryByLabelText('Act')).toBeNull();
    expect(screen.queryByLabelText('Names the Thing')).toBeNull();
  });
});
