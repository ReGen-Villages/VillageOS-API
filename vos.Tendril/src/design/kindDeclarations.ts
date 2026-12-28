import { thingsOfArchetype, type ModelIndex } from '../api/dashboardApi';
import type { InheritedRangeSetDto, ThingRangesResponse, VosThing } from '../types/vos';
import { fullPath, propertyValue, sourcesOf } from '../utils/propertyMapper';
import { NUMBER_TYPES, type PropertyCandidate } from './designFindings';

/** What the platform and the map keep on a Thing and no table has a column for. */
const NOT_OFFERED = new Set(['name_prefix', 'geometry', 'footprint', '__geometry_envelope']);

function isOffered(name: string): boolean {
  return !name.startsWith('__') && !NOT_OFFERED.has(name);
}

export function kindNamed(kind: string, modelIndex: ModelIndex): VosThing | undefined {
  return modelIndex.kindsByName.get(kind);
}

export function kindWithId(kindId: string, modelIndex: ModelIndex): VosThing | undefined {
  const kind = modelIndex.byId.get(kindId);
  return kind && modelIndex.archetypeIds.has(kind.Id) ? kind : undefined;
}

/** Nearest declaration first, up the `is` chain, each offered through the kind that first declared it; a
 *  name two kinds each declare is offered once through each. */
export function propertiesOf(kindId: string, modelIndex: ModelIndex): PropertyCandidate[] {
  const start = kindWithId(kindId, modelIndex);
  if (!start) return [];
  const example = thingsOfArchetype(kindId, modelIndex)[0];

  const offered: PropertyCandidate[] = [];
  const seen = new Set<string>();
  const visited = new Set<string>();
  const queue = [start];
  while (queue.length > 0) {
    const declaring = queue.shift()!;
    if (visited.has(declaring.Id)) continue;
    visited.add(declaring.Id);
    for (const name of Object.keys(declaring.Properties)) {
      if (!isOffered(name) || seen.has(name)) continue;
      seen.add(name);
      for (const sourceId of sourcesOf(start, name, modelIndex)) {
        const source = modelIndex.byId.get(sourceId) ?? declaring;
        const reference = fullPath(sourceId, name);
        const declared = source.Properties[name];
        const value = example ? propertyValue(example, reference, modelIndex) ?? declared : declared;
        const declaredType = source.PropertyTypes?.[name];
        offered.push({
          name,
          reference,
          declaredBy: source.Name,
          example: value,
          numeric: declaredType !== undefined ? NUMBER_TYPES.has(declaredType) : typeof value === 'number' || typeof declared === 'number',
          ...(declaredType !== undefined && { declaredType }),
        });
      }
    }
    for (const parentId of modelIndex.isParents.get(declaring.Id) ?? []) {
      const parent = modelIndex.byId.get(parentId);
      if (parent) queue.push(parent);
    }
  }
  return offered;
}

/** Its own states and every inherited one, as the platform reports them, once each and in name order. */
export function statesOf(ranges: Pick<ThingRangesResponse, 'OwnRanges' | 'InheritedRanges'>): string[] {
  const names = new Set<string>(ranges.OwnRanges.map((range) => range.Name));
  const walk = (sets: InheritedRangeSetDto[]) => {
    for (const set of sets) {
      for (const range of set.Ranges) names.add(range.Name);
      walk(set.Inherited ?? []);
    }
  };
  walk(ranges.InheritedRanges);
  return [...names].sort((a, b) => a.localeCompare(b));
}
