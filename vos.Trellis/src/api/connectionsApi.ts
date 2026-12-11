import { apiClient } from './client';
import type { AllowedChoice } from './consentApi';

export interface Connection {
  id: string;
  client: string;
  clientName: string | null;
  allowed: AllowedChoice;
  allowedUtc: string;
  lastUsedUtc: string;
  ended: boolean;
}

export const connectionsApi = {
  list: (): Promise<Connection[]> => apiClient.get('/api/auth/connections'),

  end: async (id: string): Promise<void> => {
    await apiClient.del(`/api/auth/connections/${encodeURIComponent(id)}`);
  },
};
