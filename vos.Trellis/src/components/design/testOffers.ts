import type { BindingContext } from './bindingContext';
import type { Offers } from './designOffers';

/** A catchment model's words for the design tests: springs feed a reservoir, a reservoir supplies a village. Each
 *  kind and relationship type is held by an identifier unlike its name, so a test tells which one was written. */
export function catchmentOffers(compareKind?: string): Offers {
  return {
    kinds: [{ id: 'reservoir-kind', name: 'Reservoir' }, { id: 'spring-kind', name: 'Spring' }, { id: 'village-kind', name: 'Village' }],
    compareKind,
    propertiesOf: (kind) =>
      kind === 'spring-kind'
        ? [
          { name: 'flow', reference: '{spring-kind}.flow', declaredBy: 'Spring', example: 12.5, numeric: true },
          { name: 'name', reference: '{spring-kind}.name', declaredBy: 'Spring', example: 'SPRING-1', numeric: false },
        ]
        : kind === 'reservoir-kind'
          ? [
            { name: 'capacity', reference: '{reservoir-kind}.capacity', declaredBy: 'Reservoir', example: 900, numeric: true },
            { name: 'level', reference: '{store-kind}.level', declaredBy: 'Store', example: 0.4, numeric: true },
          ]
          : [],
    edgesFrom: (kind) =>
      kind === 'spring-kind'
        ? [{ predicate: 'feeds-type', predicateName: 'feeds', direction: 'out', reaches: 'reservoir-kind', reachesName: 'Reservoir', count: 2 }]
        : kind === 'reservoir-kind'
          ? [
            { predicate: 'feeds-type', predicateName: 'feeds', direction: 'in', reaches: 'spring-kind', reachesName: 'Spring', count: 2 },
            { predicate: 'supplies-type', predicateName: 'supplies', direction: 'out', reaches: 'village-kind', reachesName: 'Village', count: 1 },
          ]
          : [],
    predicates: [{ id: 'feeds-type', name: 'feeds' }, { id: 'supplies-type', name: 'supplies' }],
    kindOfThing: (thing) => (thing === 'spring-1' ? 'spring-kind' : undefined),
    membersOf: (kind) => (kind === 'reservoir-kind' ? [{ id: 'reservoir-north', name: 'North reservoir' }, { id: 'reservoir-south', name: 'South reservoir' }] : []),
  };
}

export function catchmentContext(compareKind?: string): BindingContext {
  return {
    offers: catchmentOffers(compareKind),
    statesOf: (kind) => (kind === 'spring-kind' ? ['dry', 'flowing'] : kind === 'reservoir-kind' ? ['full'] : []),
    endpoints: ['intake'],
  };
}
