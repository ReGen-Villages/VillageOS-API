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
    expect(kindHoldsProperty('Reservoir', 'capacityM3', modelIndex)).toBe(true);
  });

  it('is yes for a property the kind derives', () => {
    expect(kindHoldsProperty('Reservoir', 'fillFraction', modelIndex)).toBe(true);
  });

  it('is yes for a property a kind above it holds', () => {
    expect(kindHoldsProperty('Reservoir', 'surveyedAt', modelIndex)).toBe(true);
  });

  it.each(['geometry', 'footprint', 'name_prefix', '__geometry_envelope'])('is yes for %s, which no menu offers', (property) => {
    expect(kindHoldsProperty('WaterBody', property, modelIndex)).toBe(true);
    expect(kindHoldsProperty('Reservoir', property, modelIndex)).toBe(true);
  });

  it('is no for a name neither the kind nor a kind above it holds', () => {
    expect(kindHoldsProperty('Reservoir', 'capacityM4', modelIndex)).toBe(false);
    expect(kindHoldsProperty('WaterBody', 'capacityM3', modelIndex)).toBe(false);
    expect(kindHoldsProperty('Reservoir', 'depthMetres', modelIndex)).toBe(false);
    expect(kindHoldsProperty('Reservoir', 'constructor', modelIndex)).toBe(false);
  });

  it('is not known for a name that is no kind', () => {
    expect(kindHoldsProperty('Dam', 'capacityM3', modelIndex)).toBeUndefined();
    expect(kindHoldsProperty('RES-1', 'depthMetres', modelIndex)).toBeUndefined();
  });

  it('is yes where any of the kinds sharing a name holds it', () => {
    const twoNamedAlike = buildModelIndex([...things, kind('reservoir-of-another-model', 'Reservoir', { linerMaterial: '' })], relationships);

    expect(kindHoldsProperty('Reservoir', 'linerMaterial', twoNamedAlike)).toBe(true);
    expect(kindHoldsProperty('Reservoir', 'capacityM3', twoNamedAlike)).toBe(true);
  });

  it('is no, and ends, where the kinds above form a loop', () => {
    const looped = buildModelIndex(things, [...relationships, is('water-body', 'reservoir')]);

    expect(kindHoldsProperty('Reservoir', 'capacityM4', looped)).toBe(false);
    expect(kindHoldsProperty('Reservoir', 'surveyedAt', looped)).toBe(true);
  });

  it('passes over a kind above that the model does not hold', () => {
    const withAMissingKind = buildModelIndex(things, [...relationships, is('reservoir', 'kind-the-model-does-not-hold')]);

    expect(kindHoldsProperty('Reservoir', 'capacityM4', withAMissingKind)).toBe(false);
    expect(kindHoldsProperty('Reservoir', 'surveyedAt', withAMissingKind)).toBe(true);
  });
});
