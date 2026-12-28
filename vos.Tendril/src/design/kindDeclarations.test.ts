import { describe, it, expect } from 'vitest';
import { buildModelIndex } from '../api/dashboardApi';
import type { VosRelationship, VosThing } from '../types/vos';
import { unwrapThing } from '../utils/propertyMapper';
import { kindNamed, propertiesOf, statesOf } from './kindDeclarations';

function thing(Id: string, Name: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing {
  return { Id, Name, Properties, IsArchetype };
}
function relationship(Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship {
  return { Id, SubjectId, PredicateId, TargetId, Properties: {} };
}

/**
 * A site model three kinds deep: a Spring is a Source is a Feature. `capacity` is declared on
 * Feature, `flow` on Spring, and `__hidden` is the platform's own.
 */
function site() {
  return buildModelIndex(
    [
      thing('is', 'is'),
      thing('feature', 'Feature', { capacity: 0 }, true),
      thing('source', 'Source', {}, true),
      thing('spring', 'Spring', { flow: 0, __hidden: true, geometry: 'POINT' }, true),
      thing('s1', 'SPRING-1', { flow: 12.5, note: 'seasonal' }),
      thing('s2', 'SPRING-2', { flow: 3 }),
    ],
    [
      relationship('i1', 'spring', 'is', 'source'),
      relationship('i2', 'source', 'is', 'feature'),
      relationship('i3', 's1', 'is', 'spring'),
      relationship('i4', 's2', 'is', 'spring'),
    ],
  );
}

function aRoleBeforeItsKind() {
  return buildModelIndex(
    [thing('binds', 'binds'), thing('spring-role', 'Spring'), thing('spring', 'Spring', { flow: 0 }, true), thing('s1', 'SPRING-1', { flow: 3 })],
    [relationship('b1', 'spring-role', 'binds', 'spring')],
  );
}

describe('the properties a kind declares', () => {
  it('offers a property declared two kinds up with the kind that declares it and its full path', () => {
    const offered = propertiesOf('spring', site());
    expect(offered.find((p) => p.name === 'capacity')).toMatchObject({ declaredBy: 'Feature', reference: '{feature}.capacity' });
    expect(offered.find((p) => p.name === 'flow')).toMatchObject({ declaredBy: 'Spring', reference: '{spring}.flow', numeric: true });
  });

  it('reads an example off an instance rather than the declaration', () => {
    expect(propertiesOf('spring', site()).find((p) => p.name === 'flow')?.example).toBe(12.5);
  });

  it('leaves the platform’s own marks and the geometry out', () => {
    const names = propertiesOf('spring', site()).map((p) => p.name);
    expect(names).not.toContain('__hidden');
    expect(names).not.toContain('geometry');
  });

  it('offers nothing for an identifier that is not a kind', () => {
    expect(propertiesOf('s1', site())).toEqual([]);
    expect(propertiesOf('nowhere', site())).toEqual([]);
  });

  it('offers the properties of a kind named by its identifier, never by its name', () => {
    expect(propertiesOf('spring', aRoleBeforeItsKind()).map((p) => p.name)).toEqual(['flow']);
    expect(propertiesOf('Spring', aRoleBeforeItsKind())).toEqual([]);
  });

  it('offers a name two kinds above each declare once through each, with each kind\'s full path', () => {
    const index = buildModelIndex(
      [thing('is', 'is'), thing('zone', 'Zone', { depth: 2 }, true), thing('field', 'Åker', { depth: 3 }, true), thing('plot', 'Plot', {}, true)],
      [relationship('i1', 'plot', 'is', 'zone'), relationship('i2', 'plot', 'is', 'field')],
    );
    expect(propertiesOf('plot', index).map((p) => [p.reference, p.declaredBy, p.example])).toEqual([['{field}.depth', 'Åker', 3], ['{zone}.depth', 'Zone', 2]]);
  });
});

describe('a kind found by its name', () => {
  it('finds a kind by its name where a role of the same name comes first', () => {
    expect(kindNamed('Spring', aRoleBeforeItsKind())?.Id).toBe('spring');
  });

  it('finds no kind for a name only a role carries', () => {
    expect(kindNamed('Spring', buildModelIndex([thing('spring-role', 'Spring')], []))).toBeUndefined();
  });
});

function reservoirDeclaring(property: string, type: string) {
  return buildModelIndex([thing('is', 'is'), unwrapThing({ Id: 'reservoir', Name: 'Reservoir', Properties: { [property]: { typeInfo: type, value: null } }, IsArchetype: true })], []);
}

describe('the type a kind declares', () => {
  it.each(['vos.Integer', 'vos.LongInteger', 'vos.Double', 'vos.Float', 'vos.Decimal', 'vos.DerivedDecimal', 'vos.DerivedInteger', 'vos.DecimalExpression'])(
    'answers a property declared %s with no value and no Thing held as a number',
    (type) => {
      expect(propertiesOf('reservoir', reservoirDeclaring('capacity', type))).toEqual([
        { name: 'capacity', reference: '{reservoir}.capacity', declaredBy: 'Reservoir', example: null, numeric: true, declaredType: type },
      ]);
    },
  );

  it.each(['vos.String', 'vos.DateTime', 'vos.Boolean', 'vos.Guid', 'vos.IfcGeometry', 'vos.GeoJson', 'vos.Grid', 'vos.DerivedSet'])(
    'answers a property declared %s with the type, and not as a number',
    (type) => {
      expect(propertiesOf('reservoir', reservoirDeclaring('operator', type))).toEqual([
        { name: 'operator', reference: '{reservoir}.operator', declaredBy: 'Reservoir', example: null, numeric: false, declaredType: type },
      ]);
    },
  );

  it('answers no type for a property the kind declares without one', () => {
    expect(propertiesOf('spring', site()).find((p) => p.name === 'flow')?.declaredType).toBeUndefined();
  });
});

describe('the states a kind derives', () => {
  it('lists own and inherited states once each, in name order', () => {
    const states = statesOf({
      OwnRanges: [{ Name: 'dry' }, { Name: 'flowing' }] as never,
      InheritedRanges: [
        { SourceId: 'source', SourceName: 'Source', Ranges: [{ Name: 'flowing' }] as never, Inherited: [
          { SourceId: 'feature', SourceName: 'Feature', Ranges: [{ Name: 'abandoned' }] as never, Inherited: [] },
        ] },
      ],
    });
    expect(states).toEqual(['abandoned', 'dry', 'flowing']);
  });
});
