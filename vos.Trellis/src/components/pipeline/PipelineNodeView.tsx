import { useEffect } from 'react';
import { Handle, Position, useUpdateNodeInternals, type NodeProps } from '@xyflow/react';
import clsx from 'clsx';
import { useTranslation } from 'react-i18next';
import type {
  ChoiceInformation, EndInformation, EndKind, FailureRuleInformation, NodeKind, NodeRunProgress, PortInformation, TypedValue,
} from '../../pipeline/model';
import type { ItemSettings } from '../../pipeline/itemSettings';
import type { RetrySettings } from '../../pipeline/retry';

export interface PipelineNodeData extends ItemSettings {
  label: string;
  /** Absent for a node calling a service. */
  kind?: NodeKind;
  connectionId?: string;
  subdomain?: string;
  ports: PortInformation[];
  /** Ports of an earlier service that wires still hang on; the canvas draws no wire to a port that is not there. */
  lostPorts?: PortInformation[];
  status?: string;
  /** Input-port name → run-parameter key. */
  parameterBindings?: Record<string, string>;
  progress?: NodeRunProgress;
  /** The Thing a boundary node stands for, held by id on the drawing and read off the model for display. */
  standsForId?: string;
  standsForIds?: string[];
  standsFor?: EndInformation;
  /** What really happens at this end today, where drawing it is not what makes it happen. */
  note?: string;
  choices?: ChoiceInformation[];
  chosen?: Record<string, string>;
  rule?: string;
  waitsFor?: string;
  follows?: string;
  waitsAtMostMinutes?: number;
  waitsAtMostRealMinutes?: number;
  waitsForName?: string;
  relating?: string;
  retry?: RetrySettings;
  failureRules?: FailureRuleInformation[];
  fixedValues?: Record<string, TypedValue>;
  awaitsThrough?: string;
  revises?: string;
  /** The sentence the orchestrator wrote on the node run of the chosen run. */
  error?: string;
  attemptsMade?: number;
  [key: string]: unknown;
}

const STATUS_RING: Record<string, string> = {
  running: 'ring-2 ring-blue-400 animate-pulse',
  trying: 'ring-2 ring-violet-400 animate-pulse',
  waiting: 'ring-2 ring-amber-400',
  succeeded: 'ring-2 ring-green-500',
  rehearsed: 'ring-2 ring-teal-500',
  failed: 'ring-2 ring-red-500',
  interrupted: 'ring-2 ring-red-400 ring-offset-1',
  refused: 'ring-2 ring-rose-600',
  cannotRehearse: 'ring-2 ring-rose-400 ring-offset-1',
  skipped: 'ring-2 ring-zinc-400 opacity-60',
  notTaken: 'ring-2 ring-zinc-300 opacity-50',
  cancelled: 'ring-2 ring-amber-500 opacity-60',
  partial: 'ring-2 ring-orange-400',
};

const SHOWS_ITS_ERROR = new Set(['refused', 'cannotRehearse']);

const END_KIND_LABEL_KEY = {
  messageKind: 'pipeline.endKind.messageKind',
  externalSystem: 'pipeline.endKind.externalSystem',
  httpConnection: 'pipeline.endKind.httpConnection',
  state: 'pipeline.endKind.state',
  relationship: 'pipeline.endKind.relationship',
  pipeline: 'pipeline.endKind.pipeline',
  cadence: 'pipeline.endKind.cadence',
  other: 'pipeline.endKind.other',
} as const satisfies Record<EndKind, string>;

const NODE_KIND_LABEL_KEY = {
  input: 'pipeline.nodeKind.input',
  output: 'pipeline.nodeKind.output',
  tell: 'pipeline.nodeKind.tell',
  followOn: 'pipeline.nodeKind.followOn',
  stop: 'pipeline.nodeKind.stop',
  wait: 'pipeline.nodeKind.wait',
  relate: 'pipeline.nodeKind.relate',
} as const satisfies Record<NodeKind, string>;

function LostPort({ port }: { port: PortInformation }) {
  const { t } = useTranslation();
  const takes = port.direction === 'in';
  return (
    <div className={clsx('relative text-red-600 dark:text-red-400', takes ? 'pl-3' : 'pr-3')} title={t('pipeline.anotherService.lostPort', { name: port.portName })}>
      <Handle
        type={takes ? 'target' : 'source'}
        position={takes ? Position.Left : Position.Right}
        id={port.portId}
        isConnectable={false}
        className="!w-2.5 !h-2.5 !bg-red-600"
      />
      <s>{port.portName}</s>
    </div>
  );
}

/** A node on the pipeline canvas: one handle per port (inputs on the left, outputs on the right). A boundary
 *  node also says what it stands for, and what really happens there today. */
export function PipelineNodeView({ id, data }: NodeProps) {
  const { t } = useTranslation();
  const d = data as PipelineNodeData;
  const inputs = d.ports.filter((p) => p.direction === 'in');
  const outputs = d.ports.filter((p) => p.direction === 'out');
  const lostPorts = d.lostPorts ?? [];
  // The canvas measures a box's handles once, so wires to another service's ports are drawn only after it is told.
  const measureAgain = useUpdateNodeInternals();
  const handles = [...d.ports, ...lostPorts].map((p) => p.portId).join(' ');
  useEffect(() => { measureAgain(id); }, [measureAgain, id, handles]);

  return (
    <div
      className={clsx(
        'rounded-md border border-zinc-300 dark:border-zinc-600 bg-white dark:bg-zinc-800 shadow-sm min-w-[180px] max-w-[260px]',
        d.status && STATUS_RING[d.status],
      )}
    >
      <div className="px-3 py-1.5 border-b border-zinc-200 dark:border-zinc-700 text-sm font-semibold text-zinc-900 dark:text-white flex items-center justify-between gap-2">
        <span className="truncate">{d.label}</span>
        <span className="flex items-center gap-1.5">
          {d.progress && d.progress.spreadOver > 1 && (
            <span className="text-[10px] font-mono text-zinc-500 dark:text-zinc-400 px-1 rounded bg-zinc-100 dark:bg-zinc-700">
              {d.progress.done}/{d.progress.reached}
            </span>
          )}
          <span className="text-[10px] font-mono text-zinc-400">{d.kind ? t(NODE_KIND_LABEL_KEY[d.kind]) : d.subdomain}</span>
        </span>
      </div>
      {d.standsFor && (
        <div className="px-3 py-1 border-b border-zinc-200 dark:border-zinc-700 text-[11px] text-zinc-600 dark:text-zinc-300 break-words">
          <span className="uppercase tracking-wide text-[9px] text-zinc-400">{t(END_KIND_LABEL_KEY[d.standsFor.kind])}</span>{' '}
          {d.standsFor.name}
        </div>
      )}
      {d.kind === 'wait' && (
        <div className="px-3 py-1 border-b border-zinc-200 dark:border-zinc-700 text-[11px] text-zinc-600 dark:text-zinc-300 break-words">
          {d.waitsForName ? t('pipeline.waitingFor', { state: d.waitsForName }) : t('pipeline.waitsForNothing')}
        </div>
      )}
      {d.kind === 'relate' && d.relating && (
        <div className="px-3 py-1 border-b border-zinc-200 dark:border-zinc-700 text-[11px] text-zinc-600 dark:text-zinc-300 break-words">
          {d.relating}
        </div>
      )}
      <div className="flex justify-between gap-4 py-2 text-xs">
        <div className="flex flex-col gap-2">
          {inputs.map((p) => (
            <div key={p.portId} className="relative pl-3 text-zinc-600 dark:text-zinc-300">
              <Handle
                type="target"
                position={Position.Left}
                id={p.portId}
                className="!w-2.5 !h-2.5 !bg-blue-500"
              />
              {p.portName}
              {p.required && <span className="text-red-400">*</span>}
            </div>
          ))}
          {lostPorts.filter((p) => p.direction === 'in').map((p) => <LostPort key={p.portId} port={p} />)}
        </div>
        <div className="flex flex-col gap-2 items-end">
          {outputs.map((p) => (
            <div key={p.portId} className="relative pr-3 text-zinc-600 dark:text-zinc-300">
              {p.portName}
              <Handle
                type="source"
                position={Position.Right}
                id={p.portId}
                className="!w-2.5 !h-2.5 !bg-green-500"
              />
            </div>
          ))}
          {lostPorts.filter((p) => p.direction === 'out').map((p) => <LostPort key={p.portId} port={p} />)}
        </div>
      </div>
      {d.status === 'trying' && d.attemptsMade !== undefined && d.retry?.attempts !== undefined && (
        <p className="px-3 pb-1 text-[11px] text-violet-600 dark:text-violet-300">
          {t('pipeline.attemptsMade', { made: d.attemptsMade, allowed: d.retry.attempts })}
        </p>
      )}
      {d.status && SHOWS_ITS_ERROR.has(d.status) && d.error && (
        <p className="px-3 pb-2 text-[11px] leading-snug text-rose-600 dark:text-rose-300 break-words">{d.error}</p>
      )}
      {d.note && (
        <p className="px-3 pb-2 text-[10px] leading-snug text-zinc-400 break-words">{d.note}</p>
      )}
    </div>
  );
}
