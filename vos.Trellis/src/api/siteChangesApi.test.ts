import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('./client', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./client')>()),
  apiClient: { ensureToken: () => Promise.resolve('token') },
}));

import { refusedChangesIn } from './refusals';
import { siteChangesApi } from './siteChangesApi';

const SITE = 'aaaaaaaa-0000-0000-0000-000000000001';
const CHANGES = [{ thingId: SITE, inputId: 'heat-limit', value: 35 }];

const calls: { url: string; request: RequestInit }[] = [];

function answering(status: number, body: unknown) {
  vi.stubGlobal('fetch', vi.fn((url: string, request: RequestInit) => {
    calls.push({ url, request });
    return Promise.resolve(new Response(JSON.stringify(body), { status }));
  }));
}

describe('siteChangesApi.send', () => {
  beforeEach(() => { calls.length = 0; });
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.unstubAllEnvs();
  });

  it('posts the changes to the intake service on the console\'s own host, under the person\'s own sign-in', async () => {
    answering(200, { returnedToReview: false });

    await siteChangesApi.send(SITE, CHANGES);

    expect(calls).toHaveLength(1);
    expect(calls[0].url).toBe(`/intake/sites/${SITE}/changes`);
    expect(calls[0].request).toMatchObject({ method: 'POST', headers: { Authorization: 'Bearer token' } });
    expect(JSON.parse(String(calls[0].request.body))).toEqual({ changes: CHANGES });
  });

  it('goes to the address a deployment names instead', async () => {
    vi.stubEnv('VITE_SITE_CHANGES_URL', 'https://intake.example.org/');
    answering(200, { returnedToReview: false });

    await siteChangesApi.send(SITE, CHANGES);

    expect(calls[0].url).toBe(`https://intake.example.org/sites/${SITE}/changes`);
  });

  it('throws a refusal that says which change was refused, so the page can show it beside its field', async () => {
    answering(400, {
      code: 'changesRefused',
      error: 'A change was refused.',
      values: { changes: [{ index: 0, code: 'changeOutOfRange', error: 'Out of range.', values: { least: 0, most: 30 } }] },
    });

    const refusal = await siteChangesApi.send(SITE, CHANGES).catch((reason: unknown) => reason);

    expect(refusedChangesIn(refusal).map((change) => change.index)).toEqual([0]);
  });
});
