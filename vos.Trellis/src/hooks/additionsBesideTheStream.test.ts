import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { SubscriptionSelector } from '../types/subscription';
import { apiClient } from '../api/client';
import { useModelStore } from '../stores/modelStore';
import { useModelData } from './useModelData';
import { useSubscription } from './useSse';
import { useThingsNamed, useWiderList } from './useWiderList';

vi.mock('../api/client', () => ({
  apiClient: {
    ensureToken: vi.fn().mockResolvedValue('sign-in-token'),
    mintStreamToken: vi.fn().mockResolvedValue('stream-token'),
  },
}));

const PAGE_THING = 'site';
const BUILDING = 'building';

interface Change { kind: string; entityId: string; payload: Record<string, unknown> }
interface Link { Id: string; SubjectId: string; PredicateId: string; TargetId: string }

/** Answers as the platform does: the log replays from any number, an answer carries the number read before its
 *  objects were chosen, and its values are read while it is written. */
class Platform {
  readonly wordings = new Map([[PAGE_THING, 'Site'], ['north', 'North building'], ['south', 'South building']]);
  readonly links: Link[] = [];
  readonly log: Change[] = [];
  readonly covered = new Set<string>();
  readonly streams = new Set<ObjectStream>();
  whileChoosing: (() => void) | null = null;
  answersLeave: Promise<void> = Promise.resolve();
  removalsArrive: () => Promise<void> = () => Promise.resolve();
  removalsDone = 0;
  additionsAsked = 0;
  refusesAdditions = false;
  isSilent = false;

  commit(change: Change): void {
    this.log.push(change);
    for (const stream of this.streams) stream.receive(change, this.log.length);
  }

  reword(id: string, wording: string): void {
    this.wordings.set(id, wording);
    this.commit({ kind: 'PropertyChanged', entityId: id, payload: { PropertyName: 'wording', Value: wording } });
  }

  delete(id: string): void {
    this.commit({ kind: 'ThingDeleted', entityId: id, payload: {} });
  }

  link(SubjectId: string, TargetId: string): void {
    const link = { Id: `${SubjectId} stands on ${TargetId}`, SubjectId, PredicateId: 'stands-on', TargetId };
    this.links.push(link);
    this.commit({ kind: 'RelationshipCreated', entityId: link.Id, payload: { Relationship: { ...link, Name: '', Properties: {} } } });
  }

  covers(entityId: string): boolean {
    const link = this.links.find((held) => held.Id === entityId);
    return this.covered.has(entityId) || (link !== undefined && (this.covered.has(link.SubjectId) || this.covered.has(link.TargetId)));
  }

  async answer(address: string, request: RequestInit): Promise<unknown> {
    const asked = request.body ? JSON.parse(request.body as string) as SubscriptionSelector : {};
    if (!address.endsWith('/objects')) {
      if (request.method === 'DELETE') return {};
      this.covered.clear();
      this.covered.add(PAGE_THING);
      return { subscriptionId: 's1', watermark: this.log.length, snapshot: this.written([PAGE_THING], []) };
    }
    if (request.method === 'DELETE') {
      await this.removalsArrive();
      for (const id of asked.ids ?? []) this.covered.delete(id);
      this.removalsDone += 1;
      return {};
    }
    this.additionsAsked += 1;
    const watermark = this.log.length;
    const chosen = asked.typeIds ? ['north', 'south'] : asked.ids ?? [];
    const links = this.links.filter((link) => chosen.includes(link.SubjectId) || chosen.includes(link.TargetId));
    this.whileChoosing?.();
    this.whileChoosing = null;
    for (const id of chosen) this.covered.add(id);
    const snapshot = this.written(chosen, links);
    await this.answersLeave;
    return { watermark, snapshot };
  }

  private written(ids: string[], links: Link[]) {
    return {
      things: ids.map((Id) => ({
        Id, Name: Id, States: [], Properties: { wording: { typeInfo: 'vos.String', value: this.wordings.get(Id) } },
      })),
      relationships: links.map((link) => ({ ...link, Name: '', Properties: {} })),
    };
  }
}

let platform: Platform;
let openings: ObjectStream[];

class ObjectStream {
  onopen: (() => void) | null = null;
  onerror: (() => void) | null = null;
  readonly address: string;
  private readonly listeners = new Map<string, (event: MessageEvent) => void>();

  constructor(url: string) {
    this.address = url;
    if (url.includes('/api/events/stream')) return;
    openings.push(this);
    const from = Number(url.split('lastEventId=')[1]);
    if (platform.isSilent) return;
    queueMicrotask(() => {
      platform.log.slice(from).forEach((change, index) => this.receive(change, from + index + 1));
      platform.streams.add(this);
    });
  }

  addEventListener(kind: string, listener: (event: MessageEvent) => void) { this.listeners.set(kind, listener); }

  close() { platform.streams.delete(this); }

  receive(change: Change, sequence: number) {
    if (!platform.covers(change.entityId)) return;
    this.listeners.get(change.kind)?.({
      data: JSON.stringify({ EntityId: change.entityId, ...change.payload }), lastEventId: String(sequence),
    } as MessageEvent);
  }
}

const heldIds = () => useModelStore.getState().things.map((thing) => thing.Id).sort();
const wordingOf = (id: string) => useModelStore.getState().things.find((thing) => thing.Id === id)?.Properties?.wording;
const heldLinks = () => useModelStore.getState().relationships.map((relationship) => relationship.Id);

function openPage(initial: { kinds?: string[]; named?: string[] }) {
  return renderHook(({ kinds, named }: { kinds?: string[]; named?: string[] }) => {
    useModelData();
    useSubscription({ ids: [PAGE_THING] });
    useWiderList(kinds ?? null, () => new Set());
    useThingsNamed(named ?? [], () => new Set());
  }, { initialProps: initial });
}

async function pageIsLive() {
  await waitFor(() => expect(heldIds()).toContain(PAGE_THING));
  await waitFor(() => expect(platform.streams.size).toBe(1));
}

/** The page applies what the stream brings in one batch, so its own Thing's new wording shows that everything sent before it is applied. */
async function theStreamIsAppliedSoFar() {
  const marker = `Site after ${platform.log.length}`;
  act(() => platform.reword(PAGE_THING, marker));
  await waitFor(() => expect(wordingOf(PAGE_THING)).toBe(marker));
}

function holdAnswers(): () => Promise<void> {
  let leave = () => {};
  platform.answersLeave = new Promise((resolve) => { leave = resolve; });
  return () => act(async () => { leave(); });
}

interface HeldToken { give: (token: string) => void; refuse: (reason: Error) => void }

function holdTheNextToken(): HeldToken {
  const held: HeldToken = { give: () => {}, refuse: () => {} };
  vi.mocked(apiClient.mintStreamToken).mockReturnValueOnce(new Promise((resolve, reject) => {
    held.give = resolve;
    held.refuse = reject;
  }));
  return held;
}

describe('Things added to an open subscription', () => {
  beforeEach(() => {
    platform = new Platform();
    openings = [];
    vi.mocked(apiClient.mintStreamToken).mockReset().mockResolvedValue('stream-token');
    useModelStore.getState().clear();
    vi.stubGlobal('EventSource', ObjectStream);
    vi.stubGlobal('fetch', vi.fn(async (address: string, request: RequestInit) => {
      if (platform.refusesAdditions && address.endsWith('/objects')) return { ok: false, status: 503 };
      const body = await platform.answer(address, request);
      return { ok: true, status: 200, json: async () => body };
    }));
  });

  afterEach(() => vi.unstubAllGlobals());

  async function changedWhileTheAnswerIsOnItsWay(change: () => void) {
    const page = openPage({});
    await pageIsLive();
    const letTheAnswerArrive = holdAnswers();
    page.rerender({ kinds: [BUILDING] });
    await waitFor(() => expect(platform.covered.has('south')).toBe(true));

    act(change);
    await theStreamIsAppliedSoFar();
    await letTheAnswerArrive();
    await waitFor(() => expect(heldIds()).toContain('south'));
  }

  it('leaves out a Thing deleted while the answer was on its way', async () => {
    await changedWhileTheAnswerIsOnItsWay(() => platform.delete('north'));

    await waitFor(() => expect(heldIds()).toEqual([PAGE_THING, 'south']));
  });

  it('holds a relationship made on an added Thing while the answer was on its way', async () => {
    await changedWhileTheAnswerIsOnItsWay(() => platform.link('north', 'south'));

    await waitFor(() => expect(heldLinks()).toEqual(['north stands on south']));
    expect(heldIds()).toEqual(['north', PAGE_THING, 'south']);
  });

  it('shows the new words of a Thing reworded while the answer was on its way', async () => {
    await changedWhileTheAnswerIsOnItsWay(() => platform.reword('north', 'North hall'));

    await waitFor(() => expect(wordingOf('north')).toBe('North hall'));
  });

  it.each([
    ['a deletion', () => platform.delete('north'), () => expect(heldIds()).toEqual([PAGE_THING, 'south'])],
    ['a new relationship', () => platform.link('north', 'south'), () => expect(heldLinks()).toEqual(['north stands on south'])],
  ])('is told of %s made after the platform chose the Things and before it covered them', async (_, change, isShown) => {
    const page = openPage({});
    await pageIsLive();
    platform.whileChoosing = change;

    page.rerender({ kinds: [BUILDING] });

    await waitFor(() => expect(heldIds()).toContain('south'));
    await waitFor(isShown);
  });

  it('opens the stream again once for additions made together, from the earliest number they carry', async () => {
    const page = openPage({});
    await pageIsLive();
    platform.whileChoosing = () => platform.reword(PAGE_THING, 'Site, reworded between the two answers');

    page.rerender({ kinds: [BUILDING], named: ['south'] });

    await waitFor(() => expect(openings).toHaveLength(2));
    await theStreamIsAppliedSoFar();
    expect(openings).toHaveLength(2);
    expect(openings[1].address).toContain('lastEventId=0');
    expect(heldIds()).toEqual(['north', PAGE_THING, 'south']);
  });

  it('leaves the stream as it was when the platform refuses the addition', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const page = openPage({});
    await pageIsLive();
    platform.refusesAdditions = true;

    page.rerender({ kinds: [BUILDING] });

    await waitFor(() => expect(warn).toHaveBeenCalled());
    await theStreamIsAppliedSoFar();
    expect(openings).toHaveLength(1);
    warn.mockRestore();
  });

  it('leaves the stream as it was when the list closes before its answer arrives, and gives back what it added', async () => {
    const page = openPage({});
    await pageIsLive();
    const letTheAnswerArrive = holdAnswers();
    page.rerender({ kinds: [BUILDING] });
    await waitFor(() => expect(platform.covered.has('south')).toBe(true));

    page.rerender({});
    await letTheAnswerArrive();

    await waitFor(() => expect([...platform.covered]).toEqual([PAGE_THING]));
    await theStreamIsAppliedSoFar();
    expect(openings).toHaveLength(1);
    expect(heldIds()).toEqual([PAGE_THING]);
  });

  it('asks for nothing for a list that closes before its turn comes', async () => {
    const page = openPage({});
    await pageIsLive();
    const letTheAnswerArrive = holdAnswers();
    page.rerender({ named: ['north'] });
    await waitFor(() => expect(platform.covered.has('north')).toBe(true));

    page.rerender({ named: ['north'], kinds: [BUILDING] });
    page.rerender({ named: ['north'] });
    await letTheAnswerArrive();

    await waitFor(() => expect(openings).toHaveLength(2));
    expect(platform.additionsAsked).toBe(1);
  });

  it('waits for an addition made while the token for the reopened stream is on its way', async () => {
    const page = openPage({});
    await pageIsLive();
    const token = holdTheNextToken();
    page.rerender({ named: ['north'] });
    await waitFor(() => expect(apiClient.mintStreamToken).toHaveBeenCalledTimes(2));
    const letTheAnswerArrive = holdAnswers();
    page.rerender({ named: ['north'], kinds: [BUILDING] });
    await waitFor(() => expect(platform.covered.has('south')).toBe(true));

    await act(async () => token.give('stream-token'));
    expect(openings).toHaveLength(1);
    await letTheAnswerArrive();

    await waitFor(() => expect(openings).toHaveLength(2));
    await theStreamIsAppliedSoFar();
    expect(openings).toHaveLength(2);
    expect(openings[1].address).toContain('lastEventId=0');
  });

  it.each([
    ['given', (token: HeldToken) => token.give('stream-token')],
    ['refused', (token: HeldToken) => token.refuse(new Error('no token'))],
  ])('leaves the stream to a reconnection that began before the token was %s', async (_, end) => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const page = openPage({});
    await pageIsLive();
    const token = holdTheNextToken();
    page.rerender({ kinds: [BUILDING] });
    await waitFor(() => expect(apiClient.mintStreamToken).toHaveBeenCalledTimes(2));

    act(() => openings[0].onerror?.());
    await act(async () => end(token));

    expect(openings).toHaveLength(1);
    expect(warn).not.toHaveBeenCalled();
    await waitFor(() => expect(openings.length).toBeGreaterThan(1), { timeout: 3000 });
    await waitFor(() => expect(heldIds()).toEqual(['north', PAGE_THING, 'south']));
    warn.mockRestore();
  });

  it('resumes from the number of the answer when the reopened stream breaks before it has sent anything', async () => {
    const page = openPage({});
    await pageIsLive();
    const letTheAnswerArrive = holdAnswers();
    page.rerender({ kinds: [BUILDING] });
    await waitFor(() => expect(platform.covered.has('south')).toBe(true));
    await theStreamIsAppliedSoFar();
    platform.isSilent = true;
    await letTheAnswerArrive();
    await waitFor(() => expect(openings).toHaveLength(2));

    platform.isSilent = false;
    act(() => openings[1].onerror?.());

    await waitFor(() => expect(openings.length).toBeGreaterThan(2), { timeout: 3000 });
    expect(openings[2].address).toContain('lastEventId=0');
    await waitFor(() => expect(heldIds()).toEqual(['north', PAGE_THING, 'south']));
  });

  it('opens a new subscription, and adds the Things to it, when no token is given for the reopened stream', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const page = openPage({});
    await pageIsLive();
    vi.mocked(apiClient.mintStreamToken).mockRejectedValueOnce(new Error('no token'));

    page.rerender({ kinds: [BUILDING] });
    await waitFor(() => expect(warn).toHaveBeenCalledWith('The stream could not be opened again:', 'no token'));

    await waitFor(() => expect(openings.length).toBeGreaterThan(1), { timeout: 3000 });
    await waitFor(() => expect(heldIds()).toEqual(['north', PAGE_THING, 'south']));
    warn.mockRestore();
  });

  it('goes on following a Thing that two selections in a row name', async () => {
    const page = openPage({ named: ['north'] });
    await pageIsLive();
    await waitFor(() => expect(heldIds()).toContain('north'));
    platform.removalsArrive = () => new Promise((resolve) => { setTimeout(resolve, 50); });

    page.rerender({ named: ['north', 'south'] });
    await waitFor(() => expect(platform.removalsDone).toBe(1));
    await waitFor(() => expect(heldIds()).toEqual(['north', PAGE_THING, 'south']));
    act(() => platform.reword('north', 'North hall'));

    await waitFor(() => expect(wordingOf('north')).toBe('North hall'));
  });

  it('takes a Thing away once neither the wider list nor the selected node names it', async () => {
    const page = openPage({ named: ['north'] });
    await pageIsLive();
    await waitFor(() => expect(heldIds()).toContain('north'));
    page.rerender({ named: ['north'], kinds: [BUILDING] });
    await waitFor(() => expect(heldIds()).toContain('south'));

    page.rerender({ kinds: [BUILDING] });
    await theStreamIsAppliedSoFar();
    expect(heldIds()).toEqual(['north', PAGE_THING, 'south']);
    expect(platform.covered.has('north')).toBe(true);

    page.rerender({});
    await waitFor(() => expect(heldIds()).toEqual([PAGE_THING]));
    await waitFor(() => expect([...platform.covered]).toEqual([PAGE_THING]));
  });
});
