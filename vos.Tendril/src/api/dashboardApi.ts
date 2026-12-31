/**
 * Dashboard discovery + generic binding resolver.
 *
 * Discovery: a model's pages are the Things beneath the archetype the page role binds, each with a
 * `specification` JSON property. They are found in the already-loaded model store and their
 * specifications parsed here.
 *
 * Resolution: every widget slot is a {@link Binding}. `resolveBinding` maps the
 * generic binding *kind* to a concrete data source — the loaded model for most of
 * them, and for those it cannot answer, the {@link ModelReads} its context
 * carries. Nothing here opens a connection, which is what lets the page a
 * submitter opens with no credential resolve the same specifications the application does.
 * The binding *values* — state names, archetypes, properties — come from the
 * model, never from this file.
 */
import type {
  VosThing,
  VosRelationship,
  TemporalAggregateQuery,
  DerivedDefinition,
  HistoryStep,
  PathStep,
} from '../types/vos';
import {
  DASHBOARD_SPECIFICATION_PROPERTY,
  IS_PREDICATE,
  SCOPE_REFERENCE,
  UTC_OFFSET_PROPERTY,
  type Binding,
  type ComputedColumn,
  type DashboardDescriptor,
  type DashboardSpecification,
  type OriginSource,
  type RelationStep,
  type ScopeEntity,
  type ScopeReference,
  type PropertyFilter,
  type HistoryStepBinding,
} from '../types/dashboard';
import type { ModelReads } from './modelReads';
import type { StateNarrowing } from './stateQuery';
import {
  effectiveProperties, effectiveDerivedDefinitions, effectivePropertyTypes, propertiesByReference, propertyReference, propertyValue,
} from '../utils/propertyMapper';
import { valueOrigin } from '../utils/propertyOrigin';
import { findRange } from '../utils/rangeHelpers';
import { tendrilWord } from '../i18n/words';
import { wordingIn, wordsInLanguage } from '../i18n/termWording';
import { propertiesNamedIn, type NamedFigures } from '../wording/verdictSentence';
import { BASE_LANGUAGE } from '../i18n/languages';
import { compareNamesIn } from './compareNames';
import { BINDS_PREDICATE_NAME, PAGE_ROLE_ID, PREDICATE_ROLE_ID } from './platformRoles';
import {
  NAMED_PROPERTY,
  NAMES_PROPERTY_OF_PREDICATE,
  PROPERTY_NAME_ROLE,
  PROPERTY_NAME_WORDING,
} from './propertyNames';

export type Row = Record<string, unknown>;
/** A value a `value` binding hands over whole: a geometry, a grid. */
type HeldObject = Record<string, unknown>;
export type BindingResult = number | string | Row[] | number[] | HeldObject | null;

export interface ModelIndex {
  byId: Map<string, VosThing>;
  byName: Map<string, VosThing>;
  /** The first declared type of each name, which `byName` misses where a Thing that is not a type
   *  carries the same name and comes first. */
  kindsByName: Map<string, VosThing>;
  /** name → ids of the declared types carrying a name `byName` already answers for. The platform
   *  keeps no name unique, and its type lookup starts from every Thing a name names, so a walk that
   *  started from one of them would lose the members it was sent for the others. Types only: a
   *  surveyed model repeats instance names by the tens of thousands, and nothing `is` an instance. */
  otherTypesByName: Map<string, string[]>;
  relationships: VosRelationship[];
  /** predicate id → the relationships asserting it, so following one predicate reads its own
   *  relationships instead of scanning every relationship in the model. */
  relationshipsByPredicate: Map<string, VosRelationship[]>;
  /** `predicate id:direction` → Thing id → the ids that predicate reaches from it. Built the
   *  first time a walk asks for it and discarded with the index. A per-row binding walks the same
   *  predicate once per row, so grouping its relationships per row would make a page cost grow with the
   *  square of the row count. */
  adjacencyByPredicate: Map<string, Map<string, string[]>>;
  predicateNameToId: Map<string, string>;
  predicateIdToName: Map<string, string>;
  /** archetype id → ids of Things directly `is`-linked to it. */
  isChildren: Map<string, string[]>;
  /** ids of the Things that declared themselves archetypes — read, never inferred from relationships. */
  archetypeIds: Set<string>;
  /** Thing id → ids of the archetypes it is directly `is`-linked to (its parents). Used to
   *  resolve inherited property defaults up the `is`-chain. */
  isParents: Map<string, string[]>;
  /** Archetype name → its instance ids, filled the first time each archetype is asked for and
   *  discarded with the index it belongs to. The walk is over a hierarchy that cannot change
   *  without a new index, and a per-row binding repeats the same question once per row. */
  archetypeMembers: Map<string, Set<string>>;
  /** The model's dashboards by the language they are listed in, parsed the first time they are asked
   *  for and discarded with the index. The navigation and the page both ask, and a specification is
   *  JSON in a property — parsing every one of them twice per model change is work neither reader
   *  needs done again. */
  dashboards: Map<string, DashboardDescriptor[]>;
  /** Archetype id → property → the Thing that names that property there. Built the first time a lever
   *  or an input asks and discarded with the index, because a page offers them on every refresh and
   *  the names change only with the model. */
  propertyNames: Map<string, Map<string, VosThing>> | null;
}

/** Every Thing beneath the root the predicate role binds, so a predicate the model declares is known
 *  before any relationship runs along it. */
function declaredPredicates(
  relationships: readonly VosRelationship[],
  predicateNameToId: ReadonlyMap<string, string>,
  isChildren: ReadonlyMap<string, string[]>,
  byId: ReadonlyMap<string, VosThing>,
): VosThing[] {
  const bindsId = predicateNameToId.get(BINDS_PREDICATE_NAME);
  const root = relationships.find((r) => r.SubjectId === PREDICATE_ROLE_ID && r.PredicateId === bindsId)?.TargetId;
  if (!bindsId || !root) return [];
  const found: VosThing[] = [];
  const seen = new Set<string>([root]);
  const waiting = [...(isChildren.get(root) ?? [])];
  while (waiting.length > 0) {
    const id = waiting.pop()!;
    if (seen.has(id)) continue;
    seen.add(id);
    const held = byId.get(id);
    if (held) found.push(held);
    waiting.push(...(isChildren.get(id) ?? []));
  }
  return found;
}

export function buildModelIndex(things: VosThing[], relationships: VosRelationship[]): ModelIndex {
  const byId = new Map<string, VosThing>();
  const byName = new Map<string, VosThing>();
  const kindsByName = new Map<string, VosThing>();
  const otherTypesByName = new Map<string, string[]>();
  const archetypeIds = new Set<string>();
  for (const t of things) {
    byId.set(t.Id, t);
    if (!byName.has(t.Name)) byName.set(t.Name, t);
    else if (t.IsArchetype) {
      const others = otherTypesByName.get(t.Name);
      if (others) others.push(t.Id);
      else otherTypesByName.set(t.Name, [t.Id]);
    }
    if (t.IsArchetype) {
      archetypeIds.add(t.Id);
      if (!kindsByName.has(t.Name)) kindsByName.set(t.Name, t);
    }
  }
  const predicateNameToId = new Map<string, string>();
  const predicateIdToName = new Map<string, string>();
  const relationshipsByPredicate = new Map<string, VosRelationship[]>();
  for (const r of relationships) {
    const asserted = relationshipsByPredicate.get(r.PredicateId);
    if (asserted) asserted.push(r);
    else relationshipsByPredicate.set(r.PredicateId, [r]);
    const p = byId.get(r.PredicateId);
    if (p) {
      predicateIdToName.set(r.PredicateId, p.Name);
      if (!predicateNameToId.has(p.Name)) predicateNameToId.set(p.Name, r.PredicateId);
    }
  }
  // Precompute the `is`-hierarchy once: children-by-archetype for a
  // transitive walk, rather than a scan of every relationship per query.
  const isId = predicateNameToId.get(IS_PREDICATE);
  const isChildren = new Map<string, string[]>();
  const isParents = new Map<string, string[]>();
  if (isId) {
    for (const r of relationships) {
      if (r.PredicateId !== isId) continue;
      const kids = isChildren.get(r.TargetId);
      if (kids) kids.push(r.SubjectId);
      else isChildren.set(r.TargetId, [r.SubjectId]);
      const parents = isParents.get(r.SubjectId);
      if (parents) parents.push(r.TargetId);
      else isParents.set(r.SubjectId, [r.TargetId]);
    }
  }
  for (const predicate of declaredPredicates(relationships, predicateNameToId, isChildren, byId)) {
    predicateIdToName.set(predicate.Id, predicate.Name);
    if (!predicateNameToId.has(predicate.Name)) predicateNameToId.set(predicate.Name, predicate.Id);
  }
  return {
    byId, byName, kindsByName, otherTypesByName, relationships, relationshipsByPredicate,
    predicateNameToId, predicateIdToName, isChildren, archetypeIds, isParents,
    archetypeMembers: new Map(),
    adjacencyByPredicate: new Map(),
    dashboards: new Map(),
    propertyNames: null,
  };
}

/** Keyed on the two arrays a model is held in, so an index — and everything it went on to
 *  remember — is collected with the model it describes rather than outliving it. */
const indexesByModel = new WeakMap<VosThing[], WeakMap<VosRelationship[], ModelIndex>>();

/** The one index built for a given model, shared by everything that reads it. Two components hold
 *  the same model arrays and would otherwise each walk the whole model on every change; sharing one
 *  index also shares the answers it remembers as they are asked for. */
export function modelIndexFor(things: VosThing[], relationships: VosRelationship[]): ModelIndex {
  let byRelationships = indexesByModel.get(things);
  if (!byRelationships) {
    byRelationships = new WeakMap();
    indexesByModel.set(things, byRelationships);
  }
  const built = byRelationships.get(relationships);
  if (built) return built;
  const index = buildModelIndex(things, relationships);
  byRelationships.set(relationships, index);
  return index;
}

/** Thing id → the ids one predicate reaches from it, in the asked-for direction. */
function adjacency(predicateId: string, inbound: boolean, index: ModelIndex): Map<string, string[]> {
  const key = `${predicateId}:${inbound ? 'in' : 'out'}`;
  const built = index.adjacencyByPredicate.get(key);
  if (built) return built;
  const edges = new Map<string, string[]>();
  for (const r of index.relationshipsByPredicate.get(predicateId) ?? []) {
    const [from, to] = inbound ? [r.TargetId, r.SubjectId] : [r.SubjectId, r.TargetId];
    const next = edges.get(from);
    if (next) next.push(to);
    else edges.set(from, [to]);
  }
  index.adjacencyByPredicate.set(key, edges);
  return edges;
}

/**
 * Ids of the Things that are of the given archetype, **transitively** over the `is`-chain
 * and counting **instances only**. An archetype can be a subtype of another, so a direct-relationship
 * match would miss every real instance under a parent archetype. The walk descends the is-chain; a Thing
 * that declares itself an archetype is a sub-type and is descended into, not counted. Cycle-guarded.
 *
 * Descending on the declaration rather than on "does anything `is` this Thing" is what makes it
 * right for a type with no members yet, which the other rule would return as a row of its own.
 *
 * The answer is remembered on the index and handed out by reference, so callers read it and
 * never write to it.
 */
export function thingIdsOfArchetype(kindId: string, index: ModelIndex): Set<string> {
  const answered = index.archetypeMembers.get(kindId);
  if (answered) return answered;
  const out = instancesBelow(index.byId.has(kindId) ? [kindId] : [], index);
  index.archetypeMembers.set(kindId, out);
  return out;
}

export function predicateIdOf(reference: string, index: ModelIndex): string | undefined {
  return index.predicateIdToName.has(reference) ? reference : undefined;
}

export function relationshipTypeOf(reference: string, index: ModelIndex): { id: string; name: string } | undefined {
  const name = index.predicateIdToName.get(reference);
  return name === undefined ? undefined : { id: reference, name };
}

function typeIdsNamed(name: string, index: ModelIndex): string[] {
  const first = index.byName.get(name);
  return first ? [first.Id, ...(index.otherTypesByName.get(name) ?? [])] : [];
}

export function thingsRelatedTo(subjectId: string, predicateReference: string, index: ModelIndex): VosThing[] {
  const predicateId = predicateIdOf(predicateReference, index);
  if (!predicateId) return [];
  return (adjacency(predicateId, false, index).get(subjectId) ?? []).flatMap((id) => index.byId.get(id) ?? []);
}

/** The Things a role binds, read from the role Thing's own `binds` relationships and never from a name. */
function boundBy(roleId: string, index: ModelIndex): string[] {
  const bindsId = index.predicateNameToId.get(BINDS_PREDICATE_NAME);
  if (!bindsId) return [];
  return adjacency(bindsId, false, index).get(roleId) ?? [];
}

function instancesBelow(typeIds: string[], index: ModelIndex): Set<string> {
  const out = new Set<string>();
  const seen = new Set<string>();          // archetype nodes already descended (cycle guard)
  const frontier = [...typeIds];
  while (frontier.length) {
    const current = frontier.pop()!;
    if (seen.has(current)) continue;
    seen.add(current);
    for (const childId of index.isChildren.get(current) ?? []) {
      if (index.archetypeIds.has(childId)) frontier.push(childId);  // a sub-archetype — descend
      else out.add(childId);                                      // a real instance — count it
    }
  }
  return out;
}

export function thingsOfArchetype(kindId: string, index: ModelIndex): VosThing[] {
  return thingsWithIds(thingIdsOfArchetype(kindId, index), index);
}

export function thingsOfArchetypeBoundBy(roleId: string, index: ModelIndex): VosThing[] {
  const archetype = thingIdBoundBy(roleId, index);
  return archetype ? thingsWithIds(instancesBelow([archetype], index), index) : [];
}

/** The Thing a role binds, or undefined where the model binds nothing under it or more than one Thing. */
export function thingIdBoundBy(roleId: string, index: ModelIndex): string | undefined {
  const bound = boundBy(roleId, index);
  return bound.length === 1 ? bound[0] : undefined;
}

function thingsWithIds(ids: Iterable<string>, index: ModelIndex): VosThing[] {
  const out: VosThing[] = [];
  for (const id of ids) {
    const t = index.byId.get(id);
    if (t) out.push(t);
  }
  return out;
}

/** Discover dashboards from an already-built model index. Prefer this wherever it runs on every
 *  model change, so the caller can share one index across discovery, scope, and binding resolution
 *  instead of rebuilding it for each.
 *
 *  Ordered by name: the archetype walk answers in no order a reader chose, so without this a
 *  dashboard's position in the navigation would move whenever the model changed. */
export function discoverDashboardsFromIndex(index: ModelIndex, language: string = BASE_LANGUAGE): DashboardDescriptor[] {
  const listed = index.dashboards.get(language);
  if (listed) return listed;
  const parsed = index.dashboards.values().next().value;
  if (parsed) {
    const inThisLanguage = [...parsed].sort((a, b) => compareNamesIn(language)(a.name, b.name));
    index.dashboards.set(language, inThisLanguage);
    return inThisLanguage;
  }
  // Every page Thing is listed, including one whose specification did not read. A specification is model data
  // and can be authored wrong; dropping such a Thing here leaves its author a page that never
  // appears and nothing anywhere saying why.
  const found = thingsOfArchetypeBoundBy(PAGE_ROLE_ID, index).map((thing) => ({
    thing,
    specification: parseSpecification(effectiveProperties(thing, index)[DASHBOARD_SPECIFICATION_PROPERTY]),
  }));
  found.sort((a, b) => compareNamesIn(language)(a.thing.Name, b.thing.Name));
  const slugs = found.map((d) => slugOf(d.thing.Name));
  const bearers = new Map<string, number>();
  for (const slug of slugs) bearers.set(slug, (bearers.get(slug) ?? 0) + 1);
  const out = found.map((d, i) => ({
    id: d.thing.Id,
    name: d.thing.Name,
    routeKey: slugs[i] && bearers.get(slugs[i]) === 1 ? slugs[i] : d.thing.Id,
    specification: d.specification,
  }));
  index.dashboards.set(language, out);
  return out;
}

/** A page the platform declares, as the same descriptor a model's `Dashboard` Thing becomes, so the
 *  navigation and the operations page draw both alike. Its id is minted under a prefix no Thing id
 *  carries, and its address is its name's — a name a segment can carry nothing of falls back to that
 *  id, as a Thing's does. A specification that could not be read is kept as null, so the page is listed
 *  and says so rather than going missing. */
export function declaredPageDescriptor(page: { name: string; specification: unknown }): DashboardDescriptor {
  const id = `declared:${page.name}`;
  return { id, name: page.name, routeKey: slugOf(page.name) || id, specification: parseSpecification(page.specification) };
}

/** A Thing's name reduced to what a URL segment can carry: accents folded onto their base letters,
 *  everything else run together with single hyphens. Empty when the name is written in a script
 *  this leaves nothing of, which is why the caller keeps the Thing's id as the fallback. */
function slugOf(name: string): string {
  return name
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
}

export function discoverDashboards(
  things: VosThing[],
  relationships: VosRelationship[],
): DashboardDescriptor[] {
  return discoverDashboardsFromIndex(buildModelIndex(things, relationships));
}

export function parseSpecification(raw: unknown): DashboardSpecification | null {
  let object: unknown = raw;
  if (typeof raw === 'string') {
    try {
      object = JSON.parse(raw);
    } catch {
      return null;
    }
  }
  if (object && typeof object === 'object' && Array.isArray((object as DashboardSpecification).sections)) {
    return object as DashboardSpecification;
  }
  return null;
}

export function scopeEntities(specification: DashboardSpecification, index: ModelIndex, language: string = BASE_LANGUAGE): ScopeEntity[] {
  if (!specification.compare) return [];
  return thingsOfArchetype(specification.compare.archetype, index)
    .map((t) => ({ id: t.Id, name: t.Name }))
    .sort((a, b) => compareNamesIn(language)(a.name, b.name));
}

export interface ResolveContext {
  index: ModelIndex;
  /** The language the page is read in, which orders the names a reader sees listed. English where
   *  none is given. */
  language?: string;
  /** Told what a page description asks that cannot be asked, where the binding then resolves to
   *  nothing. Nobody is told where this is absent. */
  warn?: (warning: string) => void;
  /** Selected compare-entity id, or null for "All". */
  scopeId: string | null;
  /** Archetype of compare entities (for `$scope` averaging + compareEntities). */
  compareArchetype?: string;
  /** Bumped on live events, so a generation of reads is not shared with the one after it. Part of
   *  identity only. */
  nonce?: number;
  /** What answers the questions a loaded model cannot — state membership, a Thing's ranges, a
   *  reduction over history, a model-side service. Supplied by whoever built the context, so this
   *  file resolves the same specifications whether the broker is reachable or not. */
  reads: ModelReads;
  /** The beat a binding the broker answers follows when nothing about its own question moved: the
   *  cadence the page's specification states, and a model reload. Part of identity only. */
  serverRefresh?: number;
  /** How many times each derived state has moved, read once for the page rather than by every
   *  widget on it. A binding the broker answers reads the counts of the states its own answer is
   *  made of, and resolves again only when one of those moved. Part of identity only. */
  stateVersions?: Record<string, number>;
  /** How many loads have replaced the Things the page holds. A binding the broker answers also reads
   *  the page's set — the Thing a verdict judges and the value it states — so it resolves again after
   *  each one. Part of identity only. */
  loadsApplied?: number;
  /** What a writing widget calls once a press was taken, so the page reads again what the press
   *  changed. A write to the model announces itself on the stream; a write the platform records
   *  outside the model — an account — does not, and this is the only word the page gets. */
  wrote?: () => void;
  /** The application's words for an endpoint's refusal, from the whole answer — the roles a press
   *  needs, say — in its own language. Nothing returned, or no function, shows the endpoint's own
   *  `error`. */
  wordRefusal?: (answer: Record<string, unknown>) => string | undefined;
}

function namesInOrder(context: ResolveContext): (a: string, b: string) => number {
  return compareNamesIn(context.language ?? BASE_LANGUAGE);
}

/** The scope as the state and temporal endpoints express it: the selected compare entity as a
 *  container, reached through the predicates the model marks as containment. Both walk outward from
 *  the container, so an inbound scope has no server expression and resolves to nothing here. */
function containerFor(
  scope: ScopeReference | undefined,
  context: ResolveContext,
): { within: string } | null {
  if (!scope || !context.scopeId || scope.direction === 'in') return null;
  return { within: context.scopeId };
}

async function stateMemberIds(state: string, context: ResolveContext): Promise<Set<string>> {
  return new Set((await context.reads.thingsInState(state)).Things?.map((t) => t.Id) ?? []);
}

/** A cell value as a number, or null where it has none — `num`'s rule about what counts as a number,
 *  kept in one place so a widget reading a resolved row cannot answer that question differently from
 *  the resolver that filled it. */
export function nullableNumber(value: unknown): number | null {
  const asNumber = number(value);
  return isNaN(asNumber) ? null : asNumber;
}

/** Members reachable from the scope entity by following a predicate transitively.
 *  The walk is transitive because a scope predicate can nest: the entity relates to
 *  intermediate Things that in turn relate to the ones a widget counts, and a one-hop walk
 *  would stop at the intermediates. The scope entity is never a member of its own scope. */
function scopeMemberIds(scope: ScopeReference | undefined, context: ResolveContext): Set<string> | null {
  if (!scope || !context.scopeId) return null;
  const predicateId = predicateIdOf(scope.viaPredicate, context.index);
  if (!predicateId) return new Set();
  const edges = adjacency(predicateId, scope.direction === 'in', context.index);
  const members = new Set<string>();
  const walked = new Set<string>([context.scopeId]);   // seeded so a cycle back to the scope re-adds nothing
  const frontier = [context.scopeId];
  while (frontier.length) {
    for (const next of edges.get(frontier.pop()!) ?? []) {
      if (walked.has(next)) continue;
      walked.add(next);
      members.add(next);
      frontier.push(next);
    }
  }
  return members;
}

/**
 * A value's number, or NaN when it has none.
 *
 * Text is never parsed, however numeric it looks. The platform states a type for every property
 * and the value it sends already carries that answer — a text property arrives as text, and every
 * numeric type arrives as a number — so parsing would replace an answer with a guess about how the
 * characters look, and read an order number or a door number as a measurement. A specification that
 * compares against a number must therefore write it as one, not as quoted text.
 */
function number(v: unknown): number {
  if (typeof v === 'number') return v;
  if (typeof v === 'boolean') return v ? 1 : 0;
  return NaN;
}

function passesFilters(thing: VosThing, filters: PropertyFilter[] | undefined, index: ModelIndex): boolean {
  if (!filters) return true;
  for (const f of filters) {
    const v = propertyValue(thing, f.property, index);
    switch (f.operator) {
      case '=': if (v !== f.value) return false; break;
      case '!=': if (v === f.value) return false; break;
      case '>': if (!(number(v) > number(f.value))) return false; break;
      case '>=': if (!(number(v) >= number(f.value))) return false; break;
      case '<': if (!(number(v) < number(f.value))) return false; break;
      case '<=': if (!(number(v) <= number(f.value))) return false; break;
      case 'in': if (!Array.isArray(f.value) || !f.value.includes(v)) return false; break;
    }
  }
  return true;
}

/** The Thing a binding names by identifier, or — absent one, or for the `$scope` reference — the
 *  selected compare entity, which inside a computed column is the row's own Thing. A name is never
 *  looked up, since two Things can share one. */
export function referencedThing(reference: string | undefined, context: ResolveContext): VosThing | null {
  if (!reference || reference === SCOPE_REFERENCE) return context.scopeId ? (context.index.byId.get(context.scopeId) ?? null) : null;
  return context.index.byId.get(reference) ?? null;
}

/** The Things one step reaches, whatever derived states the step names. */
function followRelationship(fromIds: string[], step: RelationStep, index: ModelIndex): string[] {
  const predicateId = predicateIdOf(step.predicate, index);
  if (!predicateId) return [];
  const edges = adjacency(predicateId, step.direction === 'in', index);
  const reached = new Set<string>();
  for (const id of fromIds) {
    for (const target of edges.get(id) ?? []) reached.add(target);
  }
  if (!step.archetype) return [...reached];
  const ofArchetype = thingIdsOfArchetype(step.archetype, index);
  return [...reached].filter((id) => ofArchetype.has(id));
}

/** The Things one step of a binding's path reaches from the Things reached so far. */
async function followStep(fromIds: string[], step: RelationStep, context: ResolveContext): Promise<string[]> {
  let ids = followRelationship(fromIds, step, context.index);
  if (step.inState && ids.length) {
    const inState = await stateMemberIds(step.inState, context);
    ids = ids.filter((id) => inState.has(id));
  }
  if (step.notInState && ids.length) {
    const excluded = await stateMemberIds(step.notInState, context);
    ids = ids.filter((id) => !excluded.has(id));
  }
  return ids;
}

export type Lever = {
  term: string;
  memberArchetype?: string;
  direction: 'raise' | 'lower';
  /** The input's name by language, where the model declares one. */
  words?: Readonly<Record<string, string>>;
};

function propertyNamesByArchetype(index: ModelIndex): Map<string, Map<string, VosThing>> {
  if (index.propertyNames) return index.propertyNames;
  const names = new Map<string, Map<string, VosThing>>();
  index.propertyNames = names;
  const predicateId = index.predicateNameToId.get(NAMES_PROPERTY_OF_PREDICATE);
  if (!predicateId) return names;
  const namedArchetypes = adjacency(predicateId, false, index);
  for (const nameId of instancesBelow(boundBy(PROPERTY_NAME_ROLE, index), index)) {
    const name = index.byId.get(nameId);
    if (!name) continue;
    const properties = effectiveProperties(name, index);
    const property = properties[NAMED_PROPERTY];
    if (typeof property !== 'string' || !wordingIn(properties[PROPERTY_NAME_WORDING])) continue;
    for (const archetypeId of namedArchetypes.get(nameId) ?? []) {
      const byProperty = names.get(archetypeId) ?? new Map<string, VosThing>();
      names.set(archetypeId, byProperty);
      byProperty.set(property, name);
    }
  }
  return names;
}

/** The words the nearest archetype up the `is` chain from the holders declares as the property's name. */
function declaredWords(property: string, holderIds: string[], index: ModelIndex): Readonly<Record<string, string>> | undefined {
  const name = nearestPropertyName(property, holderIds, index);
  return name ? wordingIn(effectiveProperties(name, index)[PROPERTY_NAME_WORDING]) ?? undefined : undefined;
}

export function propertyNameOf(thing: VosThing, property: string, index: ModelIndex): VosThing | undefined {
  return nearestPropertyName(property, [thing.Id], index);
}

function nearestPropertyName(property: string, holderIds: string[], index: ModelIndex): VosThing | undefined {
  const names = propertyNamesByArchetype(index);
  const seen = new Set<string>();
  let level = holderIds;
  while (level.length) {
    for (const id of level) {
      const name = names.get(id)?.get(property);
      if (name) return name;
    }
    const above: string[] = [];
    for (const id of level) {
      seen.add(id);
      for (const parentId of index.isParents.get(id) ?? []) if (!seen.has(parentId)) above.push(parentId);
    }
    level = above;
  }
  return undefined;
}

/** One input at the bottom of a derived figure. `heldBy` is the Thing whose value it is; an input a
 *  total reads is held by each member instead, and carries the members' kind and no single holder. */
interface FigureInput {
  figure: string;
  term: string;
  heldBy?: string;
  memberKind?: string;
  /** Whether the figure rises as the input rises, or falls. */
  figureMoves: 'with' | 'against';
  /** The input's name by language, where the model declares one. */
  words?: Readonly<Record<string, string>>;
}

/** An input left out because nothing can say which way it moves the figure: the definition declares
 *  no direction for it, or two routes to it move the figure opposite ways. */
interface InputLeftOut {
  figure: string;
  term: string;
  memberKind?: string;
  reason: 'noDirection' | 'routesDisagree';
}

type Leaf = { term: string; memberKind?: string; sign: 1 | -1 | 0 };

/** Every input at the bottom of a figure's derivation, each with the way the figure moves as it
 *  rises. A term with its own definition is expanded into that definition's terms with the signs
 *  composed, so what is named is what a person could actually change — a term whose definition names
 *  it back is read as a leaf rather than walked forever. A term the definition declares no
 *  direction for is reported with a sign of zero and its subtree is not walked: under a shortfall a
 *  wrong direction is worse than none. Reduction inputs live on each member, so those carry the
 *  members' kind. */
function leafInfluences(
  property: string,
  definitions: Readonly<Record<string, DerivedDefinition>>,
  sign: 1 | -1,
  visiting: Set<string>,
): Leaf[] {
  const definition = definitions[property];
  if (!definition) return [];
  visiting.add(property);
  const rises = new Set(definition.RisesWith ?? []);
  const falls = new Set(definition.FallsWith ?? []);
  const memberKind = definition.Expression === undefined ? definition.RelatedType ?? undefined : undefined;
  const leaves: Leaf[] = [];
  for (const term of definition.Reads ?? []) {
    const direction = rises.has(term) ? 1 : falls.has(term) ? -1 : 0;
    const composed = (sign * direction) as 1 | -1 | 0;
    if (composed === 0 || definition.Expression === undefined) {
      leaves.push({ term, memberKind, sign: composed });
    } else {
      const below = definitions[term] && !visiting.has(term)
        ? leafInfluences(term, definitions, composed, visiting)
        : [];
      leaves.push(...(below.length ? below : [{ term, sign: composed }]));
    }
  }
  visiting.delete(property);
  return leaves;
}

/**
 * The inputs at the bottom of a Thing's derived figures, in the order each derivation reads them:
 * of the one figure named, or of every figure the Thing derives. An input reached along two
 * agreeing routes is named once. One with no declared direction, or whose routes disagree, is left
 * out and reported with the reason, since naming either direction would be taking a side.
 */
export function inputsOf(thing: VosThing, index: ModelIndex, figure?: string): { inputs: FigureInput[]; leftOut: InputLeftOut[] } {
  const definitions = effectiveDerivedDefinitions(thing, index);
  const inputs: FigureInput[] = [];
  const leftOut: InputLeftOut[] = [];
  for (const derived of figure === undefined ? Object.keys(definitions) : [figure]) {
    const routes = new Map<string, Leaf & { reason?: InputLeftOut['reason'] }>();
    for (const leaf of leafInfluences(derived, definitions, 1, new Set())) {
      const key = `${leaf.term}\u0000${leaf.memberKind ?? ''}`;
      const seen = routes.get(key);
      if (!seen) routes.set(key, { ...leaf, ...(leaf.sign === 0 ? { reason: 'noDirection' as const } : {}) });
      else if (seen.sign !== leaf.sign && !seen.reason) Object.assign(seen, { sign: 0, reason: 'routesDisagree' as const });
    }
    for (const leaf of routes.values()) {
      const held = leaf.memberKind !== undefined ? { memberKind: leaf.memberKind } : {};
      if (leaf.reason) {
        leftOut.push({ figure: derived, term: leaf.term, ...held, reason: leaf.reason });
        continue;
      }
      const holderIds = leaf.memberKind !== undefined ? typeIdsNamed(leaf.memberKind, index) : [thing.Id];
      const words = declaredWords(leaf.term, holderIds, index);
      inputs.push({
        figure: derived,
        term: leaf.term,
        ...(leaf.memberKind !== undefined ? held : { heldBy: thing.Id }),
        figureMoves: leaf.sign > 0 ? 'with' : 'against',
        ...(words ? { words } : {}),
      });
    }
  }
  return { inputs, leftOut };
}

export type AbsentInput =
  | { term: string }
  | { term: string; along: PathStep[] }
  | { term: string; heldByEachMemberOfKind: string };

/** An unknown figure read by another is named itself where nothing below it is missing, so a reader
 *  told a figure is unknown is always given something to look at. */
export function absentInputsOf(thing: VosThing, index: ModelIndex, figure: string): AbsentInput[] {
  const definitions = effectiveDerivedDefinitions(thing, index);
  const values = effectiveProperties(thing, index);
  const absent = new Map<string, AbsentInput>();
  const visiting = new Set<string>();

  const missesBelow = (property: string): boolean => {
    const definition = definitions[property];
    let found = false;
    const miss = (input: AbsentInput) => {
      found = true;
      const key = JSON.stringify(input);
      if (!absent.has(key)) absent.set(key, input);
    };
    visiting.add(property);
    if (definition.Expression === undefined) {
      for (const term of definition.Reads ?? []) miss(definition.RelatedType !== undefined ? { term, heldByEachMemberOfKind: definition.RelatedType } : { term });
    } else {
      for (const term of definition.Reads ?? []) {
        if (values[term] != null) continue;
        const followed = definitions[term] !== undefined && !visiting.has(term) && missesBelow(term);
        if (!followed) miss({ term });
      }
      for (const { Path, Term } of definition.ReadsAlong ?? []) {
        if (!thingsAlongPath(thing, Path, index).some((holder) => effectiveProperties(holder, index)[Term] != null))
          miss({ term: Term, along: Path });
      }
    }
    visiting.delete(property);
    return found;
  };

  if (values[figure] == null && definitions[figure] !== undefined) missesBelow(figure);
  return [...absent.values()];
}

export function thingsAlongPath(thing: VosThing, path: PathStep[], index: ModelIndex): VosThing[] {
  let reached = [thing.Id];
  for (const step of path) {
    const predicateId = index.predicateNameToId.get(step.Predicate);
    if (!predicateId) return [];
    const edges = adjacency(predicateId, step.Direction === 'Incoming', index);
    const ofKind = step.Kind === undefined ? undefined : instancesBelow(typeIdsNamed(step.Kind, index), index);
    reached = [...new Set(reached.flatMap((id) => edges.get(id) ?? []))].filter((id) => ofKind === undefined || ofKind.has(id));
  }
  return thingsWithIds(reached, index);
}

/**
 * What would move a judged figure toward leaving the state it holds. The held comparison says which
 * way the result must move — a state held by sitting below its target is left by rising, one held
 * by sitting above it by falling — and each input says which way the figure moves with it.
 */
function leversFor(
  property: string,
  operator: string,
  judged: VosThing,
  index: ModelIndex,
): Lever[] {
  const figureMustRise = operator === '<' || operator === '<=' ? true
    : operator === '>' || operator === '>=' ? false
    : null;
  if (figureMustRise === null) return [];
  return inputsOf(judged, index, property).inputs.map((input) => ({
    term: input.term,
    ...(input.memberKind !== undefined ? { memberArchetype: input.memberKind } : {}),
    direction: (input.figureMoves === 'with') === figureMustRise ? 'raise' as const : 'lower' as const,
    ...(input.words ? { words: input.words } : {}),
  }));
}

/** The Things a binding reads: the one its reference names, or — when it declares a path — the
 *  Things that path reaches from there. A page can only be scoped to one Thing, and what it wants
 *  to say is rarely all on that Thing, so a binding says how to get from the scope to its subject.
 *
 *  Ordered by name, so a walk reaching several reads the same on every refresh whatever order the
 *  relationship list happened to be in. Narrow with a step's `archetype`, `inState` or `notInState`
 *  when a predicate reaches more than the binding means. */
async function thingsReached(
  reference: string | undefined,
  via: RelationStep[] | undefined,
  context: ResolveContext,
): Promise<VosThing[]> {
  const start = referencedThing(reference, context);
  if (!start) return [];
  if (!via?.length) return [start];
  let reached = [start.Id];
  for (const step of via) {
    reached = await followStep(reached, step, context);
    if (!reached.length) return [];
  }
  return reached
    .map((id) => context.index.byId.get(id))
    .filter((t): t is VosThing => !!t)
    .sort((a, b) => namesInOrder(context)(a.Name, b.Name));
}

/**
 * What the model says produced a value: the Things the source path reaches from the one holding it,
 * and when the source was last resolved.
 *
 * A walk reaching several sources names them all and reports no instant. A set of sources resolved
 * at different times has no one instant, and showing one of them would attribute the figure to a
 * source that may not have produced it, which is the mistake an origin exists to prevent.
 */
async function recordedSourceOf(
  carrying: VosThing,
  source: OriginSource | undefined,
  context: ResolveContext,
): Promise<{ source: string | null; resolvedAt: string | null }> {
  if (!source) return { source: null, resolvedAt: null };
  const reached = await thingsReached(carrying.Id, source.via, context);
  if (!reached.length) return { source: null, resolvedAt: null };
  const named = reached.map((t) => t.Name).join(', ');
  if (reached.length > 1 || !source.resolvedAt) return { source: named, resolvedAt: null };
  const resolved = propertyValue(reached[0], source.resolvedAt, context.index);
  return { source: named, resolvedAt: resolved == null ? null : String(resolved) };
}

/** Resolve each computed column once per row, with that row's Thing as the scope — so the binding
 *  a `$scope`-driven widget uses yields this row's own value here. Every row reads through the one
 *  {@link ModelReads} the context carries, which is what keeps a state-reading column at one request
 *  per state rather than one per row. */
async function withComputedColumns(
  rows: Row[],
  computed: ComputedColumn[] | undefined,
  context: ResolveContext,
): Promise<Row[]> {
  if (!computed?.length) return rows;
  return Promise.all(
    rows.map(async (row) => {
      const rowContext: ResolveContext = { ...context, scopeId: (row.id as string) ?? null };
      const values = await Promise.all(computed.map((column) => resolveBinding(column.value, rowContext)));
      computed.forEach((column, i) => (row[column.key] = column.value.kind === 'thingList' ? asRows(values[i]) : asCell(values[i])));
      return row;
    }),
  );
}

/** Substitute the `$scope` placeholder anywhere in a service binding's body with the selected
 *  compare-entity id — the same reference a `property` binding uses, so a model-side service can be
 *  asked for one entity's numbers. With "All" selected the placeholder resolves to null and the
 *  service answers for everything. */
function withScope(body: unknown, scopeId: string | null): unknown {
  if (body === SCOPE_REFERENCE) return scopeId;
  if (Array.isArray(body)) return body.map((item) => withScope(item, scopeId));
  if (body && typeof body === 'object') {
    return Object.fromEntries(
      Object.entries(body as Record<string, unknown>).map(([key, value]) => [key, withScope(value, scopeId)]),
    );
  }
  return body;
}

function selectPath(object: unknown, path?: string): unknown {
  if (!path) return object;
  return path.split('.').reduce<unknown>((acc, key) => {
    if (acc && typeof acc === 'object') return (acc as Record<string, unknown>)[key];
    return undefined;
  }, object);
}

/** The Things an aggregate reduces: the archetype's instances, narrowed to the scope and to the
 *  filters the binding states. Shared with the breakdown a figure opens to, so the rows a reader is
 *  shown are the rows the figure was reduced from rather than a second walk that could disagree.
 *
 *  Starts from the scope's members when there is a scope, not from the archetype: as a per-row
 *  column this asks about one row's handful of members, while the archetype can hold every Thing
 *  the page lists. */
export function aggregateMembers(
  binding: Extract<Binding, { kind: 'aggregate' }>,
  context: ResolveContext,
): VosThing[] {
  const members = scopeMemberIds(binding.scope, context);
  const ofArchetype = thingIdsOfArchetype(binding.archetype, context.index);
  const candidates = members ? [...members].filter((id) => ofArchetype.has(id)) : [...ofArchetype];
  return candidates
    .map((id) => context.index.byId.get(id))
    .filter((t): t is VosThing => !!t && passesFilters(t, binding.where, context.index));
}

/** An aggregate's answer over the members it reduces. A reduction over nothing answers zero, not
 *  nothing: a page asking how much of something there is has its answer when there is none of it. */
export function aggregateValue(
  binding: Extract<Binding, { kind: 'aggregate' }>,
  members: VosThing[],
  context: ResolveContext,
): number {
  if (binding.reduction === 'count') return members.length;
  const values = members
    .map((t) => number(propertyValue(t, binding.property ?? '', context.index)))
    .filter((n) => !isNaN(n));
  if (!values.length) return 0;
  switch (binding.reduction) {
    case 'sum': return values.reduce((a, b) => a + b, 0);
    case 'average': return values.reduce((a, b) => a + b, 0) / values.length;
    case 'min': return Math.min(...values);
    case 'max': return Math.max(...values);
  }
  return 0;
}

/** One value over another, or null where the division has no answer — nothing to divide, or
 *  nothing to divide by. Shared with the breakdown a ratio opens to. */
export function divide(top: number | null, bottom: number | null): number | null {
  if (top === null || bottom === null || bottom === 0) return null;
  return top / bottom;
}

/** One table row for a Thing: its id and name beside the properties it effectively holds, where
 *  the page holds the Thing. A state read answers with an id and a name and nothing else. */
export function rowOfThing(id: string, name: string, context: ResolveContext): Row {
  const held = context.index.byId.get(id);
  return { id, name, ...(held ? propertiesByReference(held, context.index) : {}) };
}

export function resolveBindingOrRefusal(binding: Binding, context: ResolveContext): Promise<BindingResult> {
  return binding.kind === 'history' ? resolveHistory(binding, context) : resolveBinding(binding, context);
}

export async function resolveBinding(binding: Binding, context: ResolveContext): Promise<BindingResult> {
  switch (binding.kind) {
    case 'const':
      return binding.value;

    case 'property':
      return resolveProperty(binding, context);

    case 'aggregate':
      return aggregateValue(binding, aggregateMembers(binding, context), context);

    case 'ratio': {
      const [numerator, denominator] = await Promise.all([
        resolveBinding(binding.numerator, context),
        resolveBinding(binding.denominator, context),
      ]);
      return divide(asNumber(numerator), asNumber(denominator));
    }

    case 'related':
      return resolveRelated(binding, context);

    case 'value':
      return resolveValue(binding, context);

    case 'stateOf':
      return resolveStateOf(binding, context);

    case 'verdict':
      return resolveVerdict(binding, context);

    case 'origin':
      return resolveOrigin(binding, context);

    case 'working':
      return resolveWorking(binding, context);

    case 'compareEntities':
      return resolveCompareEntities(binding, context);

    case 'stateCount':
      return resolveStateCount(binding, context);

    case 'stateList':
      return resolveStateList(binding, context);

    case 'thingList':
      return resolveThingList(binding, context);

    case 'timeseries':
      return resolveTimeseries(binding, context);

    case 'latest': {
      const points = await seriesPoints(binding.series, context);
      return points?.length ? points[points.length - 1] : null;
    }

    case 'service':
      return resolveService(binding, context);

    case 'history':
      // A page read as words and a question nested in another must get nothing for a refusal, not fail whole.
      return resolveHistory(binding, context).catch(() => null);
  }
}

function resolveProperty(binding: Extract<Binding, { kind: 'property' }>, context: ResolveContext): BindingResult {
  if (binding.thing === SCOPE_REFERENCE) {
    if (context.scopeId) {
      const t = context.index.byId.get(context.scopeId);
      return t ? textOrNumber(propertyValue(t, binding.property, context.index)) : null;
    }
    // With no Thing chosen, the figure is the average over every compared Thing.
    const entities = context.compareArchetype ? thingsOfArchetype(context.compareArchetype, context.index) : [];
    const values = entities.map((t) => number(propertyValue(t, binding.property, context.index))).filter((n) => !isNaN(n));
    return values.length ? values.reduce((a, b) => a + b, 0) / values.length : null;
  }
  const t = referencedThing(binding.thing, context);
  return t ? textOrNumber(propertyValue(t, binding.property, context.index)) : null;
}

function textOrNumber(value: unknown): string | number | null {
  if (value === undefined || value === null) return null;
  return typeof value === 'string' ? value : number(value);
}

async function resolveRelated(binding: Extract<Binding, { kind: 'related' }>, context: ResolveContext): Promise<BindingResult> {
  const reached = await thingsReached(binding.thing, binding.via, context);
  if (!reached.length) return null;
  if (binding.identifier) return reached.map((thing) => thing.Id).sort().join(', ');
  const values = reached
    .map((t) => (binding.property ? propertyValue(t, binding.property, context.index) : t.Name))
    .filter((v) => v != null && v !== '');
  if (!values.length) return null;
  if (values.length === 1 && typeof values[0] === 'number') return values[0];
  const distinct = [...new Set(values.map(String))];
  if (distinct.length === 1) return distinct[0];
  const words = distinct.map((value) => wordsInLanguage(wordingIn(value) ?? undefined, context.language ?? BASE_LANGUAGE) ?? value);
  // Sorted so a cell naming several Things reads the same on every refresh, whatever order the relationships arrive in.
  return words.sort(namesInOrder(context)).join(', ');
}

async function resolveValue(binding: Extract<Binding, { kind: 'value' }>, context: ResolveContext): Promise<BindingResult> {
  const reached = await thingsReached(binding.thing, binding.via, context);
  if (reached.length !== 1) return null;
  const held = reached[0];
  return heldAsIs(propertyValue(held, binding.property, context.index), declaredTypeOf(held, propertyReference(binding.property).name, context.index));
}

const GEOJSON_TYPE = 'vos.GeoJson';
export const CHART_SHAPE_TYPE = 'vos.ChartShape';
const DERIVED_VALUE_TYPE = 'vos.DerivedValue';

function declaredTypeOf(held: VosThing, name: string, index: ModelIndex): string | undefined {
  const declared = effectivePropertyTypes(held, index)[name];
  return declared === DERIVED_VALUE_TYPE ? effectiveDerivedDefinitions(held, index)[name]?.PassedType : declared;
}

// The platform sends a shape as its text.
function heldAsIs(value: unknown, declaredType: string | undefined): BindingResult {
  if (declaredType === GEOJSON_TYPE && typeof value === 'string') return geometryIn(value);
  if (declaredType === CHART_SHAPE_TYPE && typeof value === 'string') {
    const inChartUnits = geometryIn(value);
    return inChartUnits && { inChartUnits };
  }
  if (typeof value === 'number' || typeof value === 'string') return value;
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return null;
  return value as HeldObject;
}

function geometryIn(text: string): HeldObject | null {
  try {
    const geometry: unknown = JSON.parse(text);
    return geometry !== null && typeof geometry === 'object' && !Array.isArray(geometry) ? (geometry as HeldObject) : null;
  } catch {
    return null;
  }
}

async function resolveStateOf(binding: Extract<Binding, { kind: 'stateOf' }>, context: ResolveContext): Promise<BindingResult> {
  const t = referencedThing(binding.thing, context);
  if (!t) return null;
  for (const state of binding.states) {
    if ((await stateMemberIds(state, context)).has(t.Id)) return state;
  }
  return null;
}

async function resolveVerdict(binding: Extract<Binding, { kind: 'verdict' }>, context: ResolveContext): Promise<BindingResult> {
  const judged = await thingsReached(binding.thing, binding.via, context);
  if (!judged.length) return [];
  // Every state is asked at once, and once for all judged Things, because unlike `stateOf` no state comes first.
  const membership = await Promise.all(binding.states.map((c) => stateMemberIds(c.state, context)));
  const verdictsOf = await Promise.all(judged.map(async (thing) => {
    const held = binding.states.filter((_, i) => membership[i].has(thing.Id));
    if (!held.length) return [];

    const ranges = await context.reads.thingRanges(thing.Id);
    const properties = effectiveProperties(thing, context.index);
    return held.map((candidate) => {
      // A judging range tests one value, so its first comparison is the one shown; a range with none leaves the verdict without a figure.
      const range = ranges ? findRange(candidate.state, ranges) : undefined;
      const judgedAgainst = range?.Comparisons?.[0];
      const levers = candidate.levers && judgedAgainst
        ? leversFor(judgedAgainst.PropertyName, judgedAgainst.Operator, thing, context.index)
        : [];
      const reads = candidate.reads ?? wordsInLanguage(wordingIn(range?.Wording) ?? undefined, context.language ?? BASE_LANGUAGE);
      const named = propertiesNamedIn(reads ?? '');
      return {
        state: candidate.state,
        reads,
        property: judgedAgainst ? judgedAgainst.PropertyName : null,
        operator: judgedAgainst ? judgedAgainst.Operator : null,
        target: judgedAgainst ? nullableNumber(judgedAgainst.Value) : null,
        value: judgedAgainst ? nullableNumber(properties[judgedAgainst.PropertyName]) : null,
        ...(levers.length ? { levers } : {}),
        ...(named.length ? { figures: figuresOf(thing, named, context.index), figuresOn: thing.Id } : {}),
      };
    });
  }));
  return verdictsOf.flat();
}

function figuresOf(thing: VosThing, names: string[], index: ModelIndex): NamedFigures {
  const properties = effectiveProperties(thing, index);
  const declared = [properties, effectivePropertyTypes(thing, index), effectiveDerivedDefinitions(thing, index)];
  return Object.fromEntries(names
    .filter((name) => declared.some((held) => Object.hasOwn(held, name)))
    .map((name) => [name, textHeld(properties[name]) ?? nullableNumber(properties[name])]));
}

const textHeld = (value: unknown): string | null => (typeof value === 'string' && value !== '' ? value : null);

/** A held state is asked again only when a state changes, so the figures its wording names are read here. */
export function withFiguresOfTheLoadedModel(verdicts: BindingResult, index: ModelIndex): BindingResult {
  const rows = asRows(verdicts);
  if (!rows.some((row) => row.figures)) return verdicts;
  return rows.map((row) => {
    const thing = row.figures ? index.byId.get(String(row.figuresOn)) : undefined;
    return thing ? { ...row, figures: figuresOf(thing, propertiesNamedIn(String(row.reads)), index) } : row;
  });
}

async function resolveOrigin(binding: Extract<Binding, { kind: 'origin' }>, context: ResolveContext): Promise<BindingResult> {
  const carrying = await thingsReached(binding.thing, binding.via, context);
  return Promise.all(carrying.map(async (thing) => {
    const { origin, assumedFrom } = valueOrigin(thing, binding.property, context.index);
    // An assumed value already names the archetype it was inherited from, so only other origins ask the model for a source.
    const recorded = assumedFrom !== null
      ? { source: assumedFrom, resolvedAt: null }
      : await recordedSourceOf(thing, binding.source, context);
    return { origin, reads: binding.reads[origin] ?? null, ...recorded } as Row;
  }));
}

async function resolveWorking(binding: Extract<Binding, { kind: 'working' }>, context: ResolveContext): Promise<BindingResult> {
  const computing = await thingsReached(binding.thing, binding.via, context);
  return computing.flatMap((thing) => {
    const definition = effectiveDerivedDefinitions(thing, context.index)[binding.property];
    if (!definition) return [];
    const terms = definition.Reads ?? [];
    const formula = definition.Expression;
    // A reduction reads each member rather than this Thing, so its row names the members' archetype and gives no value or formula.
    if (formula === undefined) {
      return terms.map((term) => ({
        formula: null,
        term,
        memberArchetype: definition.RelatedType ?? null,
      }) as Row);
    }
    const properties = effectiveProperties(thing, context.index);
    return terms.map((term) => ({
      formula,
      term,
      value: nullableNumber(properties[term]),
    }) as Row);
  });
}

function resolveCompareEntities(binding: Extract<Binding, { kind: 'compareEntities' }>, context: ResolveContext) {
  const entities = context.compareArchetype ? thingsOfArchetype(context.compareArchetype, context.index) : [];
  entities.sort((a, b) => namesInOrder(context)(a.Name, b.Name));
  const rows = entities.map((t) => {
    const row: Row = { id: t.Id, name: t.Name };
    for (const p of binding.properties) row[p] = number(propertyValue(t, p, context.index));
    return row;
  });
  return withComputedColumns(rows, binding.computed, context);
}

async function resolveStateCount(binding: Extract<Binding, { kind: 'stateCount' }>, context: ResolveContext): Promise<BindingResult> {
  const container = containerFor(binding.scope, context);
  const narrowing: StateNarrowing = {
    type: binding.archetype,
    notIn: binding.excludeState ? [binding.excludeState] : undefined,
    ...container,
  };
  // The platform counts before any narrowing done here, so a scope the request cannot carry reads the members and counts them here.
  const members = container ? null : scopeMemberIds(binding.scope, context);
  if (members) {
    const response = await context.reads.thingsInState(binding.state, narrowing);
    return (response.Things ?? []).filter((t) => members.has(t.Id)).length;
  }
  const response = await context.reads.thingsInState(binding.state, { ...narrowing, countOnly: true });
  if (response.Count === undefined) throw new Error(tendrilWord('stateCountMissing', { state: binding.state }));
  return response.Count;
}

/** A state list's rows; given a Thing, only that Thing's row, or none where the list does not hold it. */
export async function resolveStateList(binding: Extract<Binding, { kind: 'stateList' }>, context: ResolveContext, thingId?: string) {
  const container = containerFor(binding.scope, context);
  const members = container ? null : scopeMemberIds(binding.scope, context);
  const response = await context.reads.thingsInState(binding.state, {
    type: binding.archetype,
    thing: thingId,
    // A Thing in a later stage still holds every earlier stage's state, so excluding the next stage's state keeps only the Things that reached this stage and no further.
    notIn: binding.excludeState ? [binding.excludeState] : undefined,
    // A cap the server applied would keep its first rows before the scope is narrowed here, so the cap is applied after narrowing.
    limit: members ? undefined : binding.limit,
    properties: binding.properties,
    ...container,
  });
  let list = response.Things ?? [];
  if (members) {
    list = list.filter((t) => members.has(t.Id));
    if (binding.limit) list = list.slice(0, binding.limit);
  }
  // Rows are what the platform sent, because looking each one up here would make a table of ten rows read every Thing in the model.
  const rows = list.map((reference) => ({ id: reference.Id, name: reference.Name, ...(reference.Properties ?? {}) }) as Row);
  return withComputedColumns(rows, binding.computed, context);
}

async function resolveThingList(binding: Extract<Binding, { kind: 'thingList' }>, context: ResolveContext) {
  let list = thingsOfArchetype(binding.archetype, context.index);
  const members = scopeMemberIds(binding.scope, context);
  if (members) list = list.filter((t) => members.has(t.Id));
  if (binding.via?.length && context.scopeId) {
    const reached = new Set((await thingsReached(SCOPE_REFERENCE, binding.via, context)).map((t) => t.Id));
    list = list.filter((t) => reached.has(t.Id));
  }
  if (binding.where) list = list.filter((t) => passesFilters(t, binding.where, context.index));
  if (binding.inState && list.length) {
    const inState = new Set(((await context.reads.thingsInState(binding.inState, { type: binding.archetype })).Things ?? []).map((t) => t.Id));
    list = list.filter((t) => inState.has(t.Id));
  }
  list.sort((a, b) => namesInOrder(context)(a.Name, b.Name));
  if (binding.limit) list = list.slice(0, binding.limit);
  const rows = list.map((t) => ({ id: t.Id, name: t.Name, ...propertiesByReference(t, context.index) }) as Row);
  return withComputedColumns(rows, binding.computed, context);
}

async function resolveService(binding: Extract<Binding, { kind: 'service' }>, context: ResolveContext): Promise<BindingResult> {
  try {
    const response = await context.reads.fromService(binding.endpoint, withScope(binding.body ?? {}, context.scopeId));
    const picked = selectPath(response, binding.select);
    return (picked ?? null) as BindingResult;
  } catch {
    return null;
  }
}

/** The platform's reduction names, which the binding says in the specification's own words. */
const REDUCTIONS: Record<Extract<Binding, { kind: 'timeseries' }>['reduction'], TemporalAggregateQuery['function']> = {
  count: 'Count', sum: 'Sum', average: 'Average', min: 'Min', max: 'Max',
};

/** How the buckets of one point combine into it. A sum of sums is a sum, counts add, and the least
 *  of the least is the least. An average is missing on purpose: it is not the average of its parts
 *  unless every part holds the same number of members, which nothing here knows. */
const FOLDS: Partial<
  Record<Extract<Binding, { kind: 'timeseries' }>['reduction'], (buckets: number[]) => number>
> = {
  count: (buckets) => buckets.reduce((total, bucket) => total + bucket, 0),
  sum: (buckets) => buckets.reduce((total, bucket) => total + bucket, 0),
  min: (buckets) => Math.min(...buckets),
  max: (buckets) => Math.max(...buckets),
};

/** The platform's bucketed reduction, folded into the points the widget draws. The platform reduces
 *  into buckets that do not overlap; points here do, because each covers `bucketsPerPoint` buckets
 *  and steps one bucket on. A question the platform refuses resolves to nothing rather than to an
 *  empty series, which on a chart reads as "nothing happened". */
async function seriesPoints(
  binding: Extract<Binding, { kind: 'timeseries' }>,
  context: ResolveContext,
): Promise<number[] | null> {
  // The refusals worth saying out loud: every other binding resolving to nothing is a value the
  // model has not got, while these are questions the specification cannot ask, and an author has no other
  // sign of them.
  const kindName = context.index.byId.get(binding.archetype)?.Name ?? binding.archetype;
  if (binding.scope?.direction === 'in') {
    context.warn?.(
      `timeseries over ${kindName}: the platform narrows to what a container reaches, so a ` +
        'scope reaching the other way cannot be asked for.',
    );
    return null;
  }
  const bucketsPerPoint = binding.bucketsPerPoint ?? 1;
  // A point of one bucket is that bucket, whatever the reduction — an average included.
  const fold = bucketsPerPoint === 1 ? (buckets: number[]) => buckets[0] : FOLDS[binding.reduction];
  if (!fold) {
    context.warn?.(
      `timeseries over ${kindName}: an ${binding.reduction} of several buckets is not the ` +
        `${binding.reduction} of their values, so a point cannot be folded up from them.`,
    );
    return null;
  }
  try {
    const answer = await context.reads.aggregate({
      function: REDUCTIONS[binding.reduction],
      memberType: binding.archetype,
      timestampProperty: binding.happenedAt,
      // A count reduces the members themselves, so naming a measure would ask for a value the
      // question is not about.
      measureProperty: binding.reduction === 'count' ? undefined : binding.property,
      // The oldest point covers buckets that start before it does, so the window runs back further
      // than the points do.
      windowSeconds: binding.bucketSeconds * (binding.buckets + bucketsPerPoint - 1),
      bucketSeconds: binding.bucketSeconds,
      ...containerFor(binding.scope, context),
    });
    const buckets = answer?.Buckets ?? [];
    const points: number[] = [];
    for (let oldest = 0; oldest + bucketsPerPoint <= buckets.length; oldest++)
      points.push(fold(buckets.slice(oldest, oldest + bucketsPerPoint)));
    return points;
  } catch {
    return null;
  }
}

/** One bucket is a scalar: a window as wide as its bucket is the trailing-window figure a tile
 *  shows, so a tile and the trace above it are one question asked at two granularities. */
async function resolveTimeseries(
  binding: Extract<Binding, { kind: 'timeseries' }>,
  context: ResolveContext,
): Promise<number[] | number | null> {
  const points = await seriesPoints(binding, context);
  if (points === null) return null;
  if (binding.buckets > 1) return points;
  return points.length ? points[0] : null;
}

/** The platform's reduction over one property's history on the scope entity, as rows keyed the way
 *  the platform keyed the groups. A calendar window is read in the entity's own offset, so it is
 *  not asked until the entity states one. */
async function resolveHistory(
  binding: Extract<Binding, { kind: 'history' }>,
  context: ResolveContext,
): Promise<Row[] | number[] | null> {
  if (!context.scopeId) return null;
  const entity = context.index.byId.get(context.scopeId);
  const offset = entity ? nullableNumber(effectiveProperties(entity, context.index)[UTC_OFFSET_PROPERTY]) : null;
  if (binding.calendarYears !== undefined && offset === null) return null;
  const steps = await resolveSteps(binding.steps, context);
  if (!steps) return null;
  const answer = await context.reads.reduce({
    thingId: context.scopeId,
    property: binding.property,
    ...(binding.windowSeconds !== undefined ? { windowSeconds: binding.windowSeconds } : {}),
    ...(binding.calendarYears !== undefined ? { calendarYears: binding.calendarYears } : {}),
    ...(binding.minimumDaysPerYear !== undefined ? { minimumDaysPerYear: binding.minimumDaysPerYear } : {}),
    ...(offset !== null ? { utcOffsetSeconds: offset } : {}),
    steps,
    ...(binding.bins ? { bins: binding.bins } : {}),
    ...(binding.pairedWith ? { pairedWith: binding.pairedWith } : {}),
  });
  if (binding.answer === 'coverage')
    return [{ samples: answer.Samples, unpairedSamples: answer.UnpairedSamples ?? 0, unusableSamples: answer.UnusableSamples }];
  if (binding.answer === 'countedYears') return answer.CountedYears ?? null;
  return answer.Groups.map((group) => ({ key: group.Key, value: group.Value }));
}

const STEP_PARAMETERS = ['percentile', 'from', 'to', 'threshold'] as const;

/** The steps with every bound parameter resolved to its number. A parameter the model answers nothing
 *  for is a question with no answer, not one asked with nought: the whole binding resolves to nothing. */
async function resolveSteps(steps: HistoryStepBinding[], context: ResolveContext): Promise<HistoryStep[] | null> {
  const resolved: HistoryStep[] = [];
  for (const step of steps) {
    const numeric: HistoryStep = { fold: step.fold, function: step.function };
    for (const name of STEP_PARAMETERS) {
      const given = step[name];
      if (given === undefined) continue;
      const value = typeof given === 'number' ? given : asNumber(await resolveBinding(given, context));
      if (value === null) return null;
      numeric[name] = value;
    }
    if (step.minimumCount !== undefined) numeric.minimumCount = step.minimumCount;
    resolved.push(numeric);
  }
  return resolved;
}

/** The values the loaded model holds for the step parameters bound to it. A state named along a walk is not read,
 *  because the platform answers it, so values the question leaves out can be among these. */
export function heldStepParameters(binding: Extract<Binding, { kind: 'history' }>, context: ResolveContext): unknown[] {
  return binding.steps.flatMap((step) =>
    STEP_PARAMETERS.flatMap((name) => {
      const given = step[name];
      if (typeof given !== 'object' || !('property' in given) || !given.property) return [];
      const { property } = given;
      const start = referencedThing('thing' in given ? given.thing : undefined, context);
      const path = 'via' in given ? (given.via ?? []) : [];
      const reached = path.reduce((ids, along) => followRelationship(ids, along, context.index), start ? [start.Id] : []);
      return reached.map((id) => propertyValue(context.index.byId.get(id)!, property, context.index));
    }));
}

export function asNumber(r: BindingResult): number | null {
  return typeof r === 'number' && !isNaN(r) ? r : null;
}
/** A resolved binding narrowed to what one table cell can hold. A number stays a number so the
 *  column can format and sort it as one; text stays text; a table or a series is not a cell value
 *  and lands empty rather than as its stringified self. */
function asCell(r: BindingResult): number | string | null {
  if (typeof r === 'string') return r;
  return asNumber(r);
}
export function asRows(r: BindingResult): Row[] {
  return Array.isArray(r) && (r.length === 0 || typeof r[0] === 'object') ? (r as Row[]) : [];
}
export function scaledRows(result: BindingResult, scale: number | undefined): BindingResult {
  if (scale === undefined) return result;
  const rows = asRows(result);
  if (rows.length === 0) return result;
  return rows.map((row) => (typeof row.value === 'number' ? { ...row, value: row.value * scale } : row));
}
export function asSeries(r: BindingResult): number[] {
  return Array.isArray(r) && (r.length === 0 || typeof r[0] === 'number') ? (r as number[]) : [];
}

/** Case-insensitive substring filter over table rows. `keys` limits which cells are matched;
 *  omit it to match every value in the row. `cellOf` answers what a cell shows, where that is not the value
 *  it holds. An empty query returns the rows unchanged. */
export function filterRows(
  rows: Row[], query: string | undefined, keys?: string[], cellOf: (row: Row, key: string) => unknown = (row, key) => row[key],
): Row[] {
  const q = (query ?? '').trim().toLowerCase();
  if (!q) return rows;
  return rows.filter((row) => {
    const values = (keys && keys.length ? keys : Object.keys(row)).map((key) => cellOf(row, key));
    return values.some((v) => v != null && String(v).toLowerCase().includes(q));
  });
}
