import { ROLE, judgeConnection, type ConnectionInformation, type PipelineModel, type PortInformation } from './model';
import type { EditorNode } from './serialize';

type ServiceBox = Pick<EditorNode, 'id' | 'label' | 'ports' | 'parameterBindings' | 'chosen' | 'choices' | 'fixedValues'
  | 'standsForIds' | 'waitsFor' | 'awaitsThrough'> & { connectionId?: string };

interface DrawnWire {
  id: string;
  source: string;
  sourceHandle?: string | null;
  target: string;
  targetHandle?: string | null;
}

interface ServiceDrawing<Wire extends DrawnWire> {
  nodes: { id: string; label: string; ports: PortInformation[] }[];
  edges: Wire[];
}

export type RemovedSetting =
  | { kind: 'parameter'; port: string; value: string }
  | { kind: 'chosen'; port: string; thingId: string }
  | { kind: 'worksBy'; thingId: string }
  | { kind: 'fixedValue'; name: string }
  | { kind: 'waitsFor'; thingId: string };

type ChangedSettings = Required<Pick<ServiceBox, 'label' | 'ports'>> & { connectionId: string; subdomain: string }
  & Pick<ServiceBox, 'parameterBindings' | 'chosen' | 'fixedValues' | 'standsForIds' | 'waitsFor' | 'awaitsThrough'>;

export interface ServiceChange<Wire extends DrawnWire> {
  connection: ConnectionInformation;
  settings: ChangedSettings;
  edges: Wire[];
  wiresKept: number;
  looseWires: { id: string; from: string; to: string }[];
  removed: RemovedSetting[];
  /** Choices whose rule may name an output the new service does not have. */
  choicesToCheck: string[];
}

/** How long a wait lasts belongs to the wait, and the label in other languages to the box. */
const WAIT_LIMITS = new Set(['waitsAtMostMinutes', 'waitsAtMostRealMinutes']);
const LABELS = 'wording';

export function serviceChange<Wire extends DrawnWire>(
  box: ServiceBox, drawing: ServiceDrawing<Wire>, before: ConnectionInformation | undefined, connection: ConnectionInformation,
  model: PipelineModel,
): ServiceChange<Wire> {
  const portNamed = (portId: string | null | undefined) =>
    portId ? box.ports.find((port) => port.portId === portId) ?? model.port(portId) : undefined;
  const fitting = (portId: string | null | undefined) => {
    const held = portNamed(portId);
    return held && connection.ports.find((port) => port.portName === held.portName && port.direction === held.direction);
  };
  const nodes = drawing.nodes.map((node) => (node.id === box.id ? { ...node, ports: connection.ports } : node));
  const nodeById = new Map(nodes.map((node) => [node.id, node]));
  const end = (nodeId: string, portId: string | null | undefined) => {
    const node = nodeById.get(nodeId);
    const port = node?.ports.find((candidate) => candidate.portId === portId) ?? portNamed(portId);
    return `${node?.label ?? nodeId}.${port?.portName ?? portId ?? ''}`;
  };

  const edges = drawing.edges.map((edge) => {
    if (edge.source !== box.id && edge.target !== box.id) return edge;
    return {
      ...edge,
      ...(edge.source === box.id ? { sourceHandle: fitting(edge.sourceHandle)?.portId ?? edge.sourceHandle } : {}),
      ...(edge.target === box.id ? { targetHandle: fitting(edge.targetHandle)?.portId ?? edge.targetHandle } : {}),
    };
  });
  const ofTheBox = edges.filter((edge) => edge.source === box.id || edge.target === box.id);
  const loose = ofTheBox.filter((edge) => judgeConnection(nodes, edge).kind !== 'accept');

  const removed: RemovedSetting[] = [];
  const parameterBindings: Record<string, string> = {};
  for (const [port, value] of Object.entries(box.parameterBindings ?? {})) {
    if (connection.ports.some((candidate) => candidate.portName === port && candidate.direction === 'in')) parameterBindings[port] = value;
    else removed.push({ kind: 'parameter', port, value });
  }
  const chosen: Record<string, string> = {};
  for (const [portId, thingId] of Object.entries(box.chosen ?? {})) {
    const port = fitting(portId);
    if (port && model.reachedAlong(port.portId, ROLE.Choice).some((offered) => offered.Id === thingId)) chosen[port.portId] = thingId;
    else removed.push({ kind: 'chosen', port: portNamed(portId)?.portName ?? portId, thingId });
  }

  const sameService = before?.serviceId === connection.serviceId;
  const standsForIds = sameService ? box.standsForIds : undefined;
  if (!sameService) for (const thingId of box.standsForIds ?? []) removed.push({ kind: 'worksBy', thingId });

  const awaitsThrough = box.waitsFor ? fitting(box.awaitsThrough)?.portId : undefined;
  const waitsFor = awaitsThrough ? box.waitsFor : undefined;
  if (box.waitsFor && !waitsFor) removed.push({ kind: 'waitsFor', thingId: box.waitsFor });

  const staysOnTheBox = (name: string) => sameService || name === LABELS || (waitsFor !== undefined && WAIT_LIMITS.has(name));
  const fixedValues = box.fixedValues && Object.fromEntries(Object.entries(box.fixedValues).map(([name, fixed]) => {
    if (fixed.value === null || staysOnTheBox(name)) return [name, fixed];
    removed.push({ kind: 'fixedValue', name });
    return [name, { ...fixed, value: null }];
  }));

  const labelWasTyped = !before || (box.label !== before.name && box.label !== model.thing(before.connectionId)?.Name);
  return {
    connection,
    settings: {
      label: labelWasTyped ? box.label : connection.name,
      connectionId: connection.connectionId, subdomain: connection.subdomain, ports: connection.ports,
      parameterBindings, chosen, fixedValues, standsForIds, waitsFor, awaitsThrough,
    },
    edges,
    wiresKept: ofTheBox.length - loose.length,
    looseWires: loose.map((edge) => ({ id: edge.id, from: end(edge.source, edge.sourceHandle), to: end(edge.target, edge.targetHandle) })),
    removed,
    choicesToCheck: sameService ? [] : (box.choices ?? []).filter((choice) => choice.when.trim() !== '').map((choice) => choice.name),
  };
}

/** Each other connection, those that keep every wire first. */
export function servicesOffered<Wire extends DrawnWire>(
  box: ServiceBox, drawing: ServiceDrawing<Wire>, connections: ConnectionInformation[], model: PipelineModel,
): ServiceChange<Wire>[] {
  const before = connections.find((connection) => connection.connectionId === box.connectionId);
  return connections
    .filter((connection) => connection !== before)
    .map((connection) => serviceChange(box, drawing, before, connection, model))
    .sort((one, other) => one.looseWires.length - other.looseWires.length || one.connection.name.localeCompare(other.connection.name));
}
