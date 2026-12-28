import { asNumber, type BindingState, type RangeBand } from '@tendril-ui/tendril';

export type DrawnClass = { label: string; colour: string; from: number | null; to: number | null };

/** The bands or classes a chart draws, where `bounds` holds each one's `from` then `to` in the written order.
 *  One whose written bound has no answer is left out, because drawn it would read as having no limit on that side. */
export function answeredRanges(stated: RangeBand[] | undefined, bounds: BindingState[]): DrawnClass[] {
  return (stated ?? [])
    .map((entry, at) => ({
      entry,
      from: entry.from ? asNumber(bounds[at * 2]?.value ?? null) : null,
      to: entry.to ? asNumber(bounds[at * 2 + 1]?.value ?? null) : null,
    }))
    .filter(({ entry, from, to }) => (!entry.from || from !== null) && (!entry.to || to !== null))
    .map(({ entry, from, to }) => ({ label: entry.label, colour: entry.colour, from, to }));
}

export function classHolding(classes: readonly DrawnClass[], value: number): DrawnClass | undefined {
  return classes.find((entry) => (entry.from === null || value >= entry.from) && (entry.to === null || value < entry.to));
}
