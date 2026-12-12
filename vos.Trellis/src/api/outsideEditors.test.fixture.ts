import type { VosRelationship, VosThing } from '@tendril-ui/tendril';
import { OUTSIDE_EDITOR_ROLE } from './outsideEditors';

export const SPRING_LEDGER_WORDING = { en: 'Spring ledger', nl: 'Bronnenboek' };

export const thing = (id: string, properties: Record<string, unknown> = {}): VosThing => ({ Id: id, Name: id, Properties: properties });

export const relates = (subjectId: string, predicateId: string, targetId: string): VosRelationship => ({
  Id: `${subjectId} ${predicateId} ${targetId}`, SubjectId: subjectId, PredicateId: predicateId, TargetId: targetId, Properties: {},
});

export function modelWithOutsideEditors(
  furtherThings: VosThing[] = [],
  furtherRelationships: VosRelationship[] = [],
): [VosThing[], VosRelationship[]] {
  return [
    [
      thing('is'), thing('binds'), thing('tendedIn'), thing('OutsidePage'), thing('Spring'), thing('spring one'),
      thing(OUTSIDE_EDITOR_ROLE.Page), thing(OUTSIDE_EDITOR_ROLE.EditedIn),
      thing('SpringLedger', { address: '/springs/{id}', wording: JSON.stringify(SPRING_LEDGER_WORDING) }),
      ...furtherThings,
    ],
    [
      relates(OUTSIDE_EDITOR_ROLE.Page, 'binds', 'OutsidePage'),
      relates(OUTSIDE_EDITOR_ROLE.EditedIn, 'binds', 'tendedIn'),
      relates('SpringLedger', 'is', 'OutsidePage'),
      relates('Spring', 'tendedIn', 'SpringLedger'),
      relates('spring one', 'is', 'Spring'),
      ...furtherRelationships,
    ],
  ];
}
