import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { PAGE_ROLE_ID, type ResolveContext, type VosRelationship, type VosThing } from '@tendril-ui/tendril';
import { useEntranceChanges } from '../study/entranceChanges';
import { useZoneChanges } from '../study/zoneChanges';
import { useStudyEditing } from '../study/studyEditing';

const signedIn = { role: 'editor' };
vi.mock('../hooks/useAuthentication', () => ({ useAuthentication: () => signedIn }));
vi.mock('../hooks/useSse', () => ({
  useSse: () => ({ connection: 'live', on: () => () => {} }),
  useSubscription: () => {},
}));
vi.mock('../api/siteChangesApi', () => ({ siteChangesApi: { send: vi.fn(), changeEntrance: vi.fn(), changeZone: vi.fn(), askForPlaces: vi.fn() } }));
vi.mock('../components/dashboard/DashboardSections', () => ({ DashboardSections: HeatLimit }));

import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { refusalIn } from '../api/refusals';
import { siteChangesApi } from '../api/siteChangesApi';
import { useModelStore } from '../stores/modelStore';
import { OperationsPage } from './OperationsPage';

const SPECIFICATION = JSON.stringify({ title: 'Site data', compare: { label: 'site', archetype: 'kind' }, sections: [] });

const ENTRANCE = { latitude: 39.51, longitude: -8.41 };
const ZONE = { id: 'zone-1', remove: true };

function HeatLimit({ context }: { context: ResolveContext }) {
  const editing = useStudyEditing();
  const changeEntrance = useEntranceChanges();
  const changeZone = useZoneChanges();
  const site = context.scopeId;
  if (site === null) return <button disabled={editing === null}>No site</button>;
  const set = (value: number) => editing?.edit({ thingId: site, inputId: 'heat-limit', value });
  return (
    <>
      <output>{String(editing?.unsaved(site, 'heat-limit')?.value ?? context.index.byId.get(site)?.Properties?.hotFromCelsius)}</output>
      <p>{editing?.refusal(site, 'heat-limit')}</p>
      <button disabled={editing === null} onClick={() => set(34)}>34</button>
      <button disabled={editing === null} onClick={() => set(35)}>35</button>
      <button disabled={changeEntrance === null} onClick={() => void changeEntrance?.(ENTRANCE)}>Entrance</button>
      <button disabled={changeZone === null} onClick={() => void changeZone?.(ZONE)}>Zone</button>
    </>
  );
}

function modelHolds(
  hotFromCelsius: number,
  sites: string[] = ['site-1'],
  pause: Record<string, unknown> | null = { pauseMilliseconds: 1000 },
  layoutPage: string | null = null,
) {
  const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({ Id, Name, Properties });
  const relationship = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
    ({ Id: `${SubjectId}-${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });
  useModelStore.setState({
    things: [
      thing('is', 'is'),
      thing('binds', 'binds'),
      thing(PAGE_ROLE_ID, 'Page'),
      thing(LAND_INTAKE_ROLE.PublicPagePostPause, 'Pause role'),
      ...(pause ? [thing('pause', 'Pause', pause)] : []),
      thing(LAND_INTAKE_ROLE.SubmitterProLayoutPage, 'Layout page role'),
      thing('dashboard', 'Dashboard'),
      thing('kind', 'Site'),
      thing('page', 'Site data', { specification: SPECIFICATION }),
      ...sites.map((site) => thing(site, site, { hotFromCelsius })),
    ],
    relationships: [
      relationship(PAGE_ROLE_ID, 'binds', 'dashboard'),
      relationship(LAND_INTAKE_ROLE.PublicPagePostPause, 'binds', 'pause'),
      ...(layoutPage ? [relationship(LAND_INTAKE_ROLE.SubmitterProLayoutPage, 'binds', layoutPage)] : []),
      relationship('page', 'is', 'dashboard'),
      ...sites.map((site) => relationship(site, 'is', 'kind')),
    ],
    loaded: true,
  });
}

async function openThePage() {
  render(
    <MemoryRouter initialEntries={['/operations']}>
      <Routes>
        <Route path="/operations" element={<OperationsPage />} />
        <Route path="/operations/:dashboardKey" element={<OperationsPage />} />
      </Routes>
    </MemoryRouter>,
  );
  await after(0);
}

const after = (milliseconds: number) => act(() => vi.advanceTimersByTimeAsync(milliseconds));
const press = (name: string) => fireEvent.click(screen.getByRole('button', { name }));
const figure = () => document.querySelector('output');

describe('an input of a study on a console page', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.clearAllMocks();
    localStorage.clear();
    signedIn.role = 'editor';
    vi.mocked(siteChangesApi.send).mockResolvedValue();
    modelHolds(30);
  });
  afterEach(() => {
    cleanup();
    vi.useRealTimers();
  });

  it('is greyed for a viewer', async () => {
    signedIn.role = 'viewer';

    await openThePage();

    expect(screen.getByRole('button', { name: '35' })).toBeDisabled();
  });

  it('is greyed while no one site is chosen', async () => {
    modelHolds(30, ['site-1', 'site-2']);

    await openThePage();

    expect(screen.getByRole('button', { name: 'No site' })).toBeDisabled();
  });

  it('is greyed until the page holds the pause, and is then sent after it', async () => {
    modelHolds(30, ['site-1'], null);
    await openThePage();
    expect(screen.getByRole('button', { name: '35' })).toBeDisabled();

    act(() => modelHolds(30));
    press('35');
    await after(999);
    expect(siteChangesApi.send).not.toHaveBeenCalled();
    await after(1);

    expect(siteChangesApi.send).toHaveBeenCalledOnce();
  });

  it('is greyed where the model states no pause', async () => {
    modelHolds(30, ['site-1'], {});

    await openThePage();

    expect(screen.getByRole('button', { name: '35' })).toBeDisabled();
  });

  it('is sent once, with its last value, after the pause the model states', async () => {
    await openThePage();

    press('34');
    await after(500);
    press('35');
    await after(999);
    expect(siteChangesApi.send).not.toHaveBeenCalled();
    await after(1);

    expect(siteChangesApi.send).toHaveBeenCalledExactlyOnceWith('site-1', [{ thingId: 'site-1', inputId: 'heat-limit', value: 35 }]);
  });

  it('shows the value set until the model holds the change, and the model\'s value from then on', async () => {
    await openThePage();
    press('35');
    await after(1000);
    expect(figure()).toHaveTextContent('35');

    act(() => modelHolds(35));
    act(() => modelHolds(32));

    expect(figure()).toHaveTextContent('32');
  });

  it('goes back to the model\'s value and says why when the change is refused', async () => {
    vi.mocked(siteChangesApi.send).mockRejectedValue(refusalIn({
      code: 'changesRefused',
      values: { changes: [{ index: 0, code: 'changeOutOfRange', error: 'x', values: { least: 0, most: 40 } }] },
    }, 400));
    await openThePage();

    press('35');
    await after(1000);

    expect(figure()).toHaveTextContent('30');
    expect(screen.getByText('Choose a value from 0 to 40.')).toBeInTheDocument();
  });

  it('is sent to the site it was set on when another site is chosen before the pause is over', async () => {
    modelHolds(30, ['site-1', 'site-2']);
    await openThePage();
    press('site-1');
    press('35');

    press('site-2');
    await after(0);

    expect(siteChangesApi.send).toHaveBeenCalledExactlyOnceWith('site-1', [{ thingId: 'site-1', inputId: 'heat-limit', value: 35 }]);
    expect(figure()).toHaveTextContent('30');
  });
});

describe('the places of a study on a console page', () => {
  const ask = vi.mocked(siteChangesApi.askForPlaces);
  const layoutPageHolds = (hotFromCelsius: number, sites?: string[]) => modelHolds(hotFromCelsius, sites, undefined, 'page');

  beforeEach(() => {
    vi.useFakeTimers();
    vi.clearAllMocks();
    localStorage.clear();
    signedIn.role = 'editor';
    vi.mocked(siteChangesApi.send).mockResolvedValue();
    ask.mockResolvedValue();
    layoutPageHolds(30);
  });
  afterEach(() => {
    cleanup();
    vi.useRealTimers();
  });

  it('are asked for once as the Layout page opens, and not again when the model brings an answer', async () => {
    await openThePage();
    act(() => layoutPageHolds(31));
    await after(0);

    expect(ask).toHaveBeenCalledExactlyOnceWith('site-1');
  });

  it('are asked for again after a written edit', async () => {
    await openThePage();

    press('35');
    await after(1000);

    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('are asked for again after an entrance of the site is changed', async () => {
    vi.mocked(siteChangesApi.changeEntrance).mockResolvedValue({ number: 1, ...ENTRANCE });
    await openThePage();

    press('Entrance');
    await after(0);

    expect(siteChangesApi.changeEntrance).toHaveBeenCalledExactlyOnceWith('site-1', ENTRANCE);
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it('are asked for again after a zone of the site is changed', async () => {
    vi.mocked(siteChangesApi.changeZone).mockResolvedValue(null);
    await openThePage();

    press('Zone');
    await after(0);

    expect(siteChangesApi.changeZone).toHaveBeenCalledExactlyOnceWith('site-1', ZONE);
    expect(ask).toHaveBeenCalledTimes(2);
  });

  it.each(['Entrance', 'Zone'])('let a viewer change no %s', async (changed) => {
    signedIn.role = 'viewer';

    await openThePage();

    expect(screen.getByRole('button', { name: changed })).toBeDisabled();
  });

  it('are asked for on no other page', async () => {
    modelHolds(30);

    await openThePage();

    expect(ask).not.toHaveBeenCalled();
  });

  it('are not asked for by a viewer', async () => {
    signedIn.role = 'viewer';

    await openThePage();

    expect(ask).not.toHaveBeenCalled();
  });

  it('are asked for the site chosen, and for none while no site is', async () => {
    layoutPageHolds(30, ['site-1', 'site-2']);
    await openThePage();
    expect(ask).not.toHaveBeenCalled();

    press('site-2');
    await after(0);

    expect(ask).toHaveBeenCalledExactlyOnceWith('site-2');
  });

  it('are said to be out of date when they could not be asked for', async () => {
    ask.mockRejectedValue(refusalIn({ code: 'mayNotChange' }, 403));
    await openThePage();

    expect(screen.getByRole('alert')).toHaveTextContent('The places could not be worked out again, so they may be out of date.');
  });

  it('are shown as they were for a site no submission proposes, with nothing said', async () => {
    ask.mockRejectedValue(refusalIn({ code: 'siteNotSubmitted' }, 404));
    await openThePage();

    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
