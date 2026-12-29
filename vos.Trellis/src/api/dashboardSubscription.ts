import { subscriptionForSpecification as selectorFor, type DashboardSpecification, type SubscriptionSelector } from '@tendril-ui/tendril';
import { LAND_INTAKE_ROLE } from './landIntakeRoles';
import { OUTSIDE_EDITOR_ROLE } from './outsideEditors';

export { NAVIGATION_AND_SETTINGS, bindingsOf, slotsOf } from '@tendril-ui/tendril';

/** A detail card explains the decisions about the Thing it opens on, so every dashboard is sent the roles
 *  binding the decision predicates and the constraint archetype; the predicates themselves arrive along `binds`. */
const DECISION_ROLES_A_DETAIL_CARD_READS = [
  LAND_INTAKE_ROLE.Constraint,
  LAND_INTAKE_ROLE.DecisionSubject,
  LAND_INTAKE_ROLE.Chosen,
  LAND_INTAKE_ROLE.DecidedUnder,
  LAND_INTAKE_ROLE.Refusal,
  LAND_INTAKE_ROLE.Support,
  LAND_INTAKE_ROLE.ConsiderationCause,
  LAND_INTAKE_ROLE.ConsiderationEvidence,
  LAND_INTAKE_ROLE.RefusedCandidate,
];

/** A detail card links the Thing it opens on to the page that edits its kind, so every dashboard is sent both
 *  roles and the pages themselves; the predicate arrives along `binds`. */
export function subscriptionForSpecification(specification: DashboardSpecification, scopeId: string | null): SubscriptionSelector {
  const selector = selectorFor(specification, scopeId, [
    ...DECISION_ROLES_A_DETAIL_CARD_READS,
    ...Object.values(OUTSIDE_EDITOR_ROLE),
    LAND_INTAKE_ROLE.PublicPagePostPause,
    LAND_INTAKE_ROLE.SubmitterProLayoutPage,
    LAND_INTAKE_ROLE.BasemapSource,
  ]);
  return { ...selector, boundTypes: [...(selector.boundTypes ?? []), OUTSIDE_EDITOR_ROLE.Page, LAND_INTAKE_ROLE.BasemapSource] };
}
