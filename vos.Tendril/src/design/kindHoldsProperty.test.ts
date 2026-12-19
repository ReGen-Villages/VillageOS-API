import { describe, it, expect } from 'vitest';
import { buildModelIndex } from '../api/dashboardApi';
import { IS_PREDICATE } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import { kindHoldsProperty } from './kindHoldsProperty';

const kind = (Id: string, Name: string, Properties: Record<string, unknown> = {}, DerivedProperties?: Record<string, unknown>): VosThing =>
  ({ Id, Name, IsArchetype: true, Properties, ...(DerivedProperties ? { DerivedProperties } : {}) }) as unknown as VosThing;
const is = (SubjectId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-is-${TargetId}`, SubjectId, PredicateId: IS_PREDICATE, TargetId, Properties: {} }) as VosRelationship;

const things: VosThing[] = [
  { Id: IS_PREDICATE, Name: IS_PREDICATE, Properties: {} },
  kind('water-body', 'WaterBody', { geometry: null, footprint: null, name_prefix: 'WB', __geometry_envelope: null, surveyedAt: null }),
  kind('reservoir', 'Reservoir', { capacityM3: 0 }, { fillFraction: {} }),
  { Id: 'reservoir-1', Name: 'RES-1', Properties: { depthMetres: 4 } },
];
const relationships = [is('reservoir', 'water-body'), is('reservoir-1', 'reservoir')];
const modelIndex = buildModelIndex(things, relationships);

describe('whether a kind holds a property', () => {
  it('is yes for a property the kind stores', () => {
    expect(kindHoldsProperty('reservoir', 'capacityM3', modelIndex)).toBe(true);
  });

  it('is yes for a property the kind derives', () => {
    expect(kindHoldsProperty('reservoir', 'fillFraction', modelIndex)).toBe(true);
  });

  it('is yes for a property a kind above it holds', () => {
    expect(kindHoldsProperty('reservoir', 'surveyedAt', modelIndex)).toBe(true);
  });

  it.each(['geometry', 'footprint', 'name_prefix', '__geometry_envelope'])('is yes for %s, which no menu offers', (property) => {
    expect(kindHoldsProperty('water-body', property, modelIndex)).toBe(true);
    expect(kindHoldsProperty('reservoir', property, modelIndex)).toBe(true);
  });

  it('is no for a name neither the kind nor a kind above it holds', () => {
    expect(kindHoldsProperty('reservoir', 'capacityM4', modelIndex)).toBe(false);
    expect(kindHoldsProperty('water-body', 'capacityM3', modelIndex)).toBe(false);
    expect(kindHoldsProperty('reservoir', 'depthMetres', modelIndex)).toBe(false);
    expect(kindHoldsProperty('reservoir', 'constructor', modelIndex)).toBe(false);
  });

  it('is not known for an identifier that is no kind, or a kind\'s name', () => {
    expect(kindHoldsProperty('dam', 'capacityM3', modelIndex)).toBeUndefined();
    expect(kindHoldsProperty('reservoir-1', 'depthMetres', modelIndex)).toBeUndefined();
    expect(kindHoldsProperty('Reservoir', 'capacityM3', modelIndex)).toBeUndefined();
  });

  it('reads only the kind its identifier names, not another kind of the same name', () => {
    const twoNamedAlike = buildModelIndex([...things, kind('reservoir-of-another-model', 'Reservoir', { linerMaterial: '' })], relationships);

    expect(kindHoldsProperty('reservoir', 'linerMaterial', twoNamedAlike)).toBe(false);
    expect(kindHoldsProperty('reservoir-of-another-model', 'linerMaterial', twoNamedAlike)).toBe(true);
  });

  it('is yes for a full path through the kind or a kind above it that declares the name, and no through any other', () => {
    expect(kindHoldsProperty('reservoir', '{water-body}.surveyedAt', modelIndex)).toBe(true);
    expect(kindHoldsProperty('reservoir', '{reservoir}.capacityM3', modelIndex)).toBe(true);
    expect(kindHoldsProperty('reservoir', '{reservoir}.surveyedAt', modelIndex)).toBe(false);
    expect(kindHoldsProperty('water-body', '{reservoir}.capacityM3', modelIndex)).toBe(false);
  });

  it('is no, and ends, where the kinds above form a loop', () => {
    const looped = buildModelIndex(things, [...relationships, is('water-body', 'reservoir')]);

    expect(kindHoldsProperty('reservoir', 'capacityM4', looped)).toBe(false);
    expect(kindHoldsProperty('reservoir', 'surveyedAt', looped)).toBe(true);
  });

  it('passes over a kind above that the model does not hold', () => {
    const withAMissingKind = buildModelIndex(things, [...relationships, is('reservoir', 'kind-the-model-does-not-hold')]);

    expect(kindHoldsProperty('reservoir', 'capacityM4', withAMissingKind)).toBe(false);
    expect(kindHoldsProperty('reservoir', 'surveyedAt', withAMissingKind)).toBe(true);
  });
});
