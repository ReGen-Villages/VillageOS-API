import type { SourcesSpecification, Widget } from '../types/dashboard';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import { effectiveProperties, propertyReference } from '../utils/propertyMapper';
import { thingIdBoundBy, type ModelIndex } from './dashboardApi';
import { bindingsOf } from './pageSelector';

/** One source with a coverage of a page's subject or of a Thing the subject holds: its credit line for each
 *  licence it needs, whether every one of its coverages resolved, and the property names it provides. */
export interface PageSource {
  name: string;
  credits: string[];
  resolved: boolean;
  propertyNames: string[];
  licences: PageLicence[];
}

export interface PageLicence {
  name: string;
  creditLine: string | null;
  termsAddress: string | null;
  commercialUseAllowed: boolean | null;
  creditRequired: boolean | null;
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

function truthOf(value: unknown): boolean | null {
  return typeof value === 'boolean' ? value : null;
}

export function pageSourcesOf(
  sources: SourcesSpecification | undefined,
  subjectId: string | null,
  index: ModelIndex,
  language: string,
): PageSource[] {
  if (!sources || !subjectId) return [];
  const held = sources.held ? along(sources.held, false, index)(subjectId) : [];
  const coveragesOf = along(sources.coverage, true, index);
  const sourcesOf = along(sources.source, false, index);
  const variablesOf = along(sources.variable, false, index);
  const licencesOf = along(sources.licence, false, index);
  const valueOf = (id: string, property: string) => {
    const thing = index.byId.get(id);
    return thing ? effectiveProperties(thing, index)[property] : undefined;
  };
  const everyCoverageResolved = new Map<string, boolean>();
  for (const coverageId of [subjectId, ...held].flatMap(coveragesOf)) {
    const resolved = textOf(valueOf(coverageId, sources.resolvedAt)) !== null;
    for (const sourceId of sourcesOf(coverageId)) {
      everyCoverageResolved.set(sourceId, (everyCoverageResolved.get(sourceId) ?? true) && resolved);
    }
  }
  return [...everyCoverageResolved].flatMap(([sourceId, resolved]) => {
    const source = index.byId.get(sourceId);
    if (!source) return [];
    return [{
      name: wordsInLanguage(wordingIn(valueOf(sourceId, sources.name)) ?? undefined, language) ?? source.Name,
      credits: licencesOf(sourceId).flatMap((licenceId) => textOf(valueOf(licenceId, sources.credit)) ?? []),
      resolved,
      propertyNames: variablesOf(sourceId).flatMap((variableId) => textOf(valueOf(variableId, sources.propertyName)) ?? []),
      licences: licencesOf(sourceId).map((licenceId) => ({
        name: wordsInLanguage(wordingIn(valueOf(licenceId, sources.name)) ?? undefined, language) ?? index.byId.get(licenceId)?.Name ?? licenceId,
        creditLine: textOf(valueOf(licenceId, sources.credit)),
        termsAddress: sources.termsAddress ? textOf(valueOf(licenceId, sources.termsAddress)) : null,
        commercialUseAllowed: sources.commercialUseAllowed ? truthOf(valueOf(licenceId, sources.commercialUseAllowed)) : null,
        creditRequired: sources.creditRequired ? truthOf(valueOf(licenceId, sources.creditRequired)) : null,
      })),
    }];
  });
}

function providing(rows: PageSource[], propertyNames: readonly string[]): PageSource[] {
  return rows.filter((row) => row.propertyNames.some((name) => propertyNames.includes(name)));
}

export function sourcesWaitedFor(rows: PageSource[], propertyNames: readonly string[]): string[] {
  return [...new Set(providing(rows, propertyNames).filter((row) => !row.resolved).map((row) => row.name))];
}

export function creditsFor(rows: PageSource[], propertyNames: readonly string[]): string[] {
  return [...new Set(providing(rows, propertyNames).flatMap((row) => (row.resolved ? row.credits : [])))];
}

export function propertiesShownBy(widgets: readonly Widget[]): string[] {
  const histories = widgets
    .flatMap(bindingsOf)
    .flatMap((binding) => (binding.kind === 'history' ? [binding.property, ...(binding.pairedWith ? [binding.pairedWith.property] : [])] : []));
  const cells = widgets.flatMap((widget) =>
    widget.type === 'listDetail' ? (widget.detail ?? []).flatMap((field) => (field && 'key' in field ? [field.key] : [])) : []);
  return [...new Set([...histories, ...cells].map((reference) => propertyReference(reference).name))];
}
