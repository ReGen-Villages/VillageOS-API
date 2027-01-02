import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { cleanup, render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import type { ConnectionState } from '../types/connection';

const stream: { connection: ConnectionState } = { connection: 'live' };
const declaredSubscriptions: unknown[] = [];
const streamHandlers = new Map<string, ((data?: unknown) => void)[]>();
vi.mock('../hooks/useSse', () => ({
  useSse: () => ({
    connection: stream.connection,
    on: (event: string, handler: (data?: unknown) => void) => {
      streamHandlers.set(event, [...(streamHandlers.get(event) ?? []), handler]);
      return () => streamHandlers.set(event, (streamHandlers.get(event) ?? []).filter((held) => held !== handler));
    },
  }),
  useSubscription: (selector: unknown) => { declaredSubscriptions.push(selector); },
}));
vi.mock('../api/stateApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../api/stateApi')>()),
  stateApi: { getThingsInState: vi.fn() },
}));
const signedIn = { role: 'viewer' };
vi.mock('../hooks/useAuthentication', () => ({ useAuthentication: () => signedIn }));
vi.mock('../api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('../api/client')>();
  return { ...original, apiClient: Object.assign(original.apiClient, { post: vi.fn() }) };
});

import { apiClient } from '../api/client';
import { stateApi } from '../api/stateApi';
import { usePlatformPagesStore } from '../stores/platformPagesStore';
import { subscriptionForSpecification } from '../api/dashboardSubscription';
import type { DashboardSpecification } from '@tendril-ui/tendril';
import { useModelStore } from '../stores/modelStore';
import { PAGE_ROLE_ID } from '@tendril-ui/tendril';

const PAGE_ROLE_BINDS: VosRelationship = { Id: 'page-binds', Name: '', SubjectId: PAGE_ROLE_ID, PredicateId: 'binds', TargetId: 'arch-dash', Properties: {} };
import { useUiStore } from '../stores/uiStore';
import { OperationsPage } from './OperationsPage';
import { act } from '@testing-library/react';

const SPECIFICATION = {
  title: 'Ops',
  subtitle: 'test',
  compare: { label: 'site', archetype: 'arch-vil' },
  sections: [
    {
      title: 'Headline',
      layout: 'kpi-strip',
      widgets: [
        {
          type: 'kpi',
          title: 'Self-sufficiency rate',
          value: { kind: 'property', thing: '$scope', property: 'self_sufficiency_rate' },
          format: 'decimal1',
          unit: '%',
          target: 99,
        },
        {
          type: 'kpi',
          title: 'Water stored',
          value: { kind: 'related', via: [{ predicate: 'has' }], property: 'storedCubicMetres' },
        },
      ],
    },
    {
      title: 'Pipeline',
      layout: 'single',
      widgets: [
        {
          type: 'funnel',
          title: 'Reservoirs by stage',
          stages: [{ label: 'Overflowing', color: '#10b981', count: { kind: 'stateCount', state: 'overflowing' } }],
        },
      ],
    },
    {
      title: 'Scorecard',
      layout: 'single',
      widgets: [
        {
          type: 'leaderboard',
          title: 'Site scorecard',
          labelKey: 'name',
          entities: { kind: 'compareEntities', properties: ['self_sufficiency_rate'] },
          metrics: [
            { key: 'self_sufficiency_rate', label: 'Self-sufficiency', format: 'decimal1', direction: 'up-good', weight: 1, best: 100, worst: 90 },
          ],
        },
      ],
    },
  ],
};

function seedStore() {
  const t = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing => ({ Id, Name, Properties });
  const things: VosThing[] = [
    t('is', 'is'),
    t('binds', 'binds'),
    t(PAGE_ROLE_ID, 'Page'),
    t('arch-dash', 'Dashboard'),
    t('arch-vil', 'Village'),
    t('dash1', 'Operations Dashboard', { specification: JSON.stringify(SPECIFICATION) }),
    t('vil1', 'V-1', { self_sufficiency_rate: 98.9 }),
    t('vil2', 'V-2', { self_sufficiency_rate: 94.1 }),
  ];
  const r = (s: string, tg: string): VosRelationship => ({
    Id: `${s}-is-${tg}`,
    Name: `${s} is ${tg}`,
    SubjectId: s,
    PredicateId: 'is',
    TargetId: tg,
    Properties: {},
  });
  useModelStore.setState({
    things,
    relationships: [PAGE_ROLE_BINDS, r('dash1', 'arch-dash'), r('vil1', 'arch-vil'), r('vil2', 'arch-vil')],
    loaded: true,
  });
}

function ShownPath() {
  return <span data-testid="path">{useLocation().pathname}</span>;
}

function renderAt(path = '/operations') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/operations" element={<OperationsPage />} />
        <Route path="/operations/:dashboardKey" element={<OperationsPage />} />
      </Routes>
      <ShownPath />
    </MemoryRouter>,
  );
}

// The scorecard lists every site's rate as well, so a figure is read off the KPI itself.
async function expectTheKpiToRead(figure: string): Promise<void> {
  await waitFor(() =>
    expect(screen.getByRole('button', { name: 'Self-sufficiency rate — What this figure is made of' })).toHaveTextContent(figure));
}

beforeEach(() => localStorage.clear());

describe('OperationsPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    declaredSubscriptions.length = 0;
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({ StateName: 'overflowing', Count: 2 });
    stream.connection = 'live';
    seedStore();
  });

  it.each([
    ['connecting', 'Connecting…'],
    ['live', 'Live'],
    ['lost', 'Connection lost'],
  ] as const)('says the connection is %s in the words every page uses', async (connection, words) => {
    stream.connection = connection;
    renderAt();
    await expectTheKpiToRead('98.9');
    expect(screen.getByText(words)).toBeInTheDocument();
  });

  it('renders the model-resident dashboard title + sections', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');
    expect(screen.getByText('Ops')).toBeInTheDocument();
    expect(screen.getByText('Headline')).toBeInTheDocument();
    expect(screen.getByText('Reservoirs by stage')).toBeInTheDocument();
    expect(screen.getByText('Overflowing')).toBeInTheDocument();
  });

  it('offers a scope switcher for the compare archetype', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');
    expect(screen.getByText('All')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'V-1' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'V-2' })).toBeInTheDocument();
  });

  it('resolves a $scope KPI (averaged across sites for "All")', async () => {
    renderAt();
    fireEvent.click(await screen.findByRole('button', { name: 'All' }));
    expect(await screen.findByText('96.5')).toBeInTheDocument(); // (98.9 + 94.1) / 2
  });

  it('re-resolves the KPI when another site is selected', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');
    fireEvent.click(screen.getByRole('button', { name: 'V-2' }));
    await expectTheKpiToRead('94.1');
  });

  it('resolves a stateCount funnel bar from the number the state endpoint gave', async () => {
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    expect(stateApi.getThingsInState).toHaveBeenCalledWith('overflowing', expect.objectContaining({ countOnly: true }));
  });

  it('ranks sites in the leaderboard with the winner marked', async () => {
    renderAt();
    expect(await screen.findByText('🏆')).toBeInTheDocument();
    expect(screen.getAllByText('V-1').length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText('V-2').length).toBeGreaterThanOrEqual(1);
  });

  it('shows guidance when the model has no Dashboard config', () => {
    useModelStore.setState({ things: [], relationships: [], loaded: true });
    renderAt();
    expect(screen.getByText('No dashboard configured')).toBeInTheDocument();
  });

  // The store this page reads holds nothing but what its own specification asks for — every figure above is
  // resolved from that set. What makes the set arrive is the page saying so.
  it('declares the subscription its specification describes for the site it opens on', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');

    expect(declaredSubscriptions).toContainEqual(subscriptionForSpecification(SPECIFICATION as DashboardSpecification, 'vil1'));
  });

  it('asks for one entity on a figure that walks from it while All is showing, and draws it once one is chosen', async () => {
    renderAt();
    const askingForOne = 'Shown for one choice of “site” at a time: choose one above.';
    fireEvent.click(await screen.findByRole('button', { name: 'All' }));
    expect(await screen.findByText(askingForOne)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'V-1' }));

    await waitFor(() => expect(screen.queryByText(askingForOne)).toBeNull());
    expect(screen.getByText('Water stored')).toBeInTheDocument();
  });

  // A model made from one site submission holds one site, and All of one is that one.
  it('opens on the only entity a compared archetype has, and offers no All', async () => {
    useModelStore.setState({
      relationships: useModelStore.getState().relationships.filter((relationship) => relationship.SubjectId !== 'vil2'),
    });

    renderAt();

    expect(await screen.findByRole('button', { name: 'V-1' })).toBeInTheDocument();
    expect(screen.queryByText('All')).toBeNull();
    expect(screen.queryByText(/choose one above/)).toBeNull();
    await waitFor(() =>
      expect(declaredSubscriptions).toContainEqual(subscriptionForSpecification(SPECIFICATION as DashboardSpecification, 'vil1')));
  });

  it('asks for no choice where the compared archetype has no entity to choose', async () => {
    useModelStore.setState({
      relationships: useModelStore.getState().relationships.filter((relationship) => !['vil1', 'vil2'].includes(relationship.SubjectId)),
    });

    renderAt();

    expect(await screen.findByText('Water stored')).toBeInTheDocument();
    expect(screen.queryByText(/choose one above/)).toBeNull();
  });

  it('names the selected entity in what it declares', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');

    fireEvent.click(screen.getByRole('button', { name: 'V-2' }));
    await expectTheKpiToRead('94.1');

    expect(declaredSubscriptions).toContainEqual(subscriptionForSpecification(SPECIFICATION as DashboardSpecification, 'vil2'));
  });
});

describe('a page holding a widget that needs one site (Bug 10209)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({ StateName: 'overflowing', Count: 2 });
    stream.connection = 'live';
    seedStore();
  });

  it('opens on the first site, and All stays', async () => {
    renderAt();

    await expectTheKpiToRead('98.9');
    expect(screen.getByRole('button', { name: 'All' })).toBeInTheDocument();
    expect(screen.queryByText(/choose one above/)).toBeNull();
  });

  it('opens on the site last chosen on that page', async () => {
    const first = renderAt();
    fireEvent.click(await screen.findByRole('button', { name: 'V-2' }));
    await expectTheKpiToRead('94.1');
    first.unmount();

    renderAt();

    await expectTheKpiToRead('94.1');
  });

  it('opens on All where no widget needs one site', async () => {
    const withoutOneSiteWidgets = {
      ...SPECIFICATION,
      sections: SPECIFICATION.sections.map((section) => ({ ...section, widgets: section.widgets.filter((widget) => widget.title !== 'Water stored') })),
    };
    useModelStore.setState((s) => ({
      things: s.things.map((thing) =>
        thing.Id === 'dash1' ? { ...thing, Properties: { specification: JSON.stringify(withoutOneSiteWidgets) } } : thing),
    }));

    renderAt();

    expect(await screen.findByText('96.5')).toBeInTheDocument();
  });
});

describe('a page whose widgets change the model', () => {
  const CHANGING = {
    title: 'Villages',
    compare: { label: 'Village', archetype: 'arch-vil', shownAs: 'list' },
    sections: [{
      title: 'Names',
      widgets: [
        {
          type: 'action',
          title: 'Villages',
          rows: { kind: 'thingList', archetype: 'arch-vil' },
          writes: { repeatable: true, choices: [{ label: 'Close', changes: { sets: [{ property: '{arch-vil}.open', type: 'vos.Boolean', value: false }] } }] },
        },
        {
          type: 'form',
          title: 'Another village',
          fields: [{ key: 'name', label: 'Name of the village' }],
          submit: 'Add a village',
          writes: { adds: { archetype: 'arch-vil', nameFrom: 'name', fields: {} } },
        },
      ],
    }],
  };

  beforeEach(() => {
    vi.clearAllMocks();
    seedStore();
    useModelStore.setState((s) => ({
      things: s.things.map((thing) =>
        thing.Id === 'dash1' ? { ...thing, Properties: { specification: JSON.stringify(CHANGING) } } : thing),
    }));
  });

  afterEach(() => { signedIn.role = 'viewer'; });

  const rowsNamed = (name: string) => screen.findAllByText(name, { selector: 'span' });

  it('shows a viewer the rows, and nothing to press or to fill in', async () => {
    renderAt();

    expect(await rowsNamed('V-1')).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'Close' })).toBeNull();
    expect(screen.queryByLabelText('Name of the village')).toBeNull();
  });

  it('offers an editor the press and the form', async () => {
    signedIn.role = 'editor';
    renderAt();

    expect(await screen.findAllByRole('button', { name: 'Close' })).toHaveLength(2);
    expect(screen.getByLabelText('Name of the village')).toBeInTheDocument();
  });

  it('offers the entities as a list, All first, and shows the one chosen', async () => {
    renderAt();
    const list = await screen.findByRole('combobox', { name: 'Village' });
    expect([...list.querySelectorAll('option')].map((option) => option.textContent)).toEqual(['All', 'V-1', 'V-2']);

    fireEvent.change(list, { target: { value: 'vil2' } });

    await waitFor(() =>
      expect(declaredSubscriptions).toContainEqual(subscriptionForSpecification(CHANGING as DashboardSpecification, 'vil2')));
    expect(screen.queryByRole('button', { name: 'V-2' })).toBeNull();
  });

  it('names and orders the entities of the list by their words where the model words them', async () => {
    const worded: Record<string, string> = { vil1: 'Willow Bend', vil2: 'Ash Hill' };
    useModelStore.setState((s) => ({
      things: s.things.map((thing) =>
        thing.Id in worded ? { ...thing, Properties: { ...thing.Properties, wording: JSON.stringify({ en: worded[thing.Id] }) } } : thing),
    }));
    renderAt();
    const list = await screen.findByRole('combobox', { name: 'Village' });
    expect([...list.querySelectorAll('option')].map((option) => option.textContent)).toEqual(['All', 'Ash Hill', 'Willow Bend']);
  });
});

describe('OperationsPage addressing', () => {
  const ROSTER_SPECIFICATION = { title: 'Roster', sections: [{ title: 'Rows', widgets: [] }] };

  beforeEach(() => {
    vi.clearAllMocks();
    seedStore();
    useModelStore.setState((s) => ({
      things: [...s.things, { Id: 'dash2', Name: 'Roster', Properties: { specification: JSON.stringify(ROSTER_SPECIFICATION) } }],
      relationships: [
        ...s.relationships,
        { Id: 'dash2-is', Name: 'dash2 is arch-dash', SubjectId: 'dash2', PredicateId: 'is', TargetId: 'arch-dash', Properties: {} },
      ],
    }));
  });

  it('renders the dashboard its address names, not the first one', () => {
    renderAt('/operations/roster');

    expect(screen.getByText('Roster')).toBeInTheDocument();
    expect(screen.queryByText('Ops')).toBeNull();
  });

  it('settles the bare operations address on the first dashboard', async () => {
    renderAt();
    await expectTheKpiToRead('98.9');

    expect(screen.getByTestId('path').textContent).toBe('/operations/operations-dashboard');
    expect(screen.getByText('Ops')).toBeInTheDocument();
  });

  it('settles an address naming no known dashboard on the first one', async () => {
    renderAt('/operations/a-dashboard-since-renamed');
    await expectTheKpiToRead('98.9');

    expect(screen.getByTestId('path').textContent).toBe('/operations/operations-dashboard');
    expect(screen.getByText('Ops')).toBeInTheDocument();
  });
});

describe('OperationsPage section widths', () => {
  const WIDTH_SPECIFICATION = {
    title: 'Widths',
    sections: [
      {
        title: 'Full width',
        layout: 'single',
        widgets: [{ type: 'kpi', title: 'One', value: { kind: 'const', value: 1 } }],
      },
      {
        title: 'Two columns',
        layout: 'split',
        widths: [2, 1],
        widgets: [
          { type: 'kpi', title: 'Left', value: { kind: 'const', value: 1 } },
          { type: 'kpi', title: 'Right', value: { kind: 'const', value: 2 } },
        ],
      },
    ],
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.stubGlobal('matchMedia', (media: string) => ({
      matches: true,
      media,
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
    useModelStore.setState({
      things: [
        { Id: 'is', Name: 'is', Properties: {} },
        { Id: 'binds', Name: 'binds', Properties: {} },
        { Id: PAGE_ROLE_ID, Name: 'Page', Properties: {} },
        { Id: 'arch-dash', Name: 'Dashboard', Properties: {} },
        { Id: 'dash1', Name: 'Widths', Properties: { specification: JSON.stringify(WIDTH_SPECIFICATION) } },
      ],
      relationships: [
        PAGE_ROLE_BINDS,
        { Id: 'dash1-is', Name: 'dash1 is arch-dash', SubjectId: 'dash1', PredicateId: 'is', TargetId: 'arch-dash', Properties: {} },
      ],
      loaded: true,
    });
  });

  afterEach(() => vi.unstubAllGlobals());

  async function sectionGrids() {
    const { container } = renderAt('/operations/widths');
    await screen.findByText('2');
    return Array.from(container.querySelectorAll<HTMLElement>('section > div.grid'));
  }

  it('holds a full-width section to the width it was given', async () => {
    expect((await sectionGrids())[0].style.gridTemplateColumns).toBe('minmax(0, 1fr)');
  });

  it('holds each column of a two-column section to the width it was given', async () => {
    expect((await sectionGrids())[1].style.gridTemplateColumns).toBe('minmax(0, 2fr) minmax(0, 1fr)');
  });

  it('stops a card growing past its column, whatever it holds', async () => {
    for (const grid of await sectionGrids()) {
      for (const card of Array.from(grid.children)) {
        expect(card.className).toContain('min-w-0');
      }
    }
  });
});

// A specification is model data and can be authored wrong. Every one of these draws something a
// reader can act on, rather than an empty page that looks like a model with nothing in it.
describe('OperationsPage on a specification authored wrong', () => {
  function publish(name: string, specification: string) {
    useModelStore.setState((s) => ({
      things: [...s.things, { Id: name, Name: name, Properties: { specification } }],
      relationships: [
        ...s.relationships,
        { Id: `${name}-is`, Name: `${name} is arch-dash`, SubjectId: name, PredicateId: 'is', TargetId: 'arch-dash', Properties: {} },
      ],
    }));
  }

  beforeEach(() => {
    vi.clearAllMocks();
    seedStore();
  });

  it('names the dashboard whose specification it could not read', () => {
    publish('Unreadable', '{ "title": "Half a specification"');

    renderAt('/operations/unreadable');

    expect(screen.getByText('Unreadable could not be read')).toBeInTheDocument();
  });

  it('tells a specification it could not read apart from a model publishing no dashboard', () => {
    publish('Unreadable', 'not a specification at all');

    renderAt('/operations/unreadable');

    expect(screen.queryByText('No dashboard configured')).toBeNull();
  });

  it('says an authored view holding no sections is empty', () => {
    publish('Empty', JSON.stringify({ title: 'Nothing yet', sections: [] }));

    renderAt('/operations/empty');

    expect(screen.getByText('Nothing yet')).toBeInTheDocument();
    expect(screen.getByText(/lists no sections/)).toBeInTheDocument();
  });

  it('draws the widgets it knows and names the one kind it does not', async () => {
    publish('Mixed', JSON.stringify({
      title: 'Mixed',
      sections: [{
        title: 'Both',
        layout: 'single',
        widgets: [
          { type: 'kpi', title: 'A figure the client draws', value: { kind: 'const', value: 7 } },
          { type: 'sankey', title: 'A kind it does not' },
        ],
      }],
    }));

    renderAt('/operations/mixed');

    expect(await screen.findByText('7')).toBeInTheDocument();
    expect(screen.getByText('A figure the client draws')).toBeInTheDocument();
    expect(screen.getByText(/sankey/)).toBeInTheDocument();
  });
});

// Property changes are the most frequent live event, so resolving every widget again on each one would ask
// the platform many times a second.
describe('what a live event makes the page ask again', () => {
  const stateReads = () => vi.mocked(stateApi.getThingsInState).mock.calls.length;

  function arrived(event: string, times: number, data: unknown = {}): void {
    for (let count = 0; count < times; count += 1) streamHandlers.get(event)?.forEach((handler) => handler(data));
  }

  /** Moves the states counter, as the model-data hook does on StatesChanged. */
  function statesMoved(states: string[]): void {
    useUiStore.getState().statesMoved(states);
    arrived('StatesChanged', 1, { entityId: 'p1', currentStates: states });
  }

  async function pastTheDebounce(): Promise<void> {
    await act(async () => { await vi.advanceTimersByTimeAsync(1000); });
  }

  beforeEach(() => {
    vi.clearAllMocks();
    streamHandlers.clear();
    useUiStore.setState({ stateVersions: {} });
    vi.mocked(stateApi.getThingsInState).mockResolvedValue({ StateName: 'overflowing', Count: 2 });
    seedStore();
    vi.useFakeTimers({ shouldAdvanceTime: true });
  });

  afterEach(() => { vi.useRealTimers(); });

  function withCadence(): void {
    useModelStore.setState((s) => ({
      things: s.things.map((thing) =>
        thing.Id === 'dash1' ? { ...thing, Properties: { specification: JSON.stringify({ ...SPECIFICATION, refreshSeconds: 15 }) } } : thing),
    }));
  }

  it('re-reads a figure from the model on a burst of property changes, and asks the platform nothing', async () => {
    withCadence();
    renderAt();
    await expectTheKpiToRead('98.9');
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => {
      arrived('PropertyChanged', 200);
      useModelStore.getState().applyBatch({ thingPropertyUpdates: [{ id: 'vil1', path: 'self_sufficiency_rate', value: 99.9 }] });
    });
    await pastTheDebounce();

    await expectTheKpiToRead('99.9');
    expect(stateReads()).toBe(before);
  });

  it('asks the platform once more when a state it counts moves', async () => {
    withCadence();
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => { statesMoved(['overflowing']); });
    await pastTheDebounce();

    expect(stateReads()).toBe(before + 1);
  });

  it('asks the platform nothing when a state it does not read moves', async () => {
    withCadence();
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => { statesMoved(['filling']); });
    await pastTheDebounce();

    expect(stateReads()).toBe(before);
  });

  it('asks the platform again on the cadence the specification states', async () => {
    withCadence();
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => { await vi.advanceTimersByTimeAsync(15_000); });

    expect(stateReads()).toBe(before + 1);
  });

  // The event that takes a Thing out of a state names the states it still holds and never the one it
  // left, so a page stating no refresh rate keeps the live event as what its figures refresh on.
  it('keeps the live event as the beat on a page stating no cadence', async () => {
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => { arrived('PropertyChanged', 200); });
    await pastTheDebounce();

    expect(stateReads()).toBe(before + 1);
  });

  it('asks every platform-answered figure again when the model is replaced', async () => {
    withCadence();
    renderAt();
    expect(await screen.findByText('2')).toBeInTheDocument();
    const before = stateReads();

    await act(async () => { arrived('ModelChanged', 1); });
    await pastTheDebounce();

    expect(stateReads()).toBe(before + 1);
  });
});

// A page the platform declares is drawn exactly as a model's own: one address, the same renderer,
// and its bindings and presses on the platform route the specification names.
describe('a page the platform declares', () => {
  const ACCOUNTS: DashboardSpecification = {
    title: 'Accounts',
    sections: [
      {
        widgets: [
          {
            type: 'table',
            title: 'Every account',
            columns: [{ key: 'name', label: 'Account' }],
            rows: { kind: 'service', endpoint: '/api/auth/administration', body: { view: 'accounts' } },
          },
          {
            type: 'action',
            title: 'Model access',
            rows: { kind: 'service', endpoint: '/api/auth/administration', body: { view: 'accounts' } },
            writes: { via: '/api/auth/administration', repeatable: true, choices: [{ label: 'Grant', act: 'grant' }] },
          },
        ],
      },
    ],
  };

  const postsAsking = (view: string) =>
    vi.mocked(apiClient.post).mock.calls.filter(([, body]) => (body as { view: string }).view === view).length;

  beforeEach(() => {
    vi.clearAllMocks();
    seedStore();
    usePlatformPagesStore.setState({ pages: [{ id: 'declared:accounts', name: 'Accounts', routeKey: 'accounts', specification: ACCOUNTS }] });
    vi.mocked(apiClient.post).mockImplementation(async (_path, body) =>
      (body as { view: string }).view === 'accounts' ? [{ id: 'u1', name: 'ada' }] : { said: 'ada may now enter Site A' });
  });

  afterEach(() => {
    cleanup();
    usePlatformPagesStore.setState({ pages: [], loadedFor: null });
  });

  it('is drawn at its own address from the rows the platform answers', async () => {
    renderAt('/operations/accounts');

    expect(screen.getByText('Accounts')).toBeInTheDocument();
    expect(await screen.findAllByText('ada')).not.toHaveLength(0);
    expect(vi.mocked(apiClient.post)).toHaveBeenCalledWith('/api/auth/administration', { view: 'accounts' });
  });

  it('reads the page again once a press was taken, so the table shows what the press changed', async () => {
    renderAt('/operations/accounts');
    await screen.findAllByText('ada');
    const before = postsAsking('accounts');

    fireEvent.click(await screen.findByRole('button', { name: 'Grant' }));
    expect(await screen.findByText('ada may now enter Site A')).toBeInTheDocument();

    await waitFor(() => expect(postsAsking('accounts')).toBeGreaterThan(before));
  });
});
