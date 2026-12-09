export type AllowedChoice = 'read' | 'write';

export type ConsentChoice = AllowedChoice | 'refuse';

export interface WaitingRequest {
  clientName: string;
  asked: AllowedChoice;
  mayAllow: AllowedChoice[];
}

export const consentApi = {
  read: async (request: string): Promise<WaitingRequest> => {
    throw new Error(request);
  },

  answer: async (request: string, choice: ConsentChoice): Promise<{ returnTo: string }> => {
    throw new Error(`${request}:${choice}`);
  },
};

export function sendBrowserTo(address: string): void {
  void address;
}
