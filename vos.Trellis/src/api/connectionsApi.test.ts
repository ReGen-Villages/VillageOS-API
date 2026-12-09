import { describe, it, expect, vi, beforeEach } from 'vitest';

vi.mock('./client', () => ({ apiClient: { get: vi.fn(), del: vi.fn() } }));

import { connectionsApi, type Connection } from './connectionsApi';
import { apiClient } from './client';

const connection: Connection = {
  id: 'k1',
  client: 'c1',
  clientName: 'Field notes',
  allowed: 'read',
  allowedUtc: '2026-12-01T09:00:00Z',
  lastUsedUtc: '2026-12-08T17:30:00Z',
  ended: false,
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('connectionsApi', () => {
  it("lists the signed-in person's own connections", async () => {
    vi.mocked(apiClient.get).mockResolvedValue([connection]);

    const listed = await connectionsApi.list();

    expect(apiClient.get).toHaveBeenCalledWith('/api/auth/connections');
    expect(listed).toEqual([connection]);
  });

  it('ends a connection by its identifier', async () => {
    vi.mocked(apiClient.del).mockResolvedValue({ message: 'Connection ended' });

    await connectionsApi.end('k 1');

    expect(apiClient.del).toHaveBeenCalledWith('/api/auth/connections/k%201');
  });
});
