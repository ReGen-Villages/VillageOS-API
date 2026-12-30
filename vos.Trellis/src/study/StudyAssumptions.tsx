import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { AssumptionsRegister, type StudySources } from './AssumptionsRegister';
import type { PageAsked } from './usePageFindings';

export function StudyAssumptions({ asked }: { asked: PageAsked }) {
  return <AssumptionsRegister read={(language) => sourcesRead(asked, language)} />;
}

async function sourcesRead({ session, submissionId, ticket }: PageAsked, language: string): Promise<StudySources> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.studySources(submissionId, session.emailAddress, language, current),
  );
  ticket.current = answer.ticket;
  return answer;
}
