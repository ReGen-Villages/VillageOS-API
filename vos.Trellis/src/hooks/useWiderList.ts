import { useEffect, useRef } from 'react';
import { useModelStore } from '../stores/modelStore';
import type { CoveredObjects, SubscriptionSelector } from '../types/subscription';
import type { VosRelationship } from '@tendril-ui/tendril';
import { SUBSCRIPTION_OPENED, addToSubscription, inTurn, receiveAgainFrom, removeFromSubscription, useSse } from './useSse';

/** What one addition covers, and of that what it brought to the page that it did not already hold, to take
 *  away again. */
interface Addition {
  covers: Set<string>;
  things: Set<string>;
  relationships: VosRelationship[];
}

const onThePage = new Set<Addition>();

function additionOf(covered: CoveredObjects): Addition {
  const { things, relationships } = useModelStore.getState();
  const heldThings = new Set(things.map((thing) => thing.Id));
  const heldRelationships = new Set(relationships.map((relationship) => relationship.Id));
  return {
    covers: new Set([...covered.things, ...covered.relationships].map((entity) => entity.Id)),
    things: new Set(covered.things.map((thing) => thing.Id).filter((id) => !heldThings.has(id))),
    relationships: covered.relationships.filter((relationship) => !heldRelationships.has(relationship.Id)),
  };
}

/** The Things of the kinds, except those the page still refers to, with every relationship brought in that
 *  touches one; a relationship between two Things the page keeps is kept with them. */
function toTakeAway(brought: Addition, stillReferenced: Set<string>): { things: string[]; relationships: string[] } {
  const things = [...brought.things].filter((id) => !stillReferenced.has(id));
  const leaving = new Set(things);
  const relationships = brought.relationships
    .filter((relationship) => leaving.has(relationship.SubjectId) || leaving.has(relationship.TargetId))
    .map((relationship) => relationship.Id);
  return { things, relationships };
}

/** What another addition covers too stays, and that one takes it away when it leaves in turn. */
function handOver(leaving: Addition): void {
  const stillCovering = (id: string) => [...onThePage].find((other) => other.covers.has(id));
  for (const id of leaving.things) {
    const other = stillCovering(id);
    if (!other) continue;
    other.things.add(id);
    leaving.things.delete(id);
  }
  leaving.relationships = leaving.relationships.filter((relationship) => {
    const other = stillCovering(relationship.Id);
    other?.relationships.push(relationship);
    return !other;
  });
}

function putInStore(covered: CoveredObjects): void {
  useModelStore.getState().applyBatch({
    thingUpserts: covered.things,
    relationshipUpserts: covered.relationships,
    thingStateUpdates: [...covered.thingStates].map(([id, states]) => ({ id, states })),
  });
}

export function useWiderList(kindIds: string[] | null, stillReferenced: () => Set<string>): void {
  useAddition(kindIds && kindIds.length > 0 ? { typeIds: kindIds } : null, stillReferenced);
}

export function useThingsNamed(thingIds: string[], stillReferenced: () => Set<string>): void {
  useAddition(thingIds.length > 0 ? { ids: thingIds } : null, stillReferenced);
}

/**
 * What `selector` selects is taken away when it is no longer asked for, except those `stillReferenced`
 * answers: a Thing a choice compares with is held by that relationship once saved, and by the drawing until
 * then. The addition is made again each time the subscription reopens, because a reopened one starts from
 * the page's own declaration and its snapshot replaces the store.
 */
function useAddition(selector: SubscriptionSelector | null, stillReferenced: () => Set<string>): void {
  const { on } = useSse();
  const key = selector ? JSON.stringify(selector) : null;
  const referenced = useRef(stillReferenced);
  useEffect(() => { referenced.current = stillReferenced; });

  useEffect(() => {
    if (!key) return;
    const asked = JSON.parse(key) as SubscriptionSelector;
    let addition: Addition | null = null;
    let over = false;

    const leaveThePage = () => {
      const leaving = addition;
      if (leaving) onThePage.delete(leaving);
      addition = null;
      return leaving;
    };

    const widen = () => {
      leaveThePage();
      void inTurn(async () => {
        if (over) return;
        try {
          const covered = await addToSubscription(asked);
          if (!covered) return;
          const answered = additionOf(covered);
          if (over) {
            const unwanted = toTakeAway(answered, new Set());
            const ids = [...unwanted.things, ...unwanted.relationships];
            if (ids.length > 0) await removeFromSubscription(ids);
            return;
          }
          addition = answered;
          onThePage.add(answered);
          putInStore(covered);
          receiveAgainFrom(covered.watermark);
        } catch (error) {
          console.warn('What the page added to its subscription could not be read:', error instanceof Error ? error.message : error);
        }
      });
    };

    widen();
    const off = on(SUBSCRIPTION_OPENED, widen);
    return () => {
      over = true;
      off();
      const leaving = leaveThePage();
      if (!leaving) return;
      const kept = referenced.current();
      void inTurn(async () => {
        handOver(leaving);
        const unwanted = toTakeAway(leaving, kept);
        const ids = [...unwanted.things, ...unwanted.relationships];
        if (ids.length === 0) return;
        useModelStore.getState().applyBatch({ thingRemovals: unwanted.things, relationshipRemovals: unwanted.relationships });
        await removeFromSubscription(ids);
      }).catch(() => {});
    };
  }, [key, on]);
}
