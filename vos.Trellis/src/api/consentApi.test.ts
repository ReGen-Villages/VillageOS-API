import { describe, it, expect, vi, beforeEach } from 'vitest';
import { consentApi } from './consentApi';

const fetchMock = vi.fn();

function answer(status: number, body: unknown) {
  return {
    ok: status < 400,
    status,
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  };
}

function sentWithoutABearerToken(request: RequestInit): boolean {
  return !new Headers(request.headers).has('Authorization');
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal('fetch', fetchMock);
});

describe('consentApi', () => {
  it('reads a waiting request by the console session cookie alone, never a bearer token', async () => {
    const waiting = { clientName: 'Field notes', asked: 'write', mayAllow: ['read', 'write'] };
    fetchMock.mockResolvedValue(answer(200, waiting));

    const read = await consentApi.read('a b');

    const [address, request] = fetchMock.mock.calls[0];
    expect(address).toBe('/oauth/consent?request=a%20b');
    expect(request.credentials).toBe('include');
    expect(sentWithoutABearerToken(request)).toBe(true);
    expect(read).toEqual(waiting);
  });

  it('posts the request and the choice made by the console session cookie alone, and gives back where to go', async () => {
    fetchMock.mockResolvedValue(answer(200, { returnTo: 'https://application.example.org/back?code=c1' }));

    const answered = await consentApi.answer('r1', 'write');

    const [address, request] = fetchMock.mock.calls[0];
    expect(address).toBe('/oauth/consent');
    expect(request.method).toBe('POST');
    expect(request.credentials).toBe('include');
    expect(sentWithoutABearerToken(request)).toBe(true);
    expect(new Headers(request.headers).get('Content-Type')).toBe('application/json');
    expect(JSON.parse(request.body)).toEqual({ request: 'r1', choice: 'write' });
    expect(answered).toEqual({ returnTo: 'https://application.example.org/back?code=c1' });
  });

  it('turns a refusal into the sentence the broker answered with', async () => {
    const sentence = 'No request is waiting under that identifier; it was answered or it ran out';
    fetchMock.mockResolvedValue(answer(404, { error: sentence }));

    await expect(consentApi.read('r2')).rejects.toThrow(sentence);
  });
});
