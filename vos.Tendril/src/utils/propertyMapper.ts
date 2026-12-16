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
const effectivePropertiesCache = new WeakMap<object, WeakMap<object, Readonly<Record<string, unknown>>>>();

type ResolvableThing = { Id?: string; Properties: Record<string, unknown>; InheritedOverrides?: Record<string, InheritedPropertySet> };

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

/**
 * A Thing's effective properties: inherited defaults + stored overrides + own, own winning, flattened
 * and unwrapped. Resolution walks the `is`-chain via `lookup`: each ancestor archetype contributes its
 * OWN effective properties (its defaults and overrides already resolved), so inherited values the
 * instance never overrode are included — mirroring the server's resolve-on-read. Call unwrapThing first.
 *
 * Precedence is deterministic: own > override > nearer archetype > farther archetype; among same-distance
 * siblings the one whose `Name`/`SourceName` is last in precedence order wins, so a value defined by two sibling archetypes
 * always resolves the same way regardless of key order. The result is frozen (a shared cache entry);
 * callers read or spread it but must not mutate it.
 */
export function effectiveProperties(
  thing: ResolvableThing,
  lookup: IsChainLookup,
): Readonly<Record<string, unknown>> {
  return resolveEffective(thing, lookup, new Set());
}

function resolveEffective(
  thing: ResolvableThing,
  lookup: IsChainLookup,
  visiting: Set<string>,
): Readonly<Record<string, unknown>> {
  let perModel = effectivePropertiesCache.get(lookup);
  if (!perModel) { perModel = new WeakMap(); effectivePropertiesCache.set(lookup, perModel); }
  const cached = perModel.get(thing);
  if (cached) return cached;

  const merged: Record<string, unknown> = {};

  // Ancestors fold in farthest first so a nearer archetype overwrites a farther one, each through its
  // own effective view so its overrides and deeper defaults are already resolved; then this instance's
  // stored overrides, then its own properties, each layer winning over the one before.
  foldInAncestors(thing, lookup, visiting, (parent) =>
    Object.assign(merged, resolveEffective(parent, lookup, visiting)),
  );
  collectOverrides(thing.InheritedOverrides, merged);
  Object.assign(merged, thing.Properties);

  const frozen = Object.freeze(merged);
  perModel.set(thing, frozen);
  return frozen;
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
  return Object.fromEntries(Object.entries(types).filter((entry): entry is [string, string] => entry[1] !== null));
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
  return resolveDefinitions(thing, lookup, new Set());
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
