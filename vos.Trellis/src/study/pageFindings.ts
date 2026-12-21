import type { TemporalReduceQuery } from '@tendril-ui/tendril';
import { findingsApi } from '../api/findingsApi';
import { askedUnderTicket, type HeldTicket } from '../api/heldTicket';
import { reduceUnderTicket } from '../api/reduceUnderTicket';
import { drawnFrom, type DrawnFindings } from './drawnFindings';
import type { StudySession } from './SignIn';

export async function readPageFindings(
  page: string,
  session: StudySession,
  submissionId: string,
  ticket: HeldTicket,
): Promise<DrawnFindings> {
  const read = await askedUnderTicket(ticket, (current) =>
    findingsApi.readWithTicket(submissionId, session.emailAddress, page, current),
  );
  ticket.current = read.ticket;
  const reduce = (query: TemporalReduceQuery) => reduceUnderTicket(query, submissionId, ticket);
  return drawnFrom(read.findings, reduce);
}
