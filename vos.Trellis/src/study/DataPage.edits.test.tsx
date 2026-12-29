import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import type { ResolveContext, VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import type { FormOptions } from '../api/intakeApi';
import type { FindingsAnswer } from '../publicPages/answeredFindings';
import { useStudyEditing } from './studyEditing';

vi.mock('../api/intakeApi', () => ({ intakeApi: { formOptions: vi.fn(), changeStudy: vi.fn() } }));
vi.mock('../api/findingsApi', () => ({ findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() } }));
vi.mock('../components/dashboard/ThemedTiles', () => ({ ThemedTiles: HeatLimit }));

import { findingsApi } from '../api/findingsApi';
import { intakeApi } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { DataPage } from './DataPage';

const SITE = 'aaaaaaaa-0000-0000-0000-000000000001';
const SESSION = { emailAddress: 'ana.ferreira@example.pt', projectName: 'Willow Bend', ticket: 'ticket-1' };

function HeatLimit({ context }: { context: ResolveContext }) {
  const editing = useStudyEditing();
  const heldByTheModel = context.index.byId.get(SITE)?.Properties?.hotFromCelsius;
  return (
    <>
      <output>{String(editing?.unsaved(SITE, 'heat-limit')?.value ?? heldByTheModel)}</output>
      <button onClick={() => editing?.edit({ thingId: SITE, inputId: 'heat-limit', value: 35 })}>35</button>
    </>
  );
}

function answered(hotFromCelsius: number): FindingsAnswer {
  const site = { Id: SITE, Name: 'Willow Bend', Properties: { hotFromCelsius: { typeInfo: 'vos.Double', value: hotFromCelsius } } };
  return {
    specification: JSON.stringify({ title: 'Site data', sections: [] }),
    scopeId: SITE, things: [site as unknown as VosThing], relationships: [], ranges: {}, awaitsDiscovery: false, discoveryStopped: false,
  };
}

const after = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));

describe('an input of the study on the Data page', () => {
  beforeEach(async () => {
    vi.useFakeTimers();
    vi.clearAllMocks();
    await i18n.changeLanguage('en');
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ basemapSources: [], themes: [], editPauseMilliseconds: 1000 } as unknown as FormOptions);
    vi.mocked(intakeApi.changeStudy).mockResolvedValue({ returnedToReview: false, ticket: 'ticket-6' });
    vi.mocked(findingsApi.readWithTicket)
      .mockResolvedValueOnce({ findings: answered(30), ticket: 'ticket-5' })
      .mockResolvedValue({ findings: answered(35), ticket: 'ticket-7' });
  });
  afterEach(() => vi.useRealTimers());

  it('is sent after the pause the model states, and the page reads the study once more to show what follows from it', async () => {
    render(
      <DataPage
        session={SESSION}
        submissionId="submission-1"
        page={LAND_INTAKE_ROLE.SubmitterProDataPage}
        ticket={{ current: 'ticket-4' }}
        readForm={() => intakeApi.formOptions('ticket-4')}
      />,
    );
    await after(0);
    expect(document.querySelector('output')).toHaveTextContent('30');

    fireEvent.click(screen.getByRole('button', { name: '35' }));
    await after(1000);

    expect(intakeApi.changeStudy).toHaveBeenCalledExactlyOnceWith(
      'submission-1', SESSION.emailAddress, [{ thingId: SITE, inputId: 'heat-limit', value: 35 }], 'ticket-5',
    );
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
    expect(document.querySelector('output')).toHaveTextContent('35');
  });
});
