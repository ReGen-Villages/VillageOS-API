import {
  ADJUSTABLE_BY_ROLE, buildModelIndex, MEASURED_IN_ROLE, PROPERTY_NAME_ROLE, RESTS_ON_ROLE, SOURCE_STATUS_ROLE, SUBMITTER_ROLE, UNSOURCED_ROLE,
} from '@tendril-ui/tendril';
import type { DerivedDefinition, ModelIndex, VosRelationship, VosThing } from '@tendril-ui/tendril';

const thing = (Id: string, Properties: Record<string, unknown> = {}, more: Partial<VosThing> = {}): VosThing =>
  ({ Id, Name: Id, Properties, ...more });
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId}-${PredicateId}-${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });
const words = (en: string, de: string) => JSON.stringify({ en, de });

const readFromTheStudy = (Term: string): DerivedDefinition =>
  ({ Expression: 'worked out', ReadsAlong: [{ Path: [{ Predicate: 'holds', Direction: 'Incoming', Kind: 'Study' }], Term }] });

export interface StudyDeclared {
  /** What the study holds of its own, over what its kind gives every study. */
  stated?: Record<string, unknown>;
  levels?: Record<string, unknown>;
  maySet?: boolean;
  farmSources?: readonly string[];
  /** Whether the study or its kind states that wheat grows. */
  cropStatedBy?: 'study' | 'Study';
}

/** A study whose levels, crop and roof a submitter may set, and two houses whose storeys are worked out from its levels. */
export function studyModel(
  { stated = {}, levels = {}, maySet = true, farmSources = ['handbook'], cropStatedBy = 'study' }: StudyDeclared = {},
): ModelIndex {
  const named = (property: string, more: Record<string, unknown>) => thing(`${property} name`, { namedProperty: property, ...more });
  const inputs = ['townLevels', 'farmLevels', 'hasRoof'];
  return buildModelIndex(
    [
      ...['is', 'binds', 'holds', 'grows', 'mayBeSetBy', 'ratedAs', 'takenFrom', 'in'].map((id) => thing(id)),
      thing('names', {}, { Name: 'namesPropertyOf' }),
      ...[PROPERTY_NAME_ROLE, ADJUSTABLE_BY_ROLE, SUBMITTER_ROLE, SOURCE_STATUS_ROLE, UNSOURCED_ROLE, RESTS_ON_ROLE, MEASURED_IN_ROLE].map((id) => thing(id)),
      thing('Applicant'), thing('Label', {}, { IsArchetype: true }),
      thing('Study', { townLevels: 2, farmLevels: 3, hasRoof: true }, {
        IsArchetype: true, PropertyTypes: { townLevels: 'vos.Double', farmLevels: 'vos.Double', hasRoof: 'vos.Boolean' },
      }),
      thing('study', stated),
      named('townLevels', {
        wording: words('Town levels', 'Stadtetagen'), explanation: words('Storeys of a town house.', 'Etagen eines Stadthauses.'),
        lowest: 1, highest: 30, stepSize: 0.5, ...levels,
      }),
      named('farmLevels', { wording: words('Farm levels', 'Hofetagen'), lowest: 1, highest: 30, stepSize: 1 }),
      named('hasRoof', { wording: words('Green roof', 'Gründach') }),
      thing('none yet', { wording: words('No source yet', 'Noch keine Quelle') }),
      thing('storeys', { wording: words('storeys', 'Etagen') }),
      thing('handbook', { title: 'House Handbook', address: 'https://example.org/handbook' }),
      thing('second handbook', { title: 'House Handbook', address: 'https://example.org/second-handbook' }),
      thing('wheat'), thing('barley'),
      ...['town', 'farm'].map((name) => thing(`${name} house kind`, {}, {
        IsArchetype: true, DerivedProperties: { storeys: readFromTheStudy(`${name}Levels`) },
      })),
      thing('town house', { storeys: 1.5 }), thing('farm house', { storeys: 2.5 }),
    ],
    [
      edge(PROPERTY_NAME_ROLE, 'binds', 'Label'), edge(ADJUSTABLE_BY_ROLE, 'binds', 'mayBeSetBy'), edge(SUBMITTER_ROLE, 'binds', 'Applicant'),
      edge(SOURCE_STATUS_ROLE, 'binds', 'ratedAs'), edge(UNSOURCED_ROLE, 'binds', 'none yet'),
      edge(RESTS_ON_ROLE, 'binds', 'takenFrom'), edge(MEASURED_IN_ROLE, 'binds', 'in'),
      edge('study', 'is', 'Study'), edge(cropStatedBy, 'grows', 'wheat'),
      ...inputs.flatMap((property) => [
        edge(`${property} name`, 'is', 'Label'), edge(`${property} name`, 'names', 'Study'),
        ...(maySet ? [edge(`${property} name`, 'mayBeSetBy', 'Applicant')] : []),
      ]),
      ...(maySet ? [edge('grows', 'mayBeSetBy', 'Applicant')] : []),
      edge('townLevels name', 'ratedAs', 'none yet'), edge('townLevels name', 'in', 'storeys'),
      ...farmSources.map((source) => edge('farmLevels name', 'takenFrom', source)),
      ...['town', 'farm'].flatMap((name) => [edge(`${name} house`, 'is', `${name} house kind`), edge('study', 'holds', `${name} house`)]),
    ],
  );
}
