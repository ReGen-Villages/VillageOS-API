import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import i18n from '../i18n';
import type { StudyChangeStep } from './changeLog';

vi.mock('../utils/logDownload', () => ({ triggerDownload: vi.fn() }));

import { triggerDownload } from '../utils/logDownload';
import { LogTab } from './LogTab';

const inputWording = { en: 'share of the land', de: 'Anteil der Fläche' };
const layoutWording = { en: 'street layout', de: 'Straßenführung' };
const STEPS: StudyChangeStep[] = [
  {
    at: '2026-03-02T12:00:00Z',
    changes: [{ thingId: 'food', thingName: 'Food', inputId: 'share', inputWording, before: null, after: 60 }],
  },
  {
    at: '2026-03-02T12:05:00Z',
    changes: [
      {
        thingId: 'study', thingName: 'Study', inputId: 'layout', inputWording: layoutWording,
        before: { id: 'grid', name: 'GridOfBlocks' }, after: { id: 'radial', name: 'RadialStreets' },
      },
    ],
  },
];
const nameOf = (id: string, name: string) => (id === 'grid' ? 'Grid of blocks' : name);
const savedText = async () => (vi.mocked(triggerDownload).mock.calls.at(-1)![0] as Blob).text();

describe('the log of the changes to a study', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en');
    vi.mocked(triggerDownload).mockReset();
  });

  it('lists the changes, newest first, with each input and choice in words', async () => {
    render(<LogTab read={async () => ({ more: false, steps: STEPS })} writes={0} nameOf={nameOf} />);

    const [newest, oldest] = await screen.findAllByRole('listitem');
    expect(newest).toHaveTextContent('street layout');
    expect(newest).toHaveTextContent('Grid of blocks');
    expect(newest).toHaveTextContent('RadialStreets');
    expect(oldest).toHaveTextContent('share of the land');
    expect(within(oldest).getByText(/the model’s own/)).toBeInTheDocument();
  });

  it('names an input in the page language', async () => {
    await i18n.changeLanguage('de');
    render(<LogTab read={async () => ({ more: false, steps: STEPS })} writes={0} nameOf={nameOf} />);

    expect(await screen.findByText(/Straßenführung/)).toBeInTheDocument();
  });

  it('says in the page language which changes the reviewing side made, and nothing on the submitter’s own', async () => {
    await i18n.changeLanguage('de');
    const reviewed = { ...STEPS[1], changedBy: { en: 'Reviewing side', de: 'Prüfende Seite' } };
    render(<LogTab read={async () => ({ more: false, steps: [STEPS[0], reviewed] })} writes={0} nameOf={nameOf} />);

    const [newest, oldest] = await screen.findAllByRole('listitem');
    expect(newest).toHaveTextContent('Geändert von: Prüfende Seite');
    expect(oldest).not.toHaveTextContent('Geändert von');
  });

  it('gives the changes as a table, with the mark a spreadsheet needs to read every script', async () => {
    render(<LogTab read={async () => ({ more: false, steps: STEPS })} writes={0} nameOf={nameOf} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Download the changes (CSV)' }));

    expect(vi.mocked(triggerDownload).mock.calls[0][1]).toBe('study-changes.csv');
    const bytes = new Uint8Array(await (vi.mocked(triggerDownload).mock.calls[0][0] as Blob).arrayBuffer());
    expect([...bytes.slice(0, 3)]).toEqual([0xef, 0xbb, 0xbf]);
    expect(await savedText()).toContain('Study,street layout,Grid of blocks,RadialStreets');
  });

  it('gives the changes with the inputs after each step, in the page language only', async () => {
    render(<LogTab read={async () => ({ more: false, steps: STEPS })} writes={0} nameOf={nameOf} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Download with the inputs after each step (JSON)' }));

    expect(vi.mocked(triggerDownload).mock.calls[0][1]).toBe('study-changes.json');
    const saved = JSON.parse(await savedText());
    expect(saved.steps[1].state.map((held: { input: string }) => held.input)).toEqual(['share of the land', 'street layout']);
    expect(JSON.stringify(saved)).not.toContain('Anteil der Fläche');
  });

  it('says that older changes are not listed, in the page and in the file', async () => {
    render(<LogTab read={async () => ({ more: true, steps: STEPS })} writes={0} nameOf={nameOf} />);

    expect(await screen.findByText('Older changes are not listed.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Download with the inputs after each step (JSON)' }));
    expect(JSON.parse(await savedText()).more).toBe(true);
  });

  it('offers nothing to download while there is no change', async () => {
    render(<LogTab read={async () => ({ more: false, steps: [] })} writes={0} nameOf={nameOf} />);

    expect(await screen.findByText('No input has been changed yet.')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('is read again after a change is written, and keeps its list when that read fails', async () => {
    const read = vi.fn().mockResolvedValueOnce({ more: false, steps: STEPS }).mockRejectedValue(new Error('no answer'));
    const { rerender } = render(<LogTab read={read} writes={0} nameOf={nameOf} />);
    await screen.findAllByRole('listitem');

    rerender(<LogTab read={read} writes={1} nameOf={nameOf} />);

    expect(await screen.findByText('The changes could not be read.')).toBeInTheDocument();
    expect(read).toHaveBeenCalledTimes(2);
    expect(screen.getAllByRole('listitem')).toHaveLength(2);
  });
});
