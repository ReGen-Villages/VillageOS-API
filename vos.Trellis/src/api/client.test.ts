import { describe, it, expect, vi, beforeEach, afterEach, type MockInstance } from 'vitest';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACTION_ACTIVITY_ROLE_ID, ApiError, AuthenticationRequiredError, apiClient } from './client';

function mockResponse(status: number, body: unknown): Response {
  const text = typeof body === 'string' ? body : JSON.stringify(body);
  return {
    ok: status >= 200 && status < 300,
    status,
    text: () => Promise.resolve(text),
    json: () => Promise.resolve(typeof body === 'string' ? JSON.parse(body) : body),
  } as Response;
}

const tokenResponse = {
  token: 'test-jwt-token',
  user: { Id: 'user-1', Username: 'testuser', Role: 'admin', MustChangePassword: false },
  model: { Id: 'model-1', Name: 'test-model' },
};

describe('ApiError', () => {
  it('extracts message from JSON body with "message" field', () => {
    const err = new ApiError(400, '{"message":"Bad input"}');
    expect(err.message).toBe('Bad input');
    expect(err.status).toBe(400);
    expect(err.body).toBe('{"message":"Bad input"}');
  });

  it('extracts message from JSON body with "error" field', () => {
    const err = new ApiError(500, '{"error":"Internal failure"}');
    expect(err.message).toBe('Internal failure');
  });

  it('prefers "error" over "message" when both present', () => {
    const err = new ApiError(422, '{"error":"err","message":"msg"}');
    expect(err.message).toBe('err');
  });

  it('falls back to raw body for non-JSON', () => {
    const err = new ApiError(503, 'Service Unavailable');
    expect(err.message).toBe('Service Unavailable');
  });

  it('falls back to status code when body is empty', () => {
    const err = new ApiError(404, '');
    expect(err.message).toBe('The request failed (404).');
  });

  it('preserves status and body properties', () => {
    const err = new ApiError(401, '{"message":"Unauthorized"}');
    expect(err.status).toBe(401);
    expect(err.body).toBe('{"message":"Unauthorized"}');
    expect(err.name).toBe('ApiError');
  });

  it('is an instance of Error', () => {
    const err = new ApiError(500, 'oops');
    expect(err).toBeInstanceOf(Error);
  });
});

describe('AuthRequiredError', () => {
  it('has correct name and message', () => {
    const err = new AuthenticationRequiredError();
    expect(err.name).toBe('AuthRequiredError');
    expect(err.message).toBe('Sign in again to continue.');
    expect(err).toBeInstanceOf(Error);
  });
});

describe('ApiClient', () => {
  let fetchSpy: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    apiClient.logout();
    fetchSpy = vi.spyOn(globalThis, 'fetch');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  describe('login', () => {
    it('stores token, user, and model from response', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));

      const user = await apiClient.login('testuser', 'pass');

      expect(user.Username).toBe('testuser');
      expect(user.Role).toBe('admin');
      expect(user.MustChangePassword).toBe(false);
      expect(apiClient.isAuthenticated()).toBe(true);
      expect(apiClient.getUser()).toEqual(tokenResponse.user);
      expect(apiClient.getModelId()).toBe('model-1');
      expect(apiClient.getModelName()).toBe('test-model');
    });

    it('preserves MustChangePassword flag from response', async () => {
      const response = { ...tokenResponse, user: { ...tokenResponse.user, MustChangePassword: true } };
      fetchSpy.mockResolvedValueOnce(mockResponse(200, response));

      const user = await apiClient.login('testuser', 'pass');

      expect(user.MustChangePassword).toBe(true);
    });

    it('throws ApiError on bad credentials', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(401, '{"error":"Invalid username or password"}'));

      await expect(apiClient.login('bad', 'creds')).rejects.toThrow('Invalid username or password');
      expect(apiClient.isAuthenticated()).toBe(false);
    });

    it('sends modelId when provided', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));

      await apiClient.login('testuser', 'pass', 'model-1');

      const call = fetchSpy.mock.calls[0];
      const body = JSON.parse(call[1]?.body as string);
      expect(body.ModelId).toBe('model-1');
    });
  });

  describe('authorizationHeaders', () => {
    it('names the token a signed-in session holds', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
      await apiClient.login('testuser', 'pass');

      expect(apiClient.authorizationHeaders()).toEqual({ Authorization: `Bearer ${tokenResponse.token}` });
    });

    it('names nothing once signed out', async () => {
      expect(apiClient.authorizationHeaders()).toEqual({});
    });
  });

  describe('logout', () => {
    it('clears all auth state', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
      await apiClient.login('testuser', 'pass');
      expect(apiClient.isAuthenticated()).toBe(true);

      fetchSpy.mockResolvedValueOnce(mockResponse(200, '{}'));
      await apiClient.logout();

      expect(apiClient.isAuthenticated()).toBe(false);
      expect(apiClient.getUser()).toBeNull();
      expect(apiClient.getModelId()).toBeNull();
      expect(apiClient.getModelName()).toBeNull();
    });

    it('calls POST /api/auth/session/logout on Mycelium (Bug #5290)', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
      await apiClient.login('testuser', 'pass');
      fetchSpy.mockClear();

      fetchSpy.mockResolvedValueOnce(mockResponse(200, '{}'));
      await apiClient.logout();

      const calls = fetchSpy.mock.calls as ReadonlyArray<[string, RequestInit?]>;
      const logoutCall = calls.find((c) => String(c[0]).endsWith('/api/auth/session/logout'));
      expect(logoutCall, 'expected a POST to /api/auth/session/logout').toBeDefined();
      expect(logoutCall![1]?.method).toBe('POST');
      const authenticationHeader = (logoutCall![1]?.headers as Record<string, string> | undefined)?.Authorization;
      expect(authenticationHeader).toMatch(/^Bearer /);
    });

    it('clears local state even when Mycelium logout fails', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
      await apiClient.login('testuser', 'pass');

      fetchSpy.mockRejectedValueOnce(new Error('network down'));
      await apiClient.logout();

      expect(apiClient.isAuthenticated()).toBe(false);
      expect(apiClient.getUser()).toBeNull();
    });

    it('skips Mycelium call when no token is stored', async () => {
      fetchSpy.mockClear();
      await apiClient.logout();

      expect(fetchSpy).not.toHaveBeenCalled();
    });
  });

  describe('ensureToken', () => {
    it('returns cached token when valid', async () => {
      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
      await apiClient.login('testuser', 'pass');

      const token = await apiClient.ensureToken();
      expect(token).toBe('test-jwt-token');
      expect(fetchSpy).toHaveBeenCalledTimes(1);
    });

    it('fires onAuthRequired when no token and no API key', async () => {
      const callback = vi.fn();
      apiClient.setAuthenticationRequiredCallback(callback);

      await expect(apiClient.ensureToken()).rejects.toThrow(AuthenticationRequiredError);
      expect(callback).toHaveBeenCalledTimes(1);
    });
  });

  describe('mintStreamToken', () => {
    it('asks the mint route for one, carrying the sign-in token in a header', async () => {
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse))
        .mockResolvedValueOnce(mockResponse(200, { token: 'a-stream-token' }));
      await apiClient.login('testuser', 'pass');

      const streamToken = await apiClient.mintStreamToken();

      expect(streamToken).toBe('a-stream-token');
      const [url, requestOptions] = fetchSpy.mock.calls[1] as [string, RequestInit];
      expect(url).toContain('/api/auth/stream-token');
      expect(requestOptions.method).toBe('POST');
      expect((requestOptions.headers as Record<string, string>).Authorization).toBe('Bearer test-jwt-token');
    });

    it('asks for a new one every time, because each is meant to go stale', async () => {
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse))
        .mockResolvedValueOnce(mockResponse(200, { token: 'first' }))
        .mockResolvedValueOnce(mockResponse(200, { token: 'second' }));
      await apiClient.login('testuser', 'pass');

      expect(await apiClient.mintStreamToken()).toBe('first');
      expect(await apiClient.mintStreamToken()).toBe('second');
    });

    it('reports a refused mint as authentication required rather than returning nothing', async () => {
      const callback = vi.fn();
      apiClient.setAuthenticationRequiredCallback(callback);
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse))
        .mockResolvedValueOnce(mockResponse(401, '{"error":"Unauthorized"}'));
      await apiClient.login('testuser', 'pass');

      await expect(apiClient.mintStreamToken()).rejects.toThrow(AuthenticationRequiredError);
      expect(callback).toHaveBeenCalledTimes(1);
    });
  });

  describe('changePassword', () => {
    it('sends password change request and clears MustChangePassword flag', async () => {
      const loginResponse = { ...tokenResponse, user: { ...tokenResponse.user, MustChangePassword: true } };
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, loginResponse)) // login
        .mockResolvedValueOnce(mockResponse(200, { message: 'Password changed' })); // changePassword

      await apiClient.login('testuser', 'pass');
      expect(apiClient.getUser()!.MustChangePassword).toBe(true);

      await apiClient.changePassword('user-1', 'newpass', 'oldpass');

      expect(apiClient.getUser()!.MustChangePassword).toBe(false);

      const putCall = fetchSpy.mock.calls[1];
      expect(putCall[0]).toContain('/api/auth/users/user-1/password');
      expect(putCall[1]?.method).toBe('PUT');
      const body = JSON.parse(putCall[1]?.body as string);
      expect(body.NewPassword).toBe('newpass');
      expect(body.CurrentPassword).toBe('oldpass');
    });

    it('omits CurrentPassword when not provided', async () => {
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(200, { message: 'Password changed' })); // changePassword

      await apiClient.login('testuser', 'pass');
      await apiClient.changePassword('user-1', 'newpass');

      const putCall = fetchSpy.mock.calls[1];
      const body = JSON.parse(putCall[1]?.body as string);
      expect(body.NewPassword).toBe('newpass');
      expect(body.CurrentPassword).toBeUndefined();
    });

    it('sends the token the change answered with, since the sign-in token still says the password must change', async () => {
      const loginResponse = { ...tokenResponse, user: { ...tokenResponse.user, MustChangePassword: true } };
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, loginResponse))
        .mockResolvedValueOnce(mockResponse(200, { message: 'Password changed', token: 'replacement-jwt-token' }))
        .mockResolvedValue(mockResponse(200, {}));

      await apiClient.login('testuser', 'pass');
      await apiClient.changePassword('user-1', 'newpass', 'oldpass');
      await apiClient.get('/api/things');

      const requestsAfterTheChange = fetchSpy.mock.calls.slice(2);
      expect(requestsAfterTheChange.length).toBeGreaterThan(0);
      for (const [, requestOptions] of requestsAfterTheChange) {
        expect((requestOptions?.headers as Record<string, string>).Authorization).toBe('Bearer replacement-jwt-token');
      }
    });

    it('asks for a new sign-in when the change answers with no token, rather than send the refused one', async () => {
      const loginResponse = { ...tokenResponse, user: { ...tokenResponse.user, MustChangePassword: true } };
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, loginResponse))
        .mockResolvedValueOnce(mockResponse(200, { message: 'Password changed', token: null }))
        .mockResolvedValue(mockResponse(200, {}));
      const authenticationRequired = vi.fn();
      apiClient.setAuthenticationRequiredCallback(authenticationRequired);

      await apiClient.login('testuser', 'pass');
      await apiClient.changePassword('user-1', 'newpass', 'oldpass');

      await expect(apiClient.get('/api/things')).rejects.toThrow(AuthenticationRequiredError);
      expect(authenticationRequired).toHaveBeenCalled();
      expect(fetchSpy.mock.calls.slice(2)).toHaveLength(0);
    });

    it('throws AuthRequiredError on 401', async () => {
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(401, '{"error":"Unauthorized"}')); // changePassword

      await apiClient.login('testuser', 'pass');
      await expect(apiClient.changePassword('user-1', 'newpass', 'wrong')).rejects.toThrow(AuthenticationRequiredError);
    });
  });

  describe('token refresh', () => {
    it('schedules refresh after login and refreshes token', async () => {
      vi.useFakeTimers();

      const refreshedResponse = {
        ...tokenResponse,
        token: 'refreshed-jwt-token',
        user: { ...tokenResponse.user, Username: 'testuser' },
      };

      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(200, refreshedResponse)); // refresh

      await apiClient.login('testuser', 'pass');
      expect(apiClient.isAuthenticated()).toBe(true);

      await vi.advanceTimersByTimeAsync(20 * 60 * 1000 + 1000);

      expect(fetchSpy).toHaveBeenCalledTimes(2);
      const refreshCall = fetchSpy.mock.calls[1];
      expect(refreshCall[0]).toContain('/api/auth/refresh');
      expect(refreshCall[1]?.method).toBe('POST');

      expect(apiClient.isAuthenticated()).toBe(true);
    });

    it('fires onAuthRequired on refresh failure', async () => {
      vi.useFakeTimers();

      const callback = vi.fn();
      apiClient.setAuthenticationRequiredCallback(callback);

      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(401, '{"error":"Token expired"}')); // refresh fails

      await apiClient.login('testuser', 'pass');

      await vi.advanceTimersByTimeAsync(20 * 60 * 1000 + 1000);

      expect(callback).toHaveBeenCalledTimes(1);
      expect(apiClient.isAuthenticated()).toBe(false);
    });

    it('calls onUserUpdated callback after refresh', async () => {
      vi.useFakeTimers();

      const userUpdated = vi.fn();
      apiClient.setUserUpdatedCallback(userUpdated);

      const refreshedResponse = {
        ...tokenResponse,
        token: 'refreshed-jwt-token',
      };

      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(200, refreshedResponse)); // refresh

      await apiClient.login('testuser', 'pass');

      await vi.advanceTimersByTimeAsync(20 * 60 * 1000 + 1000);

      expect(userUpdated).toHaveBeenCalledTimes(1);
      expect(userUpdated).toHaveBeenCalledWith(expect.objectContaining({ Username: 'testuser' }));
    });

    it('cancels refresh timer on logout', async () => {
      vi.useFakeTimers();

      fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse)); // login
      fetchSpy.mockResolvedValueOnce(mockResponse(200, '{}'));          // logout → session/logout

      await apiClient.login('testuser', 'pass');
      await apiClient.logout();

      await vi.advanceTimersByTimeAsync(25 * 60 * 1000);

      expect(fetchSpy).toHaveBeenCalledTimes(2);
      const urls = fetchSpy.mock.calls.map((c: unknown[]) => String(c[0]));
      expect(urls.some((u: string) => u.endsWith('/api/auth/refresh'))).toBe(false);
    });
  });

  describe('assertOk (via get)', () => {
    it('fires onAuthRequired on 401 response', async () => {
      const callback = vi.fn();
      apiClient.setAuthenticationRequiredCallback(callback);

      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(401, '{"error":"Unauthorized"}')); // get

      await apiClient.login('testuser', 'pass');
      await expect(apiClient.get('/api/things')).rejects.toThrow(AuthenticationRequiredError);
      expect(callback).toHaveBeenCalledTimes(1);
    });

    it('throws ApiError on non-401 failures', async () => {
      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(500, '{"error":"Server error"}')); // get

      await apiClient.login('testuser', 'pass');
      await expect(apiClient.get('/api/things')).rejects.toThrow('Server error');
    });
  });

  describe('switchModel', () => {
    it('updates model context and schedules refresh', async () => {
      const switchResponse = {
        ...tokenResponse,
        token: 'switched-token',
        model: { Id: 'model-2', Name: 'other-model' },
      };

      fetchSpy
        .mockResolvedValueOnce(mockResponse(200, tokenResponse)) // login
        .mockResolvedValueOnce(mockResponse(200, switchResponse)); // switchModel

      await apiClient.login('testuser', 'pass');
      const user = await apiClient.switchModel('model-2');

      expect(user.Username).toBe('testuser');
      expect(apiClient.getModelId()).toBe('model-2');
      expect(apiClient.getModelName()).toBe('other-model');
    });
  });
});

describe('a change a person asks for', () => {
  let fetchSpy: MockInstance<typeof fetch>;

  beforeEach(async () => {
    apiClient.logout();
    fetchSpy = vi.spyOn(globalThis, 'fetch');
    fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));
    await apiClient.login('testuser', 'pass');
    fetchSpy.mockClear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  let boundKind: string | null;
  let takes: (kind: string) => number;

  function answering(change: () => Response) {
    boundKind = 'kind-action';
    takes = (kind) => (kind === boundKind ? 202 : 400);
    fetchSpy.mockImplementation(async (address, request) => {
      if (String(address).endsWith(`/api/things?boundBy=${ACTION_ACTIVITY_ROLE_ID}`))
        return boundKind === null ? mockResponse(404, '{"error":"none"}') : mockResponse(200, { Id: boundKind, Name: 'Action' });
      if (String(address).endsWith('/api/operator-activity'))
        return mockResponse(takes(JSON.parse(request?.body as string).Kind), '{}');
      return change();
    });
  }

  function reports() {
    return fetchSpy.mock.calls
      .filter(([address]) => String(address).endsWith('/api/operator-activity'))
      .map(([, request]) => JSON.parse(request?.body as string));
  }

  function kindReads() {
    return fetchSpy.mock.calls.filter(([address]) => String(address).includes('/api/things?boundBy='));
  }

  it('is reported once, after it succeeds, in the words it was described in, naming the Thing the model binds to the action role', async () => {
    answering(() => mockResponse(200, { Id: 'thing-1' }));

    await apiClient.action('rename Thing thing-1 to "Pump"', () => apiClient.put('/api/things/thing-1/name', { Name: 'Pump' }));
    await vi.waitFor(() => expect(reports()).toHaveLength(1));

    expect(reports()[0]).toEqual({ Kind: 'kind-action', Description: 'rename Thing thing-1 to "Pump"', Succeeded: true });
    expect(kindReads()).toHaveLength(1);
  });

  it('is reported as failed when the broker refuses it, and the refusal still reaches the caller', async () => {
    answering(() => mockResponse(409, '{"error":"taken"}'));

    await expect(apiClient.action('create Thing "Pump"', () => apiClient.post('/api/things', { Name: 'Pump' })))
      .rejects.toThrow('taken');
    await vi.waitFor(() => expect(reports()).toHaveLength(1));

    expect(reports()[0].Succeeded).toBe(false);
  });

  it('reads the action kind once and holds it', async () => {
    answering(() => mockResponse(200, {}));

    await apiClient.reportAction('rename Thing thing-1 to "Pump"', true);
    await apiClient.reportAction('delete Thing thing-1', true);

    expect(reports().map((report) => report.Kind)).toEqual(['kind-action', 'kind-action']);
    expect(kindReads()).toHaveLength(1);
  });

  it('reads the action kind afresh once the person signs out and in again', async () => {
    answering(() => mockResponse(200, tokenResponse));
    await apiClient.reportAction('rename Thing thing-1 to "Pump"', true);

    await apiClient.logout();
    await apiClient.login('testuser', 'pass');
    await apiClient.reportAction('delete Thing thing-1', true);

    expect(kindReads()).toHaveLength(2);
  });

  it('is not reported where the model binds no action kind', async () => {
    answering(() => mockResponse(200, {}));
    boundKind = null;

    await apiClient.reportAction('delete Thing thing-1', true);

    expect(kindReads()).toHaveLength(1);
    expect(reports()).toHaveLength(0);
  });

  it('reads the action kind again and sends once more when the broker refuses the one held and the model binds another', async () => {
    answering(() => mockResponse(200, {}));
    await apiClient.reportAction('rename Thing thing-1 to "Pump"', true);

    boundKind = 'another-kind';
    await apiClient.reportAction('delete Thing thing-1', true);

    expect(reports().map((report) => report.Kind)).toEqual(['kind-action', 'kind-action', 'another-kind']);
    expect(reports()[2].Description).toBe('delete Thing thing-1');
    expect(kindReads()).toHaveLength(2);
  });

  it('is not sent again when the broker refuses it while the model binds the same action kind', async () => {
    answering(() => mockResponse(200, {}));
    takes = () => 400;

    await apiClient.reportAction('delete Thing thing-1', true);

    expect(reports()).toHaveLength(1);
    expect(kindReads()).toHaveLength(2);
  });

  it('is not sent again when the broker refuses it and the model now binds no action kind', async () => {
    answering(() => mockResponse(200, {}));
    await apiClient.reportAction('rename Thing thing-1 to "Pump"', true);

    boundKind = null;
    await apiClient.reportAction('delete Thing thing-1', true);

    expect(reports()).toHaveLength(2);
    expect(kindReads()).toHaveLength(2);
  });

  it('names the action role by the identifier the platform client holds', () => {
    const roles = readFileSync(
      join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..', 'vos.MyceliumClient', 'OperatorActivityRoles.cs'),
      'utf-8',
    );

    expect(roles).toContain(`ActionActivity = new("${ACTION_ACTIVITY_ROLE_ID}")`);
  });

  it('stands when the report cannot be made', async () => {
    fetchSpy.mockResolvedValueOnce(mockResponse(200, { Id: 'thing-1' })).mockRejectedValue(new TypeError('offline'));

    await expect(apiClient.action('delete Thing thing-1', () => apiClient.del('/api/things/thing-1')))
      .resolves.toEqual({ Id: 'thing-1' });
  });

  it('a read is not reported', async () => {
    fetchSpy.mockResolvedValue(mockResponse(200, []));

    await apiClient.get('/api/things');
    await apiClient.post('/api/temporal/aggregate', {});

    expect(reports()).toHaveLength(0);
  });

  it('every request names Trellis, so the broker can say which program was used', async () => {
    fetchSpy.mockResolvedValue(mockResponse(200, []));

    await apiClient.get('/api/things');

    expect((fetchSpy.mock.calls[0][1]?.headers as Record<string, string>)['X-Vos-Client']).toBe('Trellis');
  });

  it('signing in names Trellis too, since the broker records the sign-in itself', async () => {
    apiClient.logout();
    fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse));

    await apiClient.login('testuser', 'pass');

    const signIn = fetchSpy.mock.calls.find(([address]) => String(address).endsWith('/api/auth/login'))!;
    expect((signIn[1]?.headers as Record<string, string>)['X-Vos-Client']).toBe('Trellis');
  });
});

describe('signing in with a key', () => {
  const key = 'vos_sk_0123456789abcdefghij';
  let fetchSpy: MockInstance<typeof fetch>;
  let client: typeof apiClient;
  let RefusedError: typeof AuthenticationRequiredError;

  beforeEach(async () => {
    vi.stubEnv('VITE_API_KEY', key);
    vi.resetModules();
    ({ apiClient: client, AuthenticationRequiredError: RefusedError } = await import('./client'));
    fetchSpy = vi.spyOn(globalThis, 'fetch');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.useRealTimers();
    vi.unstubAllEnvs();
  });

  function granted(body: Record<string, unknown> = { access_token: 'key-token', token_type: 'Bearer', expires_in: 300 }) {
    return mockResponse(200, body);
  }

  it('asks the standard token route with the key as a Basic client and the client credentials grant', async () => {
    fetchSpy.mockResolvedValueOnce(granted());

    await client.ensureToken();

    const [address, request] = fetchSpy.mock.calls[0];
    expect(String(address)).toMatch(/\/oauth\/token$/);
    expect(request?.method).toBe('POST');
    const headers = request?.headers as Record<string, string>;
    expect(headers.Authorization).toBe(`Basic ${btoa(`vos_sk_0123456789:${key}`)}`);
    expect(headers['Content-Type']).toBe('application/x-www-form-urlencoded');
    expect(headers['X-API-Key']).toBeUndefined();
    const fields = new URLSearchParams(String(request?.body));
    expect(fields.get('grant_type')).toBe('client_credentials');
    expect(fields.has('model')).toBe(false);
  });

  it('names the model a person chose when the person sign-in has run out', async () => {
    vi.useFakeTimers();
    fetchSpy.mockResolvedValueOnce(mockResponse(200, tokenResponse)).mockResolvedValueOnce(granted());
    await client.login('testuser', 'pass');
    vi.setSystemTime(Date.now() + 26 * 60 * 1000);

    await client.ensureToken();

    const fields = new URLSearchParams(String(fetchSpy.mock.calls[1][1]?.body));
    expect(fields.get('model')).toBe('model-1');
  });

  it('names the model a person changes to', async () => {
    fetchSpy.mockResolvedValueOnce(granted()).mockResolvedValueOnce(granted());
    await client.ensureToken();

    await client.rescopeToModel('model-2');

    const fields = new URLSearchParams(String(fetchSpy.mock.calls[1][1]?.body));
    expect(fields.get('model')).toBe('model-2');
  });

  it('uses the access token the answer carries', async () => {
    fetchSpy.mockResolvedValueOnce(granted());

    expect(await client.ensureToken()).toBe('key-token');
  });

  it('holds the token until a minute before the lifetime the answer states', async () => {
    vi.useFakeTimers();
    fetchSpy
      .mockResolvedValueOnce(granted({ access_token: 'first', token_type: 'Bearer', expires_in: 600 }))
      .mockResolvedValueOnce(granted({ access_token: 'second', token_type: 'Bearer', expires_in: 600 }));
    const start = Date.now();
    await client.ensureToken();

    vi.setSystemTime(start + 538 * 1000);
    expect(await client.ensureToken()).toBe('first');
    vi.setSystemTime(start + 541 * 1000);
    expect(await client.ensureToken()).toBe('second');
    expect(fetchSpy).toHaveBeenCalledTimes(2);
  });

  it('does not hold a token whose answer states no lifetime', async () => {
    fetchSpy
      .mockResolvedValueOnce(granted({ access_token: 'first', token_type: 'Bearer' }))
      .mockResolvedValueOnce(granted({ access_token: 'second', token_type: 'Bearer' }));

    expect(await client.ensureToken()).toBe('first');
    expect(await client.ensureToken()).toBe('second');
  });

  it('treats an answer with no access token as a refusal', async () => {
    const authenticationRequired = vi.fn();
    client.setAuthenticationRequiredCallback(authenticationRequired);
    fetchSpy.mockResolvedValueOnce(granted({ token_type: 'Bearer', expires_in: 300 }));

    await expect(client.ensureToken()).rejects.toThrow(RefusedError);
    expect(authenticationRequired).toHaveBeenCalledTimes(1);
  });
});
