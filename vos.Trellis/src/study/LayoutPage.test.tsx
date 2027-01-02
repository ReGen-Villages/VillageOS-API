import { StrictMode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import type { DashboardSection, ResolveContext, VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import type { FormOptions } from '../api/intakeApi';
import type { FindingsAnswer } from '../publicPages/answeredFindings';
import { refusalIn } from '../api/refusals';
import { useEntranceChanges } from './entranceChanges';
import { useStudyEditing } from './studyEditing';
import { useZoneChanges } from './zoneChanges';

vi.mock('../api/intakeApi', () => ({
  intakeApi: { formOptions: vi.fn(), changeStudy: vi.fn(), changeEntrance: vi.fn(), changeZone: vi.fn(), askForPlaces: vi.fn(), studySources: vi.fn() },
}));
vi.mock('../api/findingsApi', () => ({ findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() } }));
vi.mock('../components/dashboard/DashboardSections', () => ({ DashboardSections: TurbinePlaces }));

import { findingsApi } from '../api/findingsApi';
import { intakeApi } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { LayoutPage } from './LayoutPage';

const STUDY = 'aaaaaaaa-0000-0000-0000-000000000002';
const SESSION = { emailAddress: 'ana.ferreira@example.pt', projectName: 'Willow Bend', ticket: 'ticket-1' };
const WORKING_OUT = 'The places are being worked out. They appear here as they arrive.';
const NOT_WORKED_OUT = 'The places could not be worked out again, so they may be out of date.';
const ENTRANCE = { latitude: 39.51, longitude: -8.41 };
const ZONE = { id: 'zone-1', remove: true };
const EARLIER = '2027-05-01T10:00:00Z';
const LATER = '2027-05-01T10:00:05Z';

function TurbinePlaces({ sections }: { sections: DashboardSection[]; context: ResolveContext }) {
  const editing = useStudyEditing();
  const changeEntrance = useEntranceChanges();
  const changeZone = useZoneChanges();
  return (
    <section aria-label={sections[0].title}>
      <button onClick={() => editing?.edit({ thingId: STUDY, inputId: 'turbine-places', value: 5 })}>5</button>
      <button onClick={() => void changeEntrance?.(ENTRANCE).catch(() => {})}>Entrance</button>
      <button onClick={() => void changeZone?.(ZONE).catch(() => {})}>Zone</button>
    </section>
  );
}

function answered(askedForAt: string, workedOutAt: string | null): { findings: FindingsAnswer; ticket: string } {
  const moment = (value: string | null) => ({ typeInfo: 'vos.DateTime', value });
  const study = {
    Id: STUDY, Name: 'Study', Properties: { layoutAskedForAt: moment(askedForAt), placesWorkedOutAt: moment(workedOutAt) },
  } as unknown as VosThing;
  return {
    findings: {
      specification: JSON.stringify({ title: 'Layout', sections: [{ title: 'First places', widgets: [] }] }),
      scopeId: 'site', things: [study], relationships: [], ranges: {}, awaitsDiscovery: false, discoveryStopped: false,
    },
    ticket: 'ticket-5',
  };
}

const after = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));

async function draw() {
  const drawn = render(
    <StrictMode>
      <LayoutPage
        session={SESSION}
        submissionId="submission-1"
        page={LAND_INTAKE_ROLE.SubmitterProLayoutPage}
        ticket={{ current: 'ticket-4' }}
        readForm={() => intakeApi.formOptions('ticket-4')}
      />
    </StrictMode>,
  );
  await after(0);
  return drawn;
}

describe('the Layout page of a study', () => {
  const read = vi.mocked(findingsApi.readWithTicket);
  const ask = vi.mocked(intakeApi.askForPlaces);

  beforeEach(async () => {
    vi.useFakeTimers();
    await i18n.changeLanguage('en');
    read.mockReset().mockResolvedValue(answered(EARLIER, LATER));
    ask.mockReset().mockResolvedValue('ticket-6');
    vi.mocked(intakeApi.changeStudy).mockReset().mockResolvedValue({ returnedToReview: false, ticket: 'ticket-7' });
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ basemapSources: [], editPauseMilliseconds: 1000 } as unknown as FormOptions);
  });
  afterEach(() => vi.useRealTimers());

  it('asks for the places once as it opens, and reads the study again under the renewed ticket', async () => {
    await draw();

    expect(screen.getByRole('region', { name: 'First places' })).toBeInTheDocument();
    expect(ask).toHaveBeenCalledExactlyOnceWith('submission-1', SESSION.emailAddress, 'ticket-5');
    expect(read).toHaveBeenCalledTimes(2);
    expect(read.mock.calls[1][3]).toBe('ticket-6');
  });

  it('says the places are being worked out until the study holds places as late as the request', async () => {
    read.mockResolvedValue(answered(LATER, EARLIER));
    await draw();
    expect(screen.getByText(WORKING_OUT)).toBeInTheDocument();

    read.mockResolvedValue(answered(LATER, LATER));
    await after(3000);

    expect(screen.queryByText(WORKING_OUT)).not.toBeInTheDocument();
    const reads = read.mock.calls.length;
    await after(60_000);
    expect(read).toHaveBeenCalledTimes(reads);
  });

  it('waits for the first places of a study that never had any', async () => {
    read.mockResolvedValue(answered(EARLIER, null));
    await draw();

    expect(screen.getByText(WORKING_OUT)).toBeInTheDocument();
  });

  it('reads less often once the places have been waited for a minute', async () => {
    read.mockResolvedValue(answered(LATER, EARLIER));
    await draw();
    await after(60_000);
    const reads = read.mock.calls.length;

    await after(14_000);
    expect(read).toHaveBeenCalledTimes(reads);
    await after(1000);
    expect(read).toHaveBeenCalledTimes(reads + 1);
  });

  it('asks again after a written edit and not before', async () => {
    await draw();

    fireEvent.click(screen.getByRole('button', { name: '5' }));
    await after(999);
    expect(ask).toHaveBeenCalledTimes(1);
    await after(1);

    expect(intakeApi.changeStudy).toHaveBeenCalledTimes(1);
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('sends an entrance under the ticket held, and asks for the places again', async () => {
    vi.mocked(intakeApi.changeEntrance).mockReset().mockResolvedValue({ entrance: { number: 1, ...ENTRANCE }, ticket: 'ticket-8' });
    await draw();
    const readsBefore = read.mock.calls.length;

    fireEvent.click(screen.getByRole('button', { name: 'Entrance' }));
    await after(0);

    expect(intakeApi.changeEntrance).toHaveBeenCalledExactlyOnceWith('submission-1', SESSION.emailAddress, ENTRANCE, 'ticket-5');
    expect(read.mock.calls[readsBefore][3]).toBe('ticket-8');
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('sends a zone under the ticket held, and asks for the places again', async () => {
    vi.mocked(intakeApi.changeZone).mockReset().mockResolvedValue({ zone: null, ticket: 'ticket-8' });
    await draw();
    const readsBefore = read.mock.calls.length;

    fireEvent.click(screen.getByRole('button', { name: 'Zone' }));
    await after(0);

    expect(intakeApi.changeZone).toHaveBeenCalledExactlyOnceWith('submission-1', SESSION.emailAddress, ZONE, 'ticket-5');
    expect(read.mock.calls[readsBefore][3]).toBe('ticket-8');
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('asks for no places after an entrance that was refused', async () => {
    vi.mocked(intakeApi.changeEntrance).mockReset().mockRejectedValue(refusalIn({ code: 'noBorder' }, 400));
    await draw();

    fireEvent.click(screen.getByRole('button', { name: 'Entrance' }));
    await after(0);

    expect(intakeApi.changeEntrance).toHaveBeenCalledTimes(1);
    expect(ask).toHaveBeenCalledTimes(1);
  });

  it('says that the places may be out of date when they could not be asked for, and still draws the page', async () => {
    ask.mockRejectedValue(refusalIn(null, 503));
    await draw();

    expect(screen.getByText(NOT_WORKED_OUT)).toBeInTheDocument();
    expect(screen.queryByText(WORKING_OUT)).not.toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'First places' })).toBeInTheDocument();
  });

  it('stops reading and says so when a read is refused while the places are waited for', async () => {
    read.mockResolvedValue(answered(LATER, EARLIER));
    await draw();
    read.mockRejectedValue(new Error('no answer'));

    await after(3000);
    expect(screen.getByText(NOT_WORKED_OUT)).toBeInTheDocument();
    const reads = read.mock.calls.length;
    await after(60_000);

    expect(read).toHaveBeenCalledTimes(reads);
  });
});
