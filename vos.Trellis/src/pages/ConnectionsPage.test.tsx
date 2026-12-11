import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';

vi.mock('../api/connectionsApi', () => ({
  connectionsApi: { list: vi.fn(), end: vi.fn() },
}));

import { ConnectionsPage } from './ConnectionsPage';
import { connectionsApi, type Connection } from '../api/connectionsApi';
import { formatDateTime } from '../utils/formatters';

function connection(id: string, clientName: string | null, overrides: Partial<Connection> = {}): Connection {
  return {
    id,
    client: `client-${id}`,
    clientName,
    allowed: 'read',
    allowedUtc: '2026-12-01T09:00:00Z',
    lastUsedUtc: '2026-12-08T17:30:00Z',
    ended: false,
    ...overrides,
  };
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(connectionsApi.end).mockResolvedValue();
});

describe('ConnectionsPage', () => {
  it('shows each connection in use with what was allowed, when, and when it was last used', async () => {
    vi.mocked(connectionsApi.list).mockResolvedValue([
      connection('k1', 'Field notes'),
      connection('k2', 'Water planner', { allowed: 'write' }),
    ]);

    render(<ConnectionsPage />);

    const notes = (await screen.findByText('Field notes')).closest('tr')!;
    expect(within(notes).getByText('Read only')).toBeInTheDocument();
    expect(within(notes).getByText(formatDateTime('2026-12-01T09:00:00Z'))).toBeInTheDocument();
    expect(within(notes).getByText(formatDateTime('2026-12-08T17:30:00Z'))).toBeInTheDocument();
    const planner = screen.getByText('Water planner').closest('tr')!;
    expect(within(planner).getByText('Read and change')).toBeInTheDocument();
  });

  it('names a connection by its application identifier when the broker holds no name for it', async () => {
    vi.mocked(connectionsApi.list).mockResolvedValue([connection('k4', null)]);

    render(<ConnectionsPage />);

    expect(await screen.findByText('client-k4')).toBeInTheDocument();
  });

  it('does not list a connection that has ended', async () => {
    vi.mocked(connectionsApi.list).mockResolvedValue([
      connection('k1', 'Field notes'),
      connection('k3', 'Old planner', { ended: true }),
    ]);

    render(<ConnectionsPage />);

    expect(await screen.findByText('Field notes')).toBeInTheDocument();
    expect(screen.queryByText('Old planner')).toBeNull();
  });

  it('ends a connection on End and takes it off the list', async () => {
    vi.mocked(connectionsApi.list).mockResolvedValue([connection('k1', 'Field notes'), connection('k2', 'Water planner')]);
    render(<ConnectionsPage />);

    const notes = (await screen.findByText('Field notes')).closest('tr')!;
    fireEvent.click(within(notes).getByRole('button', { name: 'End' }));

    await waitFor(() => expect(screen.queryByText('Field notes')).toBeNull());
    expect(connectionsApi.end).toHaveBeenCalledWith('k1');
    expect(screen.getByText('Water planner')).toBeInTheDocument();
  });

  it('keeps a connection the broker would not end and shows the sentence it answered with', async () => {
    const sentence = 'There is no connection of yours in use with the identifier k1';
    vi.mocked(connectionsApi.list).mockResolvedValue([connection('k1', 'Field notes')]);
    vi.mocked(connectionsApi.end).mockRejectedValue(new Error(sentence));
    render(<ConnectionsPage />);

    fireEvent.click(await screen.findByRole('button', { name: 'End' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(sentence);
    expect(screen.getByText('Field notes')).toBeInTheDocument();
  });

  it('says so when no application is connected', async () => {
    vi.mocked(connectionsApi.list).mockResolvedValue([connection('k3', 'Old planner', { ended: true })]);

    render(<ConnectionsPage />);

    expect(await screen.findByText('No application is connected to this account.')).toBeInTheDocument();
  });

  it('shows the sentence the broker refused the list with, and lists nothing', async () => {
    const sentence = 'Sign in again to see your connected applications';
    vi.mocked(connectionsApi.list).mockRejectedValue(new Error(sentence));

    render(<ConnectionsPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent(sentence);
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.queryByText('No application is connected to this account.')).toBeNull();
  });
});
