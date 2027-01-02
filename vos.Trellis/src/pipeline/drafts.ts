import { portsAreTheKinds, ROLE, type PipelineModel, type PortInformation } from './model';
import type { EditorEdge, EditorNode } from './serialize';

export interface Drawing {
  nodes: EditorNode[];
  edges: EditorEdge[];
}

export interface RosterRow {
  id: string;
  name: string;
  nodeCount: number;
  /** The pipeline has a draft, or was never published. */
  draft: boolean;
}

type NewIdentifier = (copiedFrom: string) => string;
const newIdentifier: NewIdentifier = () => crypto.randomUUID();

/** Only a node of a kind that declares its own ports holds them; the others take them from a connection or a kind. */
function holdsItsPorts(n: EditorNode): boolean {
  return n.kind !== undefined && !portsAreTheKinds(n.kind);
}

function rewired(edges: EditorEdge[], renamed: Map<string, string>): EditorEdge[] {
  const to = (id: string) => renamed.get(id) ?? id;
  return edges.map((e) => ({
    ...e,
    source: to(e.source), sourceHandle: to(e.sourceHandle), target: to(e.target), targetHandle: to(e.targetHandle),
    ...(e.takenOn ? { takenOn: e.takenOn.map(to) } : {}),
  }));
}

function withNewRules(n: EditorNode, newId: NewIdentifier): Pick<EditorNode, 'failureRules'> {
  return n.failureRules ? { failureRules: n.failureRules.map((rule) => ({ ...rule, id: newId(rule.id) })) } : {};
}

/** Everything a draft saves as its own Thing gets a new identifier, so saving the draft never writes over the live
 *  pipeline's Things. */
export function draftCopy(
  { nodes, edges }: Drawing, liveNodeOf: (canvasId: string) => string | undefined, newId: NewIdentifier = newIdentifier,
): Drawing {
  const renamed = new Map<string, string>();
  const copy = (id: string) => {
    const to = newId(id);
    renamed.set(id, to);
    return to;
  };
  const copied = nodes.map((n) => {
    const id = copy(n.id);
    const ports = holdsItsPorts(n) ? n.ports.map((port) => ({ ...port, portId: copy(port.portId) })) : n.ports;
    const choices = n.choices?.map((choice) => ({ ...choice, id: copy(choice.id) }));
    return { ...n, id, ports, ...(choices ? { choices } : {}), ...withNewRules(n, newId), revises: liveNodeOf(n.id) };
  });
  return { nodes: copied, edges: rewired(edges, renamed) };
}

/** A draft node keeps the live node's Thing, and with it the rings of the live pipeline's earlier runs. */
export function onToTheLivePipeline({ nodes, edges }: Drawing, model: PipelineModel, newId: NewIdentifier = newIdentifier): Drawing {
  const renamed = new Map<string, string>();
  const matchOrNew = <Live>(id: string, live: Live[], matches: (candidate: Live) => boolean, liveId: (candidate: Live) => string) => {
    const index = live.findIndex(matches);
    const to = index >= 0 ? liveId(live.splice(index, 1)[0]) : newId(id);
    renamed.set(id, to);
    return to;
  };
  const handedOn = nodes.map((n) => {
    const liveNodeId = n.revises && model.isOf(n.revises, ROLE.PipelineNode) ? n.revises : undefined;
    const id = liveNodeId ?? newId(n.id);
    renamed.set(n.id, id);
    const livePorts: PortInformation[] = liveNodeId ? model.ownPortRelationships(liveNodeId).map((held) => held.port) : [];
    const ports = holdsItsPorts(n)
      ? n.ports.map((port) => ({
        ...port,
        portId: matchOrNew(port.portId, livePorts,
          (live) => live.portName === port.portName && live.direction === port.direction, (live) => live.portId),
      }))
      : n.ports;
    const liveChoices = liveNodeId ? model.choicesOf(liveNodeId) : [];
    const choices = n.choices?.map((choice) =>
      ({ ...choice, id: matchOrNew(choice.id, liveChoices, (live) => live.name === choice.name, (live) => live.id) }));
    const failureRules = liveNodeId ? { failureRules: model.failureRulesOf(liveNodeId) } : withNewRules(n, newId);
    return { ...n, id, ports, ...(choices ? { choices } : {}), ...failureRules, revises: undefined };
  });
  return { nodes: handedOn, edges: rewired(edges, renamed) };
}

/** A draft of a live pipeline is opened through the live pipeline's row, so it has no row of its own. */
export function rosterOf(model: PipelineModel): RosterRow[] {
  return model.thingsOf(ROLE.Pipeline)
    .filter((pipeline) => model.liveOf(pipeline.Id) === undefined)
    .map((pipeline) => ({
      id: pipeline.Id,
      name: pipeline.Name,
      nodeCount: model.reachedAlong(pipeline.Id, ROLE.HoldsBox).filter((held) => model.isOf(held.Id, ROLE.PipelineNode)).length,
      draft: !model.isPublished(pipeline.Id) || model.draftOf(pipeline.Id) !== undefined,
    }))
    .sort((a, b) => a.name.localeCompare(b.name));
}
