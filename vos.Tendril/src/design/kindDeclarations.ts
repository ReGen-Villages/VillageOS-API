import { thingsOfArchetype, type ModelIndex } from '../api/dashboardApi';
import type { InheritedRangeSetDto, ThingRangesResponse } from '../types/vos';
import { effectiveProperties } from '../utils/propertyMapper';
import { NUMBER_TYPES, type PropertyCandidate } from './designFindings';

/** What the platform and the map keep on a Thing and no table has a column for. */
const NOT_OFFERED = new Set(['name_prefix', 'geometry', 'footprint', '__geometry_envelope']);

function isOffered(name: string): boolean {
  return !name.startsWith('__') && !NOT_OFFERED.has(name);
}

function kindNamed(kind: string, modelIndex: ModelIndex) {
  const thing = modelIndex.byName.get(kind);
  return thing && modelIndex.archetypeIds.has(thing.Id) ? thing : undefined;
}

/** Nearest declaration first, up the `is` chain; a name declared twice is offered once, by the nearest kind. */
export function propertiesOf(kind: string, modelIndex: ModelIndex): PropertyCandidate[] {
  const start = kindNamed(kind, modelIndex);
  if (!start) return [];
  const example = thingsOfArchetype(kind, modelIndex)[0];
  const exampleValues = example ? effectiveProperties(example, modelIndex) : {};

  const offered: PropertyCandidate[] = [];
  const seen = new Set<string>();
  const visited = new Set<string>();
  const queue = [start];
  while (queue.length > 0) {
    const declaring = queue.shift()!;
    if (visited.has(declaring.Id)) continue;
    visited.add(declaring.Id);
    for (const [name, declared] of Object.entries(declaring.Properties)) {
      if (!isOffered(name) || seen.has(name)) continue;
      seen.add(name);
      const value = name in exampleValues ? exampleValues[name] : declared;
      const declaredType = declaring.PropertyTypes?.[name];
      offered.push({
        name,
        declaredBy: declaring.Name,
        example: value,
        numeric: declaredType !== undefined ? NUMBER_TYPES.has(declaredType) : typeof value === 'number' || typeof declared === 'number',
        ...(declaredType !== undefined && { declaredType }),
      });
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
