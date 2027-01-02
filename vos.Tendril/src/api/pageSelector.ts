/**
 * What a page needs sent to it: the Things its widgets read, and nothing else.
 *
 * A specification already says what the page is about — the entity it compares, the types its lists draw, the
 * relationships its bindings walk. This turns that statement into the one the platform reads, so the page is
 * sent what it draws instead of the whole model. Nothing here names a domain: every kind, relationship
 * type and Thing it asks for comes out of the specification, by identifier.
 */
import {
  IS_PREDICATE,
  SCOPE_REFERENCE,
  type Binding,
  type ComputedColumn,
  type DashboardSpecification,
  type InputField,
  type RelationSpecification,
  type RelationStep,
  type ScopeReference,
  type SectionCard,
  type SourcesSpecification,
  type ValueWrittenTo,
  type Widget,
} from '../types/dashboard';
import { isShownOnlyInTheConsole } from '../design/shownOnlyInTheConsole';
import { isPlatformRoute } from './dashboardWrites';
import { BINDS_PREDICATE_NAME, DISPLAY_SETTINGS_ROLE_ID, PAGE_ROLE_ID, PREDICATE_ROLE_ID } from './platformRoles';
import { NAMES_PROPERTY_OF_PREDICATE, PROPERTY_NAME_ROLE } from './propertyNames';
import { FOLLOWED_FROM_AN_INPUT, RECOGNISED_BESIDE_AN_INPUT } from './studyInputs';

/** Which way a relationship is followed from the Things selected so far. */
export type TraverseDirection = 'outgoing' | 'incoming' | 'both';

/** One relationship to follow out from everything the selector has reached by the time the rule runs.
 *  The predicate is named by its identifier, by a word the platform declares, or by the role Thing that binds
 *  it, so a model may call it anything. */
export interface TraverseRule {
  predicate?: string;
  predicateRole?: string;
  direction?: TraverseDirection;
  /** How many hops to follow. Omitted means one. */
  depth?: number;
}

/** What a selection covers, in the shape `POST /api/subscriptions` and `POST /api/snapshots` read.
 *  The platform resolves a selector into a set of Things and the relationships between them. */
export interface SubscriptionSelector {
  /** The whole model, and every object created after the subscription opened. Every other field is
   *  ignored when this is set. */
  all?: boolean;
  /** Thing ids. The platform reads these as identifiers, so a name here is refused, not looked up. */
  ids?: string[];
  names?: string[];
  /** Things that `is` one of these, followed through the whole chain. */
  types?: string[];
  /** The same as `types`, by the archetype's identifier, because names are not unique. */
  typeIds?: string[];
  /** Role Thing ids: the archetype each role binds, and the Things that `is` it. */
  boundTypes?: string[];
  /** Role Thing ids: the one Thing each role binds, alone. Neither form carries the role Thing or its
   *  `binds` relationship; a page that has to tell which bound Thing plays which role asks for the role
   *  Things by id and follows `binds`. */
  boundArchetypes?: string[];
  /** Applied in order, each over everything selected before it. */
  traverse?: TraverseRule[];
  /** Include what each selected Thing `is`, so the values it inherits resolve. Default true. */
  includeIsAncestors?: boolean;
  /** Include the relationships between the selected Things. Default true. */
  includeRelationships?: boolean;
  /** Keep covering what `types`, `typeIds` and `boundTypes` name as it appears, rather than only what
   *  they named when the subscription opened: a Thing typed into a followed type later arrives as
   *  `ThingEntered`, and one whose last matching `is` relationship is retracted leaves as `ThingLeft`.
   *  A one-step `traverse` rule keeps following too: a relationship written along its predicate from
   *  a covered Thing brings the Thing at its other end. `ids`, `names` and a deeper traversal fix
   *  their part of the membership when the subscription opens. */
  includeLaterMatches?: boolean;
  /** Hear the samples that land on the covered Things' observation-only properties, each series held
   *  to a cadence by the platform: at once while the series is slower than the cadence, once per
   *  cadence with the latest value while it is faster. A sample arrives as `PropertyObserved`, with no
   *  event id to resume from. Off by default; a page drawing readings asks. */
  includeObservations?: boolean;
}
/**
 * What every page reads whatever it shows: the page kind and the pages the navigation lists, the Thing the
 * model states its display settings on, and the `is` and `binds` predicates. A page that needs no more than
 * this is the cheapest subscription the app opens, and it is what the shell holds until a page says
 * otherwise.
 *
 * The page kind and the settings Thing are each asked for as what a role binds, never by a name, so a model
 * may call them anything. The two role Things are asked for by identifier as well, because a snapshot carries
 * the relationships of what it selects: their `binds` relationships travel with them, and that is how a
 * reader tells the settings Thing from everything else it was sent.
 *
 * A predicate is a Thing, and the client reads a relationship's predicate by looking that Thing up, so a
 * relationship whose predicate is missing is one nothing can name — which for `is` means no Thing can be
 * told what it is. Every predicate a page follows is asked for alongside the Things it joins. The predicate
 * role travels too, so a predicate the model declares is known before any relationship runs along it.
 */
export const NAVIGATION_AND_SETTINGS: SubscriptionSelector = {
  ids: [PAGE_ROLE_ID, DISPLAY_SETTINGS_ROLE_ID, PREDICATE_ROLE_ID],
  boundTypes: [PAGE_ROLE_ID],
  boundArchetypes: [DISPLAY_SETTINGS_ROLE_ID],
  names: [IS_PREDICATE, BINDS_PREDICATE_NAME],
  includeLaterMatches: true,
};

/** A scope walk is transitive — the selected entity relates to Things that in turn relate to the
 *  ones a widget reads — and the platform stops a walk as soon as it reaches nothing new. The
 *  largest depth it accepts is therefore how a caller says "follow this relationship as far as it goes". */
const UNBOUNDED_DEPTH = 2147483647;

/** The shape the platform's `ids` field reads. A specification's Thing reference may be either an id or a
 *  name, and a name sent as an id is refused rather than looked up, so the two are told apart here.
 *  Shape only, whichever way an id was minted: the platform decides that, not this. */
const IDENTIFIER = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export const hasTheShapeOfAnIdentifier = (reference: string): boolean => IDENTIFIER.test(reference);

/** A rule naming its predicate by word, which this page always does, so the words can be asked for alongside. */
type NamedTraverseRule = TraverseRule & { predicate: string };

function ruleFor(predicate: string, direction: 'out' | 'in' | undefined, depth: number): NamedTraverseRule {
  const followed: TraverseDirection = direction === 'in' ? 'incoming' : 'outgoing';
  return { predicate, direction: followed, depth };
}

function widgetBindings(widget: Widget): (Binding | undefined)[] {
  switch (widget.type) {
    case 'kpi': return [widget.value, widget.delta, widget.spark, widget.sparkBaseline, widget.origin];
    case 'funnel': return widget.stages.flatMap((stage) => [stage.count, stage.drill]);
    case 'bullet': return widget.rows.map((row) => row.value);
    case 'table': return [widget.rows];
    case 'listDetail':
      return [widget.rows, ...widget.detail.flatMap((field) => {
        if ('figures' in field) return Object.values(field.figures);
        return 'rows' in field ? [field.rows] : [];
      })];
    case 'gantt': return [widget.rows];
    case 'leaderboard': return [widget.entities];
    case 'verdict': return widget.rows.map((row) => row.verdicts);
    case 'working': return widget.rows.flatMap((row) => [row.value, row.working]);
    case 'exceptionBar': return widget.buckets.map((bucket) => bucket.value);
    case 'rangeBar': return [
      ...[widget.months, widget.annual].flatMap((period) => period
        ? [period.recordedHigh, period.designHigh, period.averageHigh, period.mean,
          period.averageLow, period.designLow, period.recordedLow]
        : []),
      ...(widget.bands ?? []).flatMap((band) => [band.from, band.to]),
    ];
    case 'boxPlot': return [
      ...[widget.months, widget.annual].flatMap((period) => period
        ? [period.whiskerLow, period.boxLow, period.median, period.boxHigh, period.whiskerHigh]
        : []),
      ...(widget.bands ?? []).flatMap((band) => [band.from, band.to]),
    ];
    case 'depthProfile': return [widget.rows];
    case 'pie': return [widget.rows];
    case 'shareBoxes': return [widget.rows];
    case 'checkList': return [widget.rows, reasonsOn(undefined, widget.reasons)];
    case 'criteriaList': return [widget.rows, widget.judged];
    case 'polarShares': return [widget.counts, widget.cells];
    case 'densityGrid': return [widget.cells, widget.coverage, ...(widget.outlines ?? []).map((outline) => outline.shape)];
    case 'gridMap': return [
      widget.grid, widget.outline, widget.over?.grid, widget.over?.atLeast, widget.point?.latitude, widget.point?.longitude,
      ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to]),
    ];
    case 'placesMap': return [
      widget.outline, ...(widget.circles ?? []).map((circle) => circle.rows), ...(widget.places ?? []).map((place) => place.rows),
      ...[...(widget.outlines ?? []), ...(widget.lines ?? []), ...(widget.plots ?? [])].map((drawn) => drawn.rows),
      widget.arrow?.fromDegrees, widget.zones?.rows, widget.zones?.uses, widget.zones?.limitsStated,
    ];
    case 'profileLine': return [widget.profile, widget.span?.from, widget.span?.to];
    case 'raisedSurface': return [widget.surface];
    case 'lineSeries': return [
      ...widget.series.map((entry) => entry.value),
      ...(widget.bands ?? []).flatMap((band) => [band.from, band.to]),
    ];
    case 'columns':
    case 'historyTable': return widget.series.map((entry) => entry.value);
    case 'monthStrip': return [
      widget.value, widget.low, widget.note?.value, widget.bearing?.rows, widget.monthWords?.rows,
      ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to]),
    ];
    case 'overlayMap': return [
      widget.outline, widget.classTint?.value, widget.bearingLines?.speed, widget.bearingLines?.bearing.rows,
      widget.leaningDrops?.value, widget.arcDisc?.value, widget.arcDisc?.arc.rows, widget.monthWords?.rows,
      ...(widget.classTint?.classes ?? []).flatMap((entry) => [entry.from, entry.to]),
    ];
    case 'heatmap': return [
      widget.value, widget.sun?.rows,
      ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to]),
    ];
    case 'stackedShares': return [
      ...widget.classes.flatMap((entry) => [entry.share, typeof entry.colour === 'object' ? entry.colour : undefined, entry.annual]),
      widget.counted?.counts, widget.counted?.annual, widget.counted?.groups,
    ];
    case 'divergingBar': return [widget.up.value, widget.up.threshold, widget.down.value, widget.down.threshold];
    case 'smallMultiples': return [widget.bars.value, widget.line.value, widget.band?.from, widget.band?.to];
    case 'action': return [
      widget.rows,
      widget.writes.choicesFrom?.from,
      widget.decided?.rows,
      widget.changesSincePromotion?.follows,
      ...[...(widget.asks ?? []), ...widget.writes.choices.flatMap((choice) => choice.asks ?? [])].map((field) => field.options),
    ];
    case 'form': return widget.fields.map((field) => field.options);
    case 'inputs': return widget.fields.flatMap((field) => ('predicate' in field
      ? [thingOfField(field), thingOfField({ ...field, via: [...(field.via ?? []), { predicate: field.predicate }] }), field.choicesFrom]
      : [thingOfField(field)]));
  }
}

export function thingOfField({ thing, via = [] }: Pick<InputField, 'thing' | 'via'>): Extract<Binding, { kind: 'related' }> {
  return { kind: 'related', thing, via, identifier: true };
}

export function reasonsOn(thing: string | undefined, states: readonly string[] = []): Extract<Binding, { kind: 'verdict' }> {
  return { kind: 'verdict', thing, states: states.map((state) => ({ state })) };
}

const isWrittenOut = (nested: Binding | undefined): nested is Binding => !!nested;

function partsOf(binding: Binding): Binding[] {
  const inner: (Binding | undefined)[] = [];
  if (binding.kind === 'ratio') inner.push(binding.numerator, binding.denominator);
  if (binding.kind === 'latest') inner.push(binding.series);
  // A step's parameter may be bound to the model — a setpoint, a class's bound — and is read like the
  // series it shapes.
  if (binding.kind === 'history') {
    for (const step of binding.steps)
      for (const parameter of [step.percentile, step.from, step.to, step.threshold])
        if (typeof parameter === 'object') inner.push(parameter);
  }
  // A specification can name a nested binding and then not write it. Reading what a widget asks for happens
  // on the way to drawing it, so a slot left empty here would take the whole view down rather than
  // the one widget that is wrong.
  return inner.filter(isWrittenOut);
}

function columnsOf(binding: Binding): Binding[] {
  if (!('computed' in binding)) return [];
  return ((binding.computed ?? []) as ComputedColumn[]).map((column) => column?.value).filter(isWrittenOut);
}

/** A binding and everything nested in it, because a nested binding reads the model as much as the one
 *  holding it. */
function withNested(binding: Binding): Binding[] {
  return [binding, ...[...partsOf(binding), ...columnsOf(binding)].flatMap(withNested)];
}

const REQUIRED_PARTS: Partial<Record<Widget['type'], readonly string[]>> = {
  funnel: ['stages'],
  bullet: ['rows'],
  listDetail: ['label', 'detail'],
  verdict: ['rows'],
  working: ['rows'],
  exceptionBar: ['buckets'],
  lineSeries: ['series'],
  columns: ['series'],
  historyTable: ['series'],
  monthStrip: ['value'],
  placesMap: ['outline'],
  stackedShares: ['classes'],
  divergingBar: ['up', 'down'],
  smallMultiples: ['bars', 'line'],
  action: ['writes', 'writes.choices'],
  form: ['fields'],
  inputs: ['fields'],
};

function isWritten(widget: Widget, part: string): boolean {
  let held: unknown = widget;
  for (const name of part.split('.')) held = (held as Record<string, unknown> | null | undefined)?.[name];
  if (held === undefined || held === null) return false;
  return !Array.isArray(held) || held.every((entry) => entry !== undefined && entry !== null);
}

export function missingPartsOf(widget: Widget): string[] {
  const missing: string[] = [];
  for (const part of REQUIRED_PARTS[widget.type] ?? []) {
    const insideAMissingPart = missing.some((outer) => part.startsWith(`${outer}.`));
    if (!insideAMissingPart && !isWritten(widget, part)) missing.push(part);
  }
  return missing;
}

const bound = (bindings: (Binding | undefined)[]): Binding[] => bindings.filter((binding): binding is Binding => !!binding);

const wordedSlots = (widget: Widget): (Binding | undefined)[] =>
  (widget.figures ?? []).flatMap((figure) => [figure.value, figure.months?.atOrAbove, figure.months?.below]);

/** The bindings a widget declares in its own slots, without what is nested inside them. A widget
 *  written without a required part declares none, so one wrong widget stops no other widget's question. */
export function slotsOf(widget: Widget): Binding[] {
  if (missingPartsOf(widget).length > 0) return [];
  const tagged = (widget.overlayTag ?? []).flatMap((sentence) => sentence.figures.map((figure) => figure.value));
  return bound([...(widgetBindings(widget) ?? []), ...wordedSlots(widget), ...tagged]);
}

/** The slots a chat draws: of a widget shown only in the console, those its title and sentences are worded from. */
export function slotsDrawnInAChat(widget: Widget): Binding[] {
  if (!isShownOnlyInTheConsole(widget.type)) return slotsOf(widget);
  return missingPartsOf(widget).length > 0 ? [] : bound(wordedSlots(widget));
}

/** Every binding one widget holds: the slots it declares, and everything nested inside them. A
 *  widget of a kind this build has no arm for holds none that can be found this way. */
export function bindingsOf(widget: Widget): Binding[] {
  return slotsOf(widget).flatMap(withNested);
}

function slotsOfCard(card: SectionCard | undefined): Binding[] {
  if (!card) return [];
  const figures = [card.detail, card.secondDetail].flatMap((detail) => detail?.figures ?? []);
  return bound([card.reading, ...figures.map((figure) => figure?.value), card.tick, card.waiting]);
}

function slotsOfSpecification(specification: DashboardSpecification): Binding[] {
  return specification.sections.flatMap((section) => [
    ...section.widgets.flatMap(slotsOf),
    ...(section.backdrop ? slotsOf(section.backdrop) : []),
    ...slotsOfCard(section.card),
  ]);
}

export function specificationBindings(specification: DashboardSpecification): Binding[] {
  return slotsOfSpecification(specification).flatMap(withNested);
}

/** Each root-to-leaf path through a detail card's nested relations. A card walks them one after the
 *  other, so each path is a walk in its own right. */
function detailWalks(relations: RelationSpecification[] | undefined): RelationStep[][] {
  if (!relations?.length) return [];
  return relations.flatMap((relation) => {
    const step: RelationStep = { predicate: relation.predicate, direction: relation.direction };
    const below = detailWalks(relation.relations);
    return below.length ? below.map((path) => [step, ...path]) : [[step]];
  });
}

/**
 * The steps one binding walks, as a single path.
 *
 * An origin binding walks twice in sequence: `via` to the Thing holding the value, then `source.via`
 * from there to what says where the value came from. Those are one path, not two — the second starts
 * where the first ended, and asked for as a walk of its own the source relationship would be applied to the
 * scope entity, reach nothing, and select nothing.
 */
function bindingWalk(binding: Binding): RelationStep[] {
  if (binding.kind === 'origin') return [...(binding.via ?? []), ...(binding.source?.via ?? [])];
  return ('via' in binding && binding.via) || [];
}

/** A column is worked out from its row, so its walk continues the walk that reaches the rows: asked for on
 *  its own it would be applied before the rows are held, and reach nothing. */
function walksWithin(binding: Binding, reachedBy: RelationStep[]): RelationStep[][] {
  const startsAtAThingItNames = 'thing' in binding && !!binding.thing && binding.thing !== SCOPE_REFERENCE;
  const own = bindingWalk(binding);
  const walk = [...(startsAtAThingItNames ? [] : reachedBy), ...own];
  return [
    ...(own.length > 0 ? [walk] : []),
    ...partsOf(binding).flatMap((part) => walksWithin(part, reachedBy)),
    ...columnsOf(binding).flatMap((column) => walksWithin(column, walk)),
  ];
}

function walksToTheRowsOfDetails(specification: DashboardSpecification): Map<Binding, RelationStep[]> {
  const widgets = specification.sections.flatMap((section) => section.widgets).filter((widget) => missingPartsOf(widget).length === 0);
  return new Map(widgets.flatMap((widget) => (widget.type === 'listDetail'
    ? widget.detail.flatMap((field) => ('rows' in field ? [[field.rows, bindingWalk(widget.rows)] as const] : []))
    : [])));
}

function specificationWalks(specification: DashboardSpecification): RelationStep[][] {
  const reachedBy = walksToTheRowsOfDetails(specification);
  const fromBindings = slotsOfSpecification(specification).flatMap((slot) => walksWithin(slot, reachedBy.get(slot) ?? []));
  return [...fromBindings, ...detailWalks(specification.detail?.relations), ...walksFromChoicesToTheirStates(specification)];
}

function walksFromChoicesToTheirStates(specification: DashboardSpecification): RelationStep[][] {
  return choicesDrawnFromTheModel(specification).flatMap(({ offeredIn }) => (offeredIn ? [[{ predicate: offeredIn }]] : []));
}

/** The scope predicates the specification narrows by, each followed as far as it reaches. */
function scopeRules(specification: DashboardSpecification): NamedTraverseRule[] {
  const seen = new Set<string>();
  const rules: NamedTraverseRule[] = [];
  for (const binding of specificationBindings(specification)) {
    const scope = ('scope' in binding ? binding.scope : undefined) as ScopeReference | undefined;
    if (!scope) continue;
    const key = `${scope.viaPredicate}:${scope.direction ?? 'out'}`;
    if (seen.has(key)) continue;
    seen.add(key);
    rules.push(ruleFor(scope.viaPredicate, scope.direction, UNBOUNDED_DEPTH));
  }
  return rules;
}

/**
 * The walks' steps as traversal rules, asked for in the order the walks take them.
 *
 * The platform applies each rule to everything selected before it and applies it once, so a walk of
 * two steps is reproduced by asking for its first step's relationship before its second's — not by asking
 * for both relationships in whatever order the specification happened to mention them.
 */
function walkRules(walks: RelationStep[][]): NamedTraverseRule[] {
  const deepest = walks.reduce((longest, walk) => Math.max(longest, walk.length), 0);
  const rules: NamedTraverseRule[] = [];
  for (let position = 0; position < deepest; position++) {
    const seen = new Set<string>();
    for (const walk of walks) {
      const step = walk[position];
      if (!step) continue;
      const key = `${step.predicate}:${step.direction ?? 'out'}`;
      if (seen.has(key)) continue;
      seen.add(key);
      rules.push(ruleFor(step.predicate, step.direction, 1));
    }
  }
  return rules;
}

/** A coverage relates to the subject it covers, so the first step is followed inbound. */
function sourceRules(sources: SourcesSpecification | undefined): TraverseRule[] {
  if (!sources) return [];
  return [
    { predicateRole: sources.coverage, direction: 'incoming', depth: 1 },
    { predicateRole: sources.source, direction: 'outgoing', depth: 1 },
    { predicateRole: sources.variable, direction: 'outgoing', depth: 1 },
    { predicateRole: sources.licence, direction: 'outgoing', depth: 1 },
  ];
}

/**
 * The binding kinds that read a type's members out of what the page holds.
 *
 * Naming them rather than taking every binding with an `archetype` is what keeps the page from
 * asking for Things it never reads: `stateCount` and `timeseries` also name a type, and the
 * platform answers both — the count from the state endpoint, the series from the reduction — so
 * their members would arrive to be counted a second time and thrown away. A type with a member per
 * event is exactly where that is worst.
 *
 * `stateList` stays even though its rows arrive complete, because two things still read the
 * row's own Thing out of the page's set: a `computed` column resolves with that Thing as its scope
 * and walks its relationships, and a detail card opened on the row reads its properties and relations.
 * Dropping it needs both of those to ask for what the page does not hold.
 */
const READS_ITS_TYPE_LOCALLY = new Set(['thingList', 'aggregate', 'stateList']);

/** The types the page's list-shaped bindings draw.
 *
 *  A binding that narrows to the selected entity reaches its rows by that entity's relationships, so its
 *  type is asked for only while no entity is selected — when "All" is showing, the binding does run
 *  over every member of the type. */
function listedTypes(specification: DashboardSpecification, scopeId: string | null): Set<string> {
  const types = new Set<string>();
  for (const binding of specificationBindings(specification)) {
    if (binding.kind === 'compareEntities' && specification.compare) types.add(specification.compare.archetype);
    if (!READS_ITS_TYPE_LOCALLY.has(binding.kind)) continue;
    const archetype = 'archetype' in binding ? binding.archetype : undefined;
    if (!archetype) continue;
    const narrowed = ('scope' in binding && !!binding.scope) || (binding.kind === 'thingList' && !!binding.via?.length);
    if (!narrowed || scopeId === null) types.add(archetype);
  }
  return types;
}

function drawnTypes(specification: DashboardSpecification, scopeId: string | null): string[] {
  return [...new Set([...(specification.compare ? [specification.compare.archetype] : []), ...listedTypes(specification, scopeId)])];
}

/** A reference without the shape of an identifier names nothing a page can read, and sent as one it would
 *  have the whole selection refused. */
function namedThings(specification: DashboardSpecification): string[] {
  const referenced = new Set<string>();
  for (const binding of specificationBindings(specification)) {
    const thing = 'thing' in binding ? binding.thing : undefined;
    if (thing && thing !== SCOPE_REFERENCE) referenced.add(thing);
  }
  return [...referenced].filter(hasTheShapeOfAnIdentifier);
}

/**
 * What one dashboard needs the platform to send it, with `scopeId` naming the compare entity the
 * scope switcher currently shows — or null for "All", which is the page reading across every
 * compared entity rather than one. `alsoRead` names Things by identifier that the application reads
 * beside the page and the page description cannot know of.
 */
export function subscriptionForSpecification(
  specification: DashboardSpecification,
  scopeId: string | null,
  alsoRead: readonly string[] = [],
): SubscriptionSelector {
  const named = namedThings(specification);
  const edits = takesEdits(specification);
  const namesInputs = edits || offersLevers(specification);
  const sources = specification.sources;
  // Followed last, and the roles to the Things they bind after that, so no walk the specification takes
  // is applied to what the roles reach.
  const traverse: TraverseRule[] = [
    ...scopeRules(specification),
    ...walkRules(specificationWalks(specification)),
    ...sourceRules(sources),
    ...predicatesACorrectionReplacesAlong(specification).map((predicate) => ruleFor(predicate, 'out', 1)),
    ...(edits ? FOLLOWED_FROM_AN_INPUT.map((predicateRole): TraverseRule => ({ predicateRole, direction: 'outgoing', depth: 1 })) : []),
    ...(namesInputs ? [ruleFor(NAMES_PROPERTY_OF_PREDICATE, 'out', 1)] : []),
    ruleFor(BINDS_PREDICATE_NAME, 'out', 1),
  ];
  const predicates = [
    ...traverse.flatMap((rule) => (rule.predicate ? [rule.predicate] : [])),
    ...predicatesAPressRelatesAlong(specification),
    ...predicatesAnAdditionRelatesAlong(specification),
  ];
  // A Thing is created before it is typed, so only a subscription that keeps following its types is
  // sent the Thing when its `is` relationship admits it — which is what lets a roster grow on a page left open.
  return {
    ids: [...new Set([
      ...NAVIGATION_AND_SETTINGS.ids!,
      ...(scopeId ? [scopeId] : []),
      ...named,
      ...predicates.filter(hasTheShapeOfAnIdentifier),
      ...thingsAPressSendsByName(specification).filter(hasTheShapeOfAnIdentifier),
      ...(namesInputs ? [PROPERTY_NAME_ROLE] : []),
      ...(edits ? [...FOLLOWED_FROM_AN_INPUT, ...RECOGNISED_BESIDE_AN_INPUT] : []),
      ...(sources ? [sources.coverage, sources.source, sources.variable, sources.licence] : []),
      ...alsoRead,
    ])],
    boundTypes: [...NAVIGATION_AND_SETTINGS.boundTypes!, ...(namesInputs ? [PROPERTY_NAME_ROLE] : [])],
    boundArchetypes: NAVIGATION_AND_SETTINGS.boundArchetypes,
    typeIds: drawnTypes(specification, scopeId).filter(hasTheShapeOfAnIdentifier),
    names: [...new Set([
      ...NAVIGATION_AND_SETTINGS.names!,
      ...predicates.filter((predicate) => !hasTheShapeOfAnIdentifier(predicate)),
    ])],
    includeLaterMatches: true,
    includeObservations: true,
    traverse,
  };
}

/** What a page needs sent to be read once, for each of the given Things or, for a null, across everything it
 *  compares. No scope switcher is drawn, so the other Things it compares are left out unless a widget lists them. */
export function selectionReadOnce(specification: DashboardSpecification, scopeIds: readonly (string | null)[]): SubscriptionSelector {
  const named = scopeIds.filter((scopeId) => scopeId !== null);
  const selector = subscriptionForSpecification(specification, null, named);
  const isReadAcrossAll = named.length === 0 || named.length < scopeIds.length;
  const listed = listedTypes(specification, isReadAcrossAll ? null : named[0]);
  return {
    ...selector,
    typeIds: isReadAcrossAll ? selector.typeIds : selector.typeIds!.filter((type) => listed.has(type)),
    includeLaterMatches: false,
    includeObservations: false,
  };
}

function choicesDrawnFromTheModel(specification: DashboardSpecification) {
  return specification.sections
    .flatMap((section) => section.widgets)
    .filter((widget) => missingPartsOf(widget).length === 0)
    .flatMap((widget) => (widget.type === 'action' && widget.writes.choicesFrom ? [widget.writes.choicesFrom] : []));
}

function predicatesAPressRelatesAlong(specification: DashboardSpecification): string[] {
  return choicesDrawnFromTheModel(specification).map(({ predicate }) => predicate);
}

const predicatesAmong = (fields: Record<string, ValueWrittenTo> | undefined): string[] =>
  Object.values(fields ?? {}).flatMap((writtenTo) => ('predicate' in writtenTo ? [writtenTo.predicate] : []));

/** The relationship a correction withdraws has to be on the page, or the row would keep both. */
function predicatesACorrectionReplacesAlong(specification: DashboardSpecification): string[] {
  const followed = specification.sections
    .flatMap((section) => section.widgets)
    .filter((widget) => missingPartsOf(widget).length === 0)
    .flatMap((widget) => (widget.type === 'action' ? widget.writes.choices.flatMap((choice) => predicatesAmong(choice.changes?.fields)) : []));
  return [...new Set(followed)];
}

function predicatesAnAdditionRelatesAlong(specification: DashboardSpecification): string[] {
  return specification.sections
    .flatMap((section) => section.widgets)
    .flatMap((widget) => (widget.type === 'form' ? widget.writes?.adds ?? [] : []))
    .flatMap(({ fields, relates = [] }) => [...predicatesAmong(fields), ...relates.map(({ predicate }) => predicate)]);
}

function thingsAPressSendsByName(specification: DashboardSpecification): string[] {
  return specification.sections
    .flatMap((section) => section.widgets)
    .filter((widget) => missingPartsOf(widget).length === 0)
    .flatMap((widget) => (widget.type === 'action'
      ? widget.writes.choices.flatMap((choice) => {
        const route = choice.via ?? widget.writes.via;
        return choice.target && route && !isPlatformRoute(route) ? [choice.target] : [];
      })
      : []));
}

function takesEdits(specification: DashboardSpecification): boolean {
  return specification.sections.flatMap((section) => section.widgets).some((widget) =>
    widget.type === 'inputs' || widget.type === 'shareBoxes' || widget.type === 'checkList'
    || (widget.type === 'table' && widget.columns?.some((column) => column.editable)));
}

/** Whether any verdict marks a state as offering levers, each of which names its input by a Thing the
 *  page reads nothing else from. */
function offersLevers(specification: DashboardSpecification): boolean {
  return specificationBindings(specification)
    .some((binding) => binding.kind === 'verdict' && binding.states.some((state) => !!state.levers));
}
