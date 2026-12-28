import { StrictMode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import type { DashboardSection, ResolveContext, VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import type { FormOptions } from '../api/intakeApi';
import type { FindingsAnswer } from '../publicPages/answeredFindings';
import { refusalIn } from '../api/refusals';
import { useStudyEditing } from './studyEditing';

vi.mock('../api/intakeApi', () => ({
  intakeApi: { formOptions: vi.fn(), changeStudy: vi.fn(), studyHistory: vi.fn(), studySources: vi.fn() },
}));
vi.mock('../api/findingsApi', () => ({ findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() } }));
vi.mock('../components/dashboard/DashboardSections', () => ({ DashboardSections: FoodShare }));

import { findingsApi } from '../api/findingsApi';
import { intakeApi } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { VillagePage } from './VillagePage';

const SITE = 'aaaaaaaa-0000-0000-0000-000000000001';
const SESSION = { emailAddress: 'ana.ferreira@example.pt', projectName: 'Willow Bend', ticket: 'ticket-1' };
const WORKING_OUT = 'The figures are being worked out again. They change here as they arrive.';
const NOT_READ_AGAIN = 'The figures could not be read again, so they may be out of date.';

function FoodShare({ sections, context }: { sections: DashboardSection[]; context: ResolveContext }) {
  const editing = useStudyEditing();
  const heldByTheModel = context.index.byId.get(SITE)?.Properties?.foodShare;
  const set = (value: number) => editing?.edit({ thingId: SITE, inputId: 'food-share', value });
  return (
    <section aria-label={sections[0].title}>
      <output>{String(editing?.unsaved(SITE, 'food-share')?.value ?? heldByTheModel)}</output>
      <button onClick={() => set(65)}>65</button>
      <button onClick={() => set(70)}>70</button>
      <p>{editing?.refusal(SITE, 'food-share')}</p>
    </section>
  );
}

function answered(foodShare: number): FindingsAnswer {
  const site = {
    Id: SITE, Name: 'Willow Bend', Properties: { foodShare: { typeInfo: 'vos.Double', value: foodShare } },
  } as unknown as VosThing;
  return {
    specification: JSON.stringify({
      title: 'Village',
      sections: [{ title: 'Land use', widgets: [] }],
      translations: { de: { Village: 'Dorf', 'Land use': 'Flächennutzung' } },
    }),
    scopeId: SITE, things: [site], relationships: [], ranges: {}, awaitsDiscovery: false, discoveryStopped: false,
  };
}

const shown = () => document.querySelector('output')?.textContent;
const after = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));
const press = (name: string) => fireEvent.click(screen.getByRole('button', { name }));

async function draw() {
  const drawn = render(
    <StrictMode>
      <VillagePage
        session={SESSION}
        submissionId="submission-1"
        page={LAND_INTAKE_ROLE.SubmitterProVillagePage}
        ticket={{ current: 'ticket-4' }}
        readForm={() => intakeApi.formOptions('ticket-4')}
      />
    </StrictMode>,
  );
  await after(0);
  return drawn;
}

describe('the Village page of a study', () => {
  const read = vi.mocked(findingsApi.readWithTicket);
  const change = vi.mocked(intakeApi.changeStudy);

  beforeEach(async () => {
    vi.useFakeTimers();
    await i18n.changeLanguage('en');
    read.mockReset().mockResolvedValue({ findings: answered(60), ticket: 'ticket-5' });
    change.mockReset().mockResolvedValue({ returnedToReview: false, ticket: 'ticket-6' });
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ basemapSources: [], editPauseMilliseconds: 1000 } as unknown as FormOptions);
  });
  afterEach(() => vi.useRealTimers());

  it('draws the page its step shows, in the page language', async () => {
    await i18n.changeLanguage('de');
    await draw();

    expect(screen.getByRole('heading', { name: 'Dorf' })).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Flächennutzung' })).toBeInTheDocument();
    expect(read).toHaveBeenCalledTimes(1);
    expect(read).toHaveBeenCalledWith('submission-1', SESSION.emailAddress, LAND_INTAKE_ROLE.SubmitterProVillagePage, 'ticket-4');
  });

  it('shows an edit at once and sends the last one after the pause the model states', async () => {
    await draw();

    press('65');
    press('70');
    expect(shown()).toBe('70');
    await after(999);
    expect(change).not.toHaveBeenCalled();
    await after(1);

    expect(change).toHaveBeenCalledTimes(1);
    expect(change).toHaveBeenCalledWith(
      'submission-1', SESSION.emailAddress, [{ thingId: SITE, inputId: 'food-share', value: 70 }], 'ticket-5',
    );
    expect(read.mock.calls.at(-1)?.at(-1)).toBe('ticket-6');
  });

  it('reads the study once after a written edit, and says that figures are being worked out until it is answered', async () => {
    await draw();
    const readsOnOpening = read.mock.calls.length;
    let answer: (read: { findings: FindingsAnswer; ticket: string }) => void = () => {};
    read.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));

    press('65');
    await after(1000);
    expect(shown()).toBe('65');
    expect(screen.getByText(WORKING_OUT)).toBeInTheDocument();

    answer({ findings: answered(65), ticket: 'ticket-7' });
    await after(60_000);

    expect(screen.queryByText(WORKING_OUT)).not.toBeInTheDocument();
    expect(shown()).toBe('65');
    expect(read.mock.calls.length - readsOnOpening).toBe(1);
  });

  it('is sent the names of its inputs once, and says on every later read that it holds them', async () => {
    const names = { things: [], relationships: [] };
    read.mockResolvedValueOnce({ findings: { ...answered(60), names }, ticket: 'ticket-5' });
    await draw();
    read.mockResolvedValueOnce({ findings: answered(65), ticket: 'ticket-7' });

    press('65');
    await after(1000);
    press('70');
    await after(1000);

    const [first, ...later] = read.mock.calls;
    expect(first).toHaveLength(4);
    expect(later.length).toBeGreaterThan(1);
    expect(later.every((call) => call[4] === true)).toBe(true);
  });

  it('reads the log of changes only once a person opens it, and again after a written edit', async () => {
    const history = vi.mocked(intakeApi.studyHistory);
    history.mockResolvedValue({ more: false, steps: [], ticket: 'ticket-8' });
    await draw();
    expect(history).not.toHaveBeenCalled();

    press('Show details');
    await after(0);
    expect(history).toHaveBeenCalledWith('submission-1', SESSION.emailAddress, 'ticket-5');
    const readsOnOpening = history.mock.calls.length;

    press('65');
    await after(1000);
    expect(history.mock.calls.length).toBeGreaterThan(readsOnOpening);
  });

  it('names a Thing chosen in the log in the page language, where the model holds words for it', async () => {
    const CROP = 'bbbbbbbb-0000-0000-0000-000000000002';
    const wheat = {
      Id: CROP, Name: 'wheat', Properties: { wording: { typeInfo: 'vos.String', value: JSON.stringify({ en: 'Wheat', de: 'Weizen' }) } },
    } as unknown as VosThing;
    const findings = answered(60);
    read.mockResolvedValue({ findings: { ...findings, things: [...findings.things, wheat] }, ticket: 'ticket-5' });
    const chosen = {
      thingId: SITE, thingName: 'Willow Bend', inputId: 'grows', inputWording: null,
      before: { id: 'rye', name: 'rye' }, after: { id: CROP, name: 'wheat' },
    };
    vi.mocked(intakeApi.studyHistory).mockResolvedValue({
      more: false, steps: [{ at: '2027-05-01T10:00:00Z', changes: [chosen] }], ticket: 'ticket-8',
    });
    await i18n.changeLanguage('de');
    await draw();

    press(i18n.t('study.drawer.show'));
    await after(0);

    expect(screen.getByText('rye → Weizen')).toBeInTheDocument();
  });

  it('draws a section meant for the drawer as a tab before the log, and not on the page', async () => {
    const history = vi.mocked(intakeApi.studyHistory).mockClear();
    const specification = JSON.stringify({
      title: 'Village',
      sections: [{ title: 'Land use', widgets: [] }, { title: 'Checks', drawer: true, widgets: [] }],
      translations: { de: { Checks: 'Prüfungen' } },
    });
    read.mockResolvedValue({ findings: { ...answered(60), specification }, ticket: 'ticket-5' });
    await i18n.changeLanguage('de');
    await draw();
    expect(document.querySelectorAll('output')).toHaveLength(1);

    fireEvent.click(document.querySelector('aside button')!);
    await after(0);

    expect(screen.getAllByRole('tab')).toHaveLength(2);
    expect(screen.getAllByRole('tab')[0]).toHaveAccessibleName('Prüfungen');
    expect(screen.getByRole('tabpanel').querySelector('output')).toHaveTextContent('60');
    expect(history).not.toHaveBeenCalled();
  });

  it('opens the assumptions of the study from its title row, and reads them only then', async () => {
    const sources = vi.mocked(intakeApi.studySources);
    sources.mockResolvedValue({ groups: [], dataRequests: [], ticket: 'ticket-9' });
    await draw();
    expect(sources).not.toHaveBeenCalled();

    const opening = screen.getByRole('button', { name: 'Sources and credits' });
    expect(opening.parentElement).toContainElement(screen.getByRole('heading', { name: 'Village' }));
    fireEvent.click(opening);
    await after(0);

    expect(sources).toHaveBeenCalledWith('submission-1', SESSION.emailAddress, 'en', 'ticket-5');
    expect(screen.getByRole('dialog', { name: 'Sources and credits' })).toContainElement(screen.getByRole('table', { name: 'Assumptions' }));
    expect(screen.getByRole('region', { name: 'Software' })).toBeInTheDocument();
  });

  it('says why an edit was refused and shows what the model holds', async () => {
    change.mockRejectedValue(
      refusalIn({ code: 'changesRefused', values: { changes: [{ index: 0, error: 'Food can take at most 62 percent.' }] } }, 400),
    );
    await draw();

    press('65');
    await after(1000);

    expect(screen.getByText('Food can take at most 62 percent.')).toBeInTheDocument();
    expect(shown()).toBe('60');
    expect(read).toHaveBeenCalledTimes(1);
  });

  it('keeps the edit on the page and says so when the study could not be read again', async () => {
    await draw();
    read.mockRejectedValue(new Error('no answer'));

    press('65');
    await after(9000);

    expect(screen.getByText(NOT_READ_AGAIN)).toBeInTheDocument();
    expect(shown()).toBe('65');
  });

  it('sends an edit that still waits when the page is left', async () => {
    const { unmount } = await draw();

    press('65');
    unmount();
    await after(9000);

    expect(change).toHaveBeenCalledTimes(1);
    expect(read).toHaveBeenCalledTimes(1);
  });

  it('says what the service said when the page cannot be read', async () => {
    read.mockRejectedValue(new Error('This service cannot answer at the moment.'));
    await draw();

    expect(screen.getByRole('alert')).toHaveTextContent('This service cannot answer at the moment.');
  });
});
