import { describe, it, expect } from 'vitest';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';
import { edgesFrom, kindsOffered } from './modelDeclaration';

function thing(Id: string, Name: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing {
  return { Id, Name, Properties, IsArchetype };
}
function relationship(Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship {
  return { Id, SubjectId, PredicateId, TargetId, Properties: {} };
}

/**
 * A site model three kinds deep: a Spring is a Source is a Feature. `capacity` is declared on
 * Feature, `flow` on Spring, and `__hidden` is the platform's own. Two springs feed one reservoir;
 * one sits in a catchment.
 */
function site() {
  return buildModelIndex(
    [
      thing('is', 'is'),
      thing('feeds', 'feeds'),
      thing('within', 'within'),
      thing('feature', 'Feature', { capacity: 0 }, true),
      thing('source', 'Source', {}, true),
      thing('spring', 'Spring', { flow: 0, __hidden: true, geometry: 'POINT' }, true),
      thing('reservoir', 'Reservoir', {}, true),
      thing('catchment', 'Catchment', {}, true),
      thing('emptyKind', 'Wellhead', {}, true),
      thing('s1', 'SPRING-1', { flow: 12.5, note: 'seasonal' }),
      thing('s2', 'SPRING-2', { flow: 3 }),
      thing('r1', 'RESERVOIR-1'),
      thing('c1', 'CATCHMENT-1'),
    ],
    [
      relationship('i1', 'spring', 'is', 'source'),
      relationship('i2', 'source', 'is', 'feature'),
      relationship('i3', 's1', 'is', 'spring'),
      relationship('i4', 's2', 'is', 'spring'),
      relationship('i5', 'r1', 'is', 'reservoir'),
      relationship('i6', 'c1', 'is', 'catchment'),
      relationship('e1', 's1', 'feeds', 'r1'),
      relationship('e2', 's2', 'feeds', 'r1'),
      relationship('e3', 'c1', 'within', 's1'),
    ],
  );
}

describe('the links a kind’s instances carry', () => {
  it('names the far-end kind and counts the instances carrying each', () => {
    const links = edgesFrom('Spring', site());
    expect(links).toContainEqual({ predicate: 'feeds', direction: 'out', reaches: 'Reservoir', count: 2 });
    expect(links).toContainEqual({ predicate: 'within', direction: 'in', reaches: 'Catchment', count: 1 });
  });

  it('never offers `is`, which types rather than relates', () => {
    expect(edgesFrom('Spring', site()).some((link) => link.predicate === 'is')).toBe(false);
  });

  it('offers a link only where an instance carries it', () => {
    expect(edgesFrom('Catchment', site())).toEqual([{ predicate: 'within', direction: 'out', reaches: 'Spring', count: 1 }]);
    expect(edgesFrom('Wellhead', site())).toEqual([]);
  });

  it('offers the links of a kind whose role of the same name comes first', () => {
    const modelIndex = buildModelIndex(
      [
        thing('is', 'is'),
        thing('feeds', 'feeds'),
        thing('binds', 'binds'),
        thing('spring-role', 'Spring'),
        thing('spring', 'Spring', {}, true),
        thing('reservoir', 'Reservoir', {}, true),
        thing('s1', 'SPRING-1'),
        thing('r1', 'RESERVOIR-1'),
      ],
      [
        relationship('b1', 'spring-role', 'binds', 'spring'),
        relationship('i1', 's1', 'is', 'spring'),
        relationship('i2', 'r1', 'is', 'reservoir'),
        relationship('e1', 's1', 'feeds', 'r1'),
      ],
    );
    expect(edgesFrom('Spring', modelIndex)).toEqual([{ predicate: 'feeds', direction: 'out', reaches: 'Reservoir', count: 1 }]);
  });
});

describe('the kinds offered', () => {
  it('offers every kind with an instance below it, in name order, and no kind without one', () => {
    expect(kindsOffered(site())).toEqual(['Catchment', 'Feature', 'Reservoir', 'Source', 'Spring']);
  });
});
