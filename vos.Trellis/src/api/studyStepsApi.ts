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
  /** `edition` is the role of a study edition, one of LAND_INTAKE_ROLE's study edition roles. */
  readWithTicket: async (
    _edition: string,
    _emailAddress: string,
    _submissionId: string | null,
    ticket: string,
  ): Promise<{ answer: StudyStepsAnswer; ticket: string }> => ({ answer: { wording: {}, steps: [] }, ticket }),
};
