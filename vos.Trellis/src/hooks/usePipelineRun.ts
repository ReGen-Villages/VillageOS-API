import { useCallback, useEffect, useMemo, useState, type Dispatch, type SetStateAction } from 'react';
import { useTranslation } from 'react-i18next';
import type { Node } from '@xyflow/react';
import { parseParameterValue } from '../pages/parseParamValue';
import { GOING_STATUSES, PipelineModel } from '../pipeline/model';
import { requestStop } from '../pipeline/stop';
import { pipelineApi } from '../api/pipelineApi';
import type { PipelineNodeData } from '../components/pipeline/PipelineNodeView';

const NO_RUN_PAINTED = { status: undefined, progress: undefined, error: undefined, attemptsMade: undefined };

interface PipelineRunInputs {
  model: PipelineModel;
  savedId: string | null;
  /** Set while a draft is open: the live pipeline whose runs are listed beside the draft's rehearsals. */
  livePipelineId?: string;
  nodes: Node[];
  setNodes: Dispatch<SetStateAction<Node[]>>;
  thingIdByCanvasId: Record<string, string>;
  setError: (error: string | null) => void;
}

export function usePipelineRun({ model, savedId, livePipelineId, nodes, setNodes, thingIdByCanvasId, setError }: PipelineRunInputs) {
  const { t } = useTranslation();
  const [runId, setRunId] = useState<string | null>(null);
  const [runParameterValues, setRunParameterValues] = useState<Record<string, string>>({});

  const parameterKeys = useMemo(() => {
    const keys = new Set<string>();
    for (const n of nodes) {
      const b = (n.data as unknown as PipelineNodeData).parameterBindings;
      if (b) for (const k of Object.values(b)) keys.add(k);
    }
    return [...keys].sort();
  }, [nodes]);

  const liveRunStatus = runId ? model.runStatus(runId) : undefined;
  const runActive = !!runId && (liveRunStatus === undefined || GOING_STATUSES.includes(liveRunStatus));
  const runs = useMemo(() => {
    if (!savedId) return [];
    const liveRuns = livePipelineId ? model.runsOf(livePipelineId).map((run) => ({ ...run, live: true })) : [];
    return [...model.runsOf(savedId), ...liveRuns].sort((a, b) => b.startedUtc.localeCompare(a.startedUtc));
  }, [savedId, livePipelineId, model]);
  const chosenRunRequest = runs.find((r) => r.runId === runId)?.requestId;

  const clearStatuses = useCallback(() => {
    setNodes((ns) => ns.map((n) => ({ ...n, data: { ...n.data, ...NO_RUN_PAINTED } })));
  }, [setNodes]);

  const onSelectRun = useCallback((id: string) => {
    clearStatuses();
    setRunId(id || null);
  }, [clearStatuses]);

  const forgetRun = useCallback(() => setRunId(null), []);

  const setRunParameter = useCallback((key: string, value: string) => {
    setRunParameterValues((v) => ({ ...v, [key]: value }));
  }, []);

  const start = useCallback(async (rehearsal: boolean) => {
    if (!savedId) return;
    setError(null);
    clearStatuses();
    try {
      // Started without waiting: the run's identifier comes back once it is recorded, and the effect below lights up the
      // nodes as the run goes. A parameter that reads as JSON is passed as that value, so a list such as
      // `["a","b"]` runs once per item and `42` is a number; anything else is passed as text.
      const parameters = Object.fromEntries(parameterKeys.map((k) => [k, parseParameterValue(runParameterValues[k] ?? '')]));
      const accepted = rehearsal
        ? await pipelineApi.spawnAsync(savedId, parameters, true)
        : await pipelineApi.spawnAsync(savedId, parameters);
      setRunId(accepted.runId);
    } catch (e) {
      setError(e instanceof Error ? e.message : t('pipeline.runFailed'));
    }
  }, [savedId, clearStatuses, parameterKeys, runParameterValues, setError, t]);

  const onRun = useCallback(() => start(false), [start]);
  const onTry = useCallback(() => start(true), [start]);

  const onCancel = useCallback(async () => {
    if (!runId) return;
    try {
      await requestStop(runId, t('pipeline.cancelledFromThePage'), model);
    } catch (e) {
      setError(e instanceof Error ? e.message : t('pipeline.cancelFailed'));
    }
  }, [runId, setError, t, model]);

  // As Phloem writes each node run's status, the model store updates from the broker's event stream and this
  // paints each node's status ring (PipelineNodeView). A node run is keyed by its Thing's identifier, which the
  // save and load map ties to its node on the canvas.
  useEffect(() => {
    if (!runId) return;
    const statuses = model.nodeRunStatuses(runId);
    const progress = model.nodeRunProgress(runId);
    if (Object.keys(statuses).length === 0 && Object.keys(progress).length === 0) return;
    const errors = model.nodeRunErrors(runId);
    const attemptCounts = model.attemptCounts(runId);
    // A run of the live pipeline names the live nodes, which a draft's nodes reach along revises.
    const ranAs = (drawnId: string) =>
      (statuses[drawnId] === undefined && progress[drawnId] === undefined ? model.revisedNode(drawnId) : undefined) ?? drawnId;
    setNodes((ns) => ns.map((n) => {
      const thingId = ranAs(thingIdByCanvasId[n.id] ?? n.id);
      const status = statuses[thingId];
      const prog = progress[thingId];
      if (status === undefined && prog === undefined) return n;
      const d = n.data as unknown as PipelineNodeData;
      return {
        ...n,
        data: {
          ...n.data, status: status ?? d.status, progress: prog, error: errors[thingId],
          attemptsMade: attemptCounts[thingId] ?? 0,
        },
      };
    }));
  }, [runId, model, thingIdByCanvasId, setNodes]);

  return {
    runId, liveRunStatus, runActive, runs, chosenRunRequest, parameterKeys, runParameterValues,
    setRunParameter, onSelectRun, onRun, onTry, onCancel, forgetRun,
  };
}
