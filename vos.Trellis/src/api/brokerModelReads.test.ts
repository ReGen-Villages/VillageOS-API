import { describe, it, expect, vi, beforeEach } from 'vitest';
import type { ThingRangesResponse, ThingsInStateResponse } from '@tendril-ui/tendril';

// Only the calls are stubbed: the sharing key is the path stateQuery builds, so a stubbed builder would
// prove sharing the running client does not do.
vi.mock('./stateApi', () => ({ stateApi: { getThingsInState: vi.fn() } }));

vi.mock('./rangeApi', () => ({ rangeApi: { getAll: vi.fn() } }));
vi.mock('./client', async (importOriginal) => ({
  ...(await importOriginal<typeof import('./client')>()),
  apiClient: { post: vi.fn() },
}));
vi.mock('./relationshipApi', () => ({ relationshipApi: { create: vi.fn() } }));
vi.mock('./thingApi', () => ({ thingApi: { setProperty: vi.fn() } }));

import { relationshipApi } from './relationshipApi';
import { thingApi } from './thingApi';
import { stateApi } from './stateApi';
import { rangeApi } from './rangeApi';
import { apiClient, ApiError } from './client';
import { brokerModelReads } from './brokerModelReads';

const answered = (Things: { Id: string; Name: string }[]) =>
  ({ StateName: 'flagged', Things }) as ThingsInStateResponse;

const noRanges = { ThingId: 'study1', ThingName: 'Study', OwnRanges: [], InheritedRanges: [] } as ThingRangesResponse;

describe('what one refresh generation asks the broker', () => {
  beforeEach(() => {
    vi.mocked(stateApi.getThingsInState).mockReset().mockResolvedValue(answered([{ Id: 'b1', Name: 'BLD-1' }]));
    vi.mocked(rangeApi.getAll).mockReset().mockResolvedValue(noRanges);
    vi.mocked(apiClient.post).mockReset().mockResolvedValue({ reservoirs: 3 });
  });

  // A service reads all it holds to answer, so two widgets reading different parts of one reply still ask once.
  it('asks a service one question once, however many widgets ask it', async () => {
    const reads = brokerModelReads();

    const answers = await Promise.all([
      reads.fromService('/api/endpoints/reservoirs', { scope: 'site1' }),
      reads.fromService('/api/endpoints/reservoirs', { scope: 'site1' }),
    ]);

    expect(apiClient.post).toHaveBeenCalledTimes(1);
    expect(answers[1]).toEqual({ reservoirs: 3 });
  });

  it('asks again when the same service is sent a different body', async () => {
    const reads = brokerModelReads();

    await Promise.all([
      reads.fromService('/api/endpoints/reservoirs', { scope: 'site1' }),
      reads.fromService('/api/endpoints/reservoirs', { scope: null }),
    ]);

    expect(apiClient.post).toHaveBeenCalledTimes(2);
  });

  it('asks a service again once its answer has landed', async () => {
    const reads = brokerModelReads();

    await reads.fromService('/api/endpoints/readings', { view: 'book' });
    await reads.fromService('/api/endpoints/readings', { view: 'book' });

    expect(apiClient.post).toHaveBeenCalledTimes(2);
  });

  it('asks the platform what changed since the last promotion of the records named', async () => {
    vi.mocked(apiClient.post).mockResolvedValueOnce({ records: [] });
    const request = { RecordIds: ['spring1'], FollowedPredicateNames: ['p-has'] };

    expect(await brokerModelReads().changesSincePromotion!(request)).toEqual({ records: [] });
    expect(apiClient.post).toHaveBeenCalledWith('/api/model/promote/changes', request);
  });

  it('sends every press, two identical presses in flight included', async () => {
    const reads = brokerModelReads();

    await Promise.all([
      reads.press!('/api/endpoints/readings', { view: 'book' }),
      reads.press!('/api/endpoints/readings', { view: 'book' }),
    ]);

    expect(apiClient.post).toHaveBeenCalledTimes(2);
  });

  it('answers a refused press with everything the refusal held', async () => {
    const refusal = { error: 'Both changed.', toChoose: [{ thing: 'p1', property: 'depthMetres' }] };
    vi.mocked(apiClient.post).mockRejectedValueOnce(new ApiError(409, JSON.stringify(refusal)));

    expect(await brokerModelReads().press!('/api/model/promote', {})).toEqual(refusal);
  });

  it.each([
    ['holds no error of its own', new ApiError(502, 'Bad gateway')],
    ['names it another way', new ApiError(400, '{"message":"No such row"}')],
    ['never reached the platform', new Error('Offline')],
  ])('throws a refused press whose refusal %s', async (_, refused) => {
    vi.mocked(apiClient.post).mockRejectedValueOnce(refused);

    await expect(brokerModelReads().press!('/api/model/promote', {})).rejects.toBe(refused);
  });

  it('drops a refused service read rather than sharing it', async () => {
    vi.mocked(apiClient.post).mockRejectedValueOnce(new Error('service unreachable'));
    const reads = brokerModelReads();

    await expect(reads.fromService('/api/endpoints/reservoirs', {})).rejects.toThrow();
    expect(await reads.fromService('/api/endpoints/reservoirs', {})).toEqual({ reservoirs: 3 });
    expect(apiClient.post).toHaveBeenCalledTimes(2);
  });

  it('asks once for a state however many widgets want it', async () => {
    const reads = brokerModelReads();

    await Promise.all([reads.thingsInState('flagged'), reads.thingsInState('flagged')]);

    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(1);
  });

  it('asks again when the same state is narrowed differently', async () => {
    const reads = brokerModelReads();

    await reads.thingsInState('flagged', { type: 'Building' });
    await reads.thingsInState('flagged', { type: 'Ridge' });

    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(2);
  });

  it('drops a failed state read rather than sharing it', async () => {
    const reads = brokerModelReads();
    vi.mocked(stateApi.getThingsInState).mockRejectedValueOnce(new Error('broker unreachable'));

    await expect(reads.thingsInState('flagged')).rejects.toThrow();
    await expect(reads.thingsInState('flagged')).resolves.toEqual(answered([{ Id: 'b1', Name: 'BLD-1' }]));
    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(2);
  });

  // A study's ranges sit on its archetype, so several verdict rows on one page ask about one Thing.
  it('asks for one Thing\'s ranges once', async () => {
    const reads = brokerModelReads();

    await Promise.all([reads.thingRanges('study1'), reads.thingRanges('study1')]);

    expect(rangeApi.getAll).toHaveBeenCalledTimes(1);
  });

  // A verdict the model holds still reads, without the target it names.
  it('answers nothing for ranges it could not read, rather than refusing', async () => {
    const reads = brokerModelReads();
    vi.mocked(rangeApi.getAll).mockRejectedValue(new Error('broker unreachable'));

    await expect(reads.thingRanges('study1')).resolves.toBeNull();
  });

  it('shares nothing with the generation before it', async () => {
    await brokerModelReads().thingsInState('flagged');
    await brokerModelReads().thingsInState('flagged');

    expect(stateApi.getThingsInState).toHaveBeenCalledTimes(2);
  });
});

describe('what a writing widget asks the broker to write', () => {
  it('relates one Thing to another by their identifiers', async () => {
    await brokerModelReads().relate!('spring-1', 'predicate-judgedAs', 'verdict-1');

    expect(relationshipApi.create).toHaveBeenCalledWith('spring-1', 'predicate-judgedAs', 'verdict-1');
  });

  it('sets a time property as a date and time', async () => {
    await brokerModelReads().stampTime!('spring-1', 'judgedAt', new Date('2026-11-15T20:00:00Z'));

    expect(thingApi.setProperty).toHaveBeenCalledWith('spring-1', 'judgedAt', 'vos.DateTime', '2026-11-15T20:00:00.000Z');
  });
});
