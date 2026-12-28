import { describe, it, expect } from 'vitest';
import type { DashboardSpecification } from '../types/dashboard';
import aPageChecked from './aPageChecked.case.json';
import { checkDesign, type DesignCheckContext } from './designFindings';

const context: DesignCheckContext = {
  isKind: (kind) => aPageChecked.model.kinds.includes(kind),
  isPredicate: (predicate) => aPageChecked.model.predicates.includes(predicate),
  statesOf: () => undefined,
  propertiesOf: () => undefined,
  holdsProperty: () => undefined,
  iconsTaken: new Set(),
};

describe('the page of the shared case', () => {
  it('is given the findings the case states', () => {
    const findings = checkDesign(aPageChecked.specification as unknown as DashboardSpecification, aPageChecked.name, context);

    expect(findings).toEqual(aPageChecked.findings);
  });
});
