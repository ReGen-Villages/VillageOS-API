import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import {
  NOTIFIED_CONNECTION_ROLE_ID, PREDICATE_ROLE_ID, statedProperties, statedPropertyTypes, wordingIn, wordsInLanguage,
} from '@tendril-ui/tendril';
import { OUTSIDE_EDITOR_ROLE, type OutsideEditors } from '../api/outsideEditors';
import { asVosTypeName, type VosTypeName } from '../utils/constants';

// Reads the graph as Phloem does. `is` and `binds` are the platform's own predicates and are matched by name; every
// other role is a Thing under a fixed identifier that binds what plays it along `binds`, so a model may name its
// archetypes and predicates as it likes.

/** Each identifier is the version 5 identifier of the role's word, so every model declares the same role Thing. */
export const ROLE = {
  Pipeline: 'f8bc9986-6eef-54d9-9940-4aca2497109b',
  PipelineNode: 'f273f058-e3d6-5a20-aa37-34638ce64735',
  // Boundary nodes: a pipeline's external input ("from the start") and output ("at the end").
  PipelineInput: '634f9ae3-2cca-5dd9-84aa-fec4dff07a6d',
  PipelineOutput: '880d2158-25a8-5b2b-8b6a-923f21ca153d',
  Connection: 'd5a3c29f-67c1-55a5-b0e4-9241378bd08d',
  Service: '768bb2e8-e738-5345-9126-c23ad1513197',
  // A connection reaches the one service it runs on, whatever other Services it has.
  RunsOn: '8d474436-c6b3-565d-901f-5ef043ee6fb5',
  Port: '318d6995-e07b-5c83-acb5-86cd935ba4c6',
  PipelineWire: 'adfe0071-bbaf-5e7f-abc3-255c08d8735a',
  InputConnector: '1f13d260-b2cc-5757-a475-7eb9b7d2323f',
  OutputConnector: '7788a338-5eb6-5733-a208-0cf90b4269dd',
  WirePredicate: '6ded5aad-1641-5a11-9045-142c1ca4cceb',
  // A wire reaches the result its node must answer, success or fail, or the node's choice it must name, for the wire to carry.
  TakenOn: '840892f9-2d05-5e98-b573-0699851760c9',
  Success: 'ffb97ba6-4853-5257-92e4-b71a87b79691',
  Fail: '661cb599-dbca-56ca-a0dc-f9f162e587c3',
  DecisionPath: '75c2351b-0e8d-5c97-a20d-18e4d5c46363',
  // A choice reaches the Things its rule reads as `$things`.
  ComparesWith: '9bb384be-5a61-5fff-9ed9-c423a2c74c37',
  // An in port reaches the Things it offers, and a node reaches the one it chose, along the same predicate.
  Choice: '043b23a9-d2e8-5a8a-b81c-1a56bf0f525a',
  ChoiceAppliesTo: '5f4e9f0f-089f-5904-a1b7-051a21bb3b7f',
  PipelineRun: 'b682b68f-0101-5ab4-a7a9-13c3e43df873',
  // The orchestrator's record of one node's progress in a run, which the run holds along the HoldsNodeRun predicate.
  NodeRun: 'ca731d14-5acb-5236-b0da-fe8b0836d0d7',
  Attempt: 'd3014b77-c8f2-51d8-bb74-098c26296944',
  Range: 'c081de17-c325-55b7-99ca-16fb835ae545',
  // A system outside the platform that sends it messages or is sent them, and a kind of message crossing
  // that boundary.
  ExternalSystem: '03164f47-30c0-5984-9215-a81317000ec5',
  MessageKind: '0b2082d2-eec5-5eec-85dd-66431d776731',
  Cadence: 'f3883eaf-4e52-5c0c-887b-1bc696578812',
  // The orchestrator's prototype: the rail binds a state's connection to the one service of it.
  Orchestrator: 'da0ee18e-c157-5f94-b2f8-cca2d7337929',
  Trigger: 'd619eb5c-8cca-5234-8826-2f01bd6b4e7b',
  HttpTrigger: '0d47297e-72b1-596b-8d10-839f31beaba7',
  GraphTrigger: 'f68a3028-a744-56c1-8fed-1c136233cf02',
  StateTrigger: 'ee172cef-4a89-53c6-b9d4-604b31137cb2',
  StateWatch: '03590900-eb28-55bf-9731-e9a0c03dce82',
  JudgedThing: '63d59765-a9b7-53b8-8a2b-0de3899add18',
  Sends: 'ab3334f4-cb8e-5513-94b4-43debdb73acd',
  Told: '08104fb0-e74f-511a-9598-62c20da9083c',
  ArrivesAt: '79f0afcb-8c66-53dd-8081-43af167fc07a',
  StandsFor: '4277647a-93f8-5860-8717-da2a12673dbf',
  PipelineStart: '871174ab-c8e4-5712-81e1-b95accaea5ce',
  // The orchestrator's own connection, which a waiting node run is answered through to resume its run; no run starts from it.
  RunResumption: '50c894ed-a33d-56cc-a5a6-92aa82d32f4f',
  // A stop request, and the orchestrator's own connection it is related to a run along; no run starts from it.
  StopRequest: '159ef90f-8089-5055-b5a9-8839d5e28e7a',
  RunStopping: '7acbab6c-58f3-5145-a9c0-18a907197131',
  // A stop request names the run that wrote it, so a stop node never stops its own run.
  RequestedBy: 'f0511a24-8925-5ac0-8f8e-971202c1741a',
  // A run a person started again reaches the run it repeats.
  RepeatedRun: '7a0975c1-510c-5585-b39e-31995807083f',
  // A run reaches the Thing it is about, and a node run each Thing it produced.
  RunSubject: 'b0ca501e-b643-5197-aa2f-ea26b02ebce4',
  ProducedThing: 'ea6e3988-2f5c-557e-818d-408bb7a2edd5',
  // A draft reaches the live pipeline it was drawn from, and each of its nodes the live node it copies.
  Revises: 'c4a7c3fc-ba84-532c-8789-426855376abb',
  // Nodes the orchestrator runs itself, calling no service, and the predicate a system is told through.
  PipelineTell: '7fed4d74-0cb1-547d-85d8-bbcfc5992667',
  PipelineFollowOn: '0ed6e1fc-cbac-5d4e-b3f0-ef83f4a09e43',
  PipelineStop: 'a5f12016-a3f9-505c-95c7-d211fd84b8f2',
  PipelineWait: 'b5023bc8-1030-596b-8aa1-0b2f876a786a',
  PipelineRelate: 'a1066623-6cef-5404-80fc-cc222fceee59',
  // A wait box names its state, the in port whose Thing must enter it, and optionally a predicate it follows after.
  CompletionRange: '8855f3e8-6717-542a-9d49-2d91880d2751',
  AwaitsThrough: '4dd13e97-1305-566e-a922-7333e514aa64',
  ReachedAlong: 'ff5b3754-1bf3-5be9-8515-349c20d8192b',
  HoldsFailureRule: '322b93eb-6dac-5e3c-802e-feecb38a3bca',
  OfFailureKind: 'ba359165-cdba-5925-927f-b9d53fd3f8be',
  ToldThrough: 'd94c1844-76e6-56fa-ae38-d10405d52826',
  // When a connection's call counts as finished: the choices, and the predicate a connection or its service names one along.
  CallCompletion: 'cbb25882-3197-56fd-9bab-2ebcc1a000bf',
  CompletesWhen: 'd508b5e4-6534-5e41-afbb-2eaa8ab08b29',
  // A predicate names the connection a relationship along it calls.
  NotifiedConnection: NOTIFIED_CONNECTION_ROLE_ID,
  HoldsBox: '0051aae1-0884-5838-af9b-cae7451261d8',
  HoldsPort: 'b0efc52b-ee5a-5192-9069-250423ad14d2',
  CallsThrough: 'edf50757-fad6-5410-8c87-9f1462a720f6',
  HoldsWire: '241800f1-71f5-5362-807a-cd34516d4c85',
  HoldsPath: '21e54e9b-9943-5415-9168-d0d426a0e4f2',
  HoldsRun: '922b3231-0e45-5d03-b28e-8c2f3a127af8',
  HoldsNodeRun: 'c49135c3-826c-5b9a-9ec6-916d303000fd',
  HoldsAttempt: 'a6c367fb-a84a-52af-b1f6-8363cd49f54a',
  HoldsMessage: '5cd64796-d9ba-5f73-a871-529cc48fa1a8',
  RunOf: 'ac3bb71f-b074-554a-a694-4b89dc0cd9e9',
  NodeRunOf: '74f6a9ce-bd9d-5395-a857-679e0224e2ff',
} as const;

/** The roles whose predicates join a pipeline's parts and a run's records, as `PipelineRoles.cs` reserves them. */
const RESERVED_JOIN_ROLES = [
  ROLE.HoldsBox, ROLE.HoldsPort, ROLE.CallsThrough, ROLE.RunsOn, ROLE.HoldsWire, ROLE.HoldsPath,
  ROLE.HoldsRun, ROLE.HoldsNodeRun, ROLE.HoldsAttempt, ROLE.HoldsMessage, ROLE.RunOf, ROLE.NodeRunOf,
];

/** A node that calls no service: where a run comes from and what it leaves behind, or one the orchestrator runs
 *  itself to tell a system, start another pipeline, stop runs, wait for a state, or relate a Thing along a connection. */
export type NodeKind = 'input' | 'output' | 'tell' | 'followOn' | 'stop' | 'wait' | 'relate';

export const NODE_KIND_ROLE: Record<NodeKind, string> = {
  input: ROLE.PipelineInput,
  output: ROLE.PipelineOutput,
  tell: ROLE.PipelineTell,
  followOn: ROLE.PipelineFollowOn,
  stop: ROLE.PipelineStop,
  wait: ROLE.PipelineWait,
  relate: ROLE.PipelineRelate,
};

/** The kinds whose ports are declared once on the kind, so a node of one holds none of its own. */
export function portsAreTheKinds(kind: NodeKind): boolean {
  return kind === 'stop' || kind === 'wait' || kind === 'relate';
}

const EVALUATION_INTERVAL_PROPERTY = 'EvaluationIntervalSeconds';
const INTERVAL_MINUTES_PROPERTY = 'intervalMinutes';

/** Written by the orchestrator onto a run it starts from a request; the request log is outside the model,
 *  so the run names the entry rather than relating to it. */
const REQUEST_ID_PROPERTY = 'requestId';

/** The orchestrator writes a flag as text and the page writes one as a boolean. */
function isTrue(value: unknown): boolean {
  return value === true || value === 'true';
}

export const GOING_STATUSES: readonly string[] = ['queued', 'running', 'waiting', 'trying'];

/** What a boundary node may stand for, told by what the Thing it points at is. */
export type EndKind = 'messageKind' | 'externalSystem' | 'httpConnection' | 'state' | 'relationship' | 'pipeline' | 'cadence' | 'other';

export const RELATE_REFUSALS = [
  'standsForAConnection', 'namesNoConnection', 'connectionBindsNoService', 'connectionNamesNoState', 'connectionNamesTwoStates',
] as const;

type RelateRefusal = (typeof RELATE_REFUSALS)[number];

type RelateReading =
  | { accepted: true; connectionId: string; serviceId: string; stateId: string }
  | { accepted: false; refusal: RelateRefusal; connectionId?: string };

/** A Thing at one end of a pipeline: what it is, and whether a run may come from it or leave it behind. */
export interface EndInformation {
  id: string;
  name: string;
  kind: EndKind;
  mayStart: boolean;
  mayEnd: boolean;
  /** Set only for a pipeline. */
  published?: boolean;
}

export interface PipelineNamed {
  id: string;
  name: string;
}

/** How a connection is reached, told by the role its trigger plays. Empty where its trigger plays none of them. */
type TriggerKind = 'http' | 'graph' | 'state' | '';

const TRIGGER_KIND_ROLE: Record<Exclude<TriggerKind, ''>, string> = {
  http: ROLE.HttpTrigger,
  graph: ROLE.GraphTrigger,
  state: ROLE.StateTrigger,
};

const END_KIND_OF_TRIGGER: Record<TriggerKind, EndKind | undefined> = {
  http: 'httpConnection',
  graph: 'relationship',
  state: 'state',
  '': undefined,
};

/** A kind of message an external system sends or is told, and the HTTP connection it arrives at where one is declared. */
interface MessageKindInformation {
  id: string;
  name: string;
  arrivesAtConnectionId?: string;
}

interface ExternalSystemInformation {
  id: string;
  name: string;
  sends: MessageKindInformation[];
  told: MessageKindInformation[];
  toldThroughPredicateId?: string;
}

/** A connection as a catalyst: how it is reached, what it calls, and what it starts. */
export interface CatalystConnection {
  connectionId: string;
  name: string;
  trigger: TriggerKind;
  subdomain: string;
  serviceName: string;
  /** The relationship along the RunsOn predicate binding the connection to its service, and that service. */
  bindingId?: string;
  serviceId?: string;
  /** The range a state connection watches: the state itself, the kind it judges, and how often the clock re-checks it. */
  watches?: { rangeId: string; kindJudged: string; everySeconds: number };
  startsPipeline?: PipelineNamed;
}

export interface NodeRunProgress {
  done: number;
  reached: number;
  spreadOver: number;
}

export interface RunInformation {
  runId: string;
  status: string;
  startedUtc: string;
  /** The request-log entry the run started from, where a request started it. */
  requestId?: string;
  rehearsal?: boolean;
  /** Listed on a draft: a run of the live pipeline it revises. */
  live?: boolean;
}

export interface TracedNode {
  nodeId: string;
  name: string;
  status: string;
}

export interface TracedRun extends RunInformation {
  pipelineId?: string;
  pipelineName: string;
  about: boolean;
  /** The names of the nodes whose runs produced the Thing. */
  producedBy: string[];
  going: boolean;
  nodes: TracedNode[];
}

export interface AttemptInformation {
  number: number;
  startedUtc: string;
  finishedUtc: string;
  status: string;
  error?: string;
}

export interface RunARestartStopped {
  runId: string;
  pipelineName: string;
  startedUtc: string;
  reason: string;
}

export interface PortInformation {
  /** The port Thing's identifier; a wire relates to it, so renaming the port keeps the wire. */
  portId: string;
  portName: string;
  direction: 'in' | 'out';
  type: string;
  required: boolean;
}

export const WIRE_TEXT_FIELDS = ['fromPath', 'toPath', 'itemTransform', 'listTransform'] as const;
export type WireTextField = (typeof WIRE_TEXT_FIELDS)[number];

export function wireTextFrom<Value>(valueOf: (field: WireTextField) => Value): Record<WireTextField, Value> {
  return Object.fromEntries(WIRE_TEXT_FIELDS.map((field) => [field, valueOf(field)])) as Record<WireTextField, Value>;
}

interface WireRead extends Record<WireTextField, string> {
  wireId: string;
  targetId: string;
  outPortId: string;
  inPortId: string;
  takenOn: RelationshipAndTarget[];
}

interface RelationshipAndTarget {
  relationshipId: string;
  thingId: string;
}

/** A choice a node holds of where its run goes next, with the rule that decides it and the Things that rule compares with. */
export interface ChoiceInformation {
  id: string;
  name: string;
  when: string;
  comparesWith: string[];
}

export interface TypedValue {
  typeInfo: VosTypeName;
  value: unknown;
}

export interface FailureRuleInformation {
  id: string;
  name: string;
  archetypeIds: string[];
  kindOfFailureIds: string[];
  values: Record<string, TypedValue>;
}

export interface DeclaredState {
  id: string;
  name: string;
  judgedKindId?: string;
  judgedKindName: string;
}

export interface ConnectionInformation {
  connectionId: string;
  name: string;
  subdomain: string;
  serviceId: string;
  serviceName: string;
  ports: PortInformation[];
  explanation?: string;
}

export const CHOICE_TEXTS = ['explanation', 'whenToUse', 'example'] as const;
export type ChoiceTexts = Partial<Record<(typeof CHOICE_TEXTS)[number], string>>;

export class PipelineModel implements OutsideEditors {
  private readonly things: VosThing[];
  private readonly byId: Map<string, VosThing>;
  // Relationships indexed by subject, so a traversal costs a node's own relationships rather than every relationship in the model.
  private readonly bySubject: Map<string, VosRelationship[]>;
  private readonly roleCache = new Map<string, boolean>();
  private readonly boundCache = new Map<string, string | undefined>();
  private readonly statedCache = new WeakMap<VosThing, Record<string, unknown>>();
  // Relationships indexed by target, for the reads that ask what points at a Thing: which node stands for
  // a catalyst, which HTTP connection a kind arrives at. Built once with the subject index.
  private readonly byTarget: Map<string, VosRelationship[]>;

  constructor(things: VosThing[], relationships: VosRelationship[]) {
    this.things = things;
    this.byId = new Map(things.map((t) => [t.Id, t]));
    this.bySubject = new Map();
    this.byTarget = new Map();
    for (const relationship of relationships) {
      const arr = this.bySubject.get(relationship.SubjectId);
      if (arr) arr.push(relationship);
      else this.bySubject.set(relationship.SubjectId, [relationship]);
      const incoming = this.byTarget.get(relationship.TargetId);
      if (incoming) incoming.push(relationship);
      else this.byTarget.set(relationship.TargetId, [relationship]);
    }
  }

  /** The Thing a role binds: the archetype a Thing of that role `is`, or the predicate a relationship in that
   *  role is written through. Undefined where the model binds the role to nothing, which is a model this editor
   *  cannot author, and where it binds two, which seed validation refuses because a role is one Thing's job. */
  boundTo(roleId: string): string | undefined {
    if (this.boundCache.has(roleId)) return this.boundCache.get(roleId);
    const played = this.outgoing(roleId, 'binds');
    const bound = played.length === 1 ? played[0].Id : undefined;
    this.boundCache.set(roleId, bound);
    return bound;
  }

  /** Targets reached from `subjectId` along the predicate the role binds. */
  reachedAlong(subjectId: string, roleId: string): VosThing[] {
    return this.relationshipsAlong(subjectId, roleId).map((relationship) => this.byId.get(relationship.TargetId)!);
  }

  relationshipsAndTargetsAlong(subjectId: string, roleId: string): RelationshipAndTarget[] {
    return this.relationshipsAlong(subjectId, roleId)
      .map((relationship) => ({ relationshipId: relationship.Id, thingId: relationship.TargetId }));
  }

  /** Also counts a holder the page does not hold. */
  relationshipsReaching(targetId: string, roleId: string): string[] {
    const predicateId = this.boundTo(roleId);
    return (this.byTarget.get(targetId) ?? [])
      .filter((relationship) => relationship.PredicateId === predicateId)
      .map((relationship) => relationship.Id);
  }

  private firstReachedThatIs(subjectId: string, alongRoleId: string, kindRoleId: string): VosThing | undefined {
    return this.reachedAlong(subjectId, alongRoleId).find((reached) => this.isOf(reached.Id, kindRoleId));
  }

  private relationshipsAlong(subjectId: string, roleId: string): VosRelationship[] {
    const predicateId = this.boundTo(roleId);
    return (this.bySubject.get(subjectId) ?? []).filter((relationship) =>
      relationship.PredicateId === predicateId && this.byId.has(relationship.TargetId));
  }

  declaredStates(): DeclaredState[] {
    return this.thingsOf(ROLE.Range)
      .map((state) => {
        const judged = this.reachedAlong(state.Id, ROLE.JudgedThing)[0];
        return { id: state.Id, name: state.Name, judgedKindId: judged?.Id, judgedKindName: judged?.Name ?? '' };
      })
      .sort((a, b) => a.judgedKindName.localeCompare(b.judgedKindName) || a.name.localeCompare(b.name));
  }

  predicatesFollowedFrom(kindId: string | undefined): VosThing[] {
    const builtIn = new Set([this.predicateIdByName('is'), ...RESERVED_JOIN_ROLES.map((roleId) => this.boundTo(roleId))]);
    const along = new Set<string>();
    for (const member of kindId ? this.thingsOfKinds([kindId]) : [])
      for (const relationship of this.bySubject.get(member.Id) ?? [])
        if (!builtIn.has(relationship.PredicateId)) along.add(relationship.PredicateId);
    const found = [...along].map((id) => this.byId.get(id)).filter((thing): thing is VosThing => thing !== undefined);
    return (found.length > 0 ? found : this.thingsOf(PREDICATE_ROLE_ID)).sort((a, b) => a.Name.localeCompare(b.Name));
  }

  waitOf(nodeId: string): { state?: RelationshipAndTarget; follows?: RelationshipAndTarget; awaitsThrough: RelationshipAndTarget[] } {
    return {
      state: this.relationshipsAndTargetsAlong(nodeId, ROLE.CompletionRange)[0],
      follows: this.relationshipsAndTargetsAlong(nodeId, ROLE.ReachedAlong)[0],
      awaitsThrough: this.relationshipsAndTargetsAlong(nodeId, ROLE.AwaitsThrough),
    };
  }

  choicesOf(nodeId: string): ChoiceInformation[] {
    return this.reachedAlong(nodeId, ROLE.HoldsPath)
      .filter((held) => this.isOf(held.Id, ROLE.DecisionPath))
      .map((choice) => ({
        id: choice.Id,
        name: choice.Name,
        when: String(this.stated(choice.Id).when ?? ''),
        comparesWith: this.reachedAlong(choice.Id, ROLE.ComparesWith).map((compared) => compared.Id),
      }));
  }

  /** In-port identifier → the Thing the node chose among those that port offers. */
  chosenForEachInPort(nodeId: string, ports: PortInformation[]): Record<string, string> {
    const chosen: Record<string, string> = {};
    for (const thing of this.reachedAlong(nodeId, ROLE.Choice)) {
      const offering = ports.find((port) => port.direction === 'in'
        && this.reachedAlong(port.portId, ROLE.Choice).some((offered) => offered.Id === thing.Id));
      if (offering) chosen[offering.portId] = thing.Id;
    }
    return chosen;
  }

  /** The kinds of what the in ports offer: what each offered Thing directly `is`, each kind once. */
  kindsOffered(ports: PortInformation[]): string[] {
    const kinds = new Set<string>();
    for (const port of ports) {
      if (port.direction !== 'in') continue;
      for (const offered of this.reachedAlong(port.portId, ROLE.Choice))
        for (const kind of this.outgoing(offered.Id, 'is')) kinds.add(kind.Id);
    }
    return [...kinds];
  }

  /** Every Thing that `is` one of the kinds, directly or through its `is`-chain — the members, never a kind itself. */
  thingsOfKinds(kindIds: string[]): VosThing[] {
    return this.things.filter((thing) => !thing.IsArchetype
      && kindIds.some((kindId) => this.isBeneath(thing.Id, kindId, new Set([thing.Id]))));
  }

  /** Subjects that reach `targetId` along the predicate the role binds. */
  private reachingAlong(targetId: string, roleId: string): VosThing[] {
    const predicateId = this.boundTo(roleId);
    const out: VosThing[] = [];
    for (const relationship of this.byTarget.get(targetId) ?? []) {
      if (relationship.PredicateId !== predicateId) continue;
      const subject = this.byId.get(relationship.SubjectId);
      if (subject) out.push(subject);
    }
    return out;
  }

  /** Only a published pipeline is started by the model; a draft runs only as a rehearsal. */
  isPublished(pipelineId: string): boolean {
    return isTrue(this.stated(pipelineId).published);
  }

  draftOf(livePipelineId: string): string | undefined {
    return this.reachingAlong(livePipelineId, ROLE.Revises).find((draft) => this.isOf(draft.Id, ROLE.Pipeline))?.Id;
  }

  /** Undefined for a draft whose live pipeline has gone, which is then read as never published. */
  liveOf(draftId: string): string | undefined {
    return this.reachedAlong(draftId, ROLE.Revises).find((live) => this.isOf(live.Id, ROLE.Pipeline))?.Id;
  }

  revisedNode(draftNodeId: string): string | undefined {
    return this.reachedAlong(draftNodeId, ROLE.Revises).find((live) => this.isOf(live.Id, ROLE.PipelineNode))?.Id;
  }

  /** Every Thing that `is` what the role binds — the members, never the archetype itself. */
  thingsOf(roleId: string): VosThing[] {
    return this.things.filter((t) => !t.IsArchetype && this.isOf(t.Id, roleId));
  }

  /** The trigger a connection is reached by: its own, or the nearest declared above it along `is`, which is how
   *  the platform resolves it. */
  triggerOf(connectionId: string): TriggerKind {
    const seen = new Set<string>();
    const queue = [connectionId];
    while (queue.length) {
      const id = queue.shift()!;
      if (seen.has(id)) continue;
      seen.add(id);
      const trigger = this.reachedAlong(id, ROLE.Trigger)[0];
      if (trigger) return this.triggerKindPlayedBy(trigger.Id);
      for (const parent of this.outgoing(id, 'is')) queue.push(parent.Id);
    }
    return '';
  }

  private triggerKindPlayedBy(triggerId: string): TriggerKind {
    const played = (Object.keys(TRIGGER_KIND_ROLE) as Exclude<TriggerKind, ''>[])
      .find((kind) => this.boundTo(TRIGGER_KIND_ROLE[kind]) === triggerId);
    return played ?? '';
  }

  private bindingOf(connectionId: string): { relationshipId: string; service: VosThing } | undefined {
    const binding = this.relationshipsAlong(connectionId, ROLE.RunsOn)
      .find((relationship) => this.isOf(relationship.TargetId, ROLE.Service));
    return binding && { relationshipId: binding.Id, service: this.byId.get(binding.TargetId)! };
  }

  serviceOf(connectionId: string): VosThing | undefined {
    return this.bindingOf(connectionId)?.service;
  }

  /** The one service of the orchestrator's archetype. None where the model holds none or several, since
   *  binding a state to one of several would be a guess. */
  orchestratorService(): VosThing | undefined {
    const services = this.thingsOf(ROLE.Orchestrator);
    return services.length === 1 ? services[0] : undefined;
  }

  /** Every connection the model holds, as the catalyst its trigger makes it, whether or not a pipeline
   *  can call it: an HTTP connection, a predicate written along, a state watched. */
  catalystConnections(): CatalystConnection[] {
    const resumption = this.boundTo(ROLE.RunResumption);
    return this.thingsOf(ROLE.Connection).filter((connection) => connection.Id !== resumption).map((connection) => {
      const watched = this.firstReachedThatIs(connection.Id, ROLE.StateWatch, ROLE.Range);
      const started = this.firstReachedThatIs(connection.Id, ROLE.PipelineStart, ROLE.Pipeline);
      const subdomain = connection.Properties.Subdomain;
      const interval = watched ? Number(watched.Properties[EVALUATION_INTERVAL_PROPERTY] ?? 0) : 0;
      const binding = this.bindingOf(connection.Id);
      return {
        connectionId: connection.Id,
        name: connection.Name,
        trigger: this.triggerOf(connection.Id),
        subdomain: typeof subdomain === 'string' ? subdomain : '',
        serviceName: binding?.service.Name ?? '',
        ...(binding ? { bindingId: binding.relationshipId, serviceId: binding.service.Id } : {}),
        ...(watched ? {
          watches: {
            rangeId: watched.Id,
            kindJudged: this.reachedAlong(watched.Id, ROLE.JudgedThing)[0]?.Name ?? '',
            everySeconds: Number.isFinite(interval) && interval > 0 ? interval : 0,
          },
        } : {}),
        ...(started ? { startsPipeline: { id: started.Id, name: started.Name } } : {}),
      };
    });
  }

  /** Every predicate that names a connection along `notifies`, which a relationship along the predicate calls. An archetype
   *  naming one is left out: it names where its members' call records are answered, and is no predicate. */
  predicatesNotifying(): { predicate: VosThing; connectionId: string }[] {
    return this.thingsOf(ROLE.Connection).flatMap((connection) =>
      this.reachingAlong(connection.Id, ROLE.NotifiedConnection)
        .filter((predicate) => !predicate.IsArchetype)
        .map((predicate) => ({ predicate, connectionId: connection.Id })));
  }

  /** Mirrors RelatingOf in vos.Service.Phloem/Model/PipelineDagBuilder.cs, so the page never offers a box the run refuses. */
  relatingOf(thingId: string): RelateReading {
    const connection = this.firstReachedThatIs(thingId, ROLE.NotifiedConnection, ROLE.Connection);
    if (!connection)
      return { accepted: false, refusal: this.isOf(thingId, ROLE.Connection) ? 'standsForAConnection' : 'namesNoConnection' };
    const service = this.serviceOf(connection.Id);
    if (!service) return { accepted: false, refusal: 'connectionBindsNoService', connectionId: connection.Id };
    const states = this.reachedAlong(connection.Id, ROLE.CompletionRange);
    if (states.length !== 1)
      return { accepted: false, refusal: states.length === 0 ? 'connectionNamesNoState' : 'connectionNamesTwoStates', connectionId: connection.Id };
    return { accepted: true, connectionId: connection.Id, serviceId: service.Id, stateId: states[0].Id };
  }

  relatablePredicates(): VosThing[] {
    const named = new Map(this.predicatesNotifying().map(({ predicate }) => [predicate.Id, predicate]));
    return [...named.values()].filter((predicate) => this.relatingOf(predicate.Id).accepted);
  }

  labelOf(thingId: string, language: string): string {
    const thing = this.byId.get(thingId);
    return this.wordsOf(thingId, 'wording', language) ?? thing?.Name ?? thingId;
  }

  private wordsOf(thingId: string, property: string, language: string): string | undefined {
    return wordsInLanguage(wordingIn(this.stated(thingId)[property]) ?? undefined, language);
  }

  textsOf(thingId: string, language: string): ChoiceTexts {
    const texts: ChoiceTexts = {};
    for (const property of CHOICE_TEXTS) {
      const words = this.wordsOf(thingId, property, language);
      if (words) texts[property] = words;
    }
    return texts;
  }

  /** Also names Things the page does not hold: it receives the relationships of what a port offers, not the Things they reach. */
  choiceAppliesTo(choiceId: string): string[] {
    return this.targetsOf(choiceId, this.boundTo(ROLE.ChoiceAppliesTo)).sort();
  }

  /** Every cadence, with how many model minutes apart the orchestrator starts its runs. */
  cadences(): { id: string; name: string; everyMinutes: number }[] {
    return this.thingsOf(ROLE.Cadence).map((cadence) => {
      const minutes = Number(this.stated(cadence.Id)[INTERVAL_MINUTES_PROPERTY] ?? 0);
      return { id: cadence.Id, name: cadence.Name, everyMinutes: Number.isFinite(minutes) && minutes > 0 ? minutes : 0 };
    });
  }

  private messageKind(kind: VosThing): MessageKindInformation {
    const arrivesAt = this.firstReachedThatIs(kind.Id, ROLE.ArrivesAt, ROLE.Connection);
    return { id: kind.Id, name: kind.Name, ...(arrivesAt ? { arrivesAtConnectionId: arrivesAt.Id } : {}) };
  }

  /** Every external system the model holds, with the kinds of message it sends and is told. */
  externalSystems(): ExternalSystemInformation[] {
    const kinds = (systemId: string, roleId: string) =>
      this.reachedAlong(systemId, roleId)
        .filter((kind) => this.isOf(kind.Id, ROLE.MessageKind))
        .map((kind) => this.messageKind(kind))
        .sort((a, b) => a.name.localeCompare(b.name));
    return this.thingsOf(ROLE.ExternalSystem)
      .map((system) => {
        const through = this.reachedAlong(system.Id, ROLE.ToldThrough)
          .find((predicate) => this.firstReachedThatIs(predicate.Id, ROLE.NotifiedConnection, ROLE.Connection));
        return {
          id: system.Id,
          name: system.Name,
          sends: kinds(system.Id, ROLE.Sends),
          told: kinds(system.Id, ROLE.Told),
          ...(through ? { toldThroughPredicateId: through.Id } : {}),
        };
      })
      .sort((a, b) => a.name.localeCompare(b.name));
  }

  /** What a boundary node stands for, and the relationship that says so — the save replaces it through
   *  that relationship's id. Undefined for a node standing for nothing, which at the end of a run is the
   *  answer and at the start is a run started by hand. */
  standsFor(nodeId: string): { thingId: string; relationshipId: string } | undefined {
    const standsForId = this.boundTo(ROLE.StandsFor);
    for (const relationship of this.bySubject.get(nodeId) ?? []) {
      if (relationship.PredicateId === standsForId && this.byId.has(relationship.TargetId))
        return { thingId: relationship.TargetId, relationshipId: relationship.Id };
    }
    return undefined;
  }

  everyThingStoodFor(nodeId: string): string[] {
    return [...new Set(this.reachedAlong(nodeId, ROLE.StandsFor).map((thing) => thing.Id))];
  }

  /** The pipeline drawn for a catalyst or an outcome: the one whose boundary node stands for the Thing,
   *  at the given end. */
  pipelineWhoseEndStandsFor(thingId: string, end: 'input' | 'output'): PipelineNamed | undefined {
    const endRole = end === 'input' ? ROLE.PipelineInput : ROLE.PipelineOutput;
    for (const node of this.reachingAlong(thingId, ROLE.StandsFor)) {
      if (!this.isOf(node.Id, endRole)) continue;
      const pipeline = (this.byTarget.get(node.Id) ?? [])
        .map((relationship) => this.byId.get(relationship.SubjectId))
        .find((subject) => subject && this.isOf(subject.Id, ROLE.Pipeline));
      if (pipeline) return { id: pipeline.Id, name: pipeline.Name };
    }
    return undefined;
  }

  /** What a Thing is as the end of a pipeline, and which end it may be. A kind of message may start a run
   *  where a system sends it and end one where a system is told it; a system may start one where it sends
   *  anything; an HTTP connection, a state, a predicate and a pipeline only start. A run tells a system and starts a pipeline
   *  through a node wired on to its end, so neither is the end itself, as Phloem reads it. */
  endInformation(thingId: string): EndInformation {
    const thing = this.byId.get(thingId);
    const named = { id: thingId, name: thing?.Name ?? '' };
    if (!thing) return { ...named, kind: 'other', mayStart: false, mayEnd: false };
    if (this.isOf(thingId, ROLE.MessageKind)) {
      const sent = this.reachingAlong(thingId, ROLE.Sends).length > 0;
      const told = this.reachingAlong(thingId, ROLE.Told).length > 0;
      return { ...named, kind: 'messageKind', mayStart: sent, mayEnd: told };
    }
    if (this.isOf(thingId, ROLE.ExternalSystem))
      return { ...named, kind: 'externalSystem', mayStart: this.reachedAlong(thingId, ROLE.Sends).length > 0, mayEnd: false };
    if (this.isOf(thingId, ROLE.Pipeline))
      return { ...named, kind: 'pipeline', mayStart: true, mayEnd: false, published: this.isPublished(thingId) };
    if (this.isOf(thingId, ROLE.Range))
      return { ...named, kind: 'state', mayStart: true, mayEnd: false };
    if (this.isOf(thingId, ROLE.Cadence))
      return { ...named, kind: 'cadence', mayStart: true, mayEnd: false };
    if (!thing.IsArchetype && this.firstReachedThatIs(thingId, ROLE.NotifiedConnection, ROLE.Connection))
      return { ...named, kind: 'relationship', mayStart: true, mayEnd: false };
    if (this.isOf(thingId, ROLE.Connection)) {
      const trigger = this.triggerOf(thingId);
      const kind = END_KIND_OF_TRIGGER[trigger];
      // The platform calls a connection for a relationship only when the relationship's predicate names it along notifies.
      if (kind) return { ...named, kind, mayStart: trigger !== 'graph', mayEnd: false };
    }
    return { ...named, kind: 'other', mayStart: false, mayEnd: false };
  }

  thing(id: string): VosThing | undefined {
    return this.byId.get(id);
  }

  /** Targets reached from `subjectId` via a predicate matched by name (the built-in `is` and `binds`). */
  outgoing(subjectId: string, predicateName: string): VosThing[] {
    const relationships = this.bySubject.get(subjectId);
    if (!relationships) return [];
    const out: VosThing[] = [];
    for (const relationship of relationships) {
      if (this.byId.get(relationship.PredicateId)?.Name === predicateName) {
        const t = this.byId.get(relationship.TargetId);
        if (t) out.push(t);
      }
    }
    return out;
  }

  /** Does this Thing `is`, directly or through its `is`-chain, what the role binds? The walk starts above the
   *  Thing, so an archetype never plays its own role. Remembered, because the graph does not change within a build. */
  isOf(thingId: string, roleId: string): boolean {
    const key = `${thingId} ${roleId}`;
    const cached = this.roleCache.get(key);
    if (cached !== undefined) return cached;
    const archetypeId = this.boundTo(roleId);
    const result = archetypeId !== undefined && this.isBeneath(thingId, archetypeId, new Set([thingId]));
    this.roleCache.set(key, result);
    return result;
  }

  kindsOf(thingId: string): string[] {
    return this.outgoing(thingId, 'is').map((kind) => kind.Id);
  }

  pagesOf(kindId: string): VosThing[] {
    const predicateId = this.boundTo(OUTSIDE_EDITOR_ROLE.EditedIn);
    return (this.bySubject.get(kindId) ?? [])
      .filter((related) => related.PredicateId === predicateId && this.isOf(related.TargetId, OUTSIDE_EDITOR_ROLE.Page))
      .flatMap((related) => this.byId.get(related.TargetId) ?? []);
  }

  private isBeneath(thingId: string, archetypeId: string, seen: Set<string>): boolean {
    for (const parent of this.outgoing(thingId, 'is')) {
      if (seen.has(parent.Id)) continue;
      seen.add(parent.Id);
      if (parent.Id === archetypeId) return true;
      if (this.isBeneath(parent.Id, archetypeId, seen)) return true;
    }
    return false;
  }

  resolvePorts(serviceId: string): PortInformation[] {
    const ports: PortInformation[] = [];
    const seen = new Set<string>();
    const stack = [serviceId];
    while (stack.length) {
      const id = stack.pop()!;
      if (seen.has(id)) continue;
      seen.add(id);
      for (const t of this.reachedAlong(id, ROLE.HoldsPort)) {
        if (this.isOf(t.Id, ROLE.Port)) ports.push(this.toPort(t));
      }
      for (const parent of this.outgoing(id, 'is')) stack.push(parent.Id);
    }
    return ports;
  }

  /** The values a Thing states, own or in its override store, for what the page saved onto a model
   *  whose archetype declares the property. Held per Thing: the model is rebuilt on every store change,
   *  and within one build a port is read for every pipeline that lists it. */
  stated(thingId: string): Record<string, unknown> {
    const thing = this.byId.get(thingId);
    if (!thing) return {};
    let values = this.statedCache.get(thing);
    if (!values) {
      values = statedProperties(thing);
      this.statedCache.set(thing, values);
    }
    return values;
  }

  /** Without a value the platform works out, because no write may set one. */
  typedValues(thingId: string): Record<string, TypedValue> {
    const thing = this.byId.get(thingId);
    if (!thing) return {};
    const types = statedPropertyTypes(thing);
    const values: Record<string, TypedValue> = {};
    for (const [name, value] of Object.entries(this.stated(thingId))) {
      const typeInfo = types[name] ? asVosTypeName(types[name]) : null;
      if (typeInfo) values[name] = { typeInfo, value };
    }
    return values;
  }

  failureRulesOf(nodeId: string): FailureRuleInformation[] {
    const isId = this.predicateIdByName('is');
    return this.reachedAlong(nodeId, ROLE.HoldsFailureRule).map((rule) => ({
      id: rule.Id,
      name: rule.Name,
      archetypeIds: this.targetsOf(rule.Id, isId),
      kindOfFailureIds: this.targetsOf(rule.Id, this.boundTo(ROLE.OfFailureKind)),
      values: this.typedValues(rule.Id),
    }));
  }

  /** Also names targets the page does not hold. */
  private targetsOf(subjectId: string, predicateId: string | undefined): string[] {
    return (this.bySubject.get(subjectId) ?? [])
      .filter((relationship) => relationship.PredicateId === predicateId)
      .map((relationship) => relationship.TargetId);
  }

  /** Whoever holds it: a wire names a port its box lost when the box was given another service. */
  port(portId: string): PortInformation | undefined {
    const thing = this.byId.get(portId);
    return thing && this.isOf(portId, ROLE.Port) ? this.toPort(thing) : undefined;
  }

  private toPort(t: VosThing): PortInformation {
    const p = this.stated(t.Id);
    return {
      portId: t.Id,
      portName: String(p.portName ?? t.Name),
      direction: String(p.direction ?? 'in').toLowerCase() === 'out' ? 'out' : 'in',
      type: String(p.type ?? ''),
      required: String(p.required ?? 'false').toLowerCase() === 'true',
    };
  }

  /** The kind of a node that calls no service, told by the archetype it is of; undefined for one that calls a service. */
  nodeKind(thingId: string): NodeKind | undefined {
    return (Object.keys(NODE_KIND_ROLE) as NodeKind[]).find((kind) => this.isOf(thingId, NODE_KIND_ROLE[kind]));
  }

  /** The port child-Things a node declares itself, each with its Thing id — the save-diff needs the id to update
   *  a port in place or retract a removed one. */
  ownPortRelationships(nodeId: string): { portId: string; port: PortInformation }[] {
    return this.reachedAlong(nodeId, ROLE.HoldsPort)
      .filter((t) => this.isOf(t.Id, ROLE.Port))
      .map((t) => ({ portId: t.Id, port: this.toPort(t) }));
  }

  /** Every callable connection (carries a Subdomain and binds a service that declares a port) — the editor palette.
   *  A service with no port gives a step nothing to take or hand on, which leaves out the platform's own connections. */
  connections(): ConnectionInformation[] {
    const result: ConnectionInformation[] = [];
    for (const t of this.things) {
      if (!this.isOf(t.Id, ROLE.Connection)) continue;
      const subdomain = t.Properties.Subdomain;
      if (typeof subdomain !== 'string' || subdomain.length === 0) continue;
      const service = this.serviceOf(t.Id);
      if (!service) continue;
      const ports = this.resolvePorts(service.Id);
      if (ports.length === 0) continue;
      result.push({ connectionId: t.Id, name: t.Name, subdomain, serviceId: service.Id, serviceName: service.Name, ports });
    }
    return result;
  }

  paletteIn(language: string): ConnectionInformation[] {
    return this.connections().map((connection) => ({
      ...connection,
      name: this.labelOf(connection.connectionId, language),
      serviceName: this.labelOf(connection.serviceId, language),
      explanation: this.textsOf(connection.serviceId, language).explanation,
    }));
  }

  /** A wire missing its target node or either port is skipped: the save writes a wire a piece at a time. */
  outgoingWires(subjectId: string): WireRead[] {
    const out: WireRead[] = [];
    for (const held of this.reachedAlong(subjectId, ROLE.HoldsWire)) {
      if (!this.isOf(held.Id, ROLE.PipelineWire)) continue;
      const target = (this.bySubject.get(held.Id) ?? [])
        .map((r) => r.TargetId)
        .find((id) => this.isOf(id, ROLE.PipelineNode));
      const [outPort] = this.reachedAlong(held.Id, ROLE.InputConnector);
      const [inPort] = this.reachedAlong(held.Id, ROLE.OutputConnector);
      if (!target || !outPort || !inPort) continue;
      const stated = this.stated(held.Id);
      out.push({
        wireId: held.Id, targetId: target, outPortId: outPort.Id, inPortId: inPort.Id,
        ...wireTextFrom((field) => String(stated[field] ?? '')),
        takenOn: this.relationshipsAndTargetsAlong(held.Id, ROLE.TakenOn),
      });
    }
    return out;
  }

  /** Id of a predicate Thing matched by name (only ever the built-in `is` on the write path). */
  predicateIdByName(name: string): string | undefined {
    return this.things.find((t) => t.Name === name)?.Id;
  }

  /** None once the node is deleted, because its relationships are deleted with it. */
  private nodeOf(nodeRunId: string): VosThing | undefined {
    return this.reachedAlong(nodeRunId, ROLE.NodeRunOf)[0];
  }

  nodeRunStatuses(runId: string): Record<string, string> {
    const out: Record<string, string> = {};
    for (const nodeRun of this.wholeNodeRuns(runId)) {
      const node = this.nodeOf(nodeRun.Id);
      if (node) out[node.Id] = String(this.stated(nodeRun.Id).status ?? '');
    }
    return out;
  }

  /** From the records per item, which carry an `index`. Items can go on to different nodes, so a node's count is
   *  the records it has, not the first count. Empty for a node that does not spread items out. An item the node did
   *  not take when it calculated again keeps its record and counts no longer. */
  nodeRunProgress(runId: string): Record<string, NodeRunProgress> {
    const out: Record<string, NodeRunProgress> = {};
    for (const nodeRun of this.reachedAlong(runId, ROLE.HoldsNodeRun)) {
      const stated = this.stated(nodeRun.Id);
      if (stated.index === undefined) continue; // the node's whole record
      const node = this.nodeOf(nodeRun.Id);
      const status = String(stated.status ?? '');
      if (!node || status === 'notTaken') continue;
      const entry = out[node.Id] ?? { done: 0, reached: 0, spreadOver: 0 };
      entry.reached += 1;
      entry.spreadOver = Math.max(entry.spreadOver, Number(stated.total ?? 0));
      if (!GOING_STATUSES.includes(status)) entry.done += 1;
      out[node.Id] = entry;
    }
    return out;
  }

  nodeRunErrors(runId: string): Record<string, string> {
    const out: Record<string, string> = {};
    for (const nodeRun of this.wholeNodeRuns(runId)) {
      const node = this.nodeOf(nodeRun.Id);
      const { error } = this.stated(nodeRun.Id);
      if (node && typeof error === 'string' && error) out[node.Id] = error;
    }
    return out;
  }

  attemptsOf(runId: string, nodeId: string): AttemptInformation[] {
    const nodeRun = this.wholeNodeRuns(runId).find((held) => this.nodeOf(held.Id)?.Id === nodeId);
    if (!nodeRun) return [];
    return this.reachedAlong(nodeRun.Id, ROLE.HoldsAttempt)
      .filter((held) => this.isOf(held.Id, ROLE.Attempt))
      .map((attempt) => {
        const stated = this.stated(attempt.Id);
        const error = typeof stated.error === 'string' && stated.error ? { error: stated.error } : {};
        return {
          number: Number(stated.number),
          startedUtc: String(stated.startedUtc ?? ''),
          finishedUtc: String(stated.finishedUtc ?? ''),
          status: String(stated.status ?? ''),
          ...error,
        };
      })
      .sort((a, b) => a.number - b.number);
  }

  attemptCounts(runId: string): Record<string, number> {
    const out: Record<string, number> = {};
    for (const nodeRun of this.wholeNodeRuns(runId)) {
      const node = this.nodeOf(nodeRun.Id);
      if (node)
        out[node.Id] = this.reachedAlong(nodeRun.Id, ROLE.HoldsAttempt).filter((held) => this.isOf(held.Id, ROLE.Attempt)).length;
    }
    return out;
  }

  private wholeNodeRuns(runId: string): VosThing[] {
    return this.reachedAlong(runId, ROLE.HoldsNodeRun).filter((held) => this.stated(held.Id).index === undefined);
  }

  runStatus(runId: string): string | undefined {
    const s = this.stated(runId).status;
    return typeof s === 'string' ? s : undefined;
  }

  /** Finished and running runs, each a Thing reaching the pipeline along the RunOf predicate, newest first. */
  runsOf(pipelineId: string): RunInformation[] {
    const runs: RunInformation[] = [];
    for (const t of this.things) {
      if (!this.isOf(t.Id, ROLE.PipelineRun)) continue;
      if (!this.reachedAlong(t.Id, ROLE.RunOf).some((p) => p.Id === pipelineId)) continue;
      const stated = this.stated(t.Id);
      const requestId = stated[REQUEST_ID_PROPERTY];
      runs.push({
        runId: t.Id,
        status: String(stated.status ?? ''),
        startedUtc: String(stated.startedUtc ?? ''),
        ...(typeof requestId === 'string' && requestId ? { requestId } : {}),
        ...(isTrue(stated.rehearsal) ? { rehearsal: true } : {}),
      });
    }
    return runs.sort((a, b) => b.startedUtc.localeCompare(a.startedUtc));
  }

  /** Only kept runs, because clearing a run removes the relationships the trace follows. */
  traceOf(thingId: string): TracedRun[] {
    const about = new Set(this.reachingAlong(thingId, ROLE.RunSubject).map((run) => run.Id));
    const producedBy = new Map<string, Set<string>>();
    for (const nodeRun of this.reachingAlong(thingId, ROLE.ProducedThing)) {
      const node = this.nodeOf(nodeRun.Id);
      for (const run of this.reachingAlong(nodeRun.Id, ROLE.HoldsNodeRun)) {
        const names = producedBy.get(run.Id) ?? new Set();
        producedBy.set(run.Id, node ? names.add(node.Name) : names);
      }
    }
    return [...new Set([...about, ...producedBy.keys()])]
      .filter((runId) => this.isOf(runId, ROLE.PipelineRun))
      .map((runId) => this.tracedRun(runId, about.has(runId), [...(producedBy.get(runId) ?? [])]))
      .sort((a, b) => b.startedUtc.localeCompare(a.startedUtc));
  }

  private tracedRun(runId: string, about: boolean, producedBy: string[]): TracedRun {
    const stated = this.stated(runId);
    const status = String(stated.status ?? '');
    const pipeline = this.reachedAlong(runId, ROLE.RunOf)[0];
    const nodes = this.wholeNodeRuns(runId)
      .flatMap((nodeRun) => {
        const node = this.nodeOf(nodeRun.Id);
        return node ? [{ node, stated: this.stated(nodeRun.Id) }] : [];
      })
      .sort((a, b) => String(a.stated.startedUtc ?? '').localeCompare(String(b.stated.startedUtc ?? '')))
      .map(({ node, stated: nodeRun }) => ({ nodeId: node.Id, name: node.Name, status: String(nodeRun.status ?? '') }));
    return {
      runId, status, startedUtc: String(stated.startedUtc ?? ''),
      ...(pipeline ? { pipelineId: pipeline.Id } : {}),
      pipelineName: pipeline?.Name ?? '',
      about, producedBy, going: GOING_STATUSES.includes(status), nodes,
    };
  }

  tracedThings(): { id: string; name: string }[] {
    const predicates = new Set([this.boundTo(ROLE.RunSubject), this.boundTo(ROLE.ProducedThing)].filter(Boolean));
    const found = new Map<string, string>();
    for (const relationships of this.bySubject.values()) {
      for (const relationship of relationships) {
        const target = predicates.has(relationship.PredicateId) ? this.byId.get(relationship.TargetId) : undefined;
        if (target) found.set(target.Id, target.Name);
      }
    }
    return [...found].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  }

  /** Runs, newest first, that the orchestrator will start again or carry on: failed with a node a restart caught in
   *  the middle of a call, the same test it applies. */
  runsARestartStopped(): RunARestartStopped[] {
    const runs: RunARestartStopped[] = [];
    for (const run of this.things) {
      if (!this.isOf(run.Id, ROLE.PipelineRun)) continue;
      const stated = this.stated(run.Id);
      if (stated.status !== 'failed') continue;
      if (!this.wholeNodeRuns(run.Id).some((nodeRun) => this.stated(nodeRun.Id).status === 'interrupted')) continue;
      if (this.reachingAlong(run.Id, ROLE.RepeatedRun).length > 0) continue;
      runs.push({
        runId: run.Id,
        pipelineName: this.reachedAlong(run.Id, ROLE.RunOf)[0]?.Name ?? '',
        startedUtc: String(stated.startedUtc ?? ''),
        reason: String(stated.error ?? ''),
      });
    }
    return runs.sort((a, b) => b.startedUtc.localeCompare(a.startedUtc));
  }
}

/** The port a wire end reaches: the one with this identifier in this direction, so an in port and an out port of one
 *  name are never taken for each other. */
export function portOf(ports: PortInformation[] | undefined, portId: string | null | undefined, direction: 'in' | 'out'): PortInformation | undefined {
  return ports?.find((port) => port.portId === portId && port.direction === direction);
}

export function wireEnds(
  sourcePorts: PortInformation[] | undefined, sourceHandle: string | null | undefined,
  targetPorts: PortInformation[] | undefined, targetHandle: string | null | undefined,
): { outPort?: PortInformation; inPort?: PortInformation } {
  return { outPort: portOf(sourcePorts, sourceHandle, 'out'), inPort: portOf(targetPorts, targetHandle, 'in') };
}

type ConnectionVerdict =
  | { kind: 'accept' }
  | { kind: 'ignore' }
  | { kind: 'incompatible'; from: string; to: string };

export function judgeConnection(
  nodes: { id: string; ports: PortInformation[] }[],
  connection: { source: string; sourceHandle?: string | null; target: string; targetHandle?: string | null },
): ConnectionVerdict {
  const portsOf = (nodeId: string) => nodes.find((node) => node.id === nodeId)?.ports;
  const { outPort, inPort } = wireEnds(portsOf(connection.source), connection.sourceHandle, portsOf(connection.target), connection.targetHandle);
  if (!outPort || !inPort) return { kind: 'ignore' };
  if (!typesCompatible(outPort.type, inPort.type)) return { kind: 'incompatible', from: outPort.type || 'any', to: inPort.type || 'any' };
  return { kind: 'accept' };
}

/** Are two ports type-compatible? Empty/"any" on either side is a wildcard (mirrors DagValidator). */
export function typesCompatible(outType: string, inType: string): boolean {
  const a = outType.trim().toLowerCase();
  const b = inType.trim().toLowerCase();
  return a === '' || b === '' || a === 'any' || b === 'any' || a === b;
}
