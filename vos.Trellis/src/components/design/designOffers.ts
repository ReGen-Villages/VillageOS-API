import { propertiesOf, IS_PREDICATE, type ModelIndex, type PropertyCandidate } from '@tendril-ui/tendril';
import type { RelationStep } from '@tendril-ui/tendril';
import { edgesFrom, kindsOffered, type EdgeCandidate, type KindOffer } from '../../api/modelDeclaration';

/**
 * The model's own words, as the binding builder offers them: the readings the Compose page
 * built, remembered per kind for the life of one index, and the kind a path has reached so far —
 * which is what the next hop and the property at the end are offered for. Kinds and relationship
 * types are held by identifier, and their names are what a field shows.
 */
export interface Offers {
  kinds: KindOffer[];
  /** The identifier of the kind the page compares, which is what `$scope` names at the top of a page. */
  compareKind?: string;
  propertiesOf: (kind: string) => PropertyCandidate[];
  edgesFrom: (kind: string) => EdgeCandidate[];
  /** Every relationship type the model holds a relationship under, `is` aside. */
  predicates: { id: string; name: string }[];
  /** The identifier of the kind a Thing is one of, for a binding that reads a Thing by its identifier. */
  kindOfThing: (thing: string) => string | undefined;
  /** The Things directly of a kind, which a choice standing for one of them names by identifier. */
  membersOf: (kind: string) => { id: string; name: string }[];
}

export function offersFor(modelIndex: ModelIndex, compareKind?: string): Offers {
  const properties = new Map<string, PropertyCandidate[]>();
  const edges = new Map<string, EdgeCandidate[]>();
  const remembered = <T>(held: Map<string, T>, kind: string, read: () => T): T => {
    const known = held.get(kind);
    if (known) return known;
    const found = read();
    held.set(kind, found);
    return found;
  };
  return {
    kinds: kindsOffered(modelIndex),
    compareKind,
    propertiesOf: (kind) => remembered(properties, kind, () => propertiesOf(kind, modelIndex)),
    edgesFrom: (kind) => remembered(edges, kind, () => edgesFrom(kind, modelIndex)),
    predicates: [...modelIndex.predicateIdToName]
      .filter(([, name]) => name !== IS_PREDICATE)
      .map(([id, name]) => ({ id, name }))
      .sort((a, b) => a.name.localeCompare(b.name) || a.id.localeCompare(b.id)),
    kindOfThing: (thing) => (modelIndex.byId.has(thing) ? modelIndex.isParents.get(thing)?.[0] : undefined),
    membersOf: (kind) => (modelIndex.isChildren.get(kind) ?? [])
      .map((id) => ({ id, name: modelIndex.byId.get(id)?.Name ?? id }))
      .sort((a, b) => a.name.localeCompare(b.name) || a.id.localeCompare(b.id)),
  };
}

/** The kind at the end of a path from the start kind: what a step states, or else what the links the
 *  model holds say that relationship type reaches from there. Nothing where a step reaches no kind the model
 *  knows, and then no property is offered at the end — a free name is still taken. */
export function kindReachedBy(start: string | undefined, steps: RelationStep[], offers: Offers): string | undefined {
  let kind = start;
  for (const step of steps) {
    if (step.archetype) {
      kind = step.archetype;
      continue;
    }
    if (!kind) return undefined;
    const direction = step.direction ?? 'out';
    const reached = offers.edgesFrom(kind).find((edge) => edge.predicate === step.predicate && edge.direction === direction);
    kind = reached?.reaches;
    if (!kind) return undefined;
  }
  return kind;
}

/** The links of one kind grouped by relationship type, for a list that offers each type once with every
 *  way it runs. */
export function edgesByPredicate(edges: EdgeCandidate[]): Map<string, EdgeCandidate[]> {
  const grouped = new Map<string, EdgeCandidate[]>();
  for (const edge of edges) grouped.set(edge.predicate, [...(grouped.get(edge.predicate) ?? []), edge]);
  return grouped;
}
