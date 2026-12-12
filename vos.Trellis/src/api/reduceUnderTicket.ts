import type { TemporalReduceQuery, TemporalReduceResponse } from '@tendril-ui/tendril';
import { findingsApi } from './findingsApi';

/** The service scopes the question to the submission's own site, so the Thing the resolver named is dropped. */
export async function reduceUnderTicket(
  query: TemporalReduceQuery,
  submissionId: string,
  ticket: { current: string },
): Promise<TemporalReduceResponse> {
  const { thingId: _scopedByTheService, ...question } = query;
  const reduced = await findingsApi.reduceWithTicket(submissionId, ticket.current, question);
  ticket.current = reduced.ticket;
  return reduced.answer;
}
