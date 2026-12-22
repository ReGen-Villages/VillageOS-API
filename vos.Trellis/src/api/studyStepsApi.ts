import { intakeRequest, renewedTicket } from './intakeApi';

export interface StudyStepAnswer {
  pageRole: string | null;
  wording: Record<string, string>;
  opens: boolean;
}

export interface StudyStepsAnswer {
  wording: Record<string, string>;
  steps: StudyStepAnswer[];
}

export const studyStepsApi = {
  /** `edition` is the role of a study edition, one of LAND_INTAKE_ROLE's study edition roles. Before the site is
   *  confirmed there is no submission to name, and every step after the first answers closed. */
  readWithTicket: async (
    edition: string,
    emailAddress: string,
    submissionId: string | null,
    ticket: string,
  ): Promise<{ answer: StudyStepsAnswer; ticket: string }> => {
    const response = await intakeRequest('/submissions/study-steps', {
      body: { edition, emailAddress, submissionId: submissionId ?? undefined },
      ticket,
    });
    return { answer: await response.json(), ticket: renewedTicket(response, ticket) };
  },
};
