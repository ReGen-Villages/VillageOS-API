import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen, within } from '@testing-library/react';
import i18n from '../i18n';
import { AssumptionsRegister, type ListedAssumption, type StudySources } from './AssumptionsRegister';

const LEVELS: ListedAssumption = {
  name: 'townhome levels',
  values: [{ of: null, value: 3 }],
  unit: 'levels',
  status: 'Sourced',
  isUnsourced: false,
  explanation: 'Counted from the ground.',
  workingNote: 'The survey counts three.',
  restsOn: [
    { title: 'Building heights', address: 'https://survey.example/heights' },
    { title: 'Printed atlas', address: null },
  ],
};
const IRRIGATED: ListedAssumption = {
  name: 'food land irrigated',
  values: [{ of: null, value: true }],
  unit: null,
  status: 'No source yet',
  isUnsourced: true,
  explanation: null,
  workingNote: null,
  restsOn: [],
};
const FLOW: ListedAssumption = {
  ...IRRIGATED,
  name: 'least share of the flow',
  values: [{ of: 'Shallow runoff', value: 0.00025 }, { of: 'Flow path', value: 1250.5 }],
};
const SOURCES: StudySources = {
  groups: [
    { title: 'Buildings', assumptions: [LEVELS] },
    { title: 'Water', assumptions: [IRRIGATED, FLOW, { ...IRRIGATED, name: 'well depth', values: [{ of: null, value: null }] }] },
  ],
  dataRequests: [{ name: 'Soil terms', state: 'To request', termsAddress: 'https://soil.example/terms' }],
};

const rowOf = (name: string) => screen.getByRole('rowheader', { name: new RegExp(name) }).closest('tr')!;

describe('the assumptions in the Sources window', () => {
  const read = vi.fn<(language: string) => Promise<StudySources>>();

  beforeEach(async () => {
    await act(() => i18n.changeLanguage('en'));
    read.mockReset().mockResolvedValue(SOURCES);
  });

  it('lists every assumption under its group', async () => {
    render(<AssumptionsRegister read={read} />);

    const water = await screen.findByRole('rowgroup', { name: 'Water' });
    const [title, ...assumptions] = within(water).getAllByRole('rowheader');
    expect(title).toHaveTextContent('Water');
    expect(assumptions).toHaveLength(3);
    expect(within(screen.getByRole('rowgroup', { name: 'Buildings' })).getByText('townhome levels')).toBeInTheDocument();
  });

  it('shows the value, the unit, the status, the publications and the notes of an assumption', async () => {
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table', { name: 'Assumptions' });

    const levels = within(rowOf('townhome levels'));
    expect(levels.getAllByRole('cell').slice(0, 3).map((cell) => cell.textContent)).toEqual(['3', 'levels', 'Sourced']);
    expect(levels.getByRole('link', { name: 'Building heights' })).toHaveAttribute('href', 'https://survey.example/heights');
    expect(levels.getByText('Printed atlas')).toBeInTheDocument();
    expect(levels.queryByRole('link', { name: 'Printed atlas' })).not.toBeInTheDocument();
    expect(levels.getByText('Counted from the ground.')).toBeInTheDocument();
    expect(levels.getByText('The survey counts three.')).toBeInTheDocument();
  });

  it('Bug 10895: lets the unit keep its own direction', async () => {
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table', { name: 'Assumptions' });

    expect(within(rowOf('townhome levels')).getByText('levels').tagName).toBe('BDI');
  });

  it('marks an assumption with no source yet, and no other', async () => {
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table', { name: 'Assumptions' });

    expect(within(rowOf('food land irrigated')).getByRole('img', { name: 'No source yet' })).toBeInTheDocument();
    expect(within(rowOf('townhome levels')).queryByRole('img')).not.toBeInTheDocument();
  });

  it('writes a yes or no in words, a small figure without rounding it away, and an unknown value as unknown', async () => {
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table', { name: 'Assumptions' });

    expect(within(rowOf('food land irrigated')).getByText('Yes')).toBeInTheDocument();
    expect(within(rowOf('least share of the flow')).getByText('Shallow runoff: 0.00025')).toBeInTheDocument();
    expect(within(rowOf('least share of the flow')).getByText('Flow path: 1,250.5')).toBeInTheDocument();
    expect(within(rowOf('well depth')).getByText('Not known')).toBeInTheDocument();
  });

  it('lists the open data requests after the assumptions, each with its state', async () => {
    render(<AssumptionsRegister read={read} />);

    const requests = await screen.findByRole('region', { name: 'Open data requests' });
    expect(within(requests).getByRole('link', { name: 'Soil terms' })).toHaveAttribute('href', 'https://soil.example/terms');
    expect(within(requests).getByText('To request')).toBeInTheDocument();
    expect(screen.getByRole('table').compareDocumentPosition(requests)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });

  it('keeps apart what bears one name', async () => {
    const reported = vi.spyOn(console, 'error').mockImplementation(() => {});
    const twice = <T,>(one: T) => [one, one];
    const alike = { ...LEVELS, values: twice({ of: 'Flow path', value: 3 }), restsOn: twice(LEVELS.restsOn[0]) };
    read.mockResolvedValue({
      groups: twice({ title: 'Water', assumptions: twice(alike) }), dataRequests: twice(SOURCES.dataRequests[0]),
    });
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table', { name: 'Assumptions' });
    const said = reported.mock.calls.map(String);
    reported.mockRestore();

    expect(screen.getAllByText('Flow path: 3')).toHaveLength(8);
    expect(said.filter((message) => message.includes('same key'))).toEqual([]);
  });

  it('reads the assumptions again in the language a person changes to', async () => {
    render(<AssumptionsRegister read={read} />);
    await screen.findByRole('table');

    await act(() => i18n.changeLanguage('de'));

    expect(read.mock.calls).toEqual([['en'], ['de']]);
  });

  it('says so while the assumptions are being read, and when they could not be', async () => {
    read.mockRejectedValue(new Error('no answer'));
    render(<AssumptionsRegister read={read} />);

    expect(screen.getByRole('status')).toHaveTextContent('Reading the assumptions…');
    expect(await screen.findByRole('alert')).toHaveTextContent('The assumptions could not be read.');
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });
});
