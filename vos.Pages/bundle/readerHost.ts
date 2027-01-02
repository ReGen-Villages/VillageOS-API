import i18next from 'i18next';
import {
  BASE_LANGUAGE,
  BINDING_KINDS,
  BINDS_PREDICATE_NAME,
  DASHBOARD_SPECIFICATION_PROPERTY,
  IS_PREDICATE,
  SCOPE_REFERENCE,
  NAMED_PROPERTY,
  NAMES_PROPERTY_OF_PREDICATE,
  NAVIGATION_AND_SETTINGS,
  PAGE_ROLE_ID,
  PREDICATE_ROLE_ID,
  PROPERTY_NAME_ROLE,
  TENDRIL_NAMESPACE,
  TENDRIL_WORDS,
  WIDGET_TYPES,
  absentInputsOf,
  asRows,
  asksOf,
  bindingsOf,
  buildModelIndex,
  changesSincePromotion,
  checkAgainstPublishedPages,
  checkDesign,
  choiceLabelOf,
  choiceOn,
  chooses,
  complete,
  designFindingSentence,
  discoverDashboardsFromIndex,
  effectiveDerivedDefinitions,
  effectiveProperties,
  findRange,
  formRequest,
  formatNumberIn,
  hasTheShapeOfAnIdentifier,
  inputBehind,
  inputOn,
  inputsOf,
  isOfferedOn,
  isShownOnlyInTheConsole,
  kindHoldsProperty,
  kindNamed,
  kindWithId,
  missingPartsOf,
  relationshipTypeOf,
  nameOf,
  nullableNumber,
  offeredChoices,
  parseSpecification,
  pressOf,
  pathsOfName,
  postToEndpoint,
  primarySubtag,
  propertiesOf,
  propertyReference,
  readWidget,
  resolveBinding,
  resolveStateList,
  resolvedWriteKind,
  rostersForRow,
  routeFor,
  scopeEntities,
  selectionReadOnce,
  sendPress,
  shownText,
  slotsDrawnInAChat,
  slotsOf,
  stampOf,
  statedProperties,
  statesOf,
  statesOfferedIn,
  tellOfPropertiesLookedUp,
  thingIdBoundBy,
  thingsInStatePath,
  thingsOfArchetypeBoundBy,
  unwrapRelationship,
  unwrapThing,
  valueOrigin,
  wordingIn,
  workingRuns,
  type ActionWidget,
  type AskedValue,
  type Binding,
  type BindingResult,
  type DashboardDescriptor,
  type DashboardSpecification,
  type DesignCheckContext,
  type DesignFinding,
  type Entered,
  type FormPost,
  type FormWidget,
  type ModelIndex,
  type ModelReads,
  type OfferedChoice,
  type PressWrite,
  type PromotionChangesResponse,
  type RangeDto,
  type ResolveContext,
  type Row,
  type StateAChoiceIsOfferedIn,
  type SubscriptionSelector,
  type ThingRangesResponse,
  type VosThing,
  type Widget,
} from '../../vos.Tendril/src/reader';

/** What the C# side answers: a GET of a path on Mycelium, or a POST of a JSON body to one. The reader
 *  names the route, as the console's own reads do; the C# side decides whether to send it. */
interface Host {
  get(path: string): Promise<string>;
  post(path: string, bodyJson: string): Promise<string>;
}

/** What the C# side sends a press through, and decides for each write whether to send it. */
interface Writes {
  press(path: string, bodyJson: string): Promise<string>;
  relate(subjectId: string, predicateId: string, targetId: string): Promise<void>;
  stamp(thingId: string, property: string, at: string): Promise<void>;
  recordAction(description: string, succeeded: boolean): void;
}

void i18next.init({
  lng: BASE_LANGUAGE,
  initAsync: false,
  resources: Object.fromEntries(Object.entries(TENDRIL_WORDS).map(([language, words]) => [language, { [TENDRIL_NAMESPACE]: words }])),
});

const held = new Map<string, ModelIndex>();
let toldOfAWarning: ((warning: string) => void) | undefined;

function indexHeldAs(key: string): ModelIndex {
  const index = held.get(key);
  if (!index) throw new Error(`No Things are held as "${key}".`);
  return index;
}

function pageOf(index: ModelIndex, pageId: string): DashboardDescriptor {
  const page = discoverDashboardsFromIndex(index).find((candidate) => candidate.id === pageId);
  if (!page) throw new Error(`The Things held include no page with the identifier ${pageId}.`);
  return page;
}

function thingOf(index: ModelIndex, thingId: string): VosThing {
  const thing = index.byId.get(thingId);
  if (!thing) throw new Error(`The model holds no Thing with the identifier ${thingId}.`);
  return thing;
}

const rangesPath = (thingId: string): string => `/api/things/${thingId}/ranges`;

function readsAnsweredBy(host: Host): ModelReads {
  const got = async (path: string): Promise<unknown> => JSON.parse(await host.get(path));
  const posted = async (path: string, body: unknown): Promise<unknown> => JSON.parse(await host.post(path, JSON.stringify(body ?? {})));
  return {
    thingsInState: (state, narrowing) => got(thingsInStatePath(state, narrowing)) as ReturnType<ModelReads['thingsInState']>,
    // A Thing whose ranges cannot be read still reads: a verdict it holds is shown without its target.
    thingRanges: (thingId) => (got(rangesPath(thingId)) as Promise<ThingRangesResponse>).catch(() => null),
    aggregate: (query) => posted('/api/temporal/aggregate', query) as ReturnType<ModelReads['aggregate']>,
    reduce: (query) => posted('/api/temporal/reduce', query) as ReturnType<ModelReads['reduce']>,
    changesSincePromotion: (request) => posted('/api/model/promote/changes', request) as Promise<PromotionChangesResponse>,
    fromService: (endpoint, body) => posted(endpoint, body),
  };
}

function contextFor(index: ModelIndex, scopeId: string | null, language: string, host: Host, compareArchetype?: string): ResolveContext {
  return { index, scopeId, compareArchetype, reads: readsAnsweredBy(host), language, warn: toldOfAWarning };
}

/** Sending a press only writes, so a read asked of these is a fault in this file, not in a page. */
function writesAnsweredBy(writes: Writes): ModelReads {
  const notARead = (): never => {
    throw new Error('Sending a press reads nothing.');
  };
  return {
    thingsInState: notARead,
    thingRanges: notARead,
    aggregate: notARead,
    reduce: notARead,
    fromService: notARead,
    press: async (path, body) => JSON.parse(await writes.press(path, JSON.stringify(body))),
    recordAction: (description, succeeded) => writes.recordAction(description, succeeded),
    relate: (subjectId, predicateId, targetId) => writes.relate(subjectId, predicateId, targetId),
    stampTime: (thingId, property, at) => writes.stamp(thingId, property, at.toISOString()),
  };
}

const quoted = (value: string): string => JSON.stringify(value);
const messageOf = (refused: unknown): string => (refused instanceof Error ? refused.message : String(refused));

type PressedWidget = ActionWidget | FormWidget;

const isAnActionList = (widget: Widget): widget is ActionWidget => widget.type === 'action';
const isPressed = (widget: Widget): widget is PressedWidget => widget.type === 'action' || widget.type === 'form';

function widgetsOf(page: DashboardDescriptor): Widget[] {
  return page.specification!.sections.flatMap((section) => section.widgets);
}

/** Reads past a section or widget written wrong, so one bad page does not stop the listing of the others. */
function pressedWidgetsWritten(page: DashboardDescriptor): PressedWidget[] {
  const sections: (Partial<DashboardSpecification['sections'][number]> | null)[] = page.specification?.sections ?? [];
  return sections
    .flatMap((section) => (Array.isArray(section?.widgets) ? section.widgets : []))
    .filter((widget): widget is PressedWidget => Boolean(widget) && isPressed(widget));
}

const isWritten = (text: unknown): text is string => typeof text === 'string' && text.trim() !== '';
const textOr = (text: unknown, otherwise: string): string => (isWritten(text) ? text : otherwise);
const textsOf = (texts: unknown[]): string[] => [...new Set(texts.filter(isWritten))];

function oneTitled<Found extends Widget>(page: DashboardDescriptor, title: string, isOne: (widget: Widget) => widget is Found, called: string, notOne: string): Found {
  const titled = widgetsOf(page).filter((widget) => widget.title === title);
  const found = titled.filter(isOne);
  if (found.length === 1) return found[0];
  if (found.length > 1) throw new Error(`More than one ${called} on the page "${page.name}" has the title ${quoted(title)}`);
  if (titled.length > 0) throw new Error(`${notOne}: ${quoted(title)}`);
  throw new Error(`No widget on the page "${page.name}" has the title ${quoted(title)}`);
}

const actionWidgetOf = (page: DashboardDescriptor, title: string): ActionWidget =>
  oneTitled(page, title, isAnActionList, 'action widget', 'Only an action widget offers choices, and this widget is not one');

const pressedWidgetOf = (page: DashboardDescriptor, title: string): PressedWidget =>
  oneTitled(page, title, isPressed, 'action list or form', 'Only an action list or a form is pressed, and this widget is neither');

/** A name is compared with a row's words in every language, because a row may be listed in one language and asked for
 *  while the page is read in another: it then finds the same row, or both where two rows share the words. */
function rowsMatching(widget: ActionWidget, rows: Row[], asked: string): Row[] {
  const byId = rows.filter((row) => String(row.id ?? '').toLowerCase() === asked.toLowerCase());
  return byId.length === 1 ? byId : rows.filter((row) => {
    const name = nameOf(widget, row);
    return name === asked || Object.values(wordingIn(name) ?? {}).includes(asked);
  });
}

type StateListBinding = Extract<Binding, { kind: 'stateList' }>;

/** A capped list holds a row only while it is among the first by name, so only a list with no cap is asked about one row. */
const readsOneRow = (binding: Binding): binding is StateListBinding => binding.kind === 'stateList' && binding.limit === undefined;

async function rowsOf(binding: Binding, context: ResolveContext, thingId: string | undefined): Promise<Row[]> {
  return asRows(await (thingId !== undefined && readsOneRow(binding) ? resolveStateList(binding, context, thingId) : resolveBinding(binding, context)));
}

async function rowOf(widget: ActionWidget, rows: Row[], asked: string, context: ResolveContext, thingId: string | undefined): Promise<Row> {
  const matching = rowsMatching(widget, rows, asked);
  if (matching.length === 1) return matching[0];
  if (matching.length > 1) {
    throw new Error(`More than one row of this widget is named so. Ask by identifier, one of ${matching.map((row) => quoted(String(row.id ?? ''))).join(', ')}: ${quoted(asked)}`);
  }
  if (widget.decided) {
    const decided = rowsMatching(widget, await rowsOf(widget.decided.rows, context, thingId), asked);
    if (decided.length === 1) {
      throw new Error(`The row ${quoted(rowNamed(widget, decided[0], context.language ?? BASE_LANGUAGE).name)} was already decided: ${quoted(String(decided[0][widget.decided.decision] ?? ''))}. It was asked as: ${quoted(asked)}`);
    }
  }
  throw new Error(`The widget lists no row with this identifier or name: ${quoted(asked)}`);
}

const SECRET_REFUSED = 'It asks a secret, which is not sent through this program. Press it on the page.';

const CHANGE_REFUSED = 'It changes the model itself, which is not done through this program. Press it on the page.';

function pressRefusedFor(fields: AskedValue[], changesTheModel: boolean): string | undefined {
  if (changesTheModel) return CHANGE_REFUSED;
  return fields.some((field) => field.kind === 'secret') ? SECRET_REFUSED : undefined;
}

function pageInHand(key: string, pageId: string, scopeId: string | null, language: string, host: Host) {
  const index = indexHeldAs(key);
  const page = pageOf(index, pageId);
  if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
  return { page, context: contextFor(index, scopeId, language, host, page.specification.compare?.archetype) };
}

interface ActionListInHand {
  widget: ActionWidget;
  rows: Row[];
  offered: OfferedChoice[];
  drawn: Row[];
  states: StateAChoiceIsOfferedIn[];
  context: ResolveContext;
}

interface RowInHand extends ActionListInHand {
  row: Row;
}

async function actionListInHand(widget: ActionWidget, context: ResolveContext, language: string, thingId?: string): Promise<ActionListInHand> {
  const rows = await rowsOf(widget.rows, context, thingId);
  const drawn = widget.writes.choicesFrom ? asRows(await resolveBinding(widget.writes.choicesFrom.from, context)) : [];
  return {
    widget, rows, drawn, context,
    offered: offeredChoices(widget, drawn, (thing) => choiceLabelOf(thing, language)),
    states: statesOfferedIn(widget, drawn, context.index),
  };
}

async function rowInHand(page: DashboardDescriptor, widgetTitle: string, asked: string, context: ResolveContext, language: string): Promise<RowInHand> {
  const widget = actionWidgetOf(page, widgetTitle);
  const thingId = hasTheShapeOfAnIdentifier(asked) && readsOneRow(widget.rows) ? asked : undefined;
  const inHand = await actionListInHand(widget, context, language, thingId);
  const row = await rowOf(widget, inHand.rows, asked, context, thingId);
  const { id: rowId } = rowNamed(widget, row, language);
  const members = await Promise.all(inHand.states.map((offeredIn) => rowsOf(offeredIn.members, context, rowId)));
  return { ...inHand, row, offered: inHand.offered.filter((offered) => isOfferedOn(rowId, offered, inHand.states, members)) };
}

function rostersOfFields(fields: AskedValue[], context: ResolveContext): Promise<Row[][]> {
  return Promise.all(fields.map(async (field) => (chooses(field) && field.options ? asRows(await resolveBinding(field.options, context)) : [])));
}

/** The Things each field of a choice is chosen from: read for the row where the choice asks for itself,
 *  and once for the widget otherwise, as the console reads them. */
async function rostersOf(inHand: RowInHand, choice: OfferedChoice): Promise<Row[][]> {
  const fields = asksOf(inHand.widget, choice.choice);
  return choice.choice.asks ? rostersForRow(fields, inHand.context, String(inHand.row.id ?? '')) : rostersOfFields(fields, inHand.context);
}

function rowNamed(widget: ActionWidget, row: Row, language: string) {
  return { id: String(row.id ?? ''), name: shownText(nameOf(widget, row), language) };
}

async function rowsWithTheirChanges(widget: ActionWidget, rows: Row[], context: ResolveContext) {
  const named = rows.map((row) => rowNamed(widget, row, context.language ?? BASE_LANGUAGE));
  if (!widget.changesSincePromotion) return { rows: named };
  try {
    const followed = asRows(await resolveBinding(widget.changesSincePromotion.follows, context)).map((predicate) => String(predicate.id));
    const changes = await changesSincePromotion(named.map((row) => row.id), followed, context.reads);
    return { rows: named.map((row) => ({ ...row, sinceTheLastPromotion: changes.get(row.id) })) };
  } catch (refused) {
    return { rows: named, changesNotRead: messageOf(refused) };
  }
}

function choiceKeyed(inHand: RowInHand, choiceKey: string): OfferedChoice {
  const offered = inHand.offered.find((candidate) => candidate.key === choiceKey);
  if (!offered) throw new Error(`The row is offered no choice with this key: ${quoted(choiceKey)}`);
  return offered;
}

function thingStoodFor(inHand: ActionListInHand, offered: OfferedChoice) {
  const drawn = inHand.drawn.find((thing) => String(thing.id ?? '') === offered.drawnId);
  return drawn ? { id: String(drawn.id), name: String(drawn.name ?? '') } : undefined;
}

function standsFor(inHand: ActionListInHand, offered: OfferedChoice) {
  const thing = thingStoodFor(inHand, offered);
  return thing ? { standsFor: thing } : {};
}

function writesOfChoice(inHand: ActionListInHand, offered: OfferedChoice) {
  if (offered.choice.changes) return [{ write: 'change' }];
  const route = routeFor(inHand.widget, offered);
  const predicate = inHand.widget.writes.choicesFrom?.predicate ?? '';
  const first = route
    ? { write: 'post', via: route }
    : { write: 'relate', predicate: relationshipTypeOf(predicate, inHand.context.index)?.name ?? predicate, to: thingStoodFor(inHand, offered) };
  const stamped = stampOf(inHand.widget, offered);
  return [first, ...(stamped ? [{ write: 'stamp', property: stamped }] : [])];
}

function offeredOnlyIn(inHand: ActionListInHand, offered: OfferedChoice) {
  const states = inHand.states.filter((offeredIn) => offeredIn.drawnId === offered.drawnId).map((offeredIn) => offeredIn.state);
  return states.length > 0 ? { offeredOnlyIn: states } : {};
}

function asksListed(fields: AskedValue[], rosters: Row[][] | undefined) {
  return fields.map((field, position) => ({
    key: field.key,
    label: field.label,
    kind: field.kind ?? 'text',
    optional: field.optional === true,
    ...(chooses(field) ? (rosters ? { from: rosters[position] } : { fromReadForARow: true }) : {}),
  }));
}

const pressableUnless = (refused: string | undefined) => ({ pressable: !refused, ...(refused ? { notPressable: refused } : {}) });

async function choicesListed(inHand: ActionListInHand, row?: Row) {
  const choices = [];
  let widgetRosters: Promise<Row[][]> | undefined;
  for (const offered of inHand.offered) {
    const fields = asksOf(inHand.widget, offered.choice);
    const refused = pressRefusedFor(fields, offered.choice.changes !== undefined);
    const rosters = refused
      ? fields.map(() => [])
      : !offered.choice.asks
        ? await (widgetRosters ??= rostersOfFields(fields, inHand.context))
        : row
          ? await rostersForRow(fields, inHand.context, String(row.id ?? ''))
          : undefined;
    choices.push({
      key: offered.key,
      label: offered.choice.label,
      ...standsFor(inHand, offered),
      ...offeredOnlyIn(inHand, offered),
      asks: asksListed(fields, rosters),
      writes: writesOfChoice(inHand, offered),
      ...pressableUnless(refused),
    });
  }
  return choices;
}

async function formListed(widget: FormWidget, context: ResolveContext) {
  const { writes } = widget;
  const refused = pressRefusedFor(widget.fields, writes.adds !== undefined);
  const rosters = refused ? widget.fields.map(() => []) : await rostersOfFields(widget.fields, context);
  return {
    widget: widget.title,
    label: widget.submit,
    asks: asksListed(widget.fields, rosters),
    writes: [writes.adds ? { write: 'change' } : { write: 'post', via: writes.via }],
    ...(widget.preview && !refused ? { check: widget.preview.label } : {}),
    ...pressableUnless(refused),
  };
}

async function formFilled(form: FormWidget, widgetTitle: string, answersJson: string, context: ResolveContext): Promise<{ entered: Entered; post: FormPost }> {
  const { writes } = form;
  const refused = pressRefusedFor(form.fields, writes.adds !== undefined);
  if (refused || writes.adds) throw new Error(`${refused} The form: ${quoted(widgetTitle)}`);
  return { entered: enteredFrom(answersJson, form.fields, await rostersOfFields(form.fields, context), 'form'), post: writes };
}

const unreadable = (widget: PressedWidget, refused: unknown) => ({ widget: widget.title, unreadable: messageOf(refused) });

/** What was answered, each value as the console holds a typed one: as text, or a list of names. */
function enteredFrom(answersJson: string, fields: AskedValue[], rosters: Row[][], asking: 'choice' | 'form'): Entered {
  const answers: Record<string, unknown> = JSON.parse(answersJson);
  const entered: Entered = {};
  for (const [answeredKey, value] of Object.entries(answers)) {
    const position = fields.findIndex((field) => field.key === answeredKey);
    if (position < 0) throw new Error(`The ${asking} does not ask for this: ${quoted(answeredKey)}`);
    const values = Array.isArray(value) ? value.map(String) : value === null || value === undefined ? [] : [String(value)];
    if (chooses(fields[position])) {
      const offeredNames = new Set(rosters[position].map((thing) => String(thing.name ?? '')));
      const notOffered = values.find((name) => name.trim() !== '' && !offeredNames.has(name));
      if (notOffered !== undefined) throw new Error(`The field ${quoted(answeredKey)} does not offer this: ${quoted(notOffered)}`);
    }
    entered[answeredKey] = Array.isArray(value) ? values : (values[0] ?? '');
  }
  const missing = fields.filter((field) => !complete([field], entered)).map((field) => quoted(field.key));
  if (missing.length > 0) throw new Error(`The ${asking} needs an answer for each of these: ${missing.join(', ')}`);
  return entered;
}

function everyRangeOf(ranges: ThingRangesResponse | null): RangeDto[] {
  if (!ranges) return [];
  const inherited = (sets: ThingRangesResponse['InheritedRanges']): RangeDto[] => sets.flatMap((set) => [...set.Ranges, ...inherited(set.Inherited)]);
  const byName = new Map<string, RangeDto>();
  for (const range of [...ranges.OwnRanges, ...inherited(ranges.InheritedRanges)]) {
    if (!byName.has(range.Name)) byName.set(range.Name, findRange(range.Name, ranges) ?? range);
  }
  return [...byName.values()];
}

/** The ranges that judge one figure of a Thing: the state each names, what it compares the figure
 *  with, and whether the Thing holds that state now. */
function judgementsOf(thing: VosThing, figure: string, ranges: ThingRangesResponse | null) {
  // A selection sends each Thing with the states it holds, which Tendril's type for a Thing does not name.
  const holds = new Set((thing as VosThing & { States?: string[] }).States ?? []);
  return everyRangeOf(ranges)
    .map((range) => ({ range, compared: range.Comparisons?.[0] }))
    .filter(({ compared }) => compared?.PropertyName === figure)
    .map(({ range, compared }) => ({
      state: range.Name,
      comparison: compared!.Operator,
      target: nullableNumber(compared!.Value),
      held: holds.has(range.Name),
    }));
}

/** Which way an input has to go for the figure to leave a state held by sitting on one side of a
 *  target. A state held by any other comparison has no one direction out. */
function directionToLeave(comparison: string, figureMoves: 'with' | 'against'): 'raise' | 'lower' | null {
  const figureMustRise = comparison === '<' || comparison === '<=' ? true : comparison === '>' || comparison === '>=' ? false : null;
  if (figureMustRise === null) return null;
  return (figureMoves === 'with') === figureMustRise ? 'raise' : 'lower';
}

/** Where the Thing's value for a property is held: among its own properties, stated by it under a
 *  name a kind declares, or only inherited from a kind; with what the kinds alone would give it. */
function holdingOf(thing: VosThing, property: string, index: ModelIndex) {
  const own = thing.Properties?.[property] != null;
  const stated = statedProperties(thing)[property] != null;
  const withoutItsOwn = { ...thing, Properties: {}, InheritedOverrides: undefined } as VosThing;
  const inherited = effectiveProperties(withoutItsOwn, index)[property];
  const from = valueOrigin(withoutItsOwn, property, index).assumedFrom;
  return {
    held: own ? 'own' : stated ? 'statedOverInherited' : inherited != null ? 'inheritedOnly' : 'notHeld',
    value: effectiveProperties(thing, index)[property] ?? null,
    ...(inherited != null ? { inheritedValue: inherited, inheritedFrom: from } : {}),
    origin: valueOrigin(thing, property, index).origin,
    derived: effectiveDerivedDefinitions(thing, index)[property] !== undefined,
  };
}

async function inputsRead(index: ModelIndex, thing: VosThing, figure: string | null, language: string, ranges: ThingRangesResponse | null) {
  const found = inputsOf(thing, index, figure ?? undefined);
  return {
    thing: { id: thing.Id, name: thing.Name },
    inputs: found.inputs.map((input) => ({
      figure: input.figure,
      term: input.term,
      ...(input.words ? { name: input.words[language] ?? input.words[language.split('-')[0]] ?? input.words[BASE_LANGUAGE] ?? null } : {}),
      figureMoves: input.figureMoves,
      ...(input.memberKind !== undefined ? { heldByEachMemberOfKind: input.memberKind } : { heldBy: input.heldBy, ...holdingOf(thing, input.term, index) }),
      toLeave: judgementsOf(thing, input.figure, ranges)
        .filter((judged) => judged.held)
        .map((judged) => ({ state: judged.state, direction: directionToLeave(judged.comparison, input.figureMoves) }))
        .filter((leaving) => leaving.direction !== null),
    })),
    leftOut: found.leftOut,
  };
}

const BOUND_NAMES = ['lowest', 'highest', 'stepSize'] as const;

type BoundsByKindByProperty = Map<string, Map<string, Record<string, number>>>;

function boundsDeclaredIn(index: ModelIndex): BoundsByKindByProperty {
  const declared: BoundsByKindByProperty = new Map();
  const namesPropertyOf = index.predicateNameToId.get(NAMES_PROPERTY_OF_PREDICATE);
  if (!namesPropertyOf) return declared;
  const kindsNamedFor = new Map<string, string[]>();
  for (const relationship of index.relationshipsByPredicate.get(namesPropertyOf) ?? []) {
    kindsNamedFor.set(relationship.SubjectId, [...(kindsNamedFor.get(relationship.SubjectId) ?? []), relationship.TargetId]);
  }
  for (const name of thingsOfArchetypeBoundBy(PROPERTY_NAME_ROLE, index)) {
    const properties = effectiveProperties(name, index);
    const property = properties[NAMED_PROPERTY];
    if (typeof property !== 'string') continue;
    const bounds: Record<string, number> = {};
    for (const bound of BOUND_NAMES) {
      const stated = nullableNumber(properties[bound]);
      if (stated !== null) bounds[bound] = stated;
    }
    if (Object.keys(bounds).length === 0) continue;
    const byKind = declared.get(property) ?? new Map<string, Record<string, number>>();
    for (const kindId of kindsNamedFor.get(name.Id) ?? []) byKind.set(kindId, bounds);
    declared.set(property, byKind);
  }
  return declared;
}

function boundsOfTheNearestKind(boundsByKind: Map<string, Record<string, number>> | undefined, holderIds: string[], index: ModelIndex): Record<string, number> | null {
  if (!boundsByKind) return null;
  const seen = new Set<string>();
  let level = holderIds;
  while (level.length) {
    for (const id of level) {
      const bounds = boundsByKind.get(id);
      if (bounds) return bounds;
    }
    const above: string[] = [];
    for (const id of level) {
      seen.add(id);
      for (const parentId of index.isParents.get(id) ?? []) if (!seen.has(parentId)) above.push(parentId);
    }
    level = above;
  }
  return null;
}

function carriesTheName(thing: VosThing, property: string, index: ModelIndex, seen = new Set<string>()): boolean {
  if (seen.has(thing.Id)) return false;
  seen.add(thing.Id);
  if (Object.hasOwn(thing.Properties ?? {}, property) || Object.hasOwn(statedProperties(thing), property)) return true;
  return (index.isParents.get(thing.Id) ?? []).some((parentId) => {
    const parent = index.byId.get(parentId);
    return parent !== undefined && carriesTheName(parent, property, index, seen);
  });
}

function statingOf(thing: VosThing, property: string, index: ModelIndex, declared: BoundsByKindByProperty) {
  const because =
    effectiveDerivedDefinitions(thing, index)[property] !== undefined ? 'derived'
    : resolvedWriteKind(thing, property, index) === 'ObservationOnly' ? 'observationsOnly'
    : !carriesTheName(thing, property, index) ? 'notCarried'
    : null;
  const bounds = boundsOfTheNearestKind(declared.get(property), [thing.Id], index);
  return {
    canBeStated: because === null,
    ...(because !== null ? { cannotBeStatedBecause: because } : {}),
    ...(bounds ? { bounds } : {}),
  };
}

function statesHeldBy(thing: VosThing): string[] {
  return (thing as VosThing & { States?: string[] }).States ?? [];
}

async function inputsListed(index: ModelIndex, thing: VosThing, figure: string | null, language: string, ranges: ThingRangesResponse | null) {
  const read = await inputsRead(index, thing, figure, language, ranges);
  const derivedFigures = Object.keys(effectiveDerivedDefinitions(thing, index));
  const values = effectiveProperties(thing, index);
  const declared = boundsDeclaredIn(index);
  const inputs = read.inputs.map((input) => {
    const memberKind = (input as { heldByEachMemberOfKind?: string }).heldByEachMemberOfKind;
    const holder = memberKind === undefined ? thing : kindNamed(memberKind, index);
    return { ...input, ...(holder ? statingOf(holder, input.term, index, declared) : { canBeStated: false, cannotBeStatedBecause: 'notCarried' }) };
  });
  return {
    thing: read.thing,
    derivedFigures,
    inputs,
    leftOut: read.leftOut,
    unknownFigures: (figure === null ? derivedFigures : [figure])
      .filter((one) => values[one] == null)
      .map((one) => ({
        figure: one,
        absent: absentInputsOf(thing, index, one),
      })),
  };
}

type WidgetRead = { type: string; title?: string; unreadable?: string; [part: string]: unknown };
type SectionRead = { title?: string; widgets: WidgetRead[] };
type PropertyTwoKindsDeclare = { property: string; thing: { id: string; name: string }; paths: { path: string; declaredBy: string }[] };

/** A page shows a name two kinds declare as absent, so a reader is told which full paths would read it. */
function propertiesTwoKindsDeclare(widget: Widget, read: WidgetRead, index: ModelIndex, scopeId: string | null): PropertyTwoKindsDeclare[] {
  const found = new Map<string, PropertyTwoKindsDeclare>();
  const check = (thingId: string | null | undefined, property: string) => {
    const thing = thingId ? index.byId.get(thingId) : undefined;
    if (!thing || propertyReference(property).source !== undefined) return;
    const paths = pathsOfName(thing, property, index);
    if (paths.length < 2) return;
    found.set(`${thing.Id} ${property}`, {
      property,
      thing: { id: thing.Id, name: thing.Name },
      paths: paths.map((path) => {
        const declaringKind = propertyReference(path).source!;
        return { path, declaredBy: index.byId.get(declaringKind)?.Name ?? declaringKind };
      }),
    });
  };
  const thingReached = (reference: string | undefined) => (reference === undefined || reference === SCOPE_REFERENCE ? scopeId : reference);
  for (const binding of bindingsOf(widget)) {
    if (binding.kind === 'property') check(thingReached(binding.thing), binding.property);
    else if ((binding.kind === 'value' || binding.kind === 'origin') && !binding.via) check(thingReached(binding.thing), binding.property);
  }
  if (widget.type === 'table') {
    const computed = new Set(widget.rows && 'computed' in widget.rows ? (widget.rows.computed ?? []).map((column) => column.key) : []);
    const columns = (widget.columns ?? []).map((column) => column.key).filter((key) => !computed.has(key));
    for (const slot of (read.slots as { result: BindingResult }[] | undefined) ?? []) {
      for (const row of asRows(slot.result)) {
        for (const column of columns) check(typeof row.id === 'string' ? row.id : undefined, column);
      }
    }
  }
  return [...found.values()];
}

async function sectionsRead(index: ModelIndex, page: DashboardDescriptor, scopeId: string | null, language: string, host: Host): Promise<SectionRead[]> {
  if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
  const context = contextFor(index, scopeId, language, host, page.specification.compare?.archetype);
  const sections: SectionRead[] = [];
  for (const section of page.specification.sections) {
    const widgets: WidgetRead[] = [];
    for (const widget of section.widgets) {
      try {
        const read = await readWidget(widget, context) as unknown as WidgetRead;
        const twoKindsDeclare = propertiesTwoKindsDeclare(widget, read, index, scopeId);
        widgets.push(twoKindsDeclare.length > 0 ? { ...read, propertiesTwoKindsDeclare: twoKindsDeclare } : read);
      } catch (refused) {
        widgets.push({ type: widget.type, ...(widget.title !== undefined ? { title: widget.title } : {}), unreadable: messageOf(refused) });
      }
    }
    sections.push({ ...(section.title !== undefined ? { title: section.title } : {}), widgets });
  }
  return sections;
}

function tellOfLookups<Found>(map: Map<string, Found>, told: (key: string, found: Found) => void): void {
  const get = map.get.bind(map);
  map.get = (key) => {
    const found = get(key);
    if (found !== undefined) told(key, found);
    return found;
  };
  map.has = (key) => map.get(key) !== undefined;
}

/** From here on, every Thing looked up in the index is added to `noted`, and every Thing a relationship reaches
 *  that the index does not hold to `reachedAndNotHeld`. */
function noteLookups(index: ModelIndex): { noted: Set<string>; reachedAndNotHeld: Set<string> } {
  const noted = new Set<string>();
  const reachedAndNotHeld = new Set<string>();
  const isHeld = index.byId.has.bind(index.byId);
  const note = (id: string) => { noted.add(id); };
  const noteThing = (_name: string, thing: VosThing) => note(thing.Id);
  const noteReached = (id: string) => { (isHeld(id) ? noted : reachedAndNotHeld).add(id); };
  // What the index remembers of an earlier reading would answer without a lookup.
  index.archetypeMembers.clear();
  index.adjacencyByPredicate.clear();
  index.propertyNames = null;
  tellOfLookups(index.byId, note);
  tellOfLookups(index.byName, noteThing);
  tellOfLookups(index.kindsByName, noteThing);
  tellOfLookups(index.otherTypesByName, (_name, ids) => ids.forEach(note));
  tellOfLookups(index.predicateNameToId, (_name, id) => note(id));
  tellOfLookups(index.predicateIdToName, note);
  const remember = index.adjacencyByPredicate.set.bind(index.adjacencyByPredicate);
  index.adjacencyByPredicate.set = (key, reachedFrom) => {
    tellOfLookups(reachedFrom, (from, reached) => {
      note(from);
      reached.forEach(noteReached);
    });
    return remember(key, reachedFrom);
  };
  return { noted, reachedAndNotHeld };
}

const AN_IDENTIFIER = /[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/gi;

function noteIdentifiersAnswered(host: Host): { listening: Host; answered: Set<string> } {
  const answered = new Set<string>();
  const noteIn = (answer: string): string => {
    for (const [identifier] of answer.matchAll(AN_IDENTIFIER)) answered.add(identifier);
    return answer;
  };
  return {
    listening: {
      get: async (path) => noteIn(await host.get(path)),
      post: async (path, bodyJson) => noteIn(await host.post(path, bodyJson)),
    },
    answered,
  };
}

function lookUpInputsOf(widget: Widget, thing: VosThing, index: ModelIndex): void {
  switch (widget.type) {
    case 'table':
      for (const column of widget.columns ?? []) if (column.editable) inputBehind(thing, column.key, index);
      break;
    case 'shareBoxes':
    case 'checkList':
      inputOn(thing, widget.property, index);
      break;
    case 'inputs':
      for (const field of widget.fields) {
        if ('predicate' in field) choiceOn(thing, field.predicate, index);
        else inputOn(thing, field.property, index);
      }
  }
}

async function lookUpWhatIsDrawn(widget: Widget, context: ResolveContext): Promise<void> {
  if (!isShownOnlyInTheConsole(widget.type)) await readWidget(widget, context).catch(() => null);
  for (const binding of slotsDrawnInAChat(widget)) {
    const result = await resolveBinding(binding, context).catch(() => null);
    const cells = typeof result === 'string' ? [result] : asRows(result).flatMap((row) => Object.values(row));
    for (const cell of cells) {
      const thing = typeof cell === 'string' ? context.index.byId.get(cell) : undefined;
      if (thing) lookUpInputsOf(widget, thing, context.index);
    }
  }
  if (widget.type === 'listDetail' && missingPartsOf(widget).length === 0) await lookUpTheDetailsOfEachRow(widget, context);
}

async function lookUpTheDetailsOfEachRow(widget: Extract<Widget, { type: 'listDetail' }>, context: ResolveContext): Promise<void> {
  const listed = widget.detail.flatMap((field) => ('rows' in field ? [field.rows] : []));
  if (listed.length === 0) return;
  for (const row of asRows(await resolveBinding(widget.rows, context).catch(() => null))) {
    for (const binding of listed) await resolveBinding(binding, { ...context, scopeId: String(row.id) }).catch(() => null);
  }
}

const READ_OF_A_ROW_WITHOUT_THE_PAGE_NAMING_IT = ['wording', 'key', 'label', 'value'];

/** From here on, each property name looked up is added to `namesOf` its Thing. A row holds every value of its Thing, so of
 *  a row only the names written in the widget being drawn are added: a component takes a row's values by those names. */
function notePropertiesLookedUp(index: ModelIndex): { namesOf: Map<string, Set<string>>; drawing: (widget: Widget) => void } {
  const namesOf = new Map<string, Set<string>>();
  const note = (thingId: string, name: string) => {
    const names = namesOf.get(thingId);
    if (names) names.add(name);
    else namesOf.set(thingId, new Set([name]));
  };
  let written = '';
  let isWritten = new Map<string, boolean>();
  const isTakenOfARow = (name: string): boolean => {
    const known = isWritten.get(name) ?? (READ_OF_A_ROW_WITHOUT_THE_PAGE_NAMING_IT.includes(name) || written.includes(name));
    isWritten.set(name, known);
    return known;
  };
  tellOfPropertiesLookedUp(index, {
    lookedUp: note,
    madeARow: (thingId, names) => names.forEach((name) => { if (isTakenOfARow(name)) note(thingId, name); }),
  });
  return {
    namesOf,
    drawing: (widget) => {
      written = JSON.stringify(widget);
      isWritten = new Map();
    },
  };
}

interface RangesRead {
  /** The answer to each read of a Thing's ranges, by its path. */
  answers: Map<string, ThingRangesResponse>;
  statesAsked: Set<string>;
}

function notingTheRangesRead(reads: ModelReads, { answers, statesAsked }: RangesRead): ModelReads {
  return {
    ...reads,
    thingsInState: (state, narrowing) => {
      statesAsked.add(state);
      return reads.thingsInState(state, narrowing);
    },
    thingRanges: async (thingId) => {
      const ranges = await reads.thingRanges(thingId);
      if (ranges) answers.set(rangesPath(thingId), ranges);
      return ranges;
    },
  };
}

interface PageLookups {
  used: Set<string>;
  namesOf: Map<string, Set<string>>;
  ranges: RangesRead;
}

/** What a view has to be handed to draw the page as it would from every Thing held. */
async function lookUpThePage(index: ModelIndex, page: DashboardDescriptor, scopeIds: (string | null)[], language: string, host: Host): Promise<PageLookups> {
  const { sections, compare } = page.specification!;
  const { noted, reachedAndNotHeld } = noteLookups(index);
  const { namesOf, drawing } = notePropertiesLookedUp(index);
  const { listening, answered } = noteIdentifiersAnswered(host);
  const ranges: RangesRead = { answers: new Map(), statesAsked: new Set() };
  for (const scopeId of scopeIds) {
    const asking = contextFor(index, scopeId, language, listening, compare?.archetype);
    const context = { ...asking, reads: notingTheRangesRead(asking.reads, ranges) };
    if (scopeId === null) scopeEntities(page.specification!, index);
    else index.byId.get(scopeId);
    for (const widget of sections.flatMap((section) => section.widgets)) {
      drawing(widget);
      await lookUpWhatIsDrawn(widget, context);
    }
  }
  // The page's description was read before anything was noted.
  namesOf.set(page.id, new Set([...(namesOf.get(page.id) ?? []), DASHBOARD_SPECIFICATION_PROPERTY]));
  // The view finds the page and tells predicates from other Things through these two roles.
  const roles = [PAGE_ROLE_ID, PREDICATE_ROLE_ID];
  for (const role of roles) thingIdBoundBy(role, index);
  index.predicateNameToId.get(IS_PREDICATE);
  // A list the platform answers is narrowed on the page by relationships that can lead to Things it was not sent.
  const listedAndNotHeld = [...reachedAndNotHeld].filter((id) => answered.has(id));
  const used = new Set([page.id, ...roles, ...noted, ...listedAndNotHeld]);
  for (const id of used) for (const kind of index.isParents.get(id) ?? []) used.add(kind);
  return { used, namesOf: withWhatTheKindsHold(namesOf, index), ranges };
}

/** A name looked up on a Thing is looked up on every kind above it as well, and a kind that holds it can make it read otherwise. */
function withWhatTheKindsHold(namesOf: ReadonlyMap<string, ReadonlySet<string>>, index: ModelIndex): Map<string, Set<string>> {
  const held = new Map<string, Set<string>>();
  for (const [thingId, names] of namesOf) {
    const holders = new Set([thingId]);
    for (const holder of holders) {
      const heldHere = held.get(holder) ?? new Set<string>();
      held.set(holder, heldHere);
      names.forEach((name) => heldHere.add(name));
      index.isParents.get(holder)?.forEach((kind) => holders.add(kind));
    }
  }
  return held;
}

type Held = Record<string, unknown>;
type HeldSet = { SourceId: string; SourceName: string; Properties: Held; Inherited?: Record<string, HeldSet> | null };
type HeldThing = {
  Id: string; Name: string; IsArchetype?: boolean; Properties: Held; DerivedProperties?: Held | null; InheritedOverrides?: Record<string, HeldSet> | null;
};
type HeldRelationship = { Id: string; Name?: string | null; SubjectId: string; PredicateId: string; TargetId: string; Properties?: Held };

const holdsAny = (held: object | null | undefined): boolean => held !== null && held !== undefined && Object.keys(held).length > 0;

const A_LANGUAGE_TAG = /^[a-z]{2,3}(-[a-z0-9]{2,8})*$/i;

function wordsInOneLanguage(text: string, language: string): string {
  const words = wordingIn(text);
  if (!words || !Object.keys(words).every((tag) => A_LANGUAGE_TAG.test(tag))) return text;
  const tag = [language, primarySubtag(language), BASE_LANGUAGE].find((candidate) => words[candidate] !== undefined);
  return tag === undefined ? text : JSON.stringify({ [tag]: words[tag] });
}

function descriptionInOneLanguage(text: string, language: string): string {
  const description = parseSpecification(text);
  if (!description?.translations) return text;
  const translations = Object.fromEntries(
    Object.entries(description.translations).filter(([tag]) => tag === language || tag === primarySubtag(language)));
  return JSON.stringify({ ...description, translations });
}

function valueHanded(name: string, held: unknown, language: string): unknown {
  if (typeof held === 'string')
    return name === DASHBOARD_SPECIFICATION_PROPERTY ? descriptionInOneLanguage(held, language) : wordsInOneLanguage(held, language);
  if (held === null || typeof held !== 'object' || !('value' in held) || typeof held.value !== 'string') return held;
  return { ...held, value: valueHanded(name, held.value, language) };
}

function thingHanded(thing: HeldThing, names: ReadonlySet<string>, language: string): HeldThing {
  const lookedUp = (held: Held): Held => Object.fromEntries(
    Object.entries(held).filter(([name]) => names.has(name)).map(([name, value]) => [name, valueHanded(name, value, language)]));
  const setsLookedUp = (sets: Record<string, HeldSet>): Record<string, HeldSet> => Object.fromEntries(
    Object.entries(sets).flatMap(([source, { SourceId, SourceName, ...set }]): [string, HeldSet][] => {
      const Properties = lookedUp(set.Properties);
      const Inherited = setsLookedUp(set.Inherited ?? {});
      if (!holdsAny(Properties) && !holdsAny(Inherited)) return [];
      return [[source, { SourceId, SourceName, Properties, ...(holdsAny(Inherited) ? { Inherited } : {}) }]];
    }));
  const { Id, Name, IsArchetype } = thing;
  const DerivedProperties = lookedUp(thing.DerivedProperties ?? {});
  const InheritedOverrides = setsLookedUp(thing.InheritedOverrides ?? {});
  return {
    Id, Name, IsArchetype,
    Properties: lookedUp(thing.Properties),
    ...(holdsAny(DerivedProperties) ? { DerivedProperties } : {}),
    ...(holdsAny(InheritedOverrides) ? { InheritedOverrides } : {}),
  };
}

function relationshipHanded({ Id, Name, SubjectId, PredicateId, TargetId, Properties }: HeldRelationship): HeldRelationship {
  return { Id, ...(Name ? { Name } : {}), SubjectId, PredicateId, TargetId, ...(holdsAny(Properties) ? { Properties } : {}) };
}

function rangesHanded(ranges: ThingRangesResponse, states: ReadonlySet<string>, language: string): ThingRangesResponse {
  const asked = (all: RangeDto[]): RangeDto[] => all.filter((range) => states.has(range.Name)).map((range) => (
    range.Wording ? { ...range, Wording: wordsInOneLanguage(range.Wording, language) } : range));
  const inherited = (sets: ThingRangesResponse['InheritedRanges']): ThingRangesResponse['InheritedRanges'] =>
    sets.map((set) => ({ ...set, Ranges: asked(set.Ranges), Inherited: inherited(set.Inherited) }));
  return { ...ranges, OwnRanges: asked(ranges.OwnRanges), InheritedRanges: inherited(ranges.InheritedRanges) };
}

const NO_NAMES: ReadonlySet<string> = new Set();

function handedToAView({ used, namesOf, ranges }: PageLookups, things: HeldThing[], relationships: HeldRelationship[], language: string) {
  return {
    things: things.filter((thing) => used.has(thing.Id)).map((thing) => thingHanded(thing, namesOf.get(thing.Id) ?? NO_NAMES, language)),
    relationships: relationships
      .filter((one) => used.has(one.SubjectId) && used.has(one.PredicateId) && used.has(one.TargetId))
      .map(relationshipHanded),
    ranges: Object.fromEntries([...ranges.answers].map(([path, answer]) => [path, JSON.stringify(rangesHanded(answer, ranges.statesAsked, language))])),
  };
}

type LabelledRow = { label: string; [part: string]: unknown };

/** A chart or a table has no one value for each Thing to set in a row, so it is named and not compared. */
function comparedRows(readings: SectionRead[][]) {
  const rows: Record<string, unknown>[] = [];
  const notCompared: Record<string, unknown>[] = [];
  readings[0].forEach((section, sectionAt) => section.widgets.forEach((first, widgetAt) => {
    const each = readings.map((reading) => reading[sectionAt].widgets[widgetAt]);
    const named = {
      ...(section.title !== undefined ? { section: section.title } : {}),
      ...(first.title !== undefined ? { widget: first.title } : {}),
    };
    const unreadable = each.find((widget) => widget.unreadable !== undefined)?.unreadable;
    if (unreadable !== undefined) {
      notCompared.push({ ...named, type: first.type, because: unreadable });
    } else if (first.type === 'kpi') {
      rows.push({ ...named, kind: 'figure', values: each.map(({ value, worded, unit }) => ({ value, worded, ...(unit !== undefined ? { unit } : {}) })) });
    } else if (first.type === 'working') {
      (first.rows as LabelledRow[]).forEach((row, rowAt) => rows.push({
        ...named,
        kind: 'figure',
        label: row.label,
        values: each.map((widget) => (widget.rows as LabelledRow[])[rowAt]).map(({ value, worded, unit }) => ({ value, worded, ...(unit !== undefined ? { unit } : {}) })),
      }));
    } else if (first.type === 'verdict') {
      (first.rows as LabelledRow[]).forEach((row, rowAt) => rows.push({
        ...named,
        kind: 'verdict',
        label: row.label,
        values: each.map((widget) => ({
          verdicts: ((widget.rows as LabelledRow[])[rowAt].verdicts as { state: string; sentence: string }[]).map(({ state, sentence }) => ({ state, sentence })),
        })),
      }));
    } else {
      notCompared.push({ ...named, type: first.type });
    }
  }));
  return { rows, notCompared };
}

const NOT_A_PAGE = 'The description cannot be read as a page';

const isATypeOfWidget = (type: unknown): boolean => typeof type === 'string' && (WIDGET_TYPES as string[]).includes(type);

function descriptionRead(descriptionJson: string): DashboardSpecification {
  const specification = parseSpecification(descriptionJson);
  if (!specification) throw new Error(`${NOT_A_PAGE}: it has to be a JSON object holding a list of sections.`);
  if (typeof specification.title !== 'string') throw new Error(`${NOT_A_PAGE}: it has no title.`);
  for (const section of specification.sections) {
    if (!section || !Array.isArray(section.widgets)) throw new Error(`${NOT_A_PAGE}: a section holds no list of widgets.`);
    for (const widget of section.widgets) {
      if (!widget || !isATypeOfWidget(widget.type)) throw new Error(`${NOT_A_PAGE}: ${quoted(String(widget?.type))} is not a type of widget.`);
      const unknown = slotsOf(widget).find((binding) => !BINDING_KINDS.includes(binding.kind));
      if (unknown) throw new Error(`${NOT_A_PAGE}: ${quoted(String(unknown.kind))} is not a kind of binding.`);
    }
  }
  return specification;
}

function pageNamedIn(replaces: string, published: DashboardDescriptor[]): DashboardDescriptor {
  const named = published.find((page) => page.id === replaces) ?? published.find((page) => page.name === replaces);
  if (!named) throw new Error(`No page is published as ${quoted(replaces)}, so there is nothing for replaces to name.`);
  return named;
}

function inKeyOrder(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(inKeyOrder);
  if (!value || typeof value !== 'object') return value;
  const keys = Object.keys(value).sort();
  return Object.fromEntries(keys.map((key) => [key, inKeyOrder((value as Record<string, unknown>)[key])]));
}

/** Compared as JSON values, so the order a description lists its keys in and the designer's mark do not tell two descriptions apart. */
function describesTheSamePage(held: DashboardSpecification, sent: DashboardSpecification): boolean {
  const compared = (specification: DashboardSpecification) => JSON.stringify(inKeyOrder({ ...specification, designed: undefined }));
  return compared(held) === compared(sent);
}

function findingsOf(specification: DashboardSpecification, name: string, answers: DesignCheckContext): DesignFinding[] {
  try {
    return checkDesign(specification, name, answers);
  } catch (unreadable) {
    throw new Error(`${NOT_A_PAGE}: ${messageOf(unreadable)}`);
  }
}

/** The kind a full path names is asked for too, since only a kind that is read can be found to declare the property. */
function identifiersAskedOf(specification: DashboardSpecification, name: string): string[] {
  const asked = new Set<unknown>();
  const noted = (referenced: unknown) => {
    asked.add(referenced);
    return true;
  };
  findingsOf(specification, name, {
    isKind: noted,
    isPredicate: noted,
    statesOf: () => undefined,
    propertiesOf: () => undefined,
    holdsProperty: (kind, property) => {
      asked.add(kind);
      asked.add(propertyReference(property).source);
      return undefined;
    },
    iconsTaken: new Set(),
    compareKind: specification.compare?.archetype,
  });
  return [...asked].filter((referenced): referenced is string => typeof referenced === 'string' && hasTheShapeOfAnIdentifier(referenced));
}

async function statesRead(kind: VosThing, host: Host): Promise<string[]> {
  try {
    return statesOf(JSON.parse(await host.get(rangesPath(kind.Id))) as ThingRangesResponse);
  } catch {
    throw new Error(`The states of the kind ${quoted(kind.Name)} could not be read, so the description was not checked.`);
  }
}

function findingPlaced(finding: DesignFinding, specification: DashboardSpecification, language: string) {
  const section = finding.section === undefined ? undefined : specification.sections[finding.section];
  const widget: { title?: string } | undefined = finding.widget === undefined ? undefined : section?.widgets[finding.widget];
  return {
    code: finding.code,
    ...(finding.named ? { named: finding.named } : {}),
    ...(section?.title ? { section: section.title } : {}),
    ...(widget?.title ? { widget: widget.title } : {}),
    sentence: designFindingSentence(finding, language),
  };
}

const pageReader = {
  tellWarningsTo(told: (warning: string) => void): void {
    toldOfAWarning = told;
  },

  navigationSelector(): string {
    return JSON.stringify(NAVIGATION_AND_SETTINGS);
  },

  hold(key: string, thingsJson: string, relationshipsJson: string): void {
    held.set(key, buildModelIndex(JSON.parse(thingsJson).map(unwrapThing), JSON.parse(relationshipsJson).map(unwrapRelationship)));
  },

  release(key: string): void {
    held.delete(key);
  },

  listPages(key: string, language: string): string {
    return JSON.stringify(discoverDashboardsFromIndex(indexHeldAs(key), language).map((page) => ({
      id: page.id,
      name: page.name,
      title: textOr(page.specification?.title, page.name),
      address: page.routeKey,
      readable: page.specification !== null,
    })));
  },

  listPagesTakingPresses(key: string): string {
    return JSON.stringify(discoverDashboardsFromIndex(indexHeldAs(key)).flatMap((page) => {
      const pressed = pressedWidgetsWritten(page);
      if (pressed.length === 0) return [];
      return [{
        id: page.id,
        title: textOr(page.specification!.title, page.name),
        waitingStates: textsOf(pressed.map((widget) => (widget.type === 'action' && widget.rows?.kind === 'stateList' ? widget.rows.state : undefined))),
        choices: textsOf(pressed.flatMap((widget) => (widget.type === 'form' ? [widget.submit] : (widget.writes?.choices ?? []).map((choice) => choice?.label)))),
      }];
    }));
  },

  selectorFor(key: string, pageId: string, scopeIdsJson: string): string {
    const page = pageOf(indexHeldAs(key), pageId);
    if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
    return JSON.stringify(selectionReadOnce(page.specification, JSON.parse(scopeIdsJson) as (string | null)[]));
  },

  /** What one Thing needs sent for its figures to be explained: the Thing, the kinds it is, and the
   *  Things that word its inputs, with the kinds whose members hold an input where it totals over them. */
  selectorForThing(thingId: string, memberKindsJson: string): string {
    const memberKinds: string[] = JSON.parse(memberKindsJson);
    const selector: SubscriptionSelector = {
      ids: [thingId, PROPERTY_NAME_ROLE],
      boundTypes: [PROPERTY_NAME_ROLE],
      names: [IS_PREDICATE, BINDS_PREDICATE_NAME, NAMES_PROPERTY_OF_PREDICATE, ...memberKinds],
      traverse: [
        { predicate: NAMES_PROPERTY_OF_PREDICATE, direction: 'outgoing', depth: 1 },
        { predicate: BINDS_PREDICATE_NAME, direction: 'outgoing', depth: 1 },
      ],
    };
    return JSON.stringify(selector);
  },

  /** The kinds whose members hold an input of the Thing's figures, which have to be loaded as well
   *  before those inputs can be named in the reader's language. */
  memberKindsOf(key: string, thingId: string): string {
    const index = indexHeldAs(key);
    const kinds = inputsOf(thingOf(index, thingId), index).inputs.flatMap((input) => (input.memberKind ? [input.memberKind] : []));
    return JSON.stringify([...new Set(kinds)]);
  },

  scopesOf(key: string, pageId: string, language: string): string {
    const index = indexHeldAs(key);
    const page = pageOf(index, pageId);
    return JSON.stringify(page.specification ? scopeEntities(page.specification, index, language) : []);
  },

  async readPage(key: string, pageId: string, scopeId: string | null, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const page = pageOf(index, pageId);
    return JSON.stringify({ page: page.name, scopeId, language, sections: await sectionsRead(index, page, scopeId, language, host) });
  },

  /** The Things and relationships are given again as they were selected, because those held have lost how their values were written. */
  async drawnFrom(
    key: string, pageId: string, scopeIdsJson: string, language: string, thingsJson: string, relationshipsJson: string, host: Host,
  ): Promise<string> {
    const index = indexHeldAs(key);
    const lookups = await lookUpThePage(index, pageOf(index, pageId), JSON.parse(scopeIdsJson) as (string | null)[], language, host);
    return JSON.stringify(handedToAView(lookups, JSON.parse(thingsJson) as HeldThing[], JSON.parse(relationshipsJson) as HeldRelationship[], language));
  },

  async comparePage(key: string, pageId: string, scopeIdsJson: string, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const page = pageOf(index, pageId);
    const scopeIds: string[] = JSON.parse(scopeIdsJson);
    const readings: SectionRead[][] = [];
    for (const scopeId of scopeIds) readings.push(await sectionsRead(index, page, scopeId, language, host));
    return JSON.stringify({
      page: page.name,
      language,
      things: scopeIds.map((scopeId) => ({ id: scopeId, name: thingOf(index, scopeId).Name })),
      ...comparedRows(readings),
    });
  },

  async listInputs(key: string, thingId: string, figure: string | null, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const ranges = await readsAnsweredBy(host).thingRanges(thingId);
    return JSON.stringify(await inputsListed(index, thingOf(index, thingId), figure, language, ranges));
  },

  inputOfThing(key: string, thingId: string, property: string): string {
    const index = indexHeldAs(key);
    const thing = thingOf(index, thingId);
    return JSON.stringify({
      thing: { id: thing.Id, name: thing.Name, isKind: index.archetypeIds.has(thing.Id) },
      property,
      ...holdingOf(thing, property, index),
      ...statingOf(thing, property, index, boundsDeclaredIn(index)),
    });
  },

  async figuresOfThing(key: string, thingId: string, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const thing = thingOf(index, thingId);
    const ranges = await readsAnsweredBy(host).thingRanges(thingId);
    const values = effectiveProperties(thing, index);
    const held = new Set(statesHeldBy(thing));
    return JSON.stringify({
      thing: { id: thing.Id, name: thing.Name },
      figures: Object.keys(effectiveDerivedDefinitions(thing, index)).map((figure) => ({
        figure,
        value: values[figure] ?? null,
        worded: formatNumberIn(nullableNumber(values[figure]), undefined, language),
        judgedBy: judgementsOf(thing, figure, ranges),
      })),
      statesHeld: [...held],
      ranges: everyRangeOf(ranges).map((range) => ({ state: range.Name, criteria: range.Criteria, held: held.has(range.Name) })),
    });
  },

  async inputsOfThing(key: string, thingId: string, figure: string | null, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const thing = thingOf(index, thingId);
    const ranges = await readsAnsweredBy(host).thingRanges(thingId);
    return JSON.stringify(await inputsRead(index, thing, figure, language, ranges));
  },

  originOf(key: string, thingId: string, property: string): string {
    const index = indexHeldAs(key);
    const thing = thingOf(index, thingId);
    return JSON.stringify({ thing: { id: thing.Id, name: thing.Name }, property, ...holdingOf(thing, property, index), assumedFrom: valueOrigin(thing, property, index).assumedFrom });
  },

  pageRole(): string {
    return PAGE_ROLE_ID;
  },

  /** No Thing of a kind is asked for, so the cost does not grow with the model. */
  selectorForDescription(name: string | null, descriptionJson: string): string {
    const selector: SubscriptionSelector = {
      ...NAVIGATION_AND_SETTINGS,
      ids: [...new Set([...NAVIGATION_AND_SETTINGS.ids!, ...identifiersAskedOf(descriptionRead(descriptionJson), name ?? '')])],
      includeLaterMatches: false,
    };
    return JSON.stringify(selector);
  },

  async checkDescription(key: string, nameAsked: string | null, descriptionJson: string, replaces: string | null, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const specification = descriptionRead(descriptionJson);
    const published = discoverDashboardsFromIndex(index);
    const replaced = replaces === null ? undefined : pageNamedIn(replaces, published);
    const asked = nameAsked?.trim() ?? '';
    if (replaced && asked && asked !== replaced.name) throw new Error('With replaces the page keeps its name; leave name out.');
    if (!replaced && !asked) throw new Error('A new page needs a name.');
    const name = replaced?.name ?? asked;

    const publishedUnderTheName = replaced ? undefined : published.find((page) => page.name === name);
    if (publishedUnderTheName?.specification && describesTheSamePage(publishedUnderTheName.specification, specification))
      return JSON.stringify({ refusals: [], warnings: [], name, alreadyPublished: { id: publishedUnderTheName.id, name } });

    const iconsTaken = new Set(published.filter((page) => page.id !== replaced?.id).map((page) => page.specification?.icon).filter((icon): icon is string => !!icon));
    const answersWith = (statesOfKind: DesignCheckContext['statesOf']): DesignCheckContext => ({
      isKind: (kind) => !!kindWithId(kind, index),
      isPredicate: (predicate) => index.predicateIdToName.has(predicate),
      statesOf: statesOfKind,
      propertiesOf: (kind) => (kindWithId(kind, index) ? propertiesOf(kind, index) : undefined),
      holdsProperty: (kind, property) => kindHoldsProperty(kind, property, index),
      iconsTaken,
      compareKind: specification.compare?.archetype,
    });

    const kindsWithAStateNamed = new Set<string>();
    findingsOf(specification, name, answersWith((kind) => {
      kindsWithAStateNamed.add(kind);
      return undefined;
    }));
    const states = new Map<string, string[]>();
    for (const kind of kindsWithAStateNamed) {
      const held = kindWithId(kind, index);
      if (held) states.set(kind, await statesRead(held, host));
    }

    const heldByPublishedPages = checkAgainstPublishedPages(
      name,
      specification.title,
      published.map((page) => ({ id: page.id, name: page.name, title: page.specification?.title, designed: page.specification?.designed === true })),
      replaced?.id,
    );
    const findings = [...findingsOf(specification, name, answersWith((kind) => states.get(kind))), ...heldByPublishedPages];
    const pageKind = thingIdBoundBy(PAGE_ROLE_ID, index);
    const isPredicate = index.predicateNameToId.get(IS_PREDICATE);
    const placedWhere = (severity: DesignFinding['severity']) =>
      findings.filter((finding) => finding.severity === severity).map((finding) => findingPlaced(finding, specification, language));
    const refusals = placedWhere('refusal');
    return JSON.stringify({
      refusals,
      warnings: placedWhere('warning'),
      name,
      ...(replaced ? { replaces: { id: replaced.id, name: replaced.name } } : {}),
      ...(pageKind ? { pageKind } : {}),
      ...(isPredicate ? { isPredicate } : {}),
      ...(refusals.length === 0 ? { description: JSON.stringify({ ...specification, designed: true }) } : {}),
    });
  },

  async listActions(key: string, pageId: string, widgetTitle: string | null, scopeId: string | null, row: string | null, limit: number, language: string, host: Host): Promise<string> {
    const { page, context } = pageInHand(key, pageId, scopeId, language, host);
    if (row !== null) {
      if (widgetTitle === null) throw new Error('A row is named with the action widget that lists it.');
      const inHand = await rowInHand(page, widgetTitle, row, context, language);
      const listed = { widget: widgetTitle, ...(await rowsWithTheirChanges(inHand.widget, [inHand.row], context)), rowsNotShown: 0, choices: await choicesListed(inHand, inHand.row) };
      return JSON.stringify({ page: page.name, actionLists: [listed], forms: [] });
    }
    const pressed = widgetTitle === null ? widgetsOf(page).filter(isPressed) : [pressedWidgetOf(page, widgetTitle)];
    const actionLists: object[] = [];
    const forms: object[] = [];
    for (const widget of pressed) {
      try {
        if (widget.type === 'form') {
          forms.push(await formListed(widget, context));
        } else {
          const inHand = await actionListInHand(widget, context, language);
          actionLists.push({
            widget: widget.title,
            ...(await rowsWithTheirChanges(widget, inHand.rows.slice(0, limit), context)),
            rowsNotShown: Math.max(0, inHand.rows.length - limit),
            choices: await choicesListed(inHand),
          });
        }
      } catch (refused) {
        (widget.type === 'form' ? forms : actionLists).push(unreadable(widget, refused));
      }
    }
    const nothingToPress = pressed.length === 0 ? { nothingToPress: 'This page holds no action list and no form, so there is nothing on it to press.' } : {};
    return JSON.stringify({ page: page.name, actionLists, forms, ...nothingToPress });
  },

  async composePress(key: string, pageId: string, widgetTitle: string, scopeId: string | null, row: string | null, choiceKey: string | null, answersJson: string, language: string, host: Host): Promise<string> {
    const { page, context } = pageInHand(key, pageId, scopeId, language, host);
    const pressed = pressedWidgetOf(page, widgetTitle);
    if (pressed.type === 'form') {
      if (row !== null || choiceKey !== null) throw new Error('A press on a form names no row and no choice.');
      const { entered, post } = await formFilled(pressed, widgetTitle, answersJson, context);
      return JSON.stringify({ widget: widgetTitle, writes: [{ write: 'post', via: post.via, body: formRequest(pressed, entered, post.act) }] });
    }
    if (row === null || choiceKey === null) throw new Error('A press on an action list names the row and the choice.');
    const inHand = await rowInHand(page, widgetTitle, row, context, language);
    const offered = choiceKeyed(inHand, choiceKey);
    const fields = asksOf(inHand.widget, offered.choice);
    const refused = pressRefusedFor(fields, offered.choice.changes !== undefined);
    if (refused) throw new Error(`${refused} The choice: ${quoted(offered.choice.label)}`);
    const entered = enteredFrom(answersJson, fields, await rostersOf(inHand, offered), 'choice');
    const composed = pressOf(inHand.widget, inHand.row, offered, entered, (predicate) => relationshipTypeOf(predicate, inHand.context.index), (id) => inHand.context.index.byId.get(id)?.Name);
    if ('refusal' in composed) throw new Error(composed.refusal);
    return JSON.stringify({
      widget: widgetTitle,
      row: rowNamed(inHand.widget, inHand.row, language),
      choice: { key: offered.key, label: offered.choice.label, ...standsFor(inHand, offered) },
      writes: composed.writes,
    });
  },

  async checkForm(key: string, pageId: string, widgetTitle: string, scopeId: string | null, answersJson: string, language: string, host: Host): Promise<string> {
    const { page, context } = pageInHand(key, pageId, scopeId, language, host);
    const form = pressedWidgetOf(page, widgetTitle);
    if (form.type !== 'form') throw new Error(`Only a form offers a check, so this action list offers no check: ${quoted(widgetTitle)}`);
    const { entered, post } = await formFilled(form, widgetTitle, answersJson, context);
    if (!form.preview) throw new Error(`This form offers no check: ${quoted(widgetTitle)}`);
    const throughTheReads: ModelReads = { ...context.reads, press: async (path, body) => JSON.parse(await host.post(path, JSON.stringify(body))) };
    const answer = await postToEndpoint(throughTheReads, post.via, formRequest(form, entered, form.preview.act));
    return JSON.stringify({
      widget: widgetTitle,
      check: form.preview.label,
      ...(answer.error === undefined ? { said: answer.said ?? '' } : { refused: answer.error }),
    });
  },

  async sendPress(writesJson: string, writes: Writes): Promise<string> {
    return JSON.stringify(await sendPress(JSON.parse(writesJson) as PressWrite[], writesAnsweredBy(writes)));
  },

  async explain(key: string, thingId: string, figure: string, language: string, host: Host): Promise<string> {
    const index = indexHeldAs(key);
    const thing = thingOf(index, thingId);
    const context = contextFor(index, thingId, language, host);
    const ranges = await context.reads.thingRanges(thingId);
    const worked = asRows(await resolveBinding({ kind: 'working', thing: thingId, property: figure }, context));
    const read = await inputsRead(index, thing, figure, language, ranges);
    return JSON.stringify({
      thing: read.thing,
      figure,
      ...holdingOf(thing, figure, index),
      worded: formatNumberIn(nullableNumber(effectiveProperties(thing, index)[figure]), undefined, language),
      judgedBy: judgementsOf(thing, figure, ranges),
      workedOutFrom: workingRuns(worked, language),
      inputs: read.inputs,
      inputsLeftOut: read.leftOut,
    });
  },
};

(globalThis as { pageReader?: typeof pageReader }).pageReader = pageReader;
