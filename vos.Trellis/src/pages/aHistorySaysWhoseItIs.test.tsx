import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

vi.mock('../hooks/useSse', () => ({ useSubscription: () => {} }));

const temporal = vi.hoisted(() => ({ getPropertyVersions: vi.fn() }));
vi.mock('../api/temporalApi', () => ({ temporalApi: temporal }));
vi.mock('../api/thingApi', () => ({
  thingApi: { getAll: vi.fn().mockResolvedValue([{ Id: 'north', Name: 'North basin', Properties: { capacity: 80 } }]) },
}));
vi.mock('../hooks/useDeclaredPropertyTypes', () => {
  const read = { north: { 'Reservoir.capacity': { Value: 80, Type: 'number', IsInherited: true, InheritedFrom: 'reservoir' } } };
  return { useDeclaredPropertyTypes: () => read };
});

import i18n from '../i18n';
import { PropertySearchPage } from './PropertySearchPage';
import { TemporalPage } from './TemporalPage';

const answered = (HeldBy?: { Id: string; Name: string }) => ({
  ObjectId: 'north',
  ...(HeldBy && { HeldBy }),
  PropertyName: 'capacity',
  StartTime: '2025-12-30T20:00:00Z',
  EndTime: '2026-12-30T20:00:00Z',
  Versions: [{ Timestamp: '2026-12-01T08:00:00Z', Value: 1234 }],
});

async function openOnTheProperties() {
  render(<MemoryRouter><PropertySearchPage /></MemoryRouter>);
  fireEvent.change(screen.getByRole('textbox'), { target: { value: 'capacity' } });
  const link = await screen.findByTitle(i18n.t('propertySearch.viewHistory'));
  await act(async () => { fireEvent.click(link); });
}

async function openOnTheTemporalPage() {
  render(<TemporalPage />);
  fireEvent.click(screen.getByRole('button', { name: i18n.t('temporal.tabs.propertyHistory') }));
  await screen.findByRole('option', { name: 'North basin' });
  const [things, properties] = screen.getAllByRole('combobox');
  fireEvent.change(things, { target: { value: 'north' } });
  fireEvent.change(properties, { target: { value: 'capacity' } });
  await act(async () => { fireEvent.click(screen.getByRole('button', { name: i18n.t('common.query') })); });
}

describe.each([
  ['the Properties page', openOnTheProperties],
  ['the Temporal page', openOnTheTemporalPage],
])('a history on %s', (_page, open) => {
  beforeEach(async () => {
    await i18n.changeLanguage('en');
  });

  it('names the kind whose history it is', async () => {
    temporal.getPropertyVersions.mockResolvedValue(answered({ Id: 'reservoir', Name: 'Reservoir' }));
    await open();
    expect(await screen.findByText('History of the kind Reservoir')).toBeInTheDocument();
  });

  it('names the kind in the page language chosen', async () => {
    await i18n.changeLanguage('de');
    temporal.getPropertyVersions.mockResolvedValue(answered({ Id: 'reservoir', Name: 'Reservoir' }));
    await open();
    expect(await screen.findByText('Verlauf der Art Reservoir')).toBeInTheDocument();
  });

  it.each([
    ['the Thing holds it itself', { Id: 'north', Name: 'North basin' }],
    ['the answer does not say who holds it', undefined],
  ])('names no kind where %s', async (_what, heldBy) => {
    temporal.getPropertyVersions.mockResolvedValue(answered(heldBy));
    await open();
    expect(await screen.findByText(/1[.,]?234/)).toBeInTheDocument();
    expect(screen.queryByText(/History of the kind/)).toBeNull();
  });
});
