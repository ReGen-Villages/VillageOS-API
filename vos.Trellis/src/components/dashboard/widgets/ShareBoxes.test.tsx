import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import type { Binding, ResolveContext, ShareBoxesWidget, VosRelationship, VosThing } from '@tendril-ui/tendril';
import {
  ADJUSTABLE_BY_ROLE, buildModelIndex, FALLS_BACK_TO_ROLE, HIGHEST_HELD_BY_ROLE, PROPERTY_NAME_ROLE, SUBMITTER_ROLE,
} from '@tendril-ui/tendril';
import type { StudyEdit } from '../../../study/editsPerPause';
import { StudyEditingProvider, type StudyEditing } from '../../../study/studyEditing';
import { values } from '../../../testBindingValues';
import { PopUpsProvider } from '../popUps';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { ShareBoxes } = await import('./ShareBoxes');

const rows: Binding = { kind: 'thingList', archetype: 'Allocation' };
const widget: ShareBoxesWidget = {
  type: 'shareBoxes', title: 'The land', rows, property: 'share', labelKey: 'use', colourKey: 'colour', orderKey: 'order',
  laidOverKey: 'over', amountKey: 'hectares', format: 'decimal1', unit: 'ha', popUpKey: 'landUse',
};

const thing = (Id: string, Properties: Record<string, unknown> = {}, more: Partial<VosThing> = {}): VosThing =>
  ({ Id, Name: Id, Properties, ...more });
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });

interface Use { name: string; share: number | null; most: number; suggested?: number; over?: number }
const FOOD: Use = { name: 'Food', share: 60, most: 70 };
const WATER: Use = { name: 'Water', share: 10, most: 20 };
const ENERGY: Use = { name: 'Energy', share: 25, most: 100, over: 1 };

function modelOf(uses: Use[], maySet: boolean) {
  return buildModelIndex(
    [
      ...['is', 'binds', 'mayBeSetBy', 'heldIn', 'otherwise'].map((id) => thing(id)),
      thing('names', {}, { Name: 'namesPropertyOf' }),
      thing(PROPERTY_NAME_ROLE), thing(ADJUSTABLE_BY_ROLE), thing(HIGHEST_HELD_BY_ROLE), thing(FALLS_BACK_TO_ROLE), thing(SUBMITTER_ROLE), thing('Applicant'),
      thing('Label', {}, { IsArchetype: true }), thing('Allocation', {}, { IsArchetype: true }),
      thing('share name', { namedProperty: 'share', wording: JSON.stringify({ en: 'share' }), lowest: 0, highest: 100, stepSize: 5 }),
      thing('room name', { namedProperty: 'most' }),
      thing('suggested name', { namedProperty: 'suggested' }),
      ...uses.map(({ name, share, most, suggested = null }) => thing(name, { share, most, suggested })),
    ],
    [
      edge(PROPERTY_NAME_ROLE, 'binds', 'Label'), edge(ADJUSTABLE_BY_ROLE, 'binds', 'mayBeSetBy'),
      edge(HIGHEST_HELD_BY_ROLE, 'binds', 'heldIn'), edge(FALLS_BACK_TO_ROLE, 'binds', 'otherwise'), edge(SUBMITTER_ROLE, 'binds', 'Applicant'),
      ...['share name', 'room name', 'suggested name'].flatMap((name) => [edge(name, 'is', 'Label'), edge(name, 'names', 'Allocation')]),
      edge('share name', 'heldIn', 'room name'), edge('share name', 'otherwise', 'suggested name'),
      ...(maySet ? [edge('share name', 'mayBeSetBy', 'Applicant')] : []),
      ...uses.map(({ name }) => edge(name, 'is', 'Allocation')),
    ],
  );
}

const edit = vi.fn<StudyEditing['edit']>();
const open = vi.fn();
beforeEach(() => {
  edit.mockReset();
  open.mockReset();
});

interface Drawn { uses?: Use[]; unsaved?: Record<string, number>; refusal?: string; maySet?: boolean; editing?: boolean }

function draw({ uses = [WATER, FOOD, ENERGY], unsaved = {}, refusal, maySet = true, editing = true }: Drawn = {}) {
  values.set(JSON.stringify(rows), uses.map(({ name, share, over = 0 }) => ({
    id: name, use: name, over, order: ['Energy', 'Food', 'Water'].indexOf(name), colour: '#3b7dd8', hectares: share === null ? null : share / 2, landUse: `${name} land`,
  })));
  const provided: StudyEditing = {
    edit,
    dropUnsent: vi.fn(),
    unsaved: (thingId, inputId) => (thingId in unsaved ? ({ thingId, inputId, value: unsaved[thingId] } satisfies StudyEdit) : undefined),
    refusal: (thingId) => (thingId === 'Food' ? refusal : undefined),
  };
  return render(
    <PopUpsProvider value={{ opened: 'Water land', open }}>
      <StudyEditingProvider value={editing ? provided : null}>
        <ShareBoxes widget={widget} context={{ index: modelOf(uses, maySet) } as ResolveContext} />
      </StudyEditingProvider>
    </PopUpsProvider>,
  );
}

const box = (name: string) => within(screen.getByRole('group', { name }));
const press = (name: string) => fireEvent.click(screen.getByRole('button', { name }));

describe('a box for each share of a whole', () => {
  it('shows each share and what it measures, in the order the model gives', () => {
    draw();

    expect(screen.getAllByRole('group').map((group) => group.getAttribute('aria-label'))).toEqual(['Energy', 'Food', 'Water']);
    expect(box('Food').getByText('60.0%')).toBeInTheDocument();
    expect(box('Food').getByText('30.0 ha')).toBeInTheDocument();
  });

  it('moves a share by the step the model gives, and says whether that takes room the others share', () => {
    draw();

    press('More for Food');
    press('Less for Food');

    expect(edit.mock.calls).toEqual([
      [{ thingId: 'Food', inputId: 'share name', value: 65 }, 'taken'],
      [{ thingId: 'Food', inputId: 'share name', value: 55 }, 'given'],
    ]);
  });

  it('goes on from what the person set and the model does not hold yet', () => {
    draw({ unsaved: { Food: 65 } });

    expect(box('Food').getByText('65.0%')).toBeInTheDocument();
    press('More for Food');

    expect(edit).toHaveBeenCalledWith({ thingId: 'Food', inputId: 'share name', value: 70 }, 'taken');
  });

  it('stops at the room the others leave, counting what they took and is not saved, and says so', () => {
    draw({ unsaved: { Water: 18 } });
    press('More for Food');

    expect(edit).toHaveBeenCalledWith({ thingId: 'Food', inputId: 'share name', value: 62 }, 'taken');
    expect(box('Food').getByRole('status')).toHaveTextContent('62.0% is the most it can take.');
  });

  it('sends nothing where a share is already at its most, and says so', () => {
    draw({ uses: [{ ...FOOD, share: 70 }] });
    press('More for Food');

    expect(edit).not.toHaveBeenCalled();
    expect(box('Food').getByRole('status')).toHaveTextContent('70.0% is the most it can take.');
  });

  it('marks a box as busy while the model does not hold its share yet', () => {
    draw({ unsaved: { Food: 65 } });

    expect(screen.getByRole('group', { name: 'Food' })).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByRole('group', { name: 'Water' })).toHaveAttribute('aria-busy', 'false');
  });

  it('says why the model did not take a share', () => {
    draw({ refusal: 'Food needs less land.' });

    expect(box('Food').getByRole('alert')).toHaveTextContent('Food needs less land.');
  });

  it('opens what belongs to a box, and shows which box is open', () => {
    draw();
    press('Food');

    expect(open).toHaveBeenCalledWith('Food land', 'Food');
    expect(screen.getByRole('button', { name: 'Water' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: 'Food' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('says that a share is not known rather than nothing, and lets the person give the first one', () => {
    draw({ uses: [{ ...FOOD, share: null }] });

    expect(box('Food').getByText('—')).toBeInTheDocument();
    press('Less for Food');
    expect(edit).not.toHaveBeenCalled();
    press('More for Food');
    expect(edit).toHaveBeenCalledWith({ thingId: 'Food', inputId: 'share name', value: 5 }, 'taken');
  });

  it('shows the first share the person gave while the model does not hold it yet', () => {
    draw({ uses: [{ ...FOOD, share: null }], unsaved: { Food: 5 } });

    expect(box('Food').getByText('5.0%')).toBeInTheDocument();
  });

  it('shows the share the model suggests, and moves on from it', () => {
    draw({ uses: [{ ...FOOD, share: null, suggested: 40 }] });

    expect(box('Food').getByText('40.0%')).toBeInTheDocument();
    press('Less for Food');
    expect(edit).toHaveBeenCalledWith({ thingId: 'Food', inputId: 'share name', value: 35 }, 'given');
  });

  it.each([
    ['the model does not let the person set it', { maySet: false }],
    ['the page takes no edits', { editing: false }],
  ])('has no controls to move a share where %s', (_, drawn) => {
    draw(drawn);

    expect(box('Food').getByText('60.0%')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'More for Food' })).not.toBeInTheDocument();
  });
});
