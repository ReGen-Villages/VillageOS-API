import { useEffect, useRef } from 'react';
import { useModelStore } from '../stores/modelStore';
import type { CoveredObjects, SubscriptionSelector } from '../types/subscription';
import type { VosRelationship } from '@tendril-ui/tendril';
import { SUBSCRIPTION_OPENED, addToSubscription, removeFromSubscription, useSse } from './useSse';

/** What one widening brought to the page that it did not already hold, to take away again. */
interface BroughtIn {
  things: Set<string>;
  relationships: VosRelationship[];
}

const NOTHING: BroughtIn = { things: new Set(), relationships: [] };

function broughtIn(covered: CoveredObjects): BroughtIn {
  const { things, relationships } = useModelStore.getState();
  const heldThings = new Set(things.map((thing) => thing.Id));
  const heldRelationships = new Set(relationships.map((relationship) => relationship.Id));
  return {
    things: new Set(covered.things.map((thing) => thing.Id).filter((id) => !heldThings.has(id))),
    relationships: covered.relationships.filter((relationship) => !heldRelationships.has(relationship.Id)),
  };
}

/** The Things of the kinds, except those the page still refers to, with every relationship brought in that
 *  touches one; a relationship between two Things the page keeps is kept with them. */
function toTakeAway(brought: BroughtIn, stillReferenced: Set<string>): { things: string[]; relationships: string[] } {
  const things = [...brought.things].filter((id) => !stillReferenced.has(id));
  const leaving = new Set(things);
  const relationships = brought.relationships
    .filter((relationship) => leaving.has(relationship.SubjectId) || leaving.has(relationship.TargetId))
    .map((relationship) => relationship.Id);
  return { things, relationships };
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
    let brought = NOTHING;
    let over = false;

    const widen = async () => {
      brought = NOTHING;
      try {
        const covered = await addToSubscription(asked);
        if (!covered) return;
        brought = broughtIn(covered);
        if (over) {
          const unwanted = toTakeAway(brought, new Set());
          const ids = [...unwanted.things, ...unwanted.relationships];
          if (ids.length > 0) await removeFromSubscription(ids);
          return;
        }
        putInStore(covered);
      } catch (error) {
        console.warn('What the page added to its subscription could not be read:', error instanceof Error ? error.message : error);
      }
    };

    void widen();
    const off = on(SUBSCRIPTION_OPENED, () => { void widen(); });
    return () => {
      over = true;
      off();
      const unwanted = toTakeAway(brought, referenced.current());
      const ids = [...unwanted.things, ...unwanted.relationships];
      if (ids.length === 0) return;
      useModelStore.getState().applyBatch({ thingRemovals: unwanted.things, relationshipRemovals: unwanted.relationships });
      void removeFromSubscription(ids).catch(() => {});
    };
  }, [key, on]);
}
