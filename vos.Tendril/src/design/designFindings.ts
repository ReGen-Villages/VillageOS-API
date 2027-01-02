import i18next from 'i18next';
import { CHART_SHAPE_TYPE } from '../api/dashboardApi';
import { TENDRIL_NAMESPACE, TENDRIL_SENTENCE_OPTIONS } from '../i18n/words';
import type { AskedValue, Binding, DashboardSpecification, ThingAddition, ThingChange, ValueWrittenTo, Widget } from '../types/dashboard';
import { OVERLAY_DRAWINGS } from '../types/dashboard';
import { MOST_CELLS_A_MAP_DRAWS, cellsIn, gridOf } from '../utils/gridValue';
import { propertyReference } from '../utils/propertyMapper';
import { BINDING_KINDS } from './bindingKinds';
import { GEOJSON_DRAWN_IN } from './geoJsonDrawing';
import { rowKindOf, rowsBindingOf } from './rowKind';
import { unboundSlots } from './unboundSlots';

/** Nothing checks a specification written in a browser as the seed validation checks a seeded one, so its
 *  rules are carried here and judged before the page is written. A refusal stops the write; a warning does not. */

export const DESIGN_FINDING_CODES = [
  'namesAnUnknownKind',
  'namesAnUnknownPredicate',
  'namesAnUnknownState',
  'namesAnUnknownProperty',
  'propertyTwoKindsDeclare',
  'sortKeyNoColumnCarries',
  'searchKeyNoRowCarries',
  'tableWithoutARowCap',
  'pageWithoutAnIcon',
  'iconAlreadyTaken',
  'nameCarriesDashboard',
  'comparedPropertyIsNotANumber',
  'columnOnAnUnboundedValue',
  'stateBindingWithoutScope',
  'widgetBoundToNothing',
  'mapReadsAChartShape',
  'mapOutlineIsNotAValue',
  'mapEntryNamesAnUnknownGroup',
  'entrancesInAMapGroup',
  'gridOverTheMostAMapDraws',
  'nameOrTitleHeldByAPage',
  'replacesAPageTheSeedPublished',
  'overlayNamesAnUnknownDrawing',
  'writesAFieldItDoesNotAsk',
  'comparesWithoutALabel',
  'comparesWithoutAKind',
] as const;

export type DesignFindingCode = (typeof DESIGN_FINDING_CODES)[number];

export interface DesignFinding {
  severity: 'refusal' | 'warning';
  code: DesignFindingCode;
  section?: number;
  widget?: number;
  /** The word the finding is about, where there is one. */
  named?: string;
}

export function designFindingSentence(finding: Pick<DesignFinding, 'code' | 'named'>, language?: string): string {
  return i18next.t(`designFinding.${finding.code}`, {
    named: finding.named ?? '',
    ns: TENDRIL_NAMESPACE,
    lng: language,
    ...TENDRIL_SENTENCE_OPTIONS,
  });
}

export interface PropertyCandidate {
  name: string;
  /** The full path a binding holds: the identifier of the kind that first declared the name, and the name. */
  reference: string;
  /** The name of the kind that declares it — the kind asked about, or one above it. */
  declaredBy: string;
  /** A value read off one instance, so a reader can tell `capacity` on one kind from another. */
  example: unknown;
  numeric: boolean;
  declaredType?: string;
}

export const NUMBER_TYPES: ReadonlySet<string> = new Set([
  'vos.Integer', 'vos.LongInteger', 'vos.Double', 'vos.Float', 'vos.Decimal', 'vos.DerivedDecimal', 'vos.DerivedInteger', 'vos.DecimalExpression',
]);

/** A ranking turns a yes into 1 and a no into 0, so it compares a yes or no as it compares a number. */
const RANKED_AS_A_NUMBER: ReadonlySet<string> = new Set([...NUMBER_TYPES, 'vos.Boolean']);

function candidatesFor(reference: string, candidates: PropertyCandidate[]): PropertyCandidate[] {
  const { source, name } = propertyReference(reference);
  return candidates.filter((candidate) => (source === undefined ? candidate.name === name : candidate.reference === reference));
}

/** Nothing where a bare name has two sources, since the page reads no value for it then. */
function candidateFor(reference: string, candidates: PropertyCandidate[] | undefined): PropertyCandidate | undefined {
  const matching = candidatesFor(reference, candidates ?? []);
  return matching.length === 1 ? matching[0] : undefined;
}

function comparesAsANumber(property: PropertyCandidate): boolean {
  return property.declaredType !== undefined
    ? RANKED_AS_A_NUMBER.has(property.declaredType)
    : property.numeric || typeof property.example !== 'string';
}

export interface DesignCheckContext {
  isKind: (name: string) => boolean;
  isPredicate: (name: string) => boolean;
  /** The states a kind derives, or undefined where they are not known yet — nothing is refused on a
   *  state until the kind's states have been read. */
  statesOf: (kind: string) => string[] | undefined;
  /** What a kind declares, or undefined where the kind is not known. */
  propertiesOf: (kind: string) => PropertyCandidate[] | undefined;
  /** Whether a kind holds a property, or undefined where the kind is not known. */
  holdsProperty: (kind: string, property: string) => boolean | undefined;
  /** The icons the other pages ask for. */
  iconsTaken: Set<string>;
  compareKind?: string;
}

/** A text value longer than this cannot be given a column without it deciding the page's width. */
const UNBOUNDED_TEXT = 80;

/** The sidebar drops this word from a page's name, so a name made of it alone is a blank entry. */
const WORD_THE_NAVIGATION_DROPS = 'Dashboard';

type Where = { section?: number; widget?: number };

function kindOf(binding: Binding, context: DesignCheckContext, rowKind: string | undefined): string | undefined {
  if (binding.kind === 'thingList') return binding.archetype;
  const path = 'via' in binding ? binding.via : undefined;
  if (path && path.length > 0) return path[path.length - 1].archetype;
  if ('archetype' in binding && binding.archetype) return binding.archetype;
  if (binding.kind === 'compareEntities') return context.compareKind;
  if ('thing' in binding && binding.thing && binding.thing !== '$scope') return undefined;
  return rowKind ?? context.compareKind;
}

/** The archetype a binding names is the only word for what holds the state: a scope reaches a kind the
 *  specification never writes down, and the kind a page compares is a different one. */
function kindHoldingTheStates(binding: Binding, kind: string | undefined): string | undefined {
  const selectsMembersOfTheState = binding.kind === 'stateCount' || binding.kind === 'stateList';
  return selectsMembersOfTheState ? binding.archetype : kind;
}

interface HeldBinding {
  binding: Binding;
  rowKind?: string;
  underOptions: boolean;
}

/** Every binding a widget holds, however deep, with whether it lists what a field picks from and the
 *  kind of the row it is worked out for. */
function bindingsOf(node: unknown, rowKind: string | undefined, underOptions: boolean, found: HeldBinding[]): void {
  if (Array.isArray(node)) {
    for (const entry of node) bindingsOf(entry, rowKind, underOptions, found);
    return;
  }
  if (!node || typeof node !== 'object') return;
  const held = node as Record<string, unknown>;
  const isBinding = typeof held.kind === 'string' && (BINDING_KINDS as string[]).includes(held.kind);
  if (isBinding) {
    const binding = held as unknown as Binding;
    found.push({ binding, rowKind, underOptions });
    const rowKindWithin = binding.kind === 'stateList' || binding.kind === 'thingList' ? binding.archetype : binding.kind === 'compareEntities' ? undefined : rowKind;
    for (const [key, value] of Object.entries(held)) {
      if (key === 'computed') bindingsOf(value, rowKindWithin, underOptions, found);
      else bindingsOf(value, rowKind, underOptions, found);
    }
    return;
  }
  for (const [key, value] of Object.entries(held)) bindingsOf(value, rowKind, underOptions || key === 'options', found);
}

function namedStatesOf(binding: Binding): string[] {
  const named: string[] = [];
  if ('state' in binding && binding.state) named.push(binding.state);
  if ('excludeState' in binding && binding.excludeState) named.push(binding.excludeState);
  if ('inState' in binding && binding.inState) named.push(binding.inState);
  if (binding.kind === 'stateOf') named.push(...binding.states);
  if (binding.kind === 'verdict') named.push(...binding.states.map((candidate) => candidate.state));
  return named;
}

function namedPropertiesOf(binding: Binding): string[] {
  switch (binding.kind) {
    case 'aggregate':
      return binding.property ? [binding.property] : [];
    case 'history':
      return [binding.property, binding.pairedWith?.property].filter((name): name is string => !!name);
    case 'property':
    case 'working':
    case 'origin':
      return binding.property ? [binding.property] : [];
    case 'timeseries':
      return [binding.happenedAt, ...(binding.property ? [binding.property] : [])];
    default:
      return [];
  }
}

export function checkDesign(specification: DashboardSpecification, name: string, context: DesignCheckContext): DesignFinding[] {
  const findings: DesignFinding[] = [];
  const refuse = (code: DesignFindingCode, where: Where, named?: string) => findings.push({ severity: 'refusal', code, ...where, ...(named ? { named } : {}) });
  const warn = (code: DesignFindingCode, where: Where, named?: string) => findings.push({ severity: 'warning', code, ...where, ...(named ? { named } : {}) });

  if (!specification.icon) refuse('pageWithoutAnIcon', {});
  else if (context.iconsTaken.has(specification.icon)) refuse('iconAlreadyTaken', {}, specification.icon);
  if (name.includes(WORD_THE_NAVIGATION_DROPS) || specification.title.includes(WORD_THE_NAVIGATION_DROPS)) refuse('nameCarriesDashboard', {}, name);
  if (specification.compare) {
    const { label, archetype } = specification.compare;
    if (!label) refuse('comparesWithoutALabel', {});
    if (!archetype) refuse('comparesWithoutAKind', {});
    else if (!context.isKind(archetype)) refuse('namesAnUnknownKind', {}, archetype);
  }

  const report: Report = { refuse, warn };
  specification.sections.forEach((section, sectionIndex) => {
    if (section.backdrop) checkTheBindingsOf(section.backdrop, context, { section: sectionIndex }, report);
    section.widgets.forEach((widget, widgetIndex) => {
      const where = { section: sectionIndex, widget: widgetIndex };
      const rows = rowsBindingOf(widget);
      const rowKind = rowKindOf(rows, context.compareKind);

      for (const drawing of widget.overlays ?? []) {
        if (!OVERLAY_DRAWINGS.includes(drawing)) refuse('overlayNamesAnUnknownDrawing', where, drawing);
      }
      if (unboundSlots(widget).length > 0) warn('widgetBoundToNothing', where);
      if (widget.type === 'table') checkTable(widget, rows, rowKind ? context.propertiesOf(rowKind) : undefined, where, report);
      if (widget.type === 'leaderboard') checkLeaderboard(widget, context, where, report);
      const drawnChoices = widget.type === 'action' ? widget.writes.choicesFrom : undefined;
      for (const predicate of [drawnChoices?.predicate, drawnChoices?.offeredIn]) {
        if (predicate !== undefined && !context.isPredicate(predicate)) refuse('namesAnUnknownPredicate', where, predicate);
      }
      if (widget.type === 'form' && widget.writes?.adds) checkTheAddition(widget.writes.adds, widget.fields, context, where, report);
      if (widget.type === 'action') {
        for (const { changes, asks = [] } of widget.writes.choices) if (changes) checkTheChange(changes, asks, rowKind, context, where, report);
      }

      checkTheBindingsOf(widget, context, where, report, rowKind);
      if (widget.type === 'placesMap') checkTheGroupsOf(widget, where, report);
      if (widget.type === 'gridMap') {
        for (const grid of [widget.grid, widget.over?.grid]) if (grid) checkTheGridSize(grid, context, where, report);
      }
    });
  });
  return findings;
}

function checkTheBindingsOf(widget: Widget, context: DesignCheckContext, where: Where, report: Report, rowKind?: string) {
  const bindings: HeldBinding[] = [];
  bindingsOf(widget, rowKind, false, bindings);
  for (const held of bindings) {
    checkTheKindsAndPredicatesNamed(held.binding, context, where, report);
    checkTheStatesAndPropertiesNamed(held, context, where, report);
  }
  if (GEOJSON_DRAWN_IN[widget.type] === 'map') {
    for (const { binding } of bindings) {
      const property = propertyOfTheValue(binding, context);
      if (property?.declaredType === CHART_SHAPE_TYPE) report.refuse('mapReadsAChartShape', where, property.name);
    }
  }
  if ((widget.type === 'gridMap' || widget.type === 'placesMap' || widget.type === 'overlayMap') && widget.outline && widget.outline.kind !== 'value')
    report.refuse('mapOutlineIsNotAValue', where);
}

function checkTheAddition(adds: ThingAddition, asked: AskedValue[], context: DesignCheckContext, where: Where, report: Report) {
  if (!context.isKind(adds.archetype)) report.refuse('namesAnUnknownKind', where, adds.archetype);
  if (!asked.some(({ key }) => key === adds.nameFrom)) report.refuse('writesAFieldItDoesNotAsk', where, adds.nameFrom);
  checkTheWrittenFields(adds.fields, asked, adds.archetype, context, where, report);
  for (const { predicate } of adds.relates ?? []) if (!context.isPredicate(predicate)) report.refuse('namesAnUnknownPredicate', where, predicate);
}

function checkTheChange(changes: ThingChange, asked: AskedValue[], rowKind: string | undefined, context: DesignCheckContext, where: Where, report: Report) {
  checkTheWrittenFields(changes.fields ?? {}, asked, rowKind, context, where, report);
  if (rowKind) for (const { property } of changes.sets ?? []) checkTheProperty(property, rowKind, context, where, report);
}

function checkTheWrittenFields(
  fields: Record<string, ValueWrittenTo>, asked: AskedValue[], kind: string | undefined, context: DesignCheckContext, where: Where, report: Report,
) {
  const askedKeys = new Set(asked.map(({ key }) => key));
  for (const [key, writtenTo] of Object.entries(fields)) {
    if (!askedKeys.has(key)) report.refuse('writesAFieldItDoesNotAsk', where, key);
    if ('predicate' in writtenTo) {
      if (!context.isPredicate(writtenTo.predicate)) report.refuse('namesAnUnknownPredicate', where, writtenTo.predicate);
    } else if (kind) checkTheProperty(writtenTo.property, kind, context, where, report);
  }
}

function checkTheGroupsOf(widget: Extract<Widget, { type: 'placesMap' }>, where: Where, { refuse }: Report) {
  const { groups = [], circles = [], places = [], outlines = [], lines = [], plots = [] } = widget;
  const listed = new Set(groups.map(({ key }) => key));
  for (const { group } of [...circles, ...places, ...outlines, ...lines, ...plots]) {
    if (group !== undefined && !listed.has(group)) refuse('mapEntryNamesAnUnknownGroup', where, group);
  }
  if (places.some(({ markedAsEntrances, group }) => markedAsEntrances && group !== undefined)) refuse('entrancesInAMapGroup', where);
}

function propertyOfTheValue(binding: Binding, context: DesignCheckContext): PropertyCandidate | undefined {
  if (binding.kind !== 'value') return undefined;
  const kind = kindOf(binding, context, undefined);
  return kind ? candidateFor(binding.property, context.propertiesOf(kind)) : undefined;
}

// The page is designed against a kind, not a Thing, so a grid's size is known only where a Thing of the kind already holds one.
function checkTheGridSize(binding: Binding, context: DesignCheckContext, where: Where, { warn }: Report) {
  const grid = gridOf(propertyOfTheValue(binding, context)?.example);
  if (grid && cellsIn(grid) > MOST_CELLS_A_MAP_DRAWS) warn('gridOverTheMostAMapDraws', where, String(cellsIn(grid)));
}

interface Report {
  refuse: (code: DesignFindingCode, where: Where, named?: string) => void;
  warn: (code: DesignFindingCode, where: Where, named?: string) => void;
}

function checkTable(
  widget: Extract<Widget, { type: 'table' }>, rows: ReturnType<typeof rowsBindingOf>,
  rowProperties: PropertyCandidate[] | undefined, where: Where, { refuse, warn }: Report,
) {
  if (widget.visibleRows === undefined) refuse('tableWithoutARowCap', where);
  const carried = new Set([
    ...widget.columns.map((column) => column.key),
    ...(rows && 'computed' in rows ? (rows.computed ?? []).map((column) => column.key) : []),
  ]);
  if (widget.sortKey && !carried.has(widget.sortKey)) refuse('sortKeyNoColumnCarries', where, widget.sortKey);
  if (!rowProperties) return;
  for (const key of widget.searchKeys ?? [])
    if (!carried.has(key) && candidatesFor(key, rowProperties).length === 0) refuse('searchKeyNoRowCarries', where, key);
  for (const column of widget.columns) {
    const property = candidateFor(column.key, rowProperties);
    if (typeof property?.example === 'string' && property.example.length > UNBOUNDED_TEXT) warn('columnOnAnUnboundedValue', where, property.name);
  }
}

function checkLeaderboard(widget: Extract<Widget, { type: 'leaderboard' }>, context: DesignCheckContext, where: Where, { refuse }: Report) {
  if (widget.entities?.kind !== 'compareEntities' || !context.compareKind) return;
  const compared = context.propertiesOf(context.compareKind);
  for (const key of widget.entities.properties) {
    const property = candidateFor(key, compared);
    if (property && !comparesAsANumber(property)) refuse('comparedPropertyIsNotANumber', where, property.name);
  }
}

function checkTheKindsAndPredicatesNamed(binding: Binding, context: DesignCheckContext, where: Where, { refuse }: Report) {
  if ('archetype' in binding && binding.archetype && !context.isKind(binding.archetype)) refuse('namesAnUnknownKind', where, binding.archetype);
  if ('scope' in binding && binding.scope && !context.isPredicate(binding.scope.viaPredicate)) refuse('namesAnUnknownPredicate', where, binding.scope.viaPredicate);
  if (!('via' in binding)) return;
  for (const step of binding.via ?? []) {
    if (step.predicate && !context.isPredicate(step.predicate)) refuse('namesAnUnknownPredicate', where, step.predicate);
    if (step.archetype && !context.isKind(step.archetype)) refuse('namesAnUnknownKind', where, step.archetype);
  }
}

function checkTheStatesAndPropertiesNamed(
  { binding, rowKind, underOptions }: HeldBinding, context: DesignCheckContext, where: Where, { refuse, warn }: Report,
) {
  const kind = kindOf(binding, context, rowKind);
  const holdingStates = kindHoldingTheStates(binding, kind);
  const namedStates = namedStatesOf(binding);
  const states = holdingStates && namedStates.length > 0 ? context.statesOf(holdingStates) : undefined;
  if (states) for (const state of namedStates) if (!states.includes(state)) refuse('namesAnUnknownState', where, state);
  if (kind) for (const property of namedPropertiesOf(binding)) checkTheProperty(property, kind, context, where, { refuse, warn });
  if (context.compareKind && !underOptions && (binding.kind === 'stateCount' || binding.kind === 'stateList') && !binding.scope) warn('stateBindingWithoutScope', where);
}

function checkTheProperty(property: string, kind: string, context: DesignCheckContext, where: Where, { refuse, warn }: Report) {
  const { source, name } = propertyReference(property);
  if (context.holdsProperty(kind, property) === false) refuse('namesAnUnknownProperty', where, name);
  else if (source === undefined && candidatesFor(name, context.propertiesOf(kind) ?? []).length > 1) warn('propertyTwoKindsDeclare', where, name);
}
