/** Read off the model the console already holds, so a table is composed from the model's own words rather
 *  than typed from memory. */
import { IS_PREDICATE } from '@tendril-ui/tendril';
import type { ModelIndex } from '@tendril-ui/tendril';
import { thingIdsOfArchetype } from '@tendril-ui/tendril';

export interface EdgeCandidate {
  predicate: string;
  direction: 'out' | 'in';
  /** The kind at the far end, read off the instances actually reached. */
  reaches: string;
  count: number;
}

function kindNamed(kind: string, modelIndex: ModelIndex) {
  const thing = modelIndex.byName.get(kind);
  return thing && modelIndex.archetypeIds.has(thing.Id) ? thing : undefined;
}

/** Grouped by predicate, direction and the kind reached, most common first. `is` types rather than
 *  relates, so it is never offered. */
export function edgesFrom(kind: string, modelIndex: ModelIndex): EdgeCandidate[] {
  if (!kindNamed(kind, modelIndex)) return [];
  const members = thingIdsOfArchetype(kind, modelIndex);
  const isId = modelIndex.predicateNameToId.get(IS_PREDICATE);
  const counted = new Map<string, EdgeCandidate>();
  const count = (predicate: string, direction: 'out' | 'in', otherId: string) => {
    for (const parentId of modelIndex.isParents.get(otherId) ?? []) {
      const reaches = modelIndex.byId.get(parentId)?.Name;
      if (!reaches) continue;
      const key = edgeKey({ predicate, direction, reaches });
      const found = counted.get(key);
      if (found) found.count += 1;
      else counted.set(key, { predicate, direction, reaches, count: 1 });
    }
  };
  for (const relationship of modelIndex.relationships) {
    if (relationship.PredicateId === isId) continue;
    const predicate = modelIndex.predicateIdToName.get(relationship.PredicateId);
    if (!predicate) continue;
    if (members.has(relationship.SubjectId)) count(predicate, 'out', relationship.TargetId);
    if (members.has(relationship.TargetId)) count(predicate, 'in', relationship.SubjectId);
  }
  return [...counted.values()].sort(
    (a, b) => b.count - a.count || a.predicate.localeCompare(b.predicate) || a.reaches.localeCompare(b.reaches),
  );
}

/** So a list of them can be chosen from by value. */
export function edgeKey(edge: Pick<EdgeCandidate, 'predicate' | 'direction' | 'reaches'>): string {
  return `${edge.predicate}|${edge.direction}|${edge.reaches}`;
}

/** Only kinds with an instance, because a table of a kind nothing is has no rows. */
export function kindsOffered(modelIndex: ModelIndex): string[] {
  const offered: string[] = [];
  for (const id of modelIndex.archetypeIds) {
    const kind = modelIndex.byId.get(id);
    if (kind && thingIdsOfArchetype(kind.Name, modelIndex).size > 0) offered.push(kind.Name);
  }
  return offered.sort((a, b) => a.localeCompare(b));
}
