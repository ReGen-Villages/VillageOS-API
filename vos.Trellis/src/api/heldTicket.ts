export interface HeldTicket {
  current: string;
  /** Resolves once the person has signed in again and `current` holds the new ticket. */
  lapsed?: () => Promise<void>;
}

export async function askedUnderTicket<T>(ticket: HeldTicket, ask: (current: string) => Promise<T>): Promise<T> {
  return ask(ticket.current);
}
