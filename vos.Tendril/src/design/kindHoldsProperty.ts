import type { ModelIndex } from '../api/dashboardApi';
import { propertyReference } from '../utils/propertyMapper';

/** Undefined where the identifier is no kind. A full path holds only through the kind it names, which
 *  must be this kind or one above it. */
export function kindHoldsProperty(kindId: string, property: string, modelIndex: ModelIndex): boolean | undefined {
  if (!modelIndex.archetypeIds.has(kindId)) return undefined;
  const { source, name } = propertyReference(property);
  const waiting = [kindId];
  const seen = new Set<string>();
  while (waiting.length > 0) {
    const id = waiting.pop()!;
    if (seen.has(id)) continue;
    seen.add(id);
    const declaring = modelIndex.byId.get(id);
    if (!declaring) continue;
    const declares = Object.hasOwn(declaring.Properties, name) || (declaring.DerivedProperties !== undefined && Object.hasOwn(declaring.DerivedProperties, name));
    if (declares && (source === undefined || source === id)) return true;
    waiting.push(...(modelIndex.isParents.get(id) ?? []));
  }
  return false;
}
