/** Read off the model the console already holds, so a table is composed from the model's own words rather
 *  than typed from memory. */
import { IS_PREDICATE } from '@tendril-ui/tendril';
import type { ModelIndex } from '@tendril-ui/tendril';
import { kindWithId, thingIdsOfArchetype } from '@tendril-ui/tendril';

export interface KindOffer {
  id: string;
  name: string;
}

export interface EdgeCandidate {
  /** The relationship type's identifier, which a page holds. */
  predicate: string;
  predicateName: string;
  direction: 'out' | 'in';
  /** The identifier of the kind at the far end, read off the instances actually reached. */
  reaches: string;
  reachesName: string;
  count: number;
}

/** Grouped by relationship type, direction and the kind reached, most common first. `is` types rather than
 *  relates, so it is never offered. */
export function edgesFrom(kindId: string, modelIndex: ModelIndex): EdgeCandidate[] {
  if (!kindWithId(kindId, modelIndex)) return [];
  const members = thingIdsOfArchetype(kindId, modelIndex);
  const isId = modelIndex.predicateNameToId.get(IS_PREDICATE);
  const counted = new Map<string, EdgeCandidate>();
  const count = (predicate: string, predicateName: string, direction: 'out' | 'in', otherId: string) => {
    for (const reaches of modelIndex.isParents.get(otherId) ?? []) {
      const reachesName = modelIndex.byId.get(reaches)?.Name;
      if (!reachesName) continue;
      const key = edgeKey({ predicate, direction, reaches });
      const found = counted.get(key);
      if (found) found.count += 1;
      else counted.set(key, { predicate, predicateName, direction, reaches, reachesName, count: 1 });
    }
  };
  for (const relationship of modelIndex.relationships) {
    if (relationship.PredicateId === isId) continue;
    const predicateName = modelIndex.predicateIdToName.get(relationship.PredicateId);
    if (!predicateName) continue;
    if (members.has(relationship.SubjectId)) count(relationship.PredicateId, predicateName, 'out', relationship.TargetId);
    if (members.has(relationship.TargetId)) count(relationship.PredicateId, predicateName, 'in', relationship.SubjectId);
  }
  return [...counted.values()].sort(
    (a, b) => b.count - a.count || a.predicateName.localeCompare(b.predicateName) || a.reachesName.localeCompare(b.reachesName),
  );
}

/** So a list of them can be chosen from by value. */
export function edgeKey(edge: Pick<EdgeCandidate, 'predicate' | 'direction' | 'reaches'>): string {
  return `${edge.predicate}|${edge.direction}|${edge.reaches}`;
}

/** Only kinds with an instance, because a table of a kind nothing is has no rows. */
export function kindsOffered(modelIndex: ModelIndex): KindOffer[] {
  const offered: KindOffer[] = [];
  for (const id of modelIndex.archetypeIds) {
    const kind = modelIndex.byId.get(id);
    if (kind && thingIdsOfArchetype(id, modelIndex).size > 0) offered.push({ id, name: kind.Name });
  }
  return offered.sort((a, b) => a.name.localeCompare(b.name) || a.id.localeCompare(b.id));
}
