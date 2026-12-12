import type { TemporalReduceQuery } from '@tendril-ui/tendril';
import { findingsApi } from '../api/findingsApi';
import { reduceUnderTicket } from '../api/reduceUnderTicket';
import { drawnFrom, type DrawnFindings } from './drawnFindings';
import type { StudySession } from './SignIn';

export async function readPageFindings(
  page: string,
  session: StudySession,
  submissionId: string,
  ticket: { current: string },
): Promise<DrawnFindings> {
  const read = await findingsApi.readWithTicket(submissionId, session.emailAddress, page, ticket.current);
  ticket.current = read.ticket;
  const reduce = (query: TemporalReduceQuery) => reduceUnderTicket(query, submissionId, ticket);
  return drawnFrom(read.findings, reduce);
}
