import { typesCompatible, wireEnds, type EndKind, type NodeKind, type PortInformation } from './model';
import { itemsAtOnceIsOutOfRange } from './itemSettings';
import { retryIsOutOfRange, type RetrySettings } from './retry';
import i18n from '../i18n';

// Says why a pipeline will not run before Run is pressed, rather than a service call failing with no word; it
// marks the canvas and turns Run off.

export interface ValidationNode {
  id: string;
  label: string;
  ports: PortInformation[];
  parameterBindings?: Record<string, string>;
  /** In-port identifier → the Thing the node chose among those that port offers. */
  chosen?: Record<string, string>;
  kind?: NodeKind;
  /** What a node stands for, and which end it may be. */
  standsFor?: { name: string; kind: EndKind; mayStart: boolean; mayEnd: boolean; published?: boolean };
  waitsFor?: string;
  waitsAtMostMinutes?: number;
  waitsAtMostRealMinutes?: number;
  retry?: RetrySettings;
  itemsAtOnce?: number | null;
  /** Absent until a relate box stands for something. */
  relates?: { refusal?: string };
}

export interface ValidationEdge {
  source: string;
  sourceHandle: string;
  target: string;
  targetHandle: string;
  /** What the ports are called, also when their box no longer has them. */
  sourcePortName?: string;
  targetPortName?: string;
}

type ValidationIssue =
  | { kind: 'unbound-required-input'; nodeId: string; port: string; message: string }
  | {
      kind: 'wait-without-state' | 'wait-without-thing' | 'wait-limit-not-whole-minutes' | 'wait-limit-on-both-clocks'
        | 'relate-without-predicate' | 'relate-refused' | 'relate-without-thing' | 'retry-out-of-range' | 'items-at-once-out-of-range';
      nodeId: string;
      message: string;
    }
  | EndIssue
  | {
      kind: 'dangling-wire' | 'wire-types-do-not-fit';
      source: string;
      sourceHandle: string;
      target: string;
      targetHandle: string;
      message: string;
    };

type EndIssue =
  | { kind: 'start-cannot-start'; nodeId: string; named: string; message: string }
  | { kind: 'end-cannot-end'; nodeId: string; named: string; message: string }
  | { kind: 'follows-on-to-a-draft'; nodeId: string; named: string; message: string };

/** A rehearsal starts no other pipeline, so a follow-on to a draft holds back only a real run. */
export const holdsARehearsal = (issue: { kind?: string }) => issue.kind !== 'follows-on-to-a-draft';

const key = (nodeId: string, port: string) => `${nodeId} ${port}`;

const whyNoEnd = (kind: EndKind) =>
  kind === 'externalSystem' ? 'pipeline.endTellsThroughANode'
    : kind === 'pipeline' ? 'pipeline.endStartsThroughANode'
      : 'pipeline.endCannotEnd';

/** Whether each end of the drawing stands for something a run may come from or leave behind. A boundary
 *  node standing for nothing is fine: at the start it is a run started by hand, at the end the answer.
 *  Judged on the drawing, before anything runs, because the orchestrator reads none of this. A follow-on node
 *  standing for a pipeline not yet published is a finding too, because Phloem refuses that pipeline's run. */
export function validateEnds(nodes: ValidationNode[], _edges: ValidationEdge[]): EndIssue[] {
  const issues: EndIssue[] = [];
  for (const node of nodes) {
    if (!node.kind || !node.standsFor) continue;
    if (node.kind === 'input' && !node.standsFor.mayStart)
      issues.push({
        kind: 'start-cannot-start', nodeId: node.id, named: node.standsFor.name,
        message: i18n.t('pipeline.startCannotStart', { node: node.label, named: node.standsFor.name }),
      });
    if (node.kind === 'output' && !node.standsFor.mayEnd)
      issues.push({
        kind: 'end-cannot-end', nodeId: node.id, named: node.standsFor.name,
        message: i18n.t(whyNoEnd(node.standsFor.kind), { node: node.label, named: node.standsFor.name }),
      });
    if (node.kind === 'followOn' && node.standsFor.published === false)
      issues.push({
        kind: 'follows-on-to-a-draft', nodeId: node.id, named: node.standsFor.name,
        message: i18n.t('pipeline.followsOnToADraft', { node: node.label, named: node.standsFor.name }),
      });
  }
  return issues;
}

export function validatePipeline(nodes: ValidationNode[], edges: ValidationEdge[]): ValidationIssue[] {
  const issues: ValidationIssue[] = [];
  const byId = new Map(nodes.map((n) => [n.id, n]));
  // A wire is broken when either end's node or port is gone, and only a whole wire fills a required input.
  const wiredInputs = new Set<string>();
  for (const e of edges) {
    const source = byId.get(e.source);
    const dst = byId.get(e.target);
    const { outPort, inPort } = wireEnds(source?.ports, e.sourceHandle, dst?.ports, e.targetHandle);
    const from = `${source?.label ?? e.source}.${outPort?.portName ?? e.sourcePortName ?? e.sourceHandle}`;
    const to = `${dst?.label ?? e.target}.${inPort?.portName ?? e.targetPortName ?? e.targetHandle}`;
    const ends = { source: e.source, sourceHandle: e.sourceHandle, target: e.target, targetHandle: e.targetHandle };
    if (!outPort || !inPort) {
      issues.push({ kind: 'dangling-wire', ...ends, message: i18n.t('pipeline.danglingWire', { from, to }) });
      continue;
    }
    if (!typesCompatible(outPort.type, inPort.type))
      issues.push({
        kind: 'wire-types-do-not-fit', ...ends,
        message: i18n.t('pipeline.wireTypesDoNotFit', { from, to, given: outPort.type, taken: inPort.type }),
      });
    wiredInputs.add(key(e.target, inPort.portName));
  }

  for (const n of nodes) {
    for (const p of n.ports) {
      if (p.direction !== 'in' || !p.required) continue;
      const satisfied = wiredInputs.has(key(n.id, p.portName)) || Boolean(n.parameterBindings?.[p.portName]) || Boolean(n.chosen?.[p.portId]);
      if (!satisfied) {
        issues.push({
          kind: 'unbound-required-input',
          nodeId: n.id,
          port: p.portName,
          message: i18n.t('pipeline.requiredInputUnbound', { port: p.portName, node: n.label }),
        });
      }
    }
  }

  // The orchestrator refuses each of these before anything runs, so they are said here in its terms.
  for (const n of nodes) {
    if (n.kind !== 'wait' && n.kind !== 'relate') continue;
    const inPort = n.ports.find((p) => p.direction === 'in');
    const wired = inPort !== undefined && wiredInputs.has(key(n.id, inPort.portName));
    if (n.kind === 'wait') {
      if (!n.waitsFor)
        issues.push({ kind: 'wait-without-state', nodeId: n.id, message: i18n.t('pipeline.waitWithoutState', { node: n.label }) });
      if (!wired)
        issues.push({ kind: 'wait-without-thing', nodeId: n.id, message: i18n.t('pipeline.waitWithoutThing', { node: n.label }) });
    } else {
      if (!n.relates)
        issues.push({ kind: 'relate-without-predicate', nodeId: n.id, message: i18n.t('pipeline.relateWithoutPredicate', { node: n.label }) });
      else if (n.relates.refusal)
        issues.push({ kind: 'relate-refused', nodeId: n.id, message: i18n.t('pipeline.relateRefused', { node: n.label, reason: n.relates.refusal }) });
      if (!wired)
        issues.push({ kind: 'relate-without-thing', nodeId: n.id, message: i18n.t('pipeline.relateWithoutThing', { node: n.label }) });
    }
    const limit = n.waitsAtMostMinutes;
    for (const [minutes, wording] of [
      [limit, 'pipeline.waitLimitNotWholeMinutes'],
      [n.waitsAtMostRealMinutes, 'pipeline.waitLimitNotWholeRealMinutes'],
    ] as const)
      if (minutes !== undefined && !(Number.isInteger(minutes) && minutes >= 1))
        issues.push({ kind: 'wait-limit-not-whole-minutes', nodeId: n.id, message: i18n.t(wording, { node: n.label, minutes }) });
    if (limit !== undefined && n.waitsAtMostRealMinutes !== undefined)
      issues.push({ kind: 'wait-limit-on-both-clocks', nodeId: n.id, message: i18n.t('pipeline.waitLimitOnBothClocks', { node: n.label }) });
  }

  for (const n of nodes) {
    if (retryIsOutOfRange(n.retry))
      issues.push({ kind: 'retry-out-of-range', nodeId: n.id, message: i18n.t('pipeline.retryOutOfRange', { node: n.label }) });
    if (itemsAtOnceIsOutOfRange(n.itemsAtOnce))
      issues.push({ kind: 'items-at-once-out-of-range', nodeId: n.id, message: i18n.t('pipeline.itemsAtOnceOutOfRange', { node: n.label }) });
  }

  return issues;
}
