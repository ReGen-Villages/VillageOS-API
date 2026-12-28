import { describe, expect, it, vi } from 'vitest';
import { askedUnderTicket } from './heldTicket';
import { refusalIn } from './refusals';

const ticketExpired = () => refusalIn({ code: 'ticketExpired', error: 'The ticket has expired.' }, 403);

describe('askedUnderTicket', () => {
  it('asks again under the new ticket once the person has signed in again', async () => {
    const ticket = {
      current: 'ticket-1',
      lapsed: vi.fn(async () => {
        ticket.current = 'ticket-2';
      }),
    };
    const ask = vi.fn().mockRejectedValueOnce(ticketExpired()).mockResolvedValue('answered');

    await expect(askedUnderTicket(ticket, ask)).resolves.toBe('answered');
    expect(ticket.lapsed).toHaveBeenCalledOnce();
    expect(ask.mock.calls).toEqual([['ticket-1'], ['ticket-2']]);
  });

  it('lets any other refusal stand without a sign-in', async () => {
    const ticket = { current: 'ticket-1', lapsed: vi.fn(async () => {}) };
    const codeRefused = refusalIn({ code: 'codeNotAccepted', error: 'x' }, 403);

    await expect(askedUnderTicket(ticket, () => Promise.reject(codeRefused))).rejects.toBe(codeRefused);
    expect(ticket.lapsed).not.toHaveBeenCalled();
  });

  it('lets the ticket refusal stand where the page cannot sign in again', async () => {
    const refused = ticketExpired();

    await expect(askedUnderTicket({ current: 'ticket-1' }, () => Promise.reject(refused))).rejects.toBe(refused);
  });
});
