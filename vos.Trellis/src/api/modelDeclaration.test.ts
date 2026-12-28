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
  it('names the relationship type and the far-end kind by identifier, with their names to show, and counts the instances carrying each', () => {
    const links = edgesFrom('spring', site());
    expect(links).toContainEqual({ predicate: 'feeds', predicateName: 'feeds', direction: 'out', reaches: 'reservoir', reachesName: 'Reservoir', count: 2 });
    expect(links).toContainEqual({ predicate: 'within', predicateName: 'within', direction: 'in', reaches: 'catchment', reachesName: 'Catchment', count: 1 });
  });

  it('never offers `is`, which types rather than relates', () => {
    expect(edgesFrom('spring', site()).some((link) => link.predicateName === 'is')).toBe(false);
  });

  it('offers a link only where an instance carries it', () => {
    expect(edgesFrom('catchment', site())).toEqual([{ predicate: 'within', predicateName: 'within', direction: 'out', reaches: 'spring', reachesName: 'Spring', count: 1 }]);
    expect(edgesFrom('emptyKind', site())).toEqual([]);
  });

  it('offers the links of the kind its identifier names, never by a name a role also carries', () => {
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
    expect(edgesFrom('spring', modelIndex)).toEqual([{ predicate: 'feeds', predicateName: 'feeds', direction: 'out', reaches: 'reservoir', reachesName: 'Reservoir', count: 1 }]);
    expect(edgesFrom('Spring', modelIndex)).toEqual([]);
  });
});

describe('the kinds offered', () => {
  it('offers every kind with an instance below it by identifier and name, in name order, and no kind without one', () => {
    expect(kindsOffered(site())).toEqual([
      { id: 'catchment', name: 'Catchment' },
      { id: 'feature', name: 'Feature' },
      { id: 'reservoir', name: 'Reservoir' },
      { id: 'source', name: 'Source' },
      { id: 'spring', name: 'Spring' },
    ]);
  });

  it('offers each of two kinds that share a name', () => {
    const modelIndex = buildModelIndex(
      [thing('is', 'is'), thing('tank-a', 'Tank', {}, true), thing('tank-b', 'Tank', {}, true), thing('t1', 'TANK-1'), thing('t2', 'TANK-2')],
      [relationship('i1', 't1', 'is', 'tank-a'), relationship('i2', 't2', 'is', 'tank-b')],
    );
    expect(kindsOffered(modelIndex)).toEqual([{ id: 'tank-a', name: 'Tank' }, { id: 'tank-b', name: 'Tank' }]);
  });
});
