import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, render, screen, waitFor } from '@testing-library/react';
import { ModelPage } from './ModelPage';

// The viewer needs WebGL and a worker, which jsdom lacks, so it is stubbed and its pick callback kept for tests.
let capturedOnPick: ((id: string | null) => void) | null = null;
let capturedVisibility: SceneVisibility = { kind: 'everything' };
vi.mock('../components/model/BimFragmentsViewer', () => ({
  BimFragmentsViewer: ({
    bimFragmentsBytes,
    mapping,
    onPick,
    visibility,
  }: {
    bimFragmentsBytes: ArrayBuffer;
    mapping: Record<string, string>;
    onPick: (id: string | null) => void;
    visibility: SceneVisibility;
  }) => {
    capturedOnPick = onPick;
    capturedVisibility = visibility;
    return (
      <div
        data-testid="fragments-viewer-stub"
        data-bytesize={bimFragmentsBytes.byteLength}
        data-mapping-size={Object.keys(mapping).length}
        data-visibility={visibility.kind}
      />
    );
  },
}));

// Tested on its own; here only what ModelPage hands the same panel GraphPage uses.
let capturedOnDeleteProperty: ((thingId: string, propertyName: string) => Promise<void>) | null = null;
vi.mock('../components/panels/NodeDetailPanel', () => ({
  NodeDetailPanel: ({
    thing,
    onClose,
    onDeleteProperty,
  }: {
    thing: { Id: string; Name?: string; Properties?: Record<string, unknown> };
    onClose: () => void;
    onDeleteProperty: (thingId: string, propertyName: string) => Promise<void>;
  }) => {
    capturedOnDeleteProperty = onDeleteProperty;
    return (
      <aside
        data-testid="node-detail-panel"
        data-thing-id={thing.Id}
        data-thing-name={thing.Name}
        data-property-names={Object.keys(thing.Properties ?? {}).join(',')}
      >
        <button data-testid="close-panel" onClick={onClose}>x</button>
      </aside>
    );
  },
}));

// Only its children matter here, so it draws them and nothing else.
vi.mock('../components/panels/ResizablePanel', () => ({
  ResizablePanel: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

// MapView drives maplibre-gl, which needs WebGL. Stub it and report what the page handed it.
vi.mock('../components/map/MapView', () => ({
  MapView: ({
    latitude,
    longitude,
    sources,
  }: {
    latitude: number;
    longitude: number;
    sources: { name: string }[];
  }) => (
    <div
      data-testid="map-view-stub"
      data-latitude={latitude}
      data-longitude={longitude}
      data-sources={sources.map((s) => s.name).join(',')}
    />
  ),
}));

vi.mock('../api/client', () => ({
  apiClient: { getBytes: vi.fn(), get: vi.fn() },
}));

vi.mock('../api/thingApi', () => ({
  thingApi: { get: vi.fn(), deleteProperty: vi.fn(), getAll: vi.fn(), getBoundBy: vi.fn() },
}));

vi.mock('../api/relationshipApi', () => ({
  relationshipApi: { getAll: vi.fn(), deleteProperty: vi.fn() },
}));

let mockModelId: string | null = 'model-1';
vi.mock('../hooks/useAuthentication', () => ({
  useAuthentication: () => ({ modelId: mockModelId }),
}));

import { apiClient } from '../api/client';
import { thingApi } from '../api/thingApi';
import { relationshipApi } from '../api/relationshipApi';
import { useUiStore } from '../stores/uiStore';
import { useModelStore } from '../stores/modelStore';
import type { VosThing } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import type { SceneVisibility } from '../components/model/sceneVisibility';
const mockGetBytes = vi.mocked(apiClient.getBytes);
const mockGet = vi.mocked(thingApi.get);

function seedThings(things: VosThing[]) {
  useModelStore.setState({ things, relationships: [] });
}

function seedModel(things: VosThing[], relationships: import('@tendril-ui/tendril').VosRelationship[]) {
  useModelStore.setState({ things, relationships });
}

describe('ModelPage', () => {
  beforeEach(() => {
    mockGetBytes.mockReset();
    mockGet.mockReset();
    mockModelId = 'model-1';
    capturedOnPick = null;
    capturedVisibility = { kind: 'everything' };
    capturedOnDeleteProperty = null;
    vi.mocked(thingApi.deleteProperty).mockReset();
    vi.mocked(thingApi.getAll).mockReset();
    vi.mocked(thingApi.getBoundBy).mockReset();
    vi.mocked(relationshipApi.getAll).mockReset();
    // So one test's selection cannot hide a fault in the next.
    useUiStore.setState({ selectedNodeId: null, selectedEdgeId: null, hiddenTypeIds: new Set() });
    // ModelPage reads things from the model store, which the app-shell-level useModelData hook
    // populates. Tests seed it directly because they don't mount the AuthenticatedApp shell.
    seedThings([]);
  });

  it('renders the Model heading', async () => {
    mockGetBytes.mockResolvedValue(null);
    render(<ModelPage />);
    expect(await screen.findByRole('heading', { name: /model/i })).toBeInTheDocument();
  });

  it('shows loading state while fetching', () => {
    mockGetBytes.mockImplementation(() => new Promise(() => {}));
    render(<ModelPage />);
    expect(screen.getByTestId('model-viewer-loading')).toBeInTheDocument();
  });

  it('shows empty placeholder when Mycelium returns 404', async () => {
    mockGetBytes.mockResolvedValue(null);
    render(<ModelPage />);
    await waitFor(() => {
      expect(screen.getByTestId('model-viewer-placeholder')).toBeInTheDocument();
    });
  });

  it('mounts BimFragmentsViewer with bytes + mapping derived from the model store', async () => {
    const bytes = new Uint8Array([0xDE, 0xAD, 0xBE, 0xEF]).buffer;
    mockGetBytes.mockResolvedValue(bytes);
    seedThings([
      { Id: 'vos-guid-1', Name: 'T', Properties: { ifcGlobalId: '2UMzzDFwXBAe1ciOx9dLWU' } },
    ]);
    render(<ModelPage />);
    await waitFor(() => {
      expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument();
    });
    const stub = screen.getByTestId('fragments-viewer-stub');
    expect(stub.getAttribute('data-bytesize')).toBe('4');
    expect(stub.getAttribute('data-mapping-size')).toBe('1');
  });

  it('shows error placeholder when fetch throws', async () => {
    mockGetBytes.mockRejectedValue(new Error('network down'));
    render(<ModelPage />);
    await waitFor(() => {
      expect(screen.getByTestId('model-viewer-error')).toBeInTheDocument();
    });
    expect(screen.getByText(/network down/i)).toBeInTheDocument();
  });

  it('re-fetches the .frag when the JWT-scoped model changes', async () => {
    mockGetBytes.mockResolvedValue(null);
    const { rerender } = render(<ModelPage />);
    await waitFor(() => expect(mockGetBytes).toHaveBeenCalledTimes(1));

    mockModelId = 'model-2';
    rerender(<ModelPage />);
    await waitFor(() => expect(mockGetBytes).toHaveBeenCalledTimes(2));
  });

  it('mounts NodeDetailPanel (not a duplicate panel) when viewer picks an element', async () => {
    const bytes = new Uint8Array([0x01]).buffer;
    mockGetBytes.mockResolvedValue(bytes);
    seedThings([
      { Id: 'vos-guid-1', Name: 'LivingRoom_101', Properties: { ifcGlobalId: 'ifc1' } },
    ]);
    mockGet.mockResolvedValue({
      Id: 'vos-guid-1',
      Name: 'LivingRoom_101',
      Properties: { ifcGlobalId: 'ifc1', wall_color: 'white' },
    });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());
    expect(screen.queryByTestId('node-detail-panel')).toBeNull();

    await act(async () => capturedOnPick!('vos-guid-1'));
    const panel = await screen.findByTestId('node-detail-panel');
    expect(panel.getAttribute('data-thing-id')).toBe('vos-guid-1');
    expect(panel.getAttribute('data-thing-name')).toBe('LivingRoom_101');
    expect(mockGet).toHaveBeenCalledWith('vos-guid-1');
  });

  it('hides the detail panel when pick misses geometry', async () => {
    const bytes = new Uint8Array([0x01]).buffer;
    mockGetBytes.mockResolvedValue(bytes);
    seedThings([{ Id: 'vos-guid-1', Name: 'T', Properties: {} }]);
    mockGet.mockResolvedValue({ Id: 'vos-guid-1', Name: 'T', Properties: {} });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());

    await act(async () => capturedOnPick!('vos-guid-1'));
    expect(await screen.findByTestId('node-detail-panel')).toBeInTheDocument();

    await act(async () => capturedOnPick!(null));
    await waitFor(() => expect(screen.queryByTestId('node-detail-panel')).toBeNull());
  });

  it('hides the detail panel when close button is clicked', async () => {
    const bytes = new Uint8Array([0x01]).buffer;
    mockGetBytes.mockResolvedValue(bytes);
    seedThings([{ Id: 'vos-guid-1', Name: 'T', Properties: {} }]);
    mockGet.mockResolvedValue({ Id: 'vos-guid-1', Name: 'T', Properties: {} });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());

    await act(async () => capturedOnPick!('vos-guid-1'));
    const closeBtn = await screen.findByTestId('close-panel');
    await act(async () => closeBtn.click());
    await waitFor(() => expect(screen.queryByTestId('node-detail-panel')).toBeNull());
  });

  const wallWithRating: VosThing = { Id: 'vos-guid-1', Name: 'Wall_101', Properties: { ifcGlobalId: 'ifc1', fireRating: 'EI60' } };
  const wallWithoutRating: VosThing = { Id: 'vos-guid-1', Name: 'Wall_101', Properties: { ifcGlobalId: 'ifc1' } };

  async function openThePanelOn(wall: VosThing) {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedThings([wall]);
    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());
    await act(async () => capturedOnPick!(wall.Id));
    return screen.findByTestId('node-detail-panel');
  }

  it('sends only the delete when a property is deleted from the panel', async () => {
    mockGet.mockResolvedValue(wallWithRating);
    vi.mocked(thingApi.deleteProperty).mockResolvedValue({ message: 'deleted' });
    vi.mocked(thingApi.getAll).mockResolvedValue([wallWithoutRating]);
    vi.mocked(relationshipApi.getAll).mockResolvedValue([]);
    await openThePanelOn(wallWithRating);

    await act(async () => capturedOnDeleteProperty!('vos-guid-1', 'fireRating'));

    expect(thingApi.deleteProperty).toHaveBeenCalledExactlyOnceWith('vos-guid-1', 'fireRating');
    expect(thingApi.getBoundBy).not.toHaveBeenCalled();
    expect(thingApi.getAll).not.toHaveBeenCalled();
    expect(relationshipApi.getAll).not.toHaveBeenCalled();
    expect(mockGet).toHaveBeenCalledTimes(1);
  });

  it('drops a deleted property from the panel once its retraction arrives on the stream', async () => {
    let held = wallWithRating;
    mockGet.mockImplementation(async () => held);
    vi.mocked(thingApi.deleteProperty).mockImplementation(async () => {
      held = wallWithoutRating;
      return { message: 'deleted' };
    });
    vi.mocked(thingApi.getAll).mockImplementation(async () => [held]);
    vi.mocked(relationshipApi.getAll).mockResolvedValue([]);
    const panel = await openThePanelOn(wallWithRating);
    await waitFor(() => expect(panel.getAttribute('data-property-names')).toBe('ifcGlobalId,fireRating'));

    await act(async () => capturedOnDeleteProperty!('vos-guid-1', 'fireRating'));
    // useModelData's flush hands the stream's PropertyDeleted to the store this way.
    act(() => useModelStore.getState().applyBatch({ thingPropertyRemovals: [{ id: 'vos-guid-1', path: 'fireRating' }] }));

    await waitFor(() => expect(screen.getByTestId('node-detail-panel').getAttribute('data-property-names')).toBe('ifcGlobalId'));
  });

  // A partial hide covers the same three cases as applyTypeFilter on the Graph page: a hidden type's
  // instances, the hidden type Things, and untyped Things when the no-type group is hidden. Two type
  // Things, each with its own geometry as IfcWallType has, an instance of each, and one untyped Thing.
  function seedTwoTypeModel() {
    const isPredicate: VosThing = { Id: 'pred-is', Name: 'is', Properties: {} };
    const wallType: VosThing = {
      Id: 'type-wall',
      Name: 'Basic Wall:Generic-200mm',
      Properties: { ifcGlobalId: 'ifc-wall-type-guid' },
    };
    const doorType: VosThing = {
      Id: 'type-door',
      Name: 'Door:Single-Flush',
      Properties: { ifcGlobalId: 'ifc-door-type-guid' },
    };
    const wall: VosThing = {
      Id: 'inst-wall',
      Name: 'Wall_101',
      Properties: { ifcGlobalId: 'ifc-wall-guid' },
    };
    const door: VosThing = {
      Id: 'inst-door',
      Name: 'Door_202',
      Properties: { ifcGlobalId: 'ifc-door-guid' },
    };
    const untyped: VosThing = {
      Id: 'port-1',
      Name: 'Port_962966_1',
      Properties: { ifcGlobalId: 'ifc-untyped-guid' },
    };
    seedModel(
      [isPredicate, wallType, doorType, wall, door, untyped],
      [
        { Id: 'rel-1', Name: '', SubjectId: 'inst-wall', PredicateId: 'pred-is', TargetId: 'type-wall', Properties: {} },
        { Id: 'rel-2', Name: '', SubjectId: 'inst-door', PredicateId: 'pred-is', TargetId: 'type-door', Properties: {} },
      ],
    );
  }

  it('shows everything when no type is hidden', async () => {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedTwoTypeModel();

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());

    expect(capturedVisibility).toEqual({ kind: 'everything' });
  });

  it('hides instances, type-Things AND untyped Things of a partly hidden model', async () => {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedTwoTypeModel();

    const { NO_TYPE_ID } = await import('../utils/typeFilter');
    useUiStore.setState({ hiddenTypeIds: new Set(['type-wall', NO_TYPE_ID]) });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());

    expect(capturedVisibility.kind).toBe('everythingExcept');
    const guids = capturedVisibility.kind === 'everythingExcept'
      ? [...capturedVisibility.hiddenIfcGuids].sort()
      : [];
    // The door type Thing sits in the no-type bucket (nothing `is`-relates it
    // away), so hiding that bucket hides it too — its instance stays visible.
    expect(guids).toEqual([
      'ifc-door-type-guid',
      'ifc-untyped-guid',
      'ifc-wall-guid',
      'ifc-wall-type-guid',
    ]);
  });

  // A list of identifiers hides only geometry the model has a Thing for, and a .frag file holds far more, so
  // hiding every type has to say show nothing outright.
  it('shows nothing when every type is hidden, rather than listing guids to hide', async () => {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedTwoTypeModel();

    const { NO_TYPE_ID } = await import('../utils/typeFilter');
    useUiStore.setState({ hiddenTypeIds: new Set(['type-wall', 'type-door', NO_TYPE_ID]) });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());

    expect(capturedVisibility).toEqual({ kind: 'nothing' });
  });

  it('drives selection through useUiStore so it stays in sync with the GraphPage', async () => {
    const bytes = new Uint8Array([0x01]).buffer;
    mockGetBytes.mockResolvedValue(bytes);
    seedThings([{ Id: 'vos-guid-1', Name: 'T', Properties: {} }]);
    mockGet.mockResolvedValue({ Id: 'vos-guid-1', Name: 'T', Properties: {} });

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());
    expect(useUiStore.getState().selectedNodeId).toBeNull();

    await act(async () => capturedOnPick!('vos-guid-1'));
    await waitFor(() => expect(useUiStore.getState().selectedNodeId).toBe('vos-guid-1'));

    await act(async () => capturedOnPick!(null));
    await waitFor(() => expect(useUiStore.getState().selectedNodeId).toBeNull());
  });

  it('insets a map on the model centre, offering the sources the model declares', async () => {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedModel(
      [
        { Id: 'is', Name: 'is', Properties: {} },
        { Id: 'binds', Name: 'binds', Properties: {} },
        { Id: LAND_INTAKE_ROLE.BasemapSource, Name: 'basemapSource', Properties: {} },
        { Id: 'arch-basemap', Name: 'BasemapSource', Properties: {}, IsArchetype: true },
        {
          Id: 'src-1',
          Name: 'Streets',
          Properties: { styleUrl: 'https://tiles.example.org/streets', attribution: 'Example' },
        },
        { Id: 'thing-1', Name: 'T', Properties: { latitude: 41.3, longitude: -70.6 } },
      ],
      [
        {
          Id: 'r1',
          Name: 'src-1 is BasemapSource',
          SubjectId: 'src-1',
          PredicateId: 'is',
          TargetId: 'arch-basemap',
          Properties: {},
        },
        {
          Id: 'r-role',
          Name: '',
          SubjectId: LAND_INTAKE_ROLE.BasemapSource,
          PredicateId: 'binds',
          TargetId: 'arch-basemap',
          Properties: {},
        },
      ],
    );

    render(<ModelPage />);
    const stub = await screen.findByTestId('map-view-stub');
    expect(stub.getAttribute('data-latitude')).toBe('41.3');
    expect(stub.getAttribute('data-longitude')).toBe('-70.6');
    expect(stub.getAttribute('data-sources')).toBe('Streets');
  });

  it('insets no map when nothing in the model knows where it is', async () => {
    mockGetBytes.mockResolvedValue(new Uint8Array([0x01]).buffer);
    seedThings([{ Id: 'thing-1', Name: 'T', Properties: {} }]);

    render(<ModelPage />);
    await waitFor(() => expect(screen.getByTestId('fragments-viewer-stub')).toBeInTheDocument());
    expect(screen.queryByTestId('model-map-inset')).toBeNull();
  });
});
