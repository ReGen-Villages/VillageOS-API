import { effectiveProperties, type ModelIndex } from '@tendril-ui/tendril';

export function placesAreDue(index: ModelIndex): boolean {
  return [...index.byId.values()].some((thing) => {
    const { layoutAskedForAt, placesWorkedOutAt } = effectiveProperties(thing, index);
    const askedForAt = momentOf(layoutAskedForAt);
    const workedOutAt = momentOf(placesWorkedOutAt);
    return askedForAt !== null && (workedOutAt === null || workedOutAt < askedForAt);
  });
}

function momentOf(stated: unknown): number | null {
  const moment = typeof stated === 'string' ? Date.parse(stated) : NaN;
  return Number.isNaN(moment) ? null : moment;
}
