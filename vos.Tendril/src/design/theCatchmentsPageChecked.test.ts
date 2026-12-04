import { describe, it, expect } from 'vitest';
import { buildModelIndex } from '../api/dashboardApi';
import { IS_PREDICATE, type DashboardSpecification } from '../types/dashboard';
import type { VosRelationship, VosThing } from '../types/vos';
import theCatchmentsPage from './theCatchmentsPageChecked.case.json';
import { checkDesign, type DesignCheckContext } from './designFindings';
import { kindHoldsProperty } from './kindHoldsProperty';

const named = (names: string[]) => Object.fromEntries(names.map((name) => [name, 0]));

const things: VosThing[] = [
  { Id: IS_PREDICATE, Name: IS_PREDICATE, Properties: {} },
  ...theCatchmentsPage.model.kinds.map((kind) => ({
    Id: kind.name,
    Name: kind.name,
    IsArchetype: true,
    Properties: named(kind.properties),
    DerivedProperties: named(kind.derivedProperties),
  }) as unknown as VosThing),
];
const relationships = theCatchmentsPage.model.kinds.flatMap((kind) =>
  kind.is.map((above) => ({ Id: `${kind.name}-is-${above}`, SubjectId: kind.name, PredicateId: IS_PREDICATE, TargetId: above, Properties: {} }) as VosRelationship));
const modelIndex = buildModelIndex(things, relationships);

const specification = theCatchmentsPage.specification as unknown as DashboardSpecification;
const context: DesignCheckContext = {
  isKind: (name) => theCatchmentsPage.model.kinds.some((kind) => kind.name === name),
  isPredicate: (name) => theCatchmentsPage.model.predicates.includes(name),
  statesOf: () => undefined,
  propertiesOf: () => undefined,
  holdsProperty: (kind, property) => kindHoldsProperty(kind, property, modelIndex),
  iconsTaken: new Set(),
  compareKind: specification.compare?.archetype,
};

describe('the Catchments page of the test seed', () => {
  const refusalsOf = (page: DashboardSpecification) => checkDesign(page, theCatchmentsPage.name, context).filter((finding) => finding.severity === 'refusal');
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
