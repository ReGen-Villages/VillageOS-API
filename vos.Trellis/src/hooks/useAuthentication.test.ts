import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';

const mockLogin = vi.fn();
const mockRestoreSession = vi.fn().mockResolvedValue(false);
const mockSetAuthenticationRequiredCallback = vi.fn();
const mockSetUserUpdatedCallback = vi.fn();
// The real apiClient answers getUser and isAuthenticated from a field React does not watch, which is
// the fault the logout tests below pin.
let mockInitialUser: { Id: string; Username: string; Role: string } | null = null;
let mockIsAuthenticated = false;
vi.mock('../api/client', () => ({
  apiClient: {
    login: (u: string, p: string, m?: string) => mockLogin(u, p, m),
    logout: vi.fn().mockResolvedValue(undefined),
    getUser: () => mockInitialUser,
    getModelId: () => null,
    getModelName: () => null,
    isAuthenticated: () => mockIsAuthenticated,
    setAuthenticationRequiredCallback: (callback: () => void) => mockSetAuthenticationRequiredCallback(callback),
    setUserUpdatedCallback: (callback: (u: unknown) => void) => mockSetUserUpdatedCallback(callback),
    restoreSession: () => mockRestoreSession(),
    ensureToken: vi.fn().mockResolvedValue(undefined),
    rescopeToModel: vi.fn().mockResolvedValue(undefined),
  },
  AuthenticationRequiredError: class extends Error {},
}));

const mockGetStartupProgress = vi.fn();
vi.mock('../api/myceliumApi', () => ({
  myceliumApi: {
    getStartupStatus: () => mockGetStartupProgress(),
    getRunningModels: vi.fn(),
    getLibrarySeeds: vi.fn().mockResolvedValue([]),
    loadSeed: vi.fn(),
    saveSeed: vi.fn(),
  },
}));

vi.mock('../stores/modelStore', () => ({
  useModelStore: { getState: () => ({ clear: vi.fn() }) },
}));

import { useAuthenticationState } from './useAuthentication';
import { apiClient } from '../api/client';
import { myceliumApi } from '../api/myceliumApi';
import { useToastStore } from '../components/common/toastStore';

function noModelsError(): Error & { body: string } {
  const err = new Error('No models loaded') as Error & { body: string };
  err.body = JSON.stringify({ error: 'No models loaded' });
  return err;
}

describe('useAuthState login: no-models-loaded handling (Bug #5324)', () => {
  beforeEach(() => {
    mockLogin.mockReset();
    mockGetStartupProgress.mockReset();
    mockRestoreSession.mockReset().mockResolvedValue(false);
    mockInitialUser = null;
    mockIsAuthenticated = false;
    vi.useFakeTimers({ shouldAdvanceTime: true });
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('surfaces an actionable error when no seed has ever loaded', async () => {
    mockLogin.mockRejectedValue(noModelsError());
    mockGetStartupProgress.mockResolvedValue({
      IsLoading: false,
      CurrentFile: '',
      Phase: '',
      ThingsLoaded: 0,
      RelationshipsLoaded: 0,
    });

    const { result } = renderHook(() => useAuthenticationState());

    await act(async () => {
      try { await result.current.login('admin', 'admin'); } catch { /* expected */ }
    });

    await waitFor(() => {
      expect(result.current.error).not.toBeNull();
    });
    expect(result.current.error?.toLowerCase()).toMatch(/no models|no seeds|seed/);
    expect(result.current.loading).toBe(false);
    expect(result.current.isAuthenticated).toBe(false);
  });

  it('starts startup-status polling (and clears the error) when a seed is actively loading', async () => {
    mockLogin.mockRejectedValueOnce(noModelsError());
    mockGetStartupProgress.mockResolvedValue({
      IsLoading: true,
      CurrentFile: 'ExampleModel.seed.json',
      Phase: 'Deserializing',
      ThingsLoaded: 1234,
      RelationshipsLoaded: 56,
    });

    const { result } = renderHook(() => useAuthenticationState());

    await act(async () => {
      try { await result.current.login('admin', 'admin'); } catch { /* expected */ }
    });

    await waitFor(() => {
      expect(result.current.startupProgress?.IsLoading).toBe(true);
    });
    expect(result.current.error).toBeNull();
    expect(result.current.startupProgress?.CurrentFile).toBe('ExampleModel.seed.json');
  });
});

describe('useAuthState logout: forces a re-render gate (Bug #5325)', () => {
  beforeEach(() => {
    mockLogin.mockReset();
    mockGetStartupProgress.mockReset();
    mockRestoreSession.mockReset().mockResolvedValue(false);
    // Already signed in. isAuthenticated() reads a field React does not watch, so changing it alone draws nothing.
    mockInitialUser = { Id: 'u1', Username: 'admin', Role: 'admin' };
    mockIsAuthenticated = true;
  });

  it('flips isAuthenticated to false synchronously when logout is called', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    expect(result.current.isAuthenticated).toBe(true);

    await act(async () => {
      await result.current.logout();
    });

    // The mock still answers authenticated, as the client does until its token clears after the awaited
    // round-trip; the hook has to change its own React state or the sign-in form never shows.
    expect(result.current.isAuthenticated).toBe(false);
    expect(result.current.user).toBeNull();
  });
});

describe('useAuthState restoring a session', () => {
  beforeEach(() => {
    mockLogin.mockReset();
    mockInitialUser = null;
    mockIsAuthenticated = false;
  });

  it('keeps a model list loaded while the restore was still answering', async () => {
    let restored: (value: boolean) => void = () => {};
    mockRestoreSession.mockReset().mockReturnValue(new Promise<boolean>((resolve) => { restored = resolve; }));
    const models = [{ Id: 'model-1', Name: 'Model one' }];
    const refusal = new Error('Choose a model') as Error & { body: string };
    refusal.body = JSON.stringify({ models });
    mockLogin.mockRejectedValue(refusal);

    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.login('admin', 'admin'); });
    expect(result.current.availableModels).toEqual(models);

    await act(async () => { restored(true); });

    expect(result.current.availableModels).toEqual(models);
  });
});

describe('changing the model a signed-in person looks at', () => {
  const running = [{ Id: 'model-1', Name: 'Catchments' }, { Id: 'model-2', Name: 'Springs' }];

  beforeEach(() => {
    vi.clearAllMocks();
    useToastStore.setState({ toasts: [] });
    mockRestoreSession.mockReset().mockResolvedValue(false);
    mockInitialUser = { Id: 'u1', Username: 'viewer', Role: 'viewer' };
    mockIsAuthenticated = true;
    vi.mocked(myceliumApi.getRunningModels).mockReset().mockResolvedValue(running);
    vi.mocked(apiClient.rescopeToModel).mockReset().mockResolvedValue(undefined);
  });

  it('lists the running models and asks for no seed file', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.switchModel(); });

    expect(result.current.availableModels).toEqual(running);
    expect(result.current.librarySeeds).toBeNull();
    expect(myceliumApi.getLibrarySeeds).not.toHaveBeenCalled();
  });

  it('moves the session to the chosen model and loads nothing', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.switchModel(); });
    await act(async () => { await result.current.selectModel('model-2'); });

    expect(apiClient.rescopeToModel).toHaveBeenCalledWith('model-2');
    expect(myceliumApi.loadSeed).not.toHaveBeenCalled();
    expect(result.current.modelId).toBe('model-2');
    expect(result.current.modelName).toBe('Springs');
    expect(result.current.availableModels).toBeNull();
  });

  it('keeps the list and says why when the platform refuses the chosen model', async () => {
    vi.mocked(apiClient.rescopeToModel).mockRejectedValue(new Error('This account may not enter Springs'));
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.switchModel(); });
    await act(async () => { await result.current.selectModel('model-2'); });

    expect(result.current.error).toBe('This account may not enter Springs');
    expect(result.current.availableModels).toEqual(running);
    expect(result.current.modelId).toBeNull();
  });

  it('says on the present page that the models could not be listed', async () => {
    vi.mocked(myceliumApi.getRunningModels).mockRejectedValue(new Error('unreachable'));
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.switchModel(); });

    expect(result.current.availableModels).toBeNull();
    expect(useToastStore.getState().toasts).toMatchObject([{ type: 'error', message: 'Could not list the running models.' }]);
  });

  it('goes back to the present model without a change', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.switchModel(); });
    act(() => result.current.closeChoice());

    expect(result.current.availableModels).toBeNull();
    expect(apiClient.rescopeToModel).not.toHaveBeenCalled();
  });
});

describe('the seed library of an administrator', () => {
  const seeds = [{ name: 'springs.seed.json', sizeMb: 12.5 }];

  beforeEach(() => {
    vi.clearAllMocks();
    useToastStore.setState({ toasts: [] });
    mockRestoreSession.mockReset().mockResolvedValue(false);
    mockInitialUser = { Id: 'u1', Username: 'admin', Role: 'admin' };
    mockIsAuthenticated = true;
    vi.mocked(myceliumApi.getLibrarySeeds).mockReset().mockResolvedValue(seeds);
    vi.mocked(apiClient.rescopeToModel).mockReset().mockResolvedValue(undefined);
  });

  it('is opened apart from the running models', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.openSeedLibrary(); });

    expect(result.current.librarySeeds).toEqual(seeds);
    expect(result.current.availableModels).toBeNull();
  });

  it('loads the chosen seed and moves the session to the model it made', async () => {
    vi.mocked(myceliumApi.loadSeed).mockResolvedValue({ message: '', modelId: 'model-3', modelName: 'Springs' });
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.openSeedLibrary(); });
    await act(async () => { await result.current.loadSeed('springs.seed.json'); });

    expect(myceliumApi.loadSeed).toHaveBeenCalledWith('springs.seed.json');
    expect(apiClient.rescopeToModel).toHaveBeenCalledWith('model-3');
    expect(result.current.modelName).toBe('Springs');
    expect(result.current.librarySeeds).toBeNull();
  });

  it('lists a seed at once after it is saved', async () => {
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.openSeedLibrary(); });
    const withTheNewOne = [...seeds, { name: 'uplands.seed.json', sizeMb: 3 }];
    vi.mocked(myceliumApi.getLibrarySeeds).mockResolvedValue(withTheNewOne);
    await act(async () => { await result.current.saveSeed('uplands'); });

    expect(myceliumApi.saveSeed).toHaveBeenCalledWith('uplands');
    expect(result.current.librarySeeds).toEqual(withTheNewOne);
  });

  it('says on the present page that the seeds could not be listed', async () => {
    vi.mocked(myceliumApi.getLibrarySeeds).mockRejectedValue(new Error('unreachable'));
    const { result } = renderHook(() => useAuthenticationState());
    await act(async () => { await result.current.openSeedLibrary(); });

    expect(result.current.librarySeeds).toBeNull();
    expect(useToastStore.getState().toasts).toMatchObject([{ type: 'error', message: 'Could not list the seeds in the library.' }]);
  });
});
