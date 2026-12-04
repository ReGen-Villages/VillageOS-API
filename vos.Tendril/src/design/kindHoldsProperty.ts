import type { ModelIndex } from '../api/dashboardApi';

/** Undefined where the name is no kind; a name carried by several kinds holds what any of them holds. */
export function kindHoldsProperty(kind: string, property: string, modelIndex: ModelIndex): boolean | undefined {
  const first = modelIndex.byName.get(kind);
  const waiting = [...(first ? [first.Id] : []), ...(modelIndex.otherTypesByName.get(kind) ?? [])].filter((id) => modelIndex.archetypeIds.has(id));
  if (waiting.length === 0) return undefined;
  const seen = new Set<string>();
  while (waiting.length > 0) {
    const id = waiting.pop()!;
    if (seen.has(id)) continue;
    seen.add(id);
    const declaring = modelIndex.byId.get(id);
    if (!declaring) continue;
    if (Object.hasOwn(declaring.Properties, property) || (declaring.DerivedProperties && Object.hasOwn(declaring.DerivedProperties, property))) return true;
    waiting.push(...(modelIndex.isParents.get(id) ?? []));
  }
  return false;
}
