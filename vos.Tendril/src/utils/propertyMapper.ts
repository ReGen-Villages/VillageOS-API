import { DECLARED_WRITE_KINDS } from '../types/vos';
import { inPrecedenceOrder } from './precedenceOrder';
import type { DeclaredWriteKind, VosThing, VosRelationship, InheritedPropertySet, DerivedDefinition } from '../types/vos';

/** A write kind the platform has a name for. What arrives is model data, so a value outside the set
 *  is left uninterpreted rather than passed on as a declaration nothing can read. */
function isDeclaredWriteKind(value: unknown): value is DeclaredWriteKind {
  return DECLARED_WRITE_KINDS.includes(value as DeclaredWriteKind);
}

/**
 * Unwrap a single typed property value.
 * The Mycelium serializes properties as { typeInfo: "vos.String", value: "..." }.
 * A page works with raw values, so only the `value` field is kept.
 */
function unwrapPropertyValue(v: unknown): unknown {
  if (v !== null && typeof v === 'object' && 'value' in (v as Record<string, unknown>)) {
    return (v as Record<string, unknown>).value;
  }
  return v;
}

/**
 * The write kind each wrapped property was declared with, kept as the values are unwrapped.
 *
 * Read from the same envelope the value comes out of, so a Thing's declaration travels with it
 * rather than needing a second read per property. A property the platform declared nothing about
 * is left out rather than given a kind, which is the difference between the model saying a value
 * was sampled and the model saying nothing at all.
 */
function declaredWriteKinds(
  props: Record<string, unknown> | null | undefined,
): Record<string, DeclaredWriteKind> | undefined {
  if (!props) return undefined;
  const kinds: Record<string, DeclaredWriteKind> = {};
  for (const [key, value] of Object.entries(props)) {
    if (value === null || typeof value !== 'object') continue;
    const declared = (value as Record<string, unknown>).writeKind;
    if (isDeclaredWriteKind(declared)) kinds[key] = declared;
  }
  return Object.keys(kinds).length ? kinds : undefined;
}

function declaredTypes(props: Record<string, unknown> | null | undefined): Record<string, string> | undefined {
  if (!props) return undefined;
  const types: Record<string, string> = {};
  for (const [key, value] of Object.entries(props)) {
    if (value === null || typeof value !== 'object') continue;
    const declared = (value as Record<string, unknown>).typeInfo;
    if (typeof declared === 'string') types[key] = declared;
  }
  return Object.keys(types).length ? types : undefined;
}

/**
 * Unwrap all typed property values in a Properties record.
 */
export function unwrapProperties(
  props: Record<string, unknown> | null | undefined,
): Record<string, unknown> {
  if (!props) return {};
  const result: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(props)) {
    result[key] = unwrapPropertyValue(value);
  }
  return result;
}

/**
 * Recursively unwrap inherited property sets.
 */
function unwrapInheritedPropertySet(
  ips: Record<string, InheritedPropertySet> | null | undefined,
): Record<string, InheritedPropertySet> | undefined {
  if (!ips) return undefined;
  const result: Record<string, InheritedPropertySet> = {};
  for (const [key, set] of Object.entries(ips)) {
    result[key] = {
      ...set,
      Properties: unwrapProperties(set.Properties),
      PropertyWriteKinds: declaredWriteKinds(set.Properties),
      PropertyTypes: declaredTypes(set.Properties),
      Inherited: unwrapInheritedPropertySet(set.Inherited as unknown as Record<string, InheritedPropertySet>) as unknown as Record<string, InheritedPropertySet>,
    };
  }
  return result;
}

/**
 * Transform a VosThing from the API (with typed property wrappers)
 * into the GUI format (with raw property values).
 */
export function unwrapThing(thing: VosThing): VosThing {
  return {
    ...thing,
    Properties: unwrapProperties(thing.Properties),
    PropertyWriteKinds: declaredWriteKinds(thing.Properties),
    PropertyTypes: declaredTypes(thing.Properties),
    InheritedOverrides: unwrapInheritedPropertySet(thing.InheritedOverrides),
  };
}

/** Minimal is-chain lookup effectiveProperties needs to resolve inherited defaults up the `is`-chain. */
export interface IsChainLookup {
  byId: Map<string, VosThing>;
  /** Thing id → the ids of the archetypes it is directly `is`-linked to. */
  isParents: Map<string, string[]>;
}

// Memoize per (model-index identity, Thing identity). The index is rebuilt whenever the model
// changes (buildModelIndex is memoized on things+relationships), so a fresh index correctly
// invalidates every entry — including instances whose inherited defaults changed because an
// *archetype* changed, which a Thing-only key cannot see. Within a stable
// model the index identity holds, preserving the per-Thing memoization.
type ResolvableThing = { Id?: string; Properties: Record<string, unknown>; InheritedOverrides?: Record<string, InheritedPropertySet> };

export interface SourcedValue {
  value: unknown;
  holder: ResolvableThing;
}

interface Sources extends Iterable<[string, SourcedValue]> {
  readonly size: number;
  get(source: string): SourcedValue | undefined;
  has(source: string): boolean;
  keys(): IterableIterator<string>;
  values(): IterableIterator<SourcedValue>;
}

/** Keyed by name, then by the identifier of the kind that first declared it. */
type SourcedByName = ReadonlyMap<string, Sources>;

const NO_SOURCES: SourcedByName = new Map();

/** Almost every value has one source, and a table for each would cost most of the walk's memory. */
class OneSource implements Sources, SourcedValue {
  readonly source: string;
  readonly value: unknown;
  readonly holder: ResolvableThing;

  constructor(source: string, value: unknown, holder: ResolvableThing) {
    this.source = source;
    this.value = value;
    this.holder = holder;
  }

  get size() { return 1; }
  get(source: string): SourcedValue | undefined { return source === this.source ? this : undefined; }
  has(source: string) { return source === this.source; }
  keys() { return [this.source].values(); }
  values() { return [this as SourcedValue].values(); }
  [Symbol.iterator]() { return [[this.source, this as SourcedValue] as [string, SourcedValue]].values(); }
}

function oneSource(source: string, entry: SourcedValue): OneSource {
  return entry instanceof OneSource && entry.source === source ? entry : new OneSource(source, entry.value, entry.holder);
}

function perModelCache<T>(): (lookup: IsChainLookup, thing: object, compute: () => T) => T {
  const cache = new WeakMap<object, WeakMap<object, T>>();
  return (lookup, thing, compute) => {
    let perModel = cache.get(lookup);
    if (!perModel) { perModel = new WeakMap(); cache.set(lookup, perModel); }
    const found = perModel.get(thing);
    if (found !== undefined || perModel.has(thing)) return found as T;
    const answer = compute();
    perModel.set(thing, answer);
    return answer;
  };
}

const sourcedCache = perModelCache<SourcedByName>();
const effectiveCache = perModelCache<Readonly<Record<string, unknown>>>();
const byReferenceCache = perModelCache<Readonly<Record<string, unknown>>>();

export interface PropertyLookups {
  lookedUp(thingId: string, name: string): void;
  /** Told apart from a lookup, because making a row reads every value whichever of them the row's reader takes. */
  madeARow(thingId: string, names: ReadonlySet<string>): void;
}

const lookupsTold = new WeakMap<IsChainLookup, PropertyLookups>();

/** From here on, each property name looked up in the model `lookup` holds is told to `told`. */
export function tellOfPropertiesLookedUp(lookup: IsChainLookup, told: PropertyLookups): void {
  lookupsTold.set(lookup, told);
}

function tellOf(name: string, thing: { Id?: string }, lookup: IsChainLookup): void {
  if (thing.Id !== undefined) lookupsTold.get(lookup)?.lookedUp(thing.Id, name);
}

function tellingOfEachName<View extends object>(view: View, thing: { Id?: string }, lookup: IsChainLookup): View {
  if (!lookupsTold.has(lookup)) return view;
  const tell = (name: string | symbol) => { if (typeof name === 'string') tellOf(name, thing, lookup); };
  return new Proxy(view, {
    get(held, name) { tell(name); return Reflect.get(held, name); },
    has(held, name) { tell(name); return Reflect.has(held, name); },
    getOwnPropertyDescriptor(held, name) { tell(name); return Reflect.getOwnPropertyDescriptor(held, name); },
  });
}

export function propertyReference(reference: string): { source?: string; name: string } {
  const path = /^\{([^}]+)\}\.(.+)$/.exec(reference);
  return path ? { source: path[1], name: path[2] } : { name: reference };
}

export function fullPath(source: string, name: string): string {
  return `{${source}}.${name}`;
}

/** Flatten an override tree onto `merged`, farther override-sources first, the SourceName last in precedence order winning. */
function collectOverrides(sets: Record<string, InheritedPropertySet> | undefined, merged: Record<string, unknown>): void {
  eachOverrideSet(sets, (set) => Object.assign(merged, set.Properties));
}

function eachOverrideSet(sets: Record<string, InheritedPropertySet> | undefined, visit: (set: InheritedPropertySet) => void): void {
  if (!sets) return;
  const ordered = Object.values(sets).sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName));
  for (const set of ordered) {
    eachOverrideSet(set.Inherited as unknown as Record<string, InheritedPropertySet>, visit);
    visit(set);
  }
}

/**
 * What a Thing states for itself: its own properties and its override store, own winning, and never the
 * `is` chain. A value written for a name the archetype declares is kept in the override store rather than
 * among the own properties, so a reader of own properties alone finds every such value absent — a saved
 * port read as an input named after its Thing. Distinct from effectiveProperties, which resolves the chain
 * and so would hand a member every default its archetype carries, marks included. Call unwrapThing first.
 */
export function statedProperties(thing: ResolvableThing): Record<string, unknown> {
  const stated: Record<string, unknown> = {};
  collectOverrides(thing.InheritedOverrides, stated);
  Object.assign(stated, thing.Properties);
  return stated;
}

/** Call unwrapThing first, which keeps the types. */
export function statedPropertyTypes(thing: ResolvableThing & TypedLayer): Record<string, string> {
  const types: Record<string, string | null> = {};
  eachOverrideSet(thing.InheritedOverrides, (set) => takeTypesOf(set, types));
  takeTypesOf(thing, types);
  return Object.fromEntries(Object.entries(types).filter((entry): entry is [string, string] => entry[1] !== null));
}

/** A name two kinds each declare is left out, as the platform reads it as ambiguous. Call unwrapThing
 *  first. The result is a shared cache entry, frozen. */
export function effectiveProperties(
  thing: ResolvableThing,
  lookup: IsChainLookup,
): Readonly<Record<string, unknown>> {
  return tellingOfEachName(effectiveWith(thing, lookup, new Set()), thing, lookup);
}

function effectiveWith(thing: ResolvableThing, lookup: IsChainLookup, visiting: Set<string>): Readonly<Record<string, unknown>> {
  return effectiveCache(lookup, thing, () => {
    const parents = parentsOf(thing, lookup);
    if (!parents && !thing.InheritedOverrides) return Object.freeze({ ...thing.Properties });
    const kind = theOneKindItAgreesWith(thing, parents, lookup, visiting);
    if (kind) {
      const view: Record<string, unknown> = { ...kind.view };
      putStored(view, thing);
      return Object.freeze(Object.assign(view, thing.Properties));
    }
    const view: Record<string, unknown> = {};
    for (const [name, sources] of sourcedValues(thing, lookup, visiting)) {
      if (sources.size === 1) view[name] = sources.values().next().value!.value;
    }
    return Object.freeze(Object.assign(view, thing.Properties));
  });
}

interface WhatTheKindGives {
  view: Readonly<Record<string, unknown>>;
  sources: SourcedByName;
  paths: readonly (readonly [path: string, name: string, value: unknown])[];
}

const whatTheKindGivesCache = perModelCache<WhatTheKindGives | null>();

function parentsOf(thing: ResolvableThing, lookup: IsChainLookup): string[] | undefined {
  const parents = thing.Id ? lookup.isParents.get(thing.Id) : undefined;
  return parents?.length ? parents : undefined;
}

/**
 * Almost every Thing is of one kind that gives each name one source, so such a Thing reads as its kind's values
 * with its own on top and builds no table of where each value came from. It qualifies only where each value it
 * stores against a kind goes to the one source the kind gives that name, which is what keeps the answers equal.
 */
function theOneKindItAgreesWith(
  thing: ResolvableThing, parents: string[] | undefined, lookup: IsChainLookup, visiting: Set<string>,
): WhatTheKindGives | undefined {
  if (parents?.length !== 1) return undefined;
  const kind = lookup.byId.get(parents[0]);
  if (!kind || visiting.has(kind.Id)) return undefined;
  const given = whatTheKindGivesCache(lookup, kind, () => whatTheKindGives(kind, thing.Id!, lookup, visiting));
  if (!given) return undefined;
  if (thing.InheritedOverrides) {
    for (const set of Object.values(thing.InheritedOverrides)) {
      if (set.Inherited && Object.keys(set.Inherited).length > 0) return undefined;
      for (const name in set.Properties) if (!given.sources.get(name)?.has(set.SourceId)) return undefined;
    }
  }
  return given;
}

function whatTheKindGives(kind: VosThing, member: string, lookup: IsChainLookup, visiting: Set<string>): WhatTheKindGives | null {
  const sources = sourcedValues(kind, lookup, visiting);
  for (const held of sources.values()) if (held.size !== 1) return null;
  visiting.add(member);
  const view = effectiveWith(kind, lookup, visiting);
  visiting.delete(member);
  const paths = [...sources].map(([name, held]) => {
    const [source, { value }] = held[Symbol.iterator]().next().value!;
    return [fullPath(source, name), name, value] as const;
  });
  return { view, sources, paths };
}

function putStored(view: Record<string, unknown>, thing: ResolvableThing): void {
  if (!thing.InheritedOverrides) return;
  const sets = Object.values(thing.InheritedOverrides);
  if (sets.length > 1) sets.sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName));
  for (const set of sets) Object.assign(view, set.Properties);
}

/** Each inherited value also under its full path, so a row indexed by a binding's reference finds it. */
export function propertiesByReference(
  thing: ResolvableThing,
  lookup: IsChainLookup,
): Readonly<Record<string, unknown>> {
  const row = everyValueByReference(thing, lookup);
  if (thing.Id !== undefined) {
    lookupsTold.get(lookup)?.madeARow(thing.Id, new Set(Object.keys(row).map((reference) => propertyReference(reference).name)));
  }
  return row;
}

function everyValueByReference(thing: ResolvableThing, lookup: IsChainLookup): Readonly<Record<string, unknown>> {
  return byReferenceCache(lookup, thing, () => {
    const view: Record<string, unknown> = { ...effectiveWith(thing, lookup, new Set()) };
    const parents = parentsOf(thing, lookup);
    if (!parents && !thing.InheritedOverrides) return Object.freeze(view);
    const kind = theOneKindItAgreesWith(thing, parents, lookup, new Set());
    if (kind) {
      const stored: Record<string, unknown> = {};
      putStored(stored, thing);
      const own = thing.Properties ?? {};
      for (const [path, name, value] of kind.paths) {
        view[path] = Object.hasOwn(stored, name) ? stored[name] : Object.hasOwn(own, name) ? own[name] : value;
      }
      return Object.freeze(view);
    }
    for (const [name, sources] of sourcedValues(thing, lookup, new Set())) {
      for (const [source, { value }] of sources) if (source !== thing.Id) view[fullPath(source, name)] = value;
    }
    return Object.freeze(view);
  });
}

export function propertyValue(thing: ResolvableThing, reference: string, lookup: IsChainLookup): unknown {
  const { source, name } = propertyReference(reference);
  if (source === undefined) return effectiveProperties(thing, lookup)[name];
  return sourcedValue(thing, source, name, lookup)?.value;
}

export function sourcedValue(thing: ResolvableThing, source: string, name: string, lookup: IsChainLookup): SourcedValue | undefined {
  tellOf(name, thing, lookup);
  return sourcedValues(thing, lookup, new Set()).get(name)?.get(source);
}

/** The identifiers of the kinds a name reaches the Thing from, the Thing itself where it declares the name first. */
export function sourcesOf(thing: ResolvableThing, name: string, lookup: IsChainLookup): string[] {
  tellOf(name, thing, lookup);
  return [...(sourcedValues(thing, lookup, new Set()).get(name)?.keys() ?? [])].sort();
}

/** None where the Thing holds the name itself, since its own value answers then. */
export function pathsOfName(thing: ResolvableThing, name: string, lookup: IsChainLookup): string[] {
  tellOf(name, thing, lookup);
  if (Object.hasOwn(thing.Properties ?? {}, name)) return [];
  return sourcesOf(thing, name, lookup).map((source) => fullPath(source, name));
}

export function readsAsAmbiguous(thing: ResolvableThing, name: string, lookup: IsChainLookup): boolean {
  return pathsOfName(thing, name, lookup).length > 1;
}

/** Siblings merge in precedence order, so two routes to one source resolve the same way whatever order they arrive in. */
function sourcedValues(thing: ResolvableThing, lookup: IsChainLookup, visiting: Set<string>): SourcedByName {
  return sourcedCache(lookup, thing, () => {
    let merged: Map<string, Sources> | undefined;
    let shared = NO_SOURCES;
    const owned = new Set<string>();
    const writable = (): Map<string, Sources> => (merged ??= new Map(shared));
    const set = (name: string, source: string, entry: SourcedValue) => {
      const all = writable();
      const held = all.get(name);
      if (!held || (held.size === 1 && held.has(source))) { all.set(name, oneSource(source, entry)); owned.add(name); return; }
      if (!owned.has(name) || held instanceof OneSource) { all.set(name, new Map(held)); owned.add(name); }
      (all.get(name) as Map<string, SourcedValue>).set(source, entry);
    };

    let parents = 0;
    foldInAncestors(thing, lookup, visiting, (parent) => {
      const inherited = sourcedValues(parent, lookup, visiting);
      if (parents++ === 0) { shared = inherited; return; }
      for (const [name, sources] of inherited) {
        const held = (merged ?? shared).get(name);
        if (!held) writable().set(name, sources);
        else for (const [source, entry] of sources) if (held.get(source) !== entry) set(name, source, entry);
      }
    });

    for (const [name, value] of Object.entries(thing.Properties ?? {})) {
      const inherited = (merged ?? shared).get(name);
      if (!inherited) { writable().set(name, new OneSource(thing.Id ?? '', value, thing)); owned.add(name); }
      else if (inherited.size === 1) set(name, inherited.keys().next().value!, { value, holder: thing });
    }
    if (thing.InheritedOverrides) {
      for (const [name, sources] of storedValues(thing.InheritedOverrides)) {
        for (const [source, value] of sources) set(name, source, { value, holder: thing });
      }
    }
    return merged ?? shared;
  });
}

/** A nested set is a farther source on the same route, so a name both hold belongs to the farther source and takes the nearer value. */
function storedValues(sets: Record<string, InheritedPropertySet> | undefined): Map<string, Map<string, unknown>> {
  const stored = new Map<string, Map<string, unknown>>();
  if (!sets) return stored;
  for (const set of Object.values(sets).sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName))) {
    const farther = storedValues(set.Inherited);
    for (const [name, value] of Object.entries(set.Properties ?? {})) {
      const reached = farther.get(name);
      if (reached) for (const source of reached.keys()) reached.set(source, value);
      else farther.set(name, new Map([[set.SourceId, value]]));
    }
    for (const [name, sources] of farther) {
      const held = stored.get(name);
      if (held) for (const [source, value] of sources) held.set(source, value);
      else stored.set(name, sources);
    }
  }
  return stored;
}

type TypedLayer = { Properties: Record<string, unknown>; PropertyTypes?: Record<string, string> };

/**
 * The platform type each of a Thing's effective properties arrives with: the type of the layer
 * {@link effectiveProperties} takes the value from, in the same order. A value that arrives with no
 * type has none here, whatever a layer beneath it declared. Call unwrapThing first.
 */
export function effectivePropertyTypes(
  thing: ResolvableThing & TypedLayer,
  lookup: IsChainLookup,
): Readonly<Record<string, string>> {
  const types = resolveTypes(thing, lookup, new Set());
  const known = Object.fromEntries(Object.entries(types).filter((entry): entry is [string, string] => entry[1] !== null));
  return tellingOfEachName(known, thing, lookup);
}

function resolveTypes(thing: ResolvableThing & TypedLayer, lookup: IsChainLookup, visiting: Set<string>): Record<string, string | null> {
  const merged: Record<string, string | null> = {};
  foldInAncestors(thing, lookup, visiting, (parent) => Object.assign(merged, resolveTypes(parent, lookup, visiting)));
  eachOverrideSet(thing.InheritedOverrides, (set) => takeTypesOf(set, merged));
  takeTypesOf(thing, merged);
  return merged;
}

function takeTypesOf(layer: TypedLayer, merged: Record<string, string | null>): void {
  for (const name of Object.keys(layer.Properties)) merged[name] = layer.PropertyTypes?.[name] ?? null;
}

/**
 * Fold each archetype a Thing `is` into a merged view, farthest ancestor first so a nearer one
 * overwrites a farther one, and same-distance siblings in `Name` order so two declaring the same key
 * always resolve the same way. `visiting` guards against a malformed `is`-cycle.
 */
function foldInAncestors(
  thing: { Id?: string },
  lookup: IsChainLookup,
  visiting: Set<string>,
  fold: (parent: VosThing) => void,
): void {
  const parents = (thing.Id ? lookup.isParents.get(thing.Id) ?? [] : [])
    .map((id) => lookup.byId.get(id))
    .filter((p): p is VosThing => !!p && !visiting.has(p.Id))
    .sort((a, b) => inPrecedenceOrder(a.Name, b.Name));
  if (!parents.length || !thing.Id) return;
  visiting.add(thing.Id);
  for (const parent of parents) fold(parent);
  visiting.delete(thing.Id);
}

/**
 * The derived definitions a Thing resolves: its own, plus those of the archetypes it `is`, nearer
 * winning. The same `is` walk {@link effectiveProperties} makes, because a definition is declared once
 * on the Thing that owns it and every member resolves it through that chain — a member computing its
 * own value carries the value and not the formula. There is no override step: a definition is declared
 * or inherited, and nothing stores one against a Thing that did not declare it.
 *
 * Not memoized. A page asks this for the few figures it shows the working of, where
 * {@link effectiveProperties} is asked for every binding on every refresh.
 */
export function effectiveDerivedDefinitions(
  thing: { Id?: string; DerivedProperties?: Record<string, DerivedDefinition> },
  lookup: IsChainLookup,
): Readonly<Record<string, DerivedDefinition>> {
  return tellingOfEachName(resolveDefinitions(thing, lookup, new Set()), thing, lookup);
}

function resolveDefinitions(
  thing: { Id?: string; DerivedProperties?: Record<string, DerivedDefinition> },
  lookup: IsChainLookup,
  visiting: Set<string>,
): Readonly<Record<string, DerivedDefinition>> {
  const merged: Record<string, DerivedDefinition> = {};
  foldInAncestors(thing, lookup, visiting, (parent) =>
    Object.assign(merged, resolveDefinitions(parent, lookup, visiting)),
  );
  Object.assign(merged, thing.DerivedProperties);
  return merged;
}

/**
 * Transform a VosRelationship from the API (with typed property wrappers)
 * into the GUI format (with raw property values).
 */
export function unwrapRelationship(relationship: VosRelationship): VosRelationship {
  return {
    ...relationship,
    Properties: unwrapProperties(relationship.Properties),
    PropertyWriteKinds: declaredWriteKinds(relationship.Properties),
    PropertyTypes: declaredTypes(relationship.Properties),
  };
}
