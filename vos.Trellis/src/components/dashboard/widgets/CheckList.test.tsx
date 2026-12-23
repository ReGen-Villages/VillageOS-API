import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, within } from '@testing-library/react';
import { buildModelIndex, ADJUSTABLE_BY_ROLE, PROPERTY_NAME_ROLE, SUBMITTER_ROLE } from '@tendril-ui/tendril';
import type { Binding, CheckListWidget, ResolveContext, Row, VosRelationship, VosThing } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import type { StudyEdit } from '../../../study/editsPerPause';
import { StudyEditingProvider, type StudyEditing } from '../../../study/studyEditing';
import { values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { CheckList } = await import('./CheckList');

const rows: Binding = { kind: 'thingList', archetype: 'Element' };
const widget: CheckListWidget = {
  type: 'checkList', title: 'What the site includes', rows, property: 'chosen', inForceKey: 'included', availableKey: 'available',
  labelKey: 'name', wordingKey: 'wording', groupKey: 'group', groups: ['water', 'buildings'],
  reasons: ['HeldForTheRain', 'NearestSpring'], format: 'decimal1',
};

const words = (en: string, de: string) => JSON.stringify({ en, de });
const thing = (Id: string, Properties: Record<string, unknown> = {}, more: Partial<VosThing> = {}): VosThing =>
  ({ Id, Name: Id, Properties, ...more });
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });

function model(chosen: Record<string, unknown>, maySet: boolean) {
  return buildModelIndex(
    [
      ...['is', 'binds', 'mayBeSetBy', 'Applicant', PROPERTY_NAME_ROLE, ADJUSTABLE_BY_ROLE, SUBMITTER_ROLE].map((id) => thing(id)),
      thing('names', {}, { Name: 'namesPropertyOf' }),
      thing('Label', {}, { IsArchetype: true }),
      thing('Element', {}, { IsArchetype: true, PropertyTypes: { chosen: 'vos.Boolean' } }),
      thing('chosen name', { namedProperty: 'chosen', wording: words('chosen', 'gewählt') }),
      thing('water', { wording: words('Water', 'Wasser') }), thing('buildings', { wording: words('Buildings', 'Gebäude') }),
      ...['well', 'pond', 'barn', 'mast'].map((id) => thing(id, id in chosen ? { chosen: chosen[id] } : {})),
    ],
    [
      edge(PROPERTY_NAME_ROLE, 'binds', 'Label'), edge(ADJUSTABLE_BY_ROLE, 'binds', 'mayBeSetBy'), edge(SUBMITTER_ROLE, 'binds', 'Applicant'),
      edge('chosen name', 'is', 'Label'), edge('chosen name', 'names', 'Element'),
      ...(maySet ? [edge('chosen name', 'mayBeSetBy', 'Applicant')] : []),
      ...['well', 'pond', 'barn', 'mast'].map((id) => edge(id, 'is', 'Element')),
    ],
  );
}

const row = (id: string, group: string, more: Row = {}): Row => ({ id, name: id, group, included: 0, ...more });
const ROWS: Row[] = [
  row('barn', 'buildings', { wording: words('Barn', 'Scheune'), included: 1 }),
  row('well', 'water', { wording: words('Well', 'Brunnen') }),
  row('pond', 'water', { wording: words('Pond', 'Teich'), included: null }),
  row('mast', 'energy', { wording: words('Mast', 'Mast') }),
];

interface Drawn {
  chosen?: Record<string, unknown>;
  shown?: Row[];
  maySet?: boolean;
  editing?: boolean;
  unsaved?: Partial<StudyEdit>;
  refusal?: string;
}

const edit = vi.fn<StudyEditing['edit']>();
const verdictsOf = (id: string) =>
  JSON.stringify({ kind: 'verdict', thing: id, states: [{ state: 'HeldForTheRain' }, { state: 'NearestSpring' }] });

function draw({ chosen = {}, shown = ROWS, maySet = true, editing = true, unsaved, refusal }: Drawn = {}) {
  values.set(JSON.stringify(rows), shown);
  const provided: StudyEditing = {
    edit,
    dropUnsent: vi.fn(),
    unsaved: (thingId, inputId) => (thingId === 'well' && unsaved ? { thingId, inputId, ...unsaved } : undefined),
    refusal: (thingId) => (thingId === 'well' ? refusal : undefined),
  };
  return render(
    <StudyEditingProvider value={editing ? provided : null}>
      <CheckList widget={widget} context={{ index: model(chosen, maySet) } as ResolveContext} />
    </StudyEditingProvider>,
  );
}
const tick = (name: string) => screen.getByRole<HTMLInputElement>('checkbox', { name });

describe('a check list', () => {
  beforeEach(() => {
    values.clear();
    edit.mockReset();
  });
  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('lists the items under the groups the page names, in that order, and no item of another group', () => {
    draw();

    expect(screen.getAllByRole('group').map((group) => group.getAttribute('aria-label'))).toEqual(['Water', 'Buildings']);
    expect(within(screen.getByRole('group', { name: 'Water' })).getAllByRole('checkbox')).toHaveLength(2);
    expect(screen.queryByRole('checkbox', { name: 'Mast' })).toBeNull();
  });

  it('speaks the page language, and orders the items of a group by their words', async () => {
    await act(() => i18n.changeLanguage('de'));
    draw();

    const inWater = within(screen.getByRole('group', { name: 'Wasser' })).getAllByRole('checkbox');
    expect(inWater.map((box) => box.getAttribute('aria-label'))).toEqual(['Brunnen', 'Teich']);
  });

  it('shows what the model includes until a person chooses, and then what they chose', () => {
    const { unmount } = draw();
    expect(tick('Barn')).toBeChecked();
    expect(tick('Well')).not.toBeChecked();
    unmount();

    draw({ chosen: { barn: false, well: true } });
    expect(tick('Barn')).not.toBeChecked();
    expect(tick('Well')).toBeChecked();
  });

  it('shows an item the model has not decided on as neither ticked nor left out', () => {
    draw();

    expect(tick('Pond')).toBePartiallyChecked();
    expect(tick('Well')).not.toBePartiallyChecked();
  });

  it('hands each tick and untick to the page', () => {
    draw();

    fireEvent.click(tick('Well'));
    fireEvent.click(tick('Barn'));

    expect(edit.mock.calls).toEqual([
      [{ thingId: 'well', inputId: 'chosen name', value: true }], [{ thingId: 'barn', inputId: 'chosen name', value: false }],
    ]);
  });

  it('shows a tick at once and marks it until the model holds it', () => {
    draw({ unsaved: { value: true } });

    expect(tick('Well')).toBeChecked();
    expect(tick('Well')).toHaveAttribute('aria-busy', 'true');
    expect(tick('Barn')).toHaveAttribute('aria-busy', 'false');
  });

  it('says beside its item why an edit was refused', () => {
    draw({ refusal: 'This study is closed.' });

    expect(screen.getByRole('alert')).toHaveTextContent('This study is closed.');
  });

  it('gives each reason the model holds for an item, with the figure it was judged on', () => {
    values.set(verdictsOf('well'), [
      { state: 'HeldForTheRain', reads: 'Included: little rain falls here.', value: null, target: null },
      { state: 'NearestSpring', reads: 'The nearest spring is {value} km away.', value: 2.34, target: 0 },
    ]);
    draw();

    expect(tick('Well')).toHaveAccessibleDescription('Included: little rain falls here. The nearest spring is 2.3 km away.');
    expect(tick('Barn')).not.toHaveAccessibleDescription();
  });

  it('offers no tick for an item that does not suit the site, and still lets a person take one out', () => {
    const unsuited = [row('well', 'water', { wording: words('Well', 'Brunnen'), available: 0 })];
    const { unmount } = draw({ shown: unsuited });
    expect(tick('Well')).toBeDisabled();
    unmount();

    draw({ shown: unsuited, chosen: { well: true } });
    expect(tick('Well')).toBeEnabled();
  });

  it.each([['the page takes no edits', { editing: false }], ['the model lets nobody set it', { maySet: false }]])(
    'only shows what is included where %s', (_, drawn) => {
      draw(drawn);

      expect(tick('Barn')).toBeChecked();
      expect(tick('Barn')).toBeDisabled();
    },
  );
});
