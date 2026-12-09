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
  list: async (): Promise<Connection[]> => [],

  end: async (id: string): Promise<void> => {
    void id;
  },
};
