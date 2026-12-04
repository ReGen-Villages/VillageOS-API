import { describe, it, expect } from 'vitest';
import type { DashboardSpecification } from '../types/dashboard';
import aPageChecked from './aPageChecked.case.json';
import { checkDesign, type DesignCheckContext } from './designFindings';

const context: DesignCheckContext = {
  isKind: (name) => aPageChecked.model.kinds.includes(name),
  isPredicate: (name) => aPageChecked.model.predicates.includes(name),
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
