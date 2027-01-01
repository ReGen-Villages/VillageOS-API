import { useReducer, useState } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { thingOfField, type Binding, type InputField, type ResolveContext } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import type { StudyEdit } from '../../../study/editsPerPause';
import { holdingEdits } from '../../../study/heldEdits';
import { StudyEditingProvider, type StudyEditing } from '../../../study/studyEditing';
import { values } from '../../../testBindingValues';
import { studyModel, type StudyDeclared } from '../../../study/studyModel.test.fixture';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { Inputs } = await import('./Inputs');

const crops: Binding = { kind: 'thingList', archetype: 'Crop' };
const PERIODS: Binding = { kind: 'thingList', archetype: 'Period' };
const LEVELS: InputField = { property: 'townLevels', estimateLabel: 'Use the estimate' };
const CROP: InputField = { predicate: 'grows', label: 'Crop', choicesFrom: crops };
const MODELS_CHOICE = 'The model uses this until a person chooses.';

const edit = vi.fn<StudyEditing['edit']>();
beforeEach(() => edit.mockReset());
afterEach(async () => {
  await act(() => i18n.changeLanguage('en'));
});

interface Drawn extends StudyDeclared { unsaved?: Partial<StudyEdit>; refusal?: string; editing?: boolean }

function draw(field: InputField, { unsaved, refusal, editing = true, ...declared }: Drawn = {}) {
  values.set(JSON.stringify(thingOfField(field)), 'study');
  values.set(JSON.stringify(crops), [
    { id: 'wheat', name: 'wheat', wording: JSON.stringify({ en: 'Wheat', de: 'Weizen' }) }, { id: 'barley', name: 'barley' },
  ]);
  const provided: StudyEditing = {
    edit, dropUnsent: vi.fn(), unsaved: (thingId, inputId) => unsaved && { thingId, inputId, ...unsaved }, refusal: () => refusal,
  };
  return render(
    <StudyEditingProvider value={editing ? provided : null}>
      <Inputs widget={{ type: 'inputs', title: 'Homes', fields: [field] }} context={{ index: studyModel(declared) } as ResolveContext} />
    </StudyEditingProvider>,
  );
}
const levels = () => screen.getByRole<HTMLInputElement>('spinbutton', { name: 'Town levels' });

describe('a field for a number', () => {
  it('carries the name, hint, unit, limits and step of the model', () => {
    draw(LEVELS);

    expect(levels()).toHaveValue(2);
    expect([levels().min, levels().max, levels().step]).toEqual(['1', '30', '0.5']);
    expect(levels()).toHaveAccessibleDescription('Storeys of a town house.');
    expect(screen.getByText('storeys')).toBeInTheDocument();
  });

  it('Bug 10895: lets the unit keep its own direction', () => {
    draw(LEVELS);

    expect(screen.getByText('storeys').tagName).toBe('BDI');
  });

  it('speaks the page language', async () => {
    await act(() => i18n.changeLanguage('de'));
    draw(LEVELS);

    expect(screen.getByRole('spinbutton', { name: 'Stadtetagen' })).toHaveAccessibleDescription('Etagen eines Stadthauses.');
  });

  it('marks a value no source is found for, and names the publication one rests on', () => {
    const { unmount } = draw(LEVELS);
    expect(screen.getByRole('img', { name: 'No source yet' })).toBeInTheDocument();
    unmount();

    draw({ property: 'farmLevels' });
    expect(screen.queryByRole('img')).toBeNull();
    expect(screen.getByRole('link', { name: 'House Handbook' })).toHaveAttribute('href', 'https://example.org/handbook');
  });

  it('keeps two publications of one title apart', () => {
    const reported = vi.spyOn(console, 'error').mockImplementation(() => {});
    draw({ property: 'farmLevels' }, { farmSources: ['handbook', 'second handbook'] });
    const said = reported.mock.calls.map(String);
    reported.mockRestore();

    expect(screen.getAllByRole('link', { name: 'House Handbook' })).toHaveLength(2);
    expect(said.filter((message) => message.includes('same key'))).toEqual([]);
  });

  it('hands each value typed to the page', () => {
    draw(LEVELS);

    fireEvent.change(levels(), { target: { value: '4.5' } });

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'townLevels name', value: 4.5 });
  });

  it.each([['31', 'Choose a value from 1 to 30.'], ['0', 'Choose a value from 1 to 30.']])(
    'keeps %s to itself and says the limits', (typed, says) => {
      draw(LEVELS);

      fireEvent.change(levels(), { target: { value: typed } });

      expect(edit).not.toHaveBeenCalled();
      expect(levels()).toBeInvalid();
      expect(screen.getByRole('alert')).toHaveTextContent(says);
    });

  it('sends nothing for an emptied field, and shows the value held again when it is left', () => {
    draw(LEVELS);

    fireEvent.change(levels(), { target: { value: '' } });
    expect(levels()).toHaveValue(null);
    fireEvent.blur(levels());

    expect(edit).not.toHaveBeenCalled();
    expect(levels()).toHaveValue(2);
  });

  it('shows what is not saved yet as busy, and why the last value was refused', () => {
    draw(LEVELS, { unsaved: { value: 6 }, refusal: 'The site allows 5 levels.' });

    expect(levels()).toHaveValue(6);
    expect(levels()).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByRole('alert')).toHaveTextContent('The site allows 5 levels.');
  });

  it('writes a worked-out value to the places its step has', () => {
    draw(LEVELS, { stated: { townLevels: 2.48291 } });

    expect(levels()).toHaveValue(2.5);
  });
});

describe('a number typed over before it is sent', () => {
  const PAUSE = 1000;
  const send = vi.fn<(edits: StudyEdit[]) => Promise<void>>();
  const index = studyModel();
  function Page() {
    const [, drawAgain] = useReducer((times: number) => times + 1, 0);
    const [held] = useState(() => holdingEdits({ pauseMilliseconds: PAUSE, send, onWritten: () => {}, onChanged: drawAgain }));
    return (
      <StudyEditingProvider value={{ ...held }}>
        <Inputs widget={{ type: 'inputs', title: 'Homes', fields: [LEVELS] }} context={{ index } as ResolveContext} />
      </StudyEditingProvider>
    );
  }
  const type = (text: string) => fireEvent.change(levels(), { target: { value: text } });
  const pause = () => act(() => vi.advanceTimersByTimeAsync(PAUSE));

  beforeEach(() => {
    vi.useFakeTimers();
    send.mockReset().mockResolvedValue(undefined);
    values.set(JSON.stringify(thingOfField(LEVELS)), 'study');
    render(<Page />);
  });
  afterEach(() => vi.useRealTimers());

  it.each([['a value outside its limits', '31'], ['nothing', '']])('is not saved once the field holds %s', async (_, typed) => {
    type('3');
    type(typed);
    await pause();

    expect(send).not.toHaveBeenCalled();
    fireEvent.blur(levels());
    expect(levels()).toHaveValue(2);
    expect(levels()).toHaveAttribute('aria-busy', 'false');
  });

  it('stays saved where it was sent before the field was emptied, and is shown again once the field is left', async () => {
    type('3');
    await pause();
    type('');
    await pause();
    fireEvent.blur(levels());

    expect(send.mock.calls).toEqual([[[{ thingId: 'study', inputId: 'townLevels name', value: 3 }]]]);
    expect(levels()).toHaveValue(3);
  });
});

describe('a number shown as a slider', () => {
  const SLIDER: InputField = { property: 'townLevels', shownAs: 'slider' };
  const slider = () => screen.getByRole<HTMLInputElement>('slider', { name: 'Town levels' });

  it('carries the limits, step, hint and value of the model', () => {
    draw(SLIDER);

    expect([slider().min, slider().max, slider().step, slider().value]).toEqual(['1', '30', '0.5', '2']);
    expect(slider()).toHaveAccessibleDescription('Storeys of a town house.');
    expect(screen.queryByRole('spinbutton')).toBeNull();
  });

  it('Bug 10896: shows its value in the digits of the rest of the page in Arabic', async () => {
    await act(() => i18n.changeLanguage('ar-SA'));
    draw(SLIDER);

    fireEvent.input(screen.getByRole('slider'), { target: { value: '9' } });

    expect(screen.getByText('9')).toBeInTheDocument();
  });

  it('writes the value it is dragged over, and hands it to the page only once it is let go', () => {
    draw(SLIDER);

    for (const over of ['4', '6.5', '9']) fireEvent.input(slider(), { target: { value: over } });
    expect(screen.getByText('9')).toBeInTheDocument();
    expect(edit).not.toHaveBeenCalled();

    // A browser sends `change` when a slider is let go, and after each step of the arrow keys.
    fireEvent.change(slider());

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'townLevels name', value: 9 });
  });

  it('goes back to the value of the model once a refused one is dropped', () => {
    draw(SLIDER);
    fireEvent.input(slider(), { target: { value: '9' } });
    fireEvent.change(slider());

    expect(slider()).toHaveValue('2');
  });

  it('shows what is not saved yet as busy, and why the last value was refused', () => {
    draw(SLIDER, { unsaved: { value: 6 }, refusal: 'The site allows 5 levels.' });

    expect(slider()).toHaveValue('6');
    expect(slider()).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByRole('alert')).toHaveTextContent('The site allows 5 levels.');
  });

  it.each([{ lowest: undefined }, { highest: undefined }])('is a number field where the model gives no more than one limit: %j', (levelsHeld) => {
    draw(SLIDER, { levels: levelsHeld });

    expect(screen.queryByRole('slider')).toBeNull();
    expect(levels()).toHaveValue(2);
  });

  it('is greyed on a page that takes no edits', () => {
    draw(SLIDER, { editing: false });

    expect(slider()).toBeDisabled();
  });

  it('is only the value where no submitter may set it', () => {
    draw(SLIDER, { maySet: false });

    expect(screen.queryByRole('slider')).toBeNull();
    expect(screen.getByText('2')).toBeInTheDocument();
  });
});

describe('the button for the model\'s own estimate', () => {
  it('takes the stated value back, and is offered only where one is stated', () => {
    const { unmount } = draw(LEVELS);
    expect(screen.queryByRole('button')).toBeNull();
    unmount();

    draw(LEVELS, { stated: { townLevels: 7 } });
    fireEvent.click(screen.getByRole('button', { name: 'Use the estimate: Town levels' }));

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'townLevels name', withdraw: true });
  });

  it('is gone once it is pressed', () => {
    draw(LEVELS, { stated: { townLevels: 7 }, unsaved: { withdraw: true } });

    expect(levels()).toHaveAttribute('aria-busy', 'true');
    expect(screen.queryByRole('button')).toBeNull();
  });
});

describe('a field for yes or no', () => {
  it('is ticked as the model says, and hands the other answer to the page', () => {
    draw({ property: 'hasRoof' });
    const roof = screen.getByRole('checkbox', { name: 'Green roof' });

    expect(roof).toBeChecked();
    fireEvent.click(roof);

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'hasRoof name', value: false });
  });

  it('says why the last answer was refused', () => {
    draw({ property: 'hasRoof' }, { refusal: 'The roof carries panels.' });

    expect(screen.getByRole('alert')).toHaveTextContent('The roof carries panels.');
  });
});

describe('a field for a choice', () => {
  it('offers what the page lists in the words of the model, and hands the one chosen to the page', () => {
    draw(CROP);
    const crop = screen.getByRole('combobox', { name: 'Crop' });

    expect(crop).toHaveDisplayValue('Wheat');
    fireEvent.change(crop, { target: { value: 'barley' } });

    expect(edit).toHaveBeenCalledExactlyOnceWith({ thingId: 'study', inputId: 'grows', chosenId: 'barley' });
  });

  it('lists what it offers by the number the page names, where it names one', () => {
    values.set(JSON.stringify(PERIODS), [{ id: 'ten', name: '10 years', years: 10 }, { id: 'two', name: '2 years', years: 2 }]);
    draw({ ...CROP, choicesFrom: PERIODS, orderKey: 'years' });

    expect(screen.getAllByRole('option').slice(1).map((option) => option.textContent)).toEqual(['2 years', '10 years']);
  });

  it('shows the one chosen until the model holds it', () => {
    draw(CROP, { unsaved: { chosenId: 'barley' } });

    expect(screen.getByRole('combobox', { name: 'Crop' })).toHaveDisplayValue('barley');
  });

  it.each<[string, Drawn, string, string]>([
    ['says that the model chose until a person does', { cropStatedBy: 'Study' }, 'Wheat', MODELS_CHOICE],
    ['says nothing of the model once a person has chosen', {}, 'Wheat', ''],
    ['says nothing of the model while a person\'s choice is not yet saved', { cropStatedBy: 'Study', unsaved: { chosenId: 'barley' } }, 'barley', ''],
  ])('%s', (_, drawn, shown, says) => {
    draw(CROP, drawn);

    const crop = screen.getByRole('combobox', { name: 'Crop' });
    expect(crop).toHaveDisplayValue(shown);
    expect(crop).toHaveAccessibleDescription(says);
  });

  it('says that the model chose where the page takes no edits as well', () => {
    draw(CROP, { cropStatedBy: 'Study', editing: false });

    expect(screen.getByRole('combobox', { name: 'Crop' })).toHaveAccessibleDescription(MODELS_CHOICE);
  });
});

describe('a field on a page that takes no edits', () => {
  it('is greyed for a number, with the value, hint and unit of the model and no button', () => {
    draw(LEVELS, { stated: { townLevels: 2 }, editing: false });

    expect(levels()).toBeDisabled();
    expect(levels()).toHaveValue(2);
    expect(levels()).toHaveAccessibleDescription('Storeys of a town house.');
    expect(screen.getByText('storeys')).toBeInTheDocument();
    expect(screen.queryByRole('button')).toBeNull();
  });

  it('is greyed for yes or no', () => {
    draw({ property: 'hasRoof' }, { editing: false });

    expect(screen.getByRole('checkbox', { name: 'Green roof' })).toBeDisabled();
    expect(screen.getByRole('checkbox', { name: 'Green roof' })).toBeChecked();
  });

  it('is greyed for a choice, showing the one chosen', () => {
    draw(CROP, { editing: false });

    expect(screen.getByRole('combobox', { name: 'Crop' })).toBeDisabled();
    expect(screen.getByRole('combobox', { name: 'Crop' })).toHaveDisplayValue('Wheat');
  });
});

describe('a field no submitter may set', () => {
  it.each<[string, InputField, Drawn, string]>([
    ['the model lets no submitter set it', LEVELS, { maySet: false }, '2'],
    ['the model lets no submitter choose', CROP, { maySet: false }, 'Wheat'],
    ['the page only shows it', { property: 'townLevels', readOnly: true }, {}, '2'],
    ['the page only shows it and takes no edits', { property: 'townLevels', readOnly: true }, { editing: false }, '2'],
  ])('shows its value without a control where %s', (_, field, drawn, shown) => {
    draw(field, { stated: { townLevels: 2 }, ...drawn });

    expect(screen.getByText(shown)).toBeInTheDocument();
    for (const role of ['spinbutton', 'combobox', 'button']) expect(screen.queryByRole(role)).toBeNull();
  });
});
