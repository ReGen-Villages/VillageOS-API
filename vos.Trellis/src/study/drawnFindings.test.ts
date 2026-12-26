import { describe, expect, it } from 'vitest';
import type { FindingsAnswer } from '../publicPages/answeredFindings';
import { afterReadingAgain, drawnFrom } from './drawnFindings';

const reduceNothing = () => Promise.reject(new Error('no reduction is asked here'));

function answered(over: Partial<FindingsAnswer> = {}): FindingsAnswer {
  return {
    specification: JSON.stringify({ title: 'Site data', sections: [] }),
    scopeId: 'aaaaaaaa-0000-0000-0000-000000000001',
    things: [],
    relationships: [],
    ranges: {},
    awaitsDiscovery: true,
    discoveryStopped: false,
    ...over,
  };
}

const thing = (Id: string) => ({ Id, Name: Id, Properties: {} });
const edge = (SubjectId: string, TargetId: string) =>
  ({ Id: `${SubjectId} to ${TargetId}`, Name: '', SubjectId, PredicateId: 'mark', TargetId, Properties: {} });

describe('what the Data step draws after reading again', () => {
  it('is the very findings already drawn when the read answers the same, so nothing is drawn or asked again', () => {
    const drawn = drawnFrom(answered(), reduceNothing);

    expect(afterReadingAgain(drawn, drawnFrom(answered(), reduceNothing))).toBe(drawn);
  });

  it('is the later findings when the read answers anything different', () => {
    const drawn = drawnFrom(answered(), reduceNothing);
    const later = drawnFrom(answered({ awaitsDiscovery: false }), reduceNothing);

    expect(afterReadingAgain(drawn, later)).toBe(later);
  });

  it('is the very findings already drawn when the read answers the same in another order', () => {
    const drawn = drawnFrom(answered({ things: [thing('a'), thing('b')], relationships: [edge('a', 'b'), edge('b', 'a')] }), reduceNothing);
    const again = drawnFrom(answered({ things: [thing('b'), thing('a')], relationships: [edge('b', 'a'), edge('a', 'b')] }), reduceNothing);

    expect(afterReadingAgain(drawn, again)).toBe(drawn);
  });

  it('carries whether the site awaits discovery as the service answered it', () => {
    expect(drawnFrom(answered({ awaitsDiscovery: true }), reduceNothing).awaitsDiscovery).toBe(true);
    expect(drawnFrom(answered({ awaitsDiscovery: false }), reduceNothing).awaitsDiscovery).toBe(false);
  });
});
