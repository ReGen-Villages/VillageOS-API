import { ApiError } from './client';

const BASE_URL = import.meta.env.VITE_BROKER_URL || '';

export type AllowedChoice = 'read' | 'write';

export type ConsentChoice = AllowedChoice | 'refuse';

export interface WaitingRequest {
  clientName: string;
  pageHost?: string | null;
  asked: AllowedChoice;
  mayAllow: AllowedChoice[];
}

async function answered<T>(response: Response): Promise<T> {
  if (!response.ok) throw new ApiError(response.status, await response.text());
  return response.json();
}

/** Both calls go by the console's session cookie alone, because the broker refuses a bearer token on them. */
export const consentApi = {
  read: async (request: string): Promise<WaitingRequest> =>
    answered(await fetch(`${BASE_URL}/oauth/consent?request=${encodeURIComponent(request)}`, { credentials: 'include' })),

  answer: async (request: string, choice: ConsentChoice): Promise<{ returnTo: string }> =>
    answered(
      await fetch(`${BASE_URL}/oauth/consent`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify({ request, choice }),
      }),
    ),
};

export function sendBrowserTo(address: string): void {
  window.location.assign(address);
}
