import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('./client', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./client')>()),
  apiClient: { ensureToken: () => Promise.resolve('token') },
}));

import { refusedChangesIn, saysNoSubmissionProposesTheSite } from './refusals';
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

describe('siteChangesApi', () => {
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

  it('asks for the places of a site under the person\'s own sign-in, with nothing to say beside it', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string, request: RequestInit) => {
      calls.push({ url, request });
      return Promise.resolve(new Response(null, { status: 204 }));
    }));

    await siteChangesApi.askForPlaces(SITE);

    expect(calls[0].url).toBe(`/intake/sites/${SITE}/layout-request`);
    expect(calls[0].request).toMatchObject({ method: 'POST', headers: { Authorization: 'Bearer token' } });
    expect(calls[0].request.body).toBeUndefined();
  });

  it('posts one entrance under the person\'s own sign-in, and answers with it where the service stored it', async () => {
    const stored = { number: 1, latitude: 39.5, longitude: -8.4 };
    answering(200, { returnedToReview: false, entrance: stored });

    const entrance = await siteChangesApi.changeEntrance(SITE, { latitude: 39.51, longitude: -8.41 });

    expect(calls[0].url).toBe(`/intake/sites/${SITE}/entrances`);
    expect(calls[0].request).toMatchObject({
      method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer token' },
    });
    expect(JSON.parse(String(calls[0].request.body))).toEqual({ entrance: { latitude: 39.51, longitude: -8.41 } });
    expect(entrance).toEqual(stored);
  });

  it('answers with no entrance after a removal, and throws why an entrance was refused', async () => {
    answering(200, { returnedToReview: false, entrance: null });
    expect(await siteChangesApi.changeEntrance(SITE, { number: 1, remove: true })).toBeNull();

    answering(400, { code: 'noBorder', error: 'The site has no border yet.' });
    await expect(siteChangesApi.changeEntrance(SITE, { latitude: 39.51, longitude: -8.41 })).rejects.toMatchObject({ code: 'noBorder' });
  });

  it('posts one zone under the person\'s own sign-in, answers with its identifier, and throws why one was refused', async () => {
    answering(200, { returnedToReview: false, zone: 'zone-1' });
    expect(await siteChangesApi.changeZone(SITE, { id: 'zone-1', source: 'Plan 7' })).toBe('zone-1');
    expect(calls[0].url).toBe(`/intake/sites/${SITE}/zones`);
    expect(calls[0].request).toMatchObject({ method: 'POST', headers: { Authorization: 'Bearer token' } });
    expect(JSON.parse(String(calls[0].request.body))).toEqual({ zone: { id: 'zone-1', source: 'Plan 7' } });

    answering(400, { code: 'zoneOutsideTheSite', error: 'The zone covers no ground of the site.' });
    await expect(siteChangesApi.changeZone(SITE, { corners: [] })).rejects.toMatchObject({ code: 'zoneOutsideTheSite' });
  });

  it('says which refusal means that no submission proposes the site', async () => {
    answering(404, { code: 'siteNotSubmitted', error: 'No submission proposes this site.' });
    const noSubmission = await siteChangesApi.askForPlaces(SITE).catch((reason: unknown) => reason);
    answering(403, { code: 'mayNotChange', error: 'You may not change this.' });
    const notAllowed = await siteChangesApi.askForPlaces(SITE).catch((reason: unknown) => reason);

    expect(saysNoSubmissionProposesTheSite(noSubmission)).toBe(true);
    expect(saysNoSubmissionProposesTheSite(notAllowed)).toBe(false);
  });
});
