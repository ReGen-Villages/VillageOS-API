import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen, within } from '@testing-library/react';
import type { Binding, CriteriaListWidget, ResolveContext, Row } from '@tendril-ui/tendril';
import i18n from '../../../i18n';
import { values } from '../../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../../testBindingValues')).withAnsweredBindings(importOriginal));

const { CriteriaList } = await import('./CriteriaList');

const rows: Binding = { kind: 'thingList', archetype: 'Criterion' };
const judged: Binding = { kind: 'related', via: [{ predicate: 'studies', direction: 'in' }], identifier: true };
const widget: CriteriaListWidget = {
  type: 'criteriaList', title: 'Checks', rows, judged, labelKey: 'name', wordingKey: 'wording', orderKey: 'order',
  answersKey: 'answers', resultKey: 'result', format: 'integer',
};

const words = (en: string, de: string) => JSON.stringify({ en, de });
const answer = (name: string, result: string): Row => ({ id: `${name} id`, name, result });
const GOOD = words('OK', 'In Ordnung');
const OPEN = words('Open', 'Offen');
const ROWS: Row[] = [
  { id: 'storage', name: 'storage', order: 2, wording: words('Storage fits', 'Speicher passt'), answers: [answer('NoPlanDrawn', OPEN)] },
  { id: 'water', name: 'water', order: 1, wording: words('Enough water', 'Genug Wasser'), answers: [answer('EnoughWater', GOOD), answer('NoWaterFigure', OPEN)] },
  { id: 'roads', name: 'roads', order: 3, wording: words('Roads reach', 'Straßen reichen'), answers: [answer('NoPlanDrawn', OPEN), answer('RoadsReach', GOOD)] },
];
const VERDICTS = JSON.stringify({
  kind: 'verdict', thing: 'study', states: [{ state: 'EnoughWater' }, { state: 'NoWaterFigure' }, { state: 'NoPlanDrawn' }, { state: 'RoadsReach' }],
});
const held = (...states: [string, string, number?][]) =>
  values.set(VERDICTS, states.map(([state, reads, value]) => ({ state, reads, value: value ?? null, target: null })));

const draw = () => render(<CriteriaList widget={widget} context={{} as ResolveContext} />);
const item = (at: number) => within(screen.getAllByRole('listitem')[at]);

describe('a list of criteria', () => {
  beforeEach(() => {
    values.clear();
    values.set(JSON.stringify(rows), ROWS);
    values.set(JSON.stringify(judged), 'study');
  });
  afterEach(async () => {
    await act(() => i18n.changeLanguage('en'));
  });

  it('lists each criterion in the order the model gives, with its result and the reason', () => {
    held(['EnoughWater', 'Rain gives {value} litres a day.', 1200], ['NoPlanDrawn', 'No plan is drawn yet.']);
    draw();

    expect(screen.getAllByRole('listitem').map((each) => each.querySelector('h4')?.textContent)).toEqual(['Enough water', 'Storage fits', 'Roads reach']);
    expect(item(0).getByText('OK')).toBeInTheDocument();
    expect(item(0).getByText('Rain gives 1,200 litres a day.')).toBeInTheDocument();
  });

  it('gives a reason that answers several criteria under each of them', () => {
    held(['NoPlanDrawn', 'No plan is drawn yet.']);
    draw();

    for (const at of [1, 2]) {
      expect(item(at).getByText('Open')).toBeInTheDocument();
      expect(item(at).getByText('No plan is drawn yet.')).toBeInTheDocument();
    }
  });

  it('gives a criterion nothing answers yet no result and no reason', () => {
    held(['NoPlanDrawn', 'No plan is drawn yet.']);
    draw();

    expect(item(0).queryByText('OK')).toBeNull();
    expect(item(0).queryByText('Open')).toBeNull();
    expect(item(0).queryByText('No plan is drawn yet.')).toBeNull();
    expect(item(0).getByText('—')).toBeInTheDocument();
  });

  it('speaks the page language', async () => {
    held(['EnoughWater', 'Regen reicht.']);
    await act(() => i18n.changeLanguage('de'));
    draw();

    expect(item(0).getByRole('heading', { name: 'Genug Wasser' })).toBeInTheDocument();
    expect(item(0).getByText('In Ordnung')).toBeInTheDocument();
  });
});
