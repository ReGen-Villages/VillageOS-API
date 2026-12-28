import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import type { Binding, DashboardSection, ModelReads, ResolveContext } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';

import i18n from '../../i18n';
import { asked, failed, unanswered, values } from '../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../testBindingValues')).withAnsweredBindings(importOriginal));

const { ThemedTiles } = await import('./ThemedTiles');

const monthlyRain: Binding = {
  kind: 'history',
  property: 'precipitationMillimetres',
  calendarYears: 1,
  minimumDaysPerYear: 365,
  steps: [{ fold: 'monthOfYear', function: 'Sum' }],
};
const rainQuestion = JSON.stringify(monthlyRain);
const rainAsked = JSON.stringify([monthlyRain]);

const sections: DashboardSection[] = [
  {
    theme: 'theme-water',
    widgets: [
      { type: 'columns', title: 'Monthly precipitation', unit: 'mm', format: 'integer', series: [{ label: 'Rain', value: monthlyRain }] },
      { type: 'kpi', title: 'Wet days', value: { kind: 'const', value: 41 }, format: 'integer' },
    ],
  },
];

const context: ResolveContext = { index: buildModelIndex([], []), scopeId: null, reads: {} as ModelReads };

beforeEach(async () => {
  values.clear();
  unanswered.clear();
  failed.clear();
  values.set(rainQuestion, [12, 9, 14, 6, 2, 0, 1, 0, 3, 8, 16, 24].map((value, month) => ({ key: String(month + 1), value })));
  await i18n.changeLanguage('en');
});

function topic() {
  return (
    <ThemedTiles
      sections={sections}
      themes={[{ id: 'theme-water', name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 1 }]}
      wording={{}}
      context={context}
      translate={(text) => text}
    />
  );
}

async function openTheTopic() {
  const drawn = render(topic());
  fireEvent.click(screen.getByRole('button', { name: 'Water' }));
  await screen.findByText('41');
  return drawn;
}

const tile = () => screen.getByRole('button', { name: 'Monthly precipitation' });
const picture = () => tile().querySelector('svg[role="img"]');
const timesAsked = () => asked.filter((question) => question === rainAsked).length;

describe('a chart in an opened topic', () => {
  it('is a tile holding its small picture, its title and its window in words', async () => {
    await openTheTopic();

    expect(picture()).toBeVisible();
    expect(within(tile()).getByText('Monthly precipitation')).toBeVisible();
    expect(within(tile()).getByText('last calendar year')).toBeVisible();
  });

  it('is one button, and nothing in its picture can be pressed or focused', async () => {
    await openTheTopic();

    expect(within(tile()).queryAllByRole('button')).toEqual([]);
    expect(screen.queryByRole('button', { name: 'Open Monthly precipitation' })).toBeNull();
    expect(picture()!.closest('[inert]')).not.toBeNull();
  });

  it('opens full width on a press, with its labels and its table button', async () => {
    await openTheTopic();

    fireEvent.click(tile());

    expect(screen.getByRole('button', { name: 'All Water charts' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Table' })).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Monthly precipitation' }).querySelectorAll('text').length).toBeGreaterThan(0);
  });

  it.each(['Enter', ' '])('opens from the keyboard on the key "%s", and on no other key', async (key) => {
    await openTheTopic();

    fireEvent.keyDown(tile(), { key: 'a' });
    expect(screen.queryByRole('button', { name: 'All Water charts' })).toBeNull();

    fireEvent.keyDown(tile(), { key });
    expect(screen.getByRole('button', { name: 'All Water charts' })).toBeInTheDocument();
  });

  it('says it is waiting while its answers have not arrived, then draws the picture', async () => {
    unanswered.add(rainQuestion);
    const { rerender } = await openTheTopic();

    expect(within(tile()).getByText('Waiting for its figures…')).toBeVisible();
    expect(within(tile()).getByText('Monthly precipitation')).toBeVisible();
    expect(picture()).not.toBeVisible();

    unanswered.clear();
    rerender(topic());

    expect(within(tile()).queryByText('Waiting for its figures…')).toBeNull();
    expect(picture()).toBeVisible();
  });

  it('says it could not be read when a question failed, and a press asks again instead of opening it', async () => {
    failed.set(rainQuestion, undefined);
    await openTheTopic();
    expect(within(tile()).getByText('Could not be read. Press to ask again.')).toBeVisible();
    expect(picture()).not.toBeVisible();
    const askedBefore = timesAsked();

    failed.clear();
    fireEvent.click(tile());

    expect(timesAsked()).toBe(askedBefore + 1);
    expect(screen.queryByRole('button', { name: 'All Water charts' })).toBeNull();
    expect(within(tile()).queryByText('Could not be read. Press to ask again.')).toBeNull();
    expect(picture()).toBeVisible();

    fireEvent.click(tile());
    expect(screen.getByRole('button', { name: 'All Water charts' })).toBeInTheDocument();
  });

  it('shows the words a refused question was answered with above "Press to ask again."', async () => {
    const words = 'The history holds fewer calendar years than the question asks for.';
    failed.set(rainQuestion, words);
    await openTheTopic();

    const said = within(tile()).getByText(words);
    const askAgain = within(tile()).getByText('Press to ask again.');
    expect(said).toBeVisible();
    expect(askAgain).toBeVisible();
    expect(said.compareDocumentPosition(askAgain) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(within(tile()).queryByText('Could not be read. Press to ask again.')).toBeNull();
  });

  it('words the waiting and the failed tile in the page language', async () => {
    await i18n.changeLanguage('de');
    unanswered.add(rainQuestion);
    const { rerender } = await openTheTopic();
    expect(within(tile()).getByText('Die Werte werden noch geladen…')).toBeVisible();

    unanswered.clear();
    failed.set(rainQuestion, undefined);
    rerender(topic());
    expect(within(tile()).getByText('Konnte nicht gelesen werden. Zum erneuten Abrufen drücken.')).toBeVisible();

    failed.set(rainQuestion, 'Die Abfrage wurde abgelehnt.');
    fireEvent.click(tile());
    expect(within(tile()).getByText('Zum erneuten Abrufen drücken.')).toBeVisible();
  });
});

describe('a widget in an opened topic that is not a chart', () => {
  it('is drawn in full with its own button that opens it', async () => {
    await openTheTopic();

    expect(screen.getByText('41')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Wet days' })).toBeNull();
    expect(screen.getByRole('button', { name: 'Open Wet days' })).toBeInTheDocument();
  });
});
