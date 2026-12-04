import { describe, it, expect } from 'vitest';
import seed from '../../../Tests/vos.Tests.Shared/Fixtures/Catchments.seed.json';
import { buildModelIndex } from '../api/dashboardApi';
import { DASHBOARD_SPECIFICATION_PROPERTY, type DashboardSpecification } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import { checkDesign, type DesignCheckContext } from './designFindings';
import { kindHoldsProperty } from './kindHoldsProperty';

const PAGE_NAME = 'Catchments';

const things = (seed.Things as unknown as VosThing[]).map((one) => ({ ...one, Properties: one.Properties ?? {} }));
const relationships = seed.Relationships.map((one) => ({ Id: one.Id, SubjectId: one.Subject, PredicateId: one.Predicate, TargetId: one.Target, Properties: {} }) as VosRelationship);
const modelIndex = buildModelIndex(things, relationships);

const stored = things.find((one) => one.Name === PAGE_NAME && DASHBOARD_SPECIFICATION_PROPERTY in one.Properties)!.Properties[DASHBOARD_SPECIFICATION_PROPERTY] as { value: string };
const specification = JSON.parse(stored.value) as DashboardSpecification;

const context: DesignCheckContext = {
  isKind: (name) => kindHoldsProperty(name, '', modelIndex) !== undefined,
  isPredicate: (name) => modelIndex.predicateNameToId.has(name),
  statesOf: () => undefined,
  propertiesOf: () => undefined,
  holdsProperty: (kind, property) => kindHoldsProperty(kind, property, modelIndex),
  iconsTaken: new Set(),
  compareKind: specification.compare?.archetype,
};

describe('the Catchments page of the test seed', () => {
  const refusalsOf = (page: DashboardSpecification) => checkDesign(page, PAGE_NAME, context).filter((finding) => finding.severity === 'refusal');
  const twoTablesWithoutARowCap = [
    { severity: 'refusal', code: 'tableWithoutARowCap', section: 3, widget: 0 },
    { severity: 'refusal', code: 'tableWithoutARowCap', section: 3, widget: 1 },
  ];

  it('is refused for its two tables without a row cap, and for no property it names', () => {
    expect(refusalsOf(specification)).toEqual(twoTablesWithoutARowCap);
  });

  it('is refused once a binding names a property its kind does not hold', () => {
    const misspelt = JSON.parse(JSON.stringify(specification).replace('"property":"quantityM3"', '"property":"quantityM4"')) as DashboardSpecification;

    expect(refusalsOf(misspelt)).toEqual([{ severity: 'refusal', code: 'namesAnUnknownProperty', section: 0, widget: 3, named: 'quantityM4' }, ...twoTablesWithoutARowCap]);
  });
});
