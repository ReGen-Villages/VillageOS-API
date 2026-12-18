import type { TemporalReduceQuery, TemporalReduceResponse } from '@tendril-ui/tendril';
import { findingsApi } from './findingsApi';
import { askedUnderTicket, type HeldTicket } from './heldTicket';

/** The service scopes the question to the submission's own site, so the Thing the resolver named is dropped. */
export async function reduceUnderTicket(
  query: TemporalReduceQuery,
  submissionId: string,
  ticket: HeldTicket,
): Promise<TemporalReduceResponse> {
  const { thingId: _scopedByTheService, ...question } = query;
  const reduced = await askedUnderTicket(ticket, (current) => findingsApi.reduceWithTicket(submissionId, current, question));
  ticket.current = reduced.ticket;
  return reduced.answer;
}
