import { thingApi } from '../api/thingApi';
import { modelApi } from '../api/modelApi';
import {
  NODE_KIND_ROLE, PipelineModel, ROLE, WIRE_TEXT_FIELDS, portsAreTheKinds, wireTextFrom,
  type ChoiceInformation, type FailureRuleInformation, type NodeKind, type PortInformation, type TypedValue,
} from './model';
import { ITEM_SETTINGS, itemSettingsOf, type ItemSettings } from './itemSettings';
import { RETRY_FIELDS, retrySettingsOf, type RetrySettings } from './retry';
import { UnfinishedSave } from './unfinishedSave';
import type { VosTypeName } from '../utils/constants';
import i18n from '../i18n';

// A pipeline is saved in the seed's shape, and every archetype an `is` is written to is the one the model binds
// to that role, never one named here. A node's place on the canvas is kept as x and y on its Thing, and a canvas
// handle is its port's Thing identifier, so a wire follows a renamed port.

const DOUBLE: VosTypeName = 'vos.Double';
const STRING: VosTypeName = 'vos.String';
const BOOLEAN: VosTypeName = 'vos.Boolean';
const INTEGER: VosTypeName = 'vos.Integer';
const env = (typeInfo: VosTypeName, value: unknown) => ({ typeInfo, value });

const WAIT_LIMITS = ['waitsAtMostMinutes', 'waitsAtMostRealMinutes'] as const;

function propertiesThePageSets(kind: NodeKind | undefined): readonly string[] {
  const ofEveryNode = ['x', 'y', 'parameterBindings'];
  if (!kind) return [...ofEveryNode, ...RETRY_FIELDS, ...ITEM_SETTINGS];
  if (kind === 'output') return [...ofEveryNode, 'when'];
  return kind === 'wait' || kind === 'relate' ? [...ofEveryNode, ...WAIT_LIMITS] : ofEveryNode;
}

export interface EditorNode extends ItemSettings {
  id: string;
  connectionId: string;
  label: string;
  x: number;
  y: number;
  ports: PortInformation[];
  /** In-port name to run-parameter key, kept as JSON in the node's `parameterBindings` property. */
  parameterBindings?: Record<string, string>;
  /** Absent for a node calling a service. A node of any kind binds no connection; a stop node's ports are its kind's,
   *  and every other kind's are declared by the person and persisted as its own port child-Things. */
  kind?: NodeKind;
  /** The Thing a node stands for — its catalyst at the start, its outcome at the end, the system a tell node tells, the
   *  pipeline a follow-on node starts — written as a relationship through the predicate the model binds to that role. */
  standsForId?: string;
  /** Every Thing a node calling a service stands for, which the person reads and does not change here. */
  standsForIds?: string[];
  choices?: ChoiceInformation[];
  /** In-port identifier → the Thing the node chose among those that port offers. */
  chosen?: Record<string, string>;
  /** The Output node's rule over what reached it; none means any fail wire reaching it fails the run. */
  rule?: string;
  /** A wait box's state, and the predicate whose reached Things it hands on once the state is entered. */
  waitsFor?: string;
  follows?: string;
  waitsAtMostMinutes?: number;
  waitsAtMostRealMinutes?: number;
  /** Only a node that calls a service is retried. */
  retry?: RetrySettings;
  failureRules?: FailureRuleInformation[];
  /** Every stated property the page has no field for. One the person removed stays here with the value null, so
   *  publishing empties it on the live node. */
  fixedValues?: Record<string, TypedValue>;
  /** The in port of a service node whose Thing must enter the state the node waits for. */
  awaitsThrough?: string;
  /** On a draft, the live node this node was copied from. */
  revises?: string;
}

export interface EditorEdge {
  id: string;
  source: string;
  sourceHandle: string;
  target: string;
  targetHandle: string;
  /** Dotted paths: this part of the output upstream goes to that part of the input downstream; empty means the
   *  whole payload. */
  fromPath?: string;
  toPath?: string;
  /** A JSONata expression run on each item, before the list expression sees them all and its value is placed. */
  itemTransform?: string;
  listTransform?: string;
  /** The results and choices the wire carries on: success, fail, or a choice of its source node. */
  takenOn?: string[];
}

/** A wire nobody has marked carries on success, as a newly drawn wire does. */
export function takenOnOf(takenOn: string[] | undefined, model: PipelineModel): string[] {
  const success = model.boundTo(ROLE.Success);
  return takenOn?.length ? takenOn : success ? [success] : [];
}

interface LoadedPipeline {
  name: string;
  nodes: EditorNode[];
  edges: EditorEdge[];
}

/** What a save needs the model to declare, in the order a refusal names them. */
export const PIPELINE_DECLARATIONS = [
  'isPredicate', 'pipelineArchetype', 'nodeArchetype', 'wireArchetype', 'wirePredicate',
  'inputConnector', 'outputConnector', 'takenOnPredicate', 'successResult',
  'holdsBoxPredicate', 'holdsPortPredicate', 'callsThroughPredicate', 'runsOnPredicate', 'holdsWirePredicate',
  'holdsPathPredicate',
] as const;
type PipelineDeclaration = (typeof PIPELINE_DECLARATIONS)[number];

/** The map from canvas node to Thing lets the editor put each node run's status, keyed by Thing, on its canvas node. */
interface SavedPipeline {
  pipelineId: string;
  nodeIdMap: Record<string, string>;
}

interface SaveOptions {
  /** The live pipeline a new draft is drawn from. */
  revises?: string;
  thingIdByCanvasId?: Record<string, string>;
  unfinished?: UnfinishedSave;
}

// An existing pipeline is updated in place, so its nodes keep their identifiers. Everything that changes what a run
// reads goes in one fragment, so a run starting meanwhile reads the old drawing or the new one and never a part of
// each. A fragment removes no Thing, so what the pipeline no longer holds is removed after it.
export async function savePipeline(
  name: string,
  nodes: EditorNode[],
  edges: EditorEdge[],
  model: PipelineModel,
  existingPipelineId?: string,
  options: SaveOptions = {},
): Promise<SavedPipeline> {
  const roles = rolesForSaving(nodes, model, options);
  const unfinished = options.unfinished ?? new UnfinishedSave();
  const pipelineId = existingPipelineId ?? unfinished.identifierFor('the pipeline');

  // A node keeps the Thing it was loaded or last saved into, so saving the fragment updates that Thing instead of adding a duplicate.
  const nodeThingId = new Map<string, string>();
  for (const n of nodes)
    nodeThingId.set(n.id,
      options.thingIdByCanvasId?.[n.id] ?? (model.isOf(n.id, ROLE.PipelineNode) ? n.id : unfinished.identifierFor(n.id)));

  const pipeline = { name, pipelineId, isNew: existingPipelineId === undefined, revises: options.revises };
  const fragment = pipelineFragment(pipeline, nodes, nodeThingId, roles, model);
  const persistedNodeIds = nodeIdsOf(pipelineId, model);
  addWires(fragment, edges, nodes, nodeThingId, persistedNodeIds, roles, unfinished, model);
  const keptNodeIds = new Set(nodeThingId.values());
  for (const nodeId of persistedNodeIds)
    if (!keptNodeIds.has(nodeId)) dropNode(fragment, model, pipelineId, nodeId);

  // What an earlier try left to remove stands again once a holder or this drawing has it.
  const stated = new Set(fragment.things.map((thing) => thing.Id));
  for (const thingId of [...unfinished.toRemove])
    if (stated.has(thingId) || isHeld(model, thingId)) unfinished.toRemove.delete(thingId);
  for (const thingId of fragment.thingsToRemove) unfinished.toRemove.add(thingId);
  await modelApi.applyFragment(JSON.stringify({
    Name: name, Things: fragment.things, Relationships: fragment.relationships,
    ...(fragment.retractions.size > 0 ? { Retractions: [...fragment.retractions].map((id) => ({ Id: id })) } : {}),
  }));
  for (const thingId of [...unfinished.toRemove]) {
    if (model.thing(thingId)) await thingApi.remove(thingId);
    unfinished.toRemove.delete(thingId);
  }

  return { pipelineId, nodeIdMap: Object.fromEntries(nodeThingId) };
}

function nodeIdsOf(pipelineId: string, model: PipelineModel): string[] {
  return model.reachedAlong(pipelineId, ROLE.HoldsBox).filter((t) => model.isOf(t.Id, ROLE.PipelineNode)).map((t) => t.Id);
}

/** A relationship in a fragment carries the predicate's name beside its identifier. */
interface JoinPredicate {
  id: string;
  name: string;
}

interface SavingRoles {
  isId: string;
  holdsBox: JoinPredicate;
  holdsPort: JoinPredicate;
  holdsWire: JoinPredicate;
  holdsPath: JoinPredicate;
  pipelineArchetype: string;
  nodeArchetype: string;
  wireArchetype: string;
  portArchetype: string | undefined;
  standsForId: string | undefined;
  choiceArchetype: string | undefined;
  revisesId: string | undefined;
  kindArchetype: (kind: NodeKind) => string | undefined;
}

function rolesForSaving(nodes: EditorNode[], model: PipelineModel, options: SaveOptions): SavingRoles {
  const isId = model.predicateIdByName('is');
  const joinAlong = (roleId: string): JoinPredicate | undefined => {
    const id = model.boundTo(roleId);
    return id ? { id, name: model.thing(id)?.Name ?? '' } : undefined;
  };
  const holdsBox = joinAlong(ROLE.HoldsBox);
  const holdsPort = joinAlong(ROLE.HoldsPort);
  const callsThrough = joinAlong(ROLE.CallsThrough);
  const runsOn = joinAlong(ROLE.RunsOn);
  const holdsWire = joinAlong(ROLE.HoldsWire);
  const holdsPath = joinAlong(ROLE.HoldsPath);
  const wireId = model.boundTo(ROLE.WirePredicate);
  const pipelineArchetype = model.boundTo(ROLE.Pipeline);
  const nodeArchetype = model.boundTo(ROLE.PipelineNode);
  // A wire is written as a Thing of the wire archetype, pointing at its target through the wire predicate,
  // so a save needs both — the archetype to say what the Thing is, the predicate to say where it goes.
  const wireArchetype = model.boundTo(ROLE.PipelineWire);
  const inputConnector = model.boundTo(ROLE.InputConnector);
  const outputConnector = model.boundTo(ROLE.OutputConnector);
  const takenOnId = model.boundTo(ROLE.TakenOn);
  const successId = model.boundTo(ROLE.Success);
  // The refusal names only what is missing; these checks also narrow what is answered below.
  if (!isId || !wireId || !wireArchetype || !pipelineArchetype || !nodeArchetype || !inputConnector || !outputConnector
      || !takenOnId || !successId || !holdsBox || !holdsPort || !callsThrough || !runsOn || !holdsWire || !holdsPath) {
    const found: Record<PipelineDeclaration, string | undefined> = {
      isPredicate: isId, pipelineArchetype, nodeArchetype, wireArchetype, wirePredicate: wireId,
      inputConnector, outputConnector, takenOnPredicate: takenOnId, successResult: successId,
      holdsBoxPredicate: holdsBox?.id, holdsPortPredicate: holdsPort?.id, callsThroughPredicate: callsThrough?.id,
      runsOnPredicate: runsOn?.id, holdsWirePredicate: holdsWire?.id, holdsPathPredicate: holdsPath?.id,
    };
    const missing = PIPELINE_DECLARATIONS.filter((declaration) => !found[declaration])
      .map((declaration) => i18n.t(`pipeline.declarations.${declaration}`));
    throw new Error(i18n.t('pipeline.noPipelineDeclarations', { missing: missing.join(', ') }));
  }

  const portArchetype = model.boundTo(ROLE.Port);
  const kindArchetype = (kind: NodeKind) => model.boundTo(NODE_KIND_ROLE[kind]);
  if (nodes.some((n) => n.kind && (!kindArchetype(n.kind) || (!portsAreTheKinds(n.kind) && !portArchetype))))
    throw new Error(i18n.t('pipeline.noPortRoles'));
  const standsForId = model.boundTo(ROLE.StandsFor);
  if (nodes.some((n) => n.standsForId || n.standsForIds?.length) && !standsForId)
    throw new Error(i18n.t('pipeline.noStandsForRole'));
  const choiceArchetype = model.boundTo(ROLE.DecisionPath);
  if (nodes.some((n) => n.choices?.length) && !choiceArchetype)
    throw new Error(i18n.t('pipeline.noChoiceRole'));
  const comparesWithId = model.boundTo(ROLE.ComparesWith);
  if (nodes.some((n) => n.choices?.some((choice) => choice.comparesWith.length)) && !comparesWithId)
    throw new Error(i18n.t('pipeline.noComparesWithRole'));
  const waits = nodes.filter((n) => n.kind === 'wait');
  if ((waits.length > 0 && (!model.boundTo(ROLE.CompletionRange) || !model.boundTo(ROLE.AwaitsThrough)))
      || (waits.some((n) => n.follows) && !model.boundTo(ROLE.ReachedAlong)))
    throw new Error(i18n.t('pipeline.noWaitRoles'));
  const revisesId = model.boundTo(ROLE.Revises);
  if ((options.revises || nodes.some((n) => n.revises)) && !revisesId)
    throw new Error(i18n.t('pipeline.noRevisesRole'));

  return {
    isId, holdsBox, holdsPort, holdsWire, holdsPath, pipelineArchetype, nodeArchetype, wireArchetype,
    portArchetype, standsForId, choiceArchetype, revisesId, kindArchetype,
  };
}

interface FragmentThing {
  Id: string;
  Name: string;
  Properties: Record<string, unknown>;
}

interface Dropped {
  /** Identifiers of relationships. */
  retractions: Set<string>;
  thingsToRemove: string[];
}

interface PipelineFragment extends Dropped {
  things: FragmentThing[];
  relationships: Array<{ Name: string; Subject: string; Predicate: string; Target: string }>;
}

/** A Thing another holder keeps is only let go of. */
function dropHeld(dropped: Dropped, model: PipelineModel, holderId: string, roleId: string, thingId: string) {
  for (const held of model.relationshipsAndTargetsAlong(holderId, roleId))
    if (held.thingId === thingId) dropped.retractions.add(held.relationshipId);
  if (model.relationshipsReaching(thingId, roleId).every((relationshipId) => dropped.retractions.has(relationshipId)))
    dropped.thingsToRemove.push(thingId);
}

const HOLDING_ROLES = [ROLE.HoldsBox, ROLE.HoldsPort, ROLE.HoldsPath, ROLE.HoldsFailureRule, ROLE.HoldsWire];

function isHeld(model: PipelineModel, thingId: string): boolean {
  return HOLDING_ROLES.some((roleId) => model.relationshipsReaching(thingId, roleId).length > 0);
}

function dropNode(dropped: Dropped, model: PipelineModel, pipelineId: string, nodeId: string) {
  for (const held of model.ownPortRelationships(nodeId)) dropHeld(dropped, model, nodeId, ROLE.HoldsPort, held.portId);
  for (const choice of model.choicesOf(nodeId)) dropHeld(dropped, model, nodeId, ROLE.HoldsPath, choice.id);
  for (const rule of model.failureRulesOf(nodeId)) dropHeld(dropped, model, nodeId, ROLE.HoldsFailureRule, rule.id);
  dropHeld(dropped, model, pipelineId, ROLE.HoldsBox, nodeId);
}

function addHeldThing(
  fragment: PipelineFragment, roles: SavingRoles, ownerId: string, along: JoinPredicate, thing: FragmentThing, archetypeId: string,
) {
  fragment.things.push(thing);
  fragment.relationships.push({ Name: 'is', Subject: thing.Id, Predicate: roles.isId, Target: archetypeId });
  fragment.relationships.push({ Name: along.name, Subject: ownerId, Predicate: along.id, Target: thing.Id });
}

interface PipelineBeingSaved {
  name: string;
  pipelineId: string;
  isNew: boolean;
  revises: string | undefined;
}

function pipelineFragment(
  { name, pipelineId, isNew, revises }: PipelineBeingSaved, nodes: EditorNode[], nodeThingId: Map<string, string>,
  roles: SavingRoles, model: PipelineModel,
): PipelineFragment {
  const { isId, pipelineArchetype, nodeArchetype } = roles;
  const fragment: PipelineFragment = {
    // A new pipeline is a draft until it is published; a fragment keeps a saved pipeline's value it leaves out.
    things: [{ Id: pipelineId, Name: name, Properties: isNew ? { published: env(BOOLEAN, false) } : {} }],
    relationships: [{ Name: 'is', Subject: pipelineId, Predicate: isId, Target: pipelineArchetype }],
    retractions: new Set(),
    thingsToRemove: [],
  };
  if (revises) fragment.relationships.push({ Name: 'revises', Subject: pipelineId, Predicate: roles.revisesId!, Target: revises });
  for (const n of nodes) {
    const thingId = nodeThingId.get(n.id)!;
    const props: Record<string, unknown> = { x: env(DOUBLE, n.x), y: env(DOUBLE, n.y) };
    if (n.parameterBindings && Object.keys(n.parameterBindings).length > 0)
      props.parameterBindings = env(STRING, JSON.stringify(n.parameterBindings));
    else if (parseParameterBindings(model.stated(thingId).parameterBindings)) props.parameterBindings = env(STRING, null);
    if (n.kind === 'output') props.when = env(STRING, n.rule ?? '');
    if (n.kind === 'wait' || n.kind === 'relate') {
      // A fragment keeps a value it leaves out, so a cleared limit is written empty, and the orchestrator reads empty as none.
      const stated = model.stated(thingId);
      for (const name of WAIT_LIMITS) {
        if (n[name] !== undefined) props[name] = env(INTEGER, n[name]);
        else if (stated[name] !== undefined) props[name] = env(INTEGER, null);
      }
    }
    if (!n.kind) {
      for (const field of RETRY_FIELDS) {
        const type = field === 'attempts' ? INTEGER : DOUBLE;
        const value = n.retry?.[field];
        if (value !== undefined) props[field] = env(type, value);
        else if (model.stated(thingId)[field] !== undefined) props[field] = env(type, null);
      }
      if (n.onItemError !== undefined) props.onItemError = env(STRING, n.onItemError);
      if (n.itemsAtOnce !== undefined) props.itemsAtOnce = env(INTEGER, n.itemsAtOnce);
    }
    const alreadyStated = model.stated(thingId);
    for (const [name, fixed] of Object.entries(n.fixedValues ?? {}))
      if (alreadyStated[name] !== fixed.value) props[name] = fixed;
    // Each kind's archetype is itself a pipeline node archetype, so a node of a kind is typed by its kind alone.
    const archetype = n.kind ? roles.kindArchetype(n.kind)! : nodeArchetype;
    addHeldThing(fragment, roles, pipelineId, roles.holdsBox, { Id: thingId, Name: n.label, Properties: props }, archetype);
    if (n.revises)
      fragment.relationships.push({ Name: 'revises', Subject: thingId, Predicate: roles.revisesId!, Target: n.revises });

    if (n.kind) addNodeOfAKind(n, n.kind, thingId, roles, model, fragment);
    else addConnectionNode(n, thingId, roles, model, fragment);
  }
  return fragment;
}

function addNodeOfAKind(
  n: EditorNode, kind: NodeKind, thingId: string, roles: SavingRoles, model: PipelineModel, fragment: PipelineFragment,
) {
  const { portArchetype, standsForId } = roles;
  const { relationships } = fragment;
  // Each declared port is written under its own identifier, so renaming it updates the same Thing; a port no
  // longer declared is retracted.
  const stale = new Set(model.ownPortRelationships(thingId).map((r) => r.portId));
  for (const p of portsAreTheKinds(kind) ? [] : n.ports) {
    stale.delete(p.portId);
    addHeldThing(fragment, roles, thingId, roles.holdsPort, {
      Id: p.portId,
      Name: p.portName,
      Properties: {
        portName: env(STRING, p.portName),
        direction: env(STRING, p.direction),
        type: env(STRING, p.type || 'any'),
        required: env(STRING, String(p.required)),
      },
    }, portArchetype!);
  }
  for (const staleId of stale) dropHeld(fragment, model, thingId, ROLE.HoldsPort, staleId);

  const stood = model.standsFor(thingId);
  if (stood && stood.thingId !== n.standsForId) fragment.retractions.add(stood.relationshipId);
  if (n.standsForId && stood?.thingId !== n.standsForId)
    relationships.push({ Name: 'standsFor', Subject: thingId, Predicate: standsForId!, Target: n.standsForId });
  if (kind !== 'wait') return;
  const inPort = n.ports.find((port) => port.direction === 'in');
  relateToExactly(fragment, model, thingId, ROLE.CompletionRange, n.waitsFor ? [n.waitsFor] : []);
  relateToExactly(fragment, model, thingId, ROLE.AwaitsThrough, inPort ? [inPort.portId] : []);
  relateToExactly(fragment, model, thingId, ROLE.ReachedAlong, n.follows ? [n.follows] : []);
}

function addConnectionNode(n: EditorNode, thingId: string, roles: SavingRoles, model: PipelineModel, fragment: PipelineFragment) {
  const calledBefore = model.reachedAlong(thingId, ROLE.CallsThrough).map((called) => called.Id);
  // The orchestrator calls the first connection it finds, so a box is never left reaching two.
  if (n.connectionId) relateToExactly(fragment, model, thingId, ROLE.CallsThrough, [n.connectionId]);
  const givenAnotherService = calledBefore.length > 0 && !calledBefore.includes(n.connectionId);
  // On the same service these are only added: a draft saved before drafts kept them would otherwise take them off the live step.
  const relateTo = givenAnotherService ? relateToExactly : relateToAlso;
  relateTo(fragment, model, thingId, ROLE.StandsFor, n.standsForIds ?? []);
  const waits = n.waitsFor !== undefined && n.awaitsThrough !== undefined;
  if (givenAnotherService || !model.waitOf(thingId).state) {
    relateTo(fragment, model, thingId, ROLE.CompletionRange, waits ? [n.waitsFor!] : []);
    relateTo(fragment, model, thingId, ROLE.AwaitsThrough, waits ? [n.awaitsThrough!] : []);
  }

  const held = new Set((n.choices ?? []).map((choice) => choice.id));
  for (const choice of n.choices ?? []) {
    addHeldThing(fragment, roles, thingId, roles.holdsPath,
      { Id: choice.id, Name: choice.name, Properties: { when: env(STRING, choice.when) } }, roles.choiceArchetype!);
    relateToExactly(fragment, model, choice.id, ROLE.ComparesWith, choice.comparesWith);
  }
  for (const persisted of model.choicesOf(thingId))
    if (!held.has(persisted.id)) dropHeld(fragment, model, thingId, ROLE.HoldsPath, persisted.id);
  relateToExactly(fragment, model, thingId, ROLE.Choice, Object.values(n.chosen ?? {}));
  addFailureRules(n, thingId, roles, model, fragment);
}

function addFailureRules(n: EditorNode, thingId: string, roles: SavingRoles, model: PipelineModel, fragment: PipelineFragment) {
  const alreadyHeld = new Set(model.failureRulesOf(thingId).map((rule) => rule.id));
  for (const rule of n.failureRules ?? []) {
    if (alreadyHeld.has(rule.id)) continue;
    fragment.things.push({ Id: rule.id, Name: rule.name, Properties: rule.values });
    for (const archetypeId of rule.archetypeIds)
      fragment.relationships.push({ Name: 'is', Subject: rule.id, Predicate: roles.isId, Target: archetypeId });
    relateAlong(fragment, model, thingId, ROLE.HoldsFailureRule, rule.id);
    for (const kindOfFailureId of rule.kindOfFailureIds) relateAlong(fragment, model, rule.id, ROLE.OfFailureKind, kindOfFailureId);
  }
}

function relateAlong(fragment: PipelineFragment, model: PipelineModel, subjectId: string, roleId: string, targetId: string) {
  const predicateId = model.boundTo(roleId)!;
  fragment.relationships.push({ Name: model.thing(predicateId)?.Name ?? '', Subject: subjectId, Predicate: predicateId, Target: targetId });
}

function relateToAlso(fragment: PipelineFragment, model: PipelineModel, subjectId: string, roleId: string, wanted: string[]) {
  const reached = new Set(model.reachedAlong(subjectId, roleId).map((thing) => thing.Id));
  for (const thingId of new Set(wanted))
    if (!reached.has(thingId)) relateAlong(fragment, model, subjectId, roleId, thingId);
}

function relateToExactly(fragment: PipelineFragment, model: PipelineModel, subjectId: string, roleId: string, wanted: string[]) {
  relateToAlso(fragment, model, subjectId, roleId, wanted);
  for (const held of model.relationshipsAndTargetsAlong(subjectId, roleId))
    if (!wanted.includes(held.thingId)) fragment.retractions.add(held.relationshipId);
}

// A wire is identified by its two nodes and its two ports, so an edit to its field paths updates the saved wire
// rather than adding a second one.
function addWires(
  fragment: PipelineFragment, edges: EditorEdge[], nodes: EditorNode[], nodeThingId: Map<string, string>,
  persistedNodeIds: string[], roles: SavingRoles, unfinished: UnfinishedSave, model: PipelineModel,
) {
  const wireKey = (from: string, outPortId: string, to: string, inPortId: string) => `${from}|${outPortId}|${to}|${inPortId}`;
  const drawnPorts = new Map(nodes.flatMap((n) => n.ports.map((p) => [p.portId, p.portName] as const)));
  const removed = new Set(fragment.thingsToRemove);
  const portName = (portId: string) => drawnPorts.get(portId) ?? (removed.has(portId) ? undefined : model.port(portId)?.portName);
  const persistedWires = persistedNodeIds.flatMap((nodeId) =>
    model.outgoingWires(nodeId).map((w) => ({ ...w, from: nodeId, key: wireKey(nodeId, w.outPortId, w.targetId, w.inPortId) })));
  const persistedByKey = new Map(persistedWires.map((w) => [w.key, w]));

  const drawn = new Set<string>();
  for (const e of edges) {
    const from = nodeThingId.get(e.source);
    const to = nodeThingId.get(e.target);
    const outPortName = portName(e.sourceHandle);
    const inPortName = portName(e.targetHandle);
    // The platform refuses a whole fragment in which one relationship names a port the model does not hold.
    if (!from || !to || outPortName === undefined || inPortName === undefined) continue;
    const key = wireKey(from, e.sourceHandle, to, e.targetHandle);
    drawn.add(key);
    const held = persistedByKey.get(key);
    const wireId = held?.wireId ?? unfinished.identifierFor(key);
    const changed = WIRE_TEXT_FIELDS.filter((field) => !held || (e[field] ?? '') !== held[field]);
    const values = Object.fromEntries(changed.map((field) => [field, env(STRING, e[field] ?? '')]));
    if (!held) {
      addHeldThing(fragment, roles, from, roles.holdsWire,
        { Id: wireId, Name: `${outPortName} to ${inPortName}`, Properties: values }, roles.wireArchetype);
      relateAlong(fragment, model, wireId, ROLE.WirePredicate, to);
      relateAlong(fragment, model, wireId, ROLE.InputConnector, e.sourceHandle);
      relateAlong(fragment, model, wireId, ROLE.OutputConnector, e.targetHandle);
    } else if (changed.length > 0) {
      fragment.things.push({ Id: wireId, Name: model.thing(wireId)!.Name, Properties: values });
    }
    relateToExactly(fragment, model, wireId, ROLE.TakenOn, takenOnOf(e.takenOn, model));
  }
  for (const w of persistedWires)
    if (!drawn.has(w.key)) dropHeld(fragment, model, w.from, ROLE.HoldsWire, w.wireId);
}

/** For a pipeline never published, whose drawing is already saved. */
export async function publishPipeline(pipelineId: string, name: string): Promise<void> {
  await modelApi.applyFragment(JSON.stringify({
    Name: name,
    Things: [{ Id: pipelineId, Name: name, Properties: { published: env(BOOLEAN, true) } }],
    Relationships: [],
  }));
}

/** Removes a draft once it is published or discarded. */
export async function retractPipeline(pipelineId: string, model: PipelineModel): Promise<void> {
  const dropped: Dropped = { retractions: new Set(), thingsToRemove: [] };
  for (const nodeId of nodeIdsOf(pipelineId, model)) {
    for (const wire of model.outgoingWires(nodeId)) dropHeld(dropped, model, nodeId, ROLE.HoldsWire, wire.wireId);
    dropNode(dropped, model, pipelineId, nodeId);
  }
  for (const thingId of [...dropped.thingsToRemove, pipelineId]) await thingApi.remove(thingId);
}

/** Anything that is not the expected JSON reads as no bindings. */
function parseParameterBindings(raw: unknown): Record<string, string> | undefined {
  if (typeof raw !== 'string' || raw.trim() === '') return undefined;
  try {
    const parsed = JSON.parse(raw);
    if (!parsed || typeof parsed !== 'object') return undefined;
    const out: Record<string, string> = {};
    for (const [port, key] of Object.entries(parsed)) if (typeof key === 'string' && key) out[port] = key;
    return Object.keys(out).length > 0 ? out : undefined;
  } catch {
    return undefined;
  }
}

// A template may write the limit as text; text that is no number is kept as NaN so validation reports it.
function minutesOf(raw: unknown): number | undefined {
  if (typeof raw === 'number') return raw;
  if (typeof raw !== 'string' || raw.trim() === '') return undefined;
  return Number(raw);
}

export function loadPipeline(pipelineId: string, model: PipelineModel): LoadedPipeline | null {
  const pipe = model.thing(pipelineId);
  if (!pipe || !model.isOf(pipelineId, ROLE.Pipeline)) return null;

  const connectionsById = new Map(model.connections().map((c) => [c.connectionId, c]));
  const nodeThings = model.reachedAlong(pipelineId, ROLE.HoldsBox).filter((t) => model.isOf(t.Id, ROLE.PipelineNode));
  const nodeIds = new Set(nodeThings.map((t) => t.Id));

  const nodes: EditorNode[] = nodeThings.map((t, i) => {
    const stated = model.stated(t.Id);
    const revises = model.revisedNode(t.Id);
    const kind = model.nodeKind(t.Id);
    const setByThePage = new Set(propertiesThePageSets(kind));
    const fixedValues = Object.fromEntries(Object.entries(model.typedValues(t.Id)).filter(([name]) => !setByThePage.has(name)));
    const base = {
      id: t.Id,
      label: t.Name,
      x: Number(stated.x ?? i * 280),
      y: Number(stated.y ?? 80),
      parameterBindings: parseParameterBindings(stated.parameterBindings),
      ...(Object.keys(fixedValues).length > 0 ? { fixedValues } : {}),
      ...(revises ? { revises } : {}),
    };
    if (kind) {
      const stood = model.standsFor(t.Id);
      const rule = kind === 'output' && typeof stated.when === 'string' && stated.when.trim() !== '' ? stated.when : undefined;
      const ports = portsAreTheKinds(kind) ? model.resolvePorts(t.Id) : model.ownPortRelationships(t.Id).map((r) => r.port);
      const wait = kind === 'wait' ? model.waitOf(t.Id) : undefined;
      const limit = kind === 'wait' || kind === 'relate' ? minutesOf(stated.waitsAtMostMinutes) : undefined;
      const realLimit = kind === 'wait' || kind === 'relate' ? minutesOf(stated.waitsAtMostRealMinutes) : undefined;
      return {
        ...base, kind, connectionId: '', ports,
        ...(stood ? { standsForId: stood.thingId } : {}), ...(rule !== undefined ? { rule } : {}),
        ...(wait?.state ? { waitsFor: wait.state.thingId } : {}), ...(wait?.follows ? { follows: wait.follows.thingId } : {}),
        ...(limit !== undefined ? { waitsAtMostMinutes: limit } : {}),
        ...(realLimit !== undefined ? { waitsAtMostRealMinutes: realLimit } : {}),
      };
    }

    const conn = model.reachedAlong(t.Id, ROLE.CallsThrough).find((c) => model.isOf(c.Id, ROLE.Connection));
    const ports = conn ? connectionsById.get(conn.Id)?.ports ?? [] : [];
    const retry = retrySettingsOf(stated);
    const standsForIds = model.everyThingStoodFor(t.Id);
    const failureRules = model.failureRulesOf(t.Id);
    const { state, awaitsThrough: [through] } = model.waitOf(t.Id);
    return {
      ...base, connectionId: conn?.Id ?? '', ports, ...(standsForIds.length > 0 ? { standsForIds } : {}),
      choices: model.choicesOf(t.Id), chosen: model.chosenForEachInPort(t.Id, ports),
      ...(retry ? { retry } : {}), ...itemSettingsOf(stated), ...(failureRules.length > 0 ? { failureRules } : {}),
      ...(state && through ? { waitsFor: state.thingId, awaitsThrough: through.thingId } : {}),
    };
  });

  const edges: EditorEdge[] = [];
  for (const t of nodeThings)
    for (const wire of model.outgoingWires(t.Id)) {
      if (!nodeIds.has(wire.targetId)) continue;
      edges.push({
        id: wire.wireId,
        source: t.Id,
        sourceHandle: wire.outPortId,
        target: wire.targetId,
        targetHandle: wire.inPortId,
        ...wireTextFrom((field) => wire[field] || undefined),
        takenOn: wire.takenOn.map((taken) => taken.thingId),
      });
    }

  return { name: pipe.Name, nodes, edges };
}
