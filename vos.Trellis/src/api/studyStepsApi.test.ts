import { describe, it, expect, vi, beforeEach } from 'vitest';

import { studyStepsApi } from './studyStepsApi';
import { LAND_INTAKE_ROLE } from './landIntakeRoles';

const fetchMock = vi.fn();

const REFERENCE = '9f1c74d6-0b8e-4a52-bd31-6c7e5a92f048';
const ADDRESS = 'ana.ferreira@example.pt';
const EDITION = LAND_INTAKE_ROLE.SubmitterProStudyEdition;

const ANSWER = {
  wording: { en: 'Pro' },
  steps: [
    { pageRole: LAND_INTAKE_ROLE.SubmitterLocationPage, wording: { en: 'Location' }, opens: true },
    { pageRole: LAND_INTAKE_ROLE.SubmitterProDataPage, wording: { en: 'Data' }, opens: false },
  ],
};

function answering(headers: Headers) {
  fetchMock.mockResolvedValue({ ok: true, headers, json: () => Promise.resolve(ANSWER) });
}

beforeEach(() => {
  vi.clearAllMocks();
  (import.meta.env as Record<string, string>).VITE_INTAKE_URL = 'http://localhost:6200';
  vi.stubGlobal('fetch', fetchMock);
});

describe('asking the intake service for a study edition\'s steps', () => {
  it('asks under the ticket for the edition, the address and the submission', async () => {
    answering(new Headers());

    await studyStepsApi.readWithTicket(EDITION, ADDRESS, REFERENCE, 'ticket-1');

    expect(fetchMock).toHaveBeenCalledWith(
      'http://localhost:6200/submissions/study-steps',
      expect.objectContaining({
        headers: expect.objectContaining({ 'X-Submission-Ticket': 'ticket-1' }),
        body: JSON.stringify({ edition: EDITION, emailAddress: ADDRESS, submissionId: REFERENCE }),
      }),
    );
  });

  it('names no submission before the site is confirmed', async () => {
    answering(new Headers());

    await studyStepsApi.readWithTicket(EDITION, ADDRESS, null, 'ticket-1');

    expect(fetchMock).toHaveBeenCalledWith(
      'http://localhost:6200/submissions/study-steps',
      expect.objectContaining({ body: JSON.stringify({ edition: EDITION, emailAddress: ADDRESS }) }),
    );
  });

  it('answers with the steps the service read, and the ticket the page carries on with', async () => {
    answering(new Headers({ 'X-Submission-Ticket': 'ticket-2' }));

    await expect(studyStepsApi.readWithTicket(EDITION, ADDRESS, REFERENCE, 'ticket-1'))
      .resolves.toEqual({ answer: ANSWER, ticket: 'ticket-2' });
  });
});
