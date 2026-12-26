import { describe, expect, it } from 'vitest';
import { readsFrom, type HandedPage } from './handedPage';

const handed = (some: Partial<HandedPage>): HandedPage => ({
  pageId: 'inflow', scopeIds: [null], language: 'en', things: [], relationships: [], answers: [], refused: [], ...some,
});

describe('the reads of a page handed to a view', () => {
  it('answer each question with the answer handed over for it', async () => {
    const reads = readsFrom(handed({
      answers: [
        { method: 'GET', path: '/api/states/RunningLow/things?countOnly=true', body: null, answer: '{"StateName":"RunningLow","Count":3}' },
        { method: 'GET', path: '/api/things/upper-spring/ranges', body: null, answer: '{"ObjectId":"upper-spring"}' },
        { method: 'POST', path: '/api/endpoints/inflow', body: '{"about":"upper-spring"}', answer: '{"litres":42}' },
        { method: 'POST', path: '/api/endpoints/inflow', body: '{"about":"lower-spring"}', answer: '{"litres":7}' },
      ],
    }));

    expect(await reads.thingsInState('RunningLow', { countOnly: true })).toEqual({ StateName: 'RunningLow', Count: 3 });
    expect(await reads.thingRanges('upper-spring')).toEqual({ ObjectId: 'upper-spring' });
    expect(await reads.fromService('/api/endpoints/inflow', { about: 'upper-spring' })).toEqual({ litres: 42 });
    expect(await reads.fromService('/api/endpoints/inflow', { about: 'lower-spring' })).toEqual({ litres: 7 });
  });

  it('ask a service that is sent nothing with the empty body the page reader asked it with', async () => {
    const reads = readsFrom(handed({ answers: [{ method: 'POST', path: '/api/endpoints/inflow', body: '{}', answer: '{"litres":42}' }] }));

    expect(await reads.fromService('/api/endpoints/inflow', undefined)).toEqual({ litres: 42 });
  });

  it('refuse a question nothing was handed over for without a message, and tell of it by its address', async () => {
    const told: string[] = [];
    const reads = readsFrom(handed({}), (path) => told.push(path));

    await expect(reads.thingsInState('RunningLow')).rejects.toHaveProperty('message', '');
    await expect(reads.fromService('/api/endpoints/inflow', {})).rejects.toHaveProperty('message', '');
    expect(await reads.thingRanges('upper-spring')).toBeNull();

    expect(told).toEqual(['/api/states/RunningLow/things', '/api/endpoints/inflow', '/api/things/upper-spring/ranges']);
  });

  it('refuse a question the platform refused without telling of it as unanswered', async () => {
    const told: string[] = [];
    const reads = readsFrom(
      handed({ refused: [{ method: 'POST', path: '/api/endpoints/inflow', body: '{}' }] }), (path) => told.push(path),
    );

    await expect(reads.fromService('/api/endpoints/inflow', {})).rejects.toHaveProperty('message', '');

    expect(told).toEqual([]);
  });

  it('offer no way to press or to write', () => {
    const reads = readsFrom(handed({}));

    expect(reads.press).toBeUndefined();
    expect(reads.relate).toBeUndefined();
    expect(reads.stampTime).toBeUndefined();
    expect(reads.recordAction).toBeUndefined();
  });
});
