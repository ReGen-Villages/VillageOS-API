import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import i18n from '../i18n';
import { SourcesDialog } from './SourcesDialog';
import type { ListedSource } from './sourcesAndCredits';

const RAINFALL: ListedSource = {
  name: 'Rainfall archive',
  credits: ['© Rainfall archive'],
  licences: [
    {
      name: 'Open licence',
      creditLine: '© Rainfall archive contributors',
      termsAddress: 'https://licence.example/terms',
      commercialUseAllowed: true,
      creditRequired: true,
    },
  ],
};
const GAZETTEER: ListedSource = {
  name: 'Gazetteer',
  credits: ['© Gazetteer'],
  licences: [{ name: 'Register licence', creditLine: null, termsAddress: null, commercialUseAllowed: false, creditRequired: null }],
};
const STREETS: ListedSource = { name: 'Streets', credits: ['© Street map'], licences: [] };

const onClose = vi.fn();

beforeEach(async () => {
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
  render(<SourcesDialog sources={[RAINFALL]} lookups={[GAZETTEER]} basemaps={[STREETS]} onClose={onClose} />);
});

describe('the Sources and credits dialog', () => {
  it('lists the data sources, the lookups, the map tiles and the software, each under its heading', () => {
    const dialog = screen.getByRole('dialog', { name: 'Sources and credits' });
    expect(within(within(dialog).getByRole('region', { name: 'Data sources' })).getByText('Rainfall archive')).toBeInTheDocument();
    expect(within(within(dialog).getByRole('region', { name: 'Searches and lookups' })).getByText('Gazetteer')).toBeInTheDocument();
    expect(within(within(dialog).getByRole('region', { name: 'Map tiles' })).getByText('© Street map')).toBeInTheDocument();
    expect(within(within(dialog).getByRole('region', { name: 'Software' })).getByText('MapLibre GL JS')).toBeInTheDocument();
  });

  it("shows each licence's fields, and the credit line of a licence that requires credit", () => {
    const rainfall = screen.getByRole('listitem', { name: 'Rainfall archive' });
    expect(within(rainfall).getByRole('link', { name: 'Open licence' })).toHaveAttribute('href', 'https://licence.example/terms');
    expect(within(rainfall).getByText('© Rainfall archive contributors')).toBeInTheDocument();
    expect(within(rainfall).getByText('Commercial use: allowed')).toBeInTheDocument();
    expect(within(rainfall).getByText('Credit required: yes')).toBeInTheDocument();

    const gazetteer = screen.getByRole('listitem', { name: 'Gazetteer' });
    expect(within(gazetteer).getByText('Register licence')).toBeInTheDocument();
    expect(within(gazetteer).getByText('Commercial use: not allowed')).toBeInTheDocument();
    expect(within(gazetteer).getByText('Credit required: not stated')).toBeInTheDocument();
  });

  it('closes from its button and from the Escape key', () => {
    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    fireEvent.keyDown(screen.getByRole('dialog'), { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(2);
  });
});
