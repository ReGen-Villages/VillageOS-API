import { describe, it, expect } from 'vitest';
import { NAVIGATION_AND_SETTINGS, subscriptionForSpecification } from './dashboardSubscription';
import { OUTSIDE_EDITOR_ROLE } from './outsideEditors';
import { LAND_INTAKE_ROLE } from './landIntakeRoles';

describe('the decisions a detail card explains', () => {
  // The card finds each predicate through its role, so the role Things come by id and their bindings are
  // followed last, after every walk the specification takes.
  it('asks every dashboard for the decision roles and follows their bindings', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.ids).toEqual(expect.arrayContaining([
      LAND_INTAKE_ROLE.Constraint,
      LAND_INTAKE_ROLE.DecisionSubject,
      LAND_INTAKE_ROLE.Chosen,
      LAND_INTAKE_ROLE.DecidedUnder,
      LAND_INTAKE_ROLE.Refusal,
      LAND_INTAKE_ROLE.Support,
      LAND_INTAKE_ROLE.ConsiderationCause,
      LAND_INTAKE_ROLE.ConsiderationEvidence,
      LAND_INTAKE_ROLE.RefusedCandidate,
    ]));
    expect(selector.traverse?.at(-1)).toEqual({ predicate: 'binds', direction: 'outgoing', depth: 1 });
    expect(selector.names).toContain('binds');
  });
});

describe('the pause before a page sends an edit', () => {
  it('is asked for by every dashboard, with the Thing its role binds', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.ids).toContain(LAND_INTAKE_ROLE.PublicPagePostPause);
    expect(selector.traverse?.at(-1)).toEqual({ predicate: 'binds', direction: 'outgoing', depth: 1 });
  });
});

describe('the basemap sources a map on a dashboard draws on', () => {
  it('are asked for by every dashboard, with the role that names their kind', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.boundTypes).toContain(LAND_INTAKE_ROLE.BasemapSource);
    expect(selector.ids).toContain(LAND_INTAKE_ROLE.BasemapSource);
  });
});

describe('the page that asks for the places of a study', () => {
  it('is known to every dashboard by its role', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.ids).toContain(LAND_INTAKE_ROLE.SubmitterProLayoutPage);
  });
});

describe('the pages that edit a kind outside the console', () => {
  it('are asked for by every dashboard, with the predicate a kind relates to one along', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.ids).toEqual(expect.arrayContaining([OUTSIDE_EDITOR_ROLE.Page, OUTSIDE_EDITOR_ROLE.EditedIn]));
    expect(selector.boundTypes).toContain(OUTSIDE_EDITOR_ROLE.Page);
    expect(selector.traverse?.at(-1)).toEqual({ predicate: 'binds', direction: 'outgoing', depth: 1 });
  });

  it('are added to what the specification already asks for', () => {
    const selector = subscriptionForSpecification({ title: 'Ops', sections: [] }, null);

    expect(selector.boundTypes).toEqual(expect.arrayContaining(NAVIGATION_AND_SETTINGS.boundTypes!));
  });
});
