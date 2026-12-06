import type { SourcesSpecification, Widget } from '../types/dashboard';
import { effectiveProperties } from '../utils/propertyMapper';
import { thingIdBoundBy, type ModelIndex } from './dashboardApi';
import { bindingsOf } from './pageSelector';

/** One coverage of a page's subject: the source it is read from, and the property names that source provides. */
export interface PageSource {
  name: string;
  attribution: string | null;
  resolved: boolean;
  propertyNames: string[];
}

function along(roleId: string, inbound: boolean, index: ModelIndex): (fromId: string) => string[] {
  const predicateId = thingIdBoundBy(roleId, index);
  const reached = new Map<string, string[]>();
  for (const relationship of predicateId ? (index.relationshipsByPredicate.get(predicateId) ?? []) : []) {
    const [from, to] = inbound ? [relationship.TargetId, relationship.SubjectId] : [relationship.SubjectId, relationship.TargetId];
    const next = reached.get(from);
    if (next) next.push(to);
    else reached.set(from, [to]);
  }
  return (fromId) => reached.get(fromId) ?? [];
}

function textOf(value: unknown): string | null {
  return typeof value === 'string' && value !== '' ? value : null;
}

export function pageSourcesOf(sources: SourcesSpecification | undefined, subjectId: string | null, index: ModelIndex): PageSource[] {
  if (!sources || !subjectId) return [];
  const coveragesOf = along(sources.coverage, true, index);
  const sourcesOf = along(sources.source, false, index);
  const variablesOf = along(sources.variable, false, index);
  const valueOf = (id: string, property: string) => {
    const thing = index.byId.get(id);
    return thing ? effectiveProperties(thing, index)[property] : undefined;
  };
  return coveragesOf(subjectId).flatMap((coverageId) => {
    const resolved = textOf(valueOf(coverageId, sources.resolvedAt)) !== null;
    return sourcesOf(coverageId).flatMap((sourceId) => {
      const source = index.byId.get(sourceId);
      if (!source) return [];
      return [{
        name: source.Name,
        attribution: textOf(valueOf(sourceId, sources.attribution)),
        resolved,
        propertyNames: variablesOf(sourceId).flatMap((variableId) => textOf(valueOf(variableId, sources.propertyName)) ?? []),
      }];
    });
  });
}

function providing(rows: PageSource[], propertyNames: readonly string[]): PageSource[] {
  return rows.filter((row) => row.propertyNames.some((name) => propertyNames.includes(name)));
}

export function sourcesWaitedFor(rows: PageSource[], propertyNames: readonly string[]): string[] {
  return [...new Set(providing(rows, propertyNames).filter((row) => !row.resolved).map((row) => row.name))];
}

export function attributionsToCredit(rows: PageSource[], propertyNames: readonly string[]): string[] {
  return [...new Set(providing(rows, propertyNames).flatMap((row) => (row.resolved && row.attribution ? [row.attribution] : [])))];
}

export function historyPropertiesOf(widgets: readonly Widget[]): string[] {
  return [...new Set(widgets
    .flatMap(bindingsOf)
    .flatMap((binding) => (binding.kind === 'history' ? [binding.property, ...(binding.pairedWith ? [binding.pairedWith.property] : [])] : [])))];
}
