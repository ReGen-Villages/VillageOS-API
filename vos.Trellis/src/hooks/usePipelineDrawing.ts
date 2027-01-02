import { useCallback, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { addEdge, useEdgesState, useNodesState, type Connection, type Edge, type Node } from '@xyflow/react';
import { PipelineModel, ROLE, judgeConnection, type ChoiceInformation, type ConnectionInformation, type PortInformation } from '../pipeline/model';
import { savePipeline, loadPipeline, publishPipeline, retractPipeline, takenOnOf, type EditorNode, type EditorEdge } from '../pipeline/serialize';
import { draftCopy, onToTheLivePipeline, type Drawing } from '../pipeline/drafts';
import { UnfinishedSave } from '../pipeline/unfinishedSave';
import { servicesOffered, type ServiceChange } from '../pipeline/serviceChange';
import { wireDrawing, withoutChoices, type WireData } from '../pipeline/wireDrawing';
import { validatePipeline, validateEnds } from '../pipeline/validate';
import { relateRefusalReason, relatingLine } from '../pipeline/relate';
import { type CatalystRow, type OutputRow } from '../pipeline/catalysts';
import { passedOn } from '../pipeline/passedOn';
import type { ItemSettings } from '../pipeline/itemSettings';
import type { RetrySettings } from '../pipeline/retry';
import { handStateToOrchestrator } from '../pipeline/handOver';
import type { TFunction } from 'i18next';
import { relationshipApi } from '../api/relationshipApi';
import { ApiError } from '../api/client';
import type { PipelineNodeData } from '../components/pipeline/PipelineNodeView';
import type { WirePaths } from '../components/pipeline/WireInspector';
import type { WaitSetting } from '../components/pipeline/NodeInspector';
import { useEditorHistory } from './useEditorHistory';

let nodeSequence = 0;

interface PipelineDrawingInputs {
  model: PipelineModel;
  connections: ConnectionInformation[];
  setError: (error: string | null) => void;
}

export function usePipelineDrawing({ model, connections, setError }: PipelineDrawingInputs) {
  const { t, i18n } = useTranslation();
  const language = i18n.language;
  const [nodes, setNodes, onNodesChange] = useNodesState<Node>([]);
  const [edges, setEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const [name, setName] = useState(() => t('pipeline.newPipelineName'));
  const [savedId, setSavedId] = useState<string | null>(null);
  // The pipeline being edited. It is kept across edits, which clear savedId to mark the canvas changed, so a
  // save updates the loaded pipeline in place instead of making a copy.
  const [editingPipelineId, setEditingPipelineId] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [thingIdByCanvasId, setThingIdByCanvasId] = useState<Record<string, string>>({});
  const unfinishedSave = useRef(new UnfinishedSave());
  const livePipelineId = editingPipelineId ? model.liveOf(editingPipelineId) : undefined;
  const published = editingPipelineId ? model.isPublished(editingPipelineId) : false;

  const markUnsaved = useCallback(() => setSavedId(null), []);
  const history = useEditorHistory({ nodes, edges, setNodes, setEdges, onUndone: markUnsaved });
  const { recordSnapshot, markSaved, current } = history;

  // Checked before a run and shown under the canvas: an input nothing fills, a wire to nowhere, or an end
  // standing for something a run cannot come from or leave behind. Run stays off until the list is empty,
  // so a broken pipeline is refused where it is drawn rather than failing once it runs.
  const validationIssues = useMemo(() => {
    const validationNodes = nodes.map((n) => {
      const d = n.data as unknown as PipelineNodeData;
      const stood = d.standsForId ? model.endInformation(d.standsForId) : undefined;
      if (d.kind === 'relate') {
        const refusal = d.standsForId ? relateRefusalReason(model, d.standsForId, language) : undefined;
        return {
          id: n.id, label: d.label, ports: d.ports, parameterBindings: d.parameterBindings, kind: d.kind, waitsAtMostMinutes: d.waitsAtMostMinutes,
          waitsAtMostRealMinutes: d.waitsAtMostRealMinutes,
          ...(d.standsForId ? { relates: refusal ? { refusal } : {} } : {}),
        };
      }
      return {
        id: n.id, label: d.label, ports: d.ports, parameterBindings: d.parameterBindings, chosen: d.chosen, kind: d.kind, waitsFor: d.waitsFor,
        waitsAtMostMinutes: d.waitsAtMostMinutes, waitsAtMostRealMinutes: d.waitsAtMostRealMinutes, retry: d.retry, itemsAtOnce: d.itemsAtOnce,
        ...(stood ? { standsFor: { name: stood.name, kind: stood.kind, mayStart: stood.mayStart, mayEnd: stood.mayEnd, published: stood.published } } : {}),
      };
    });
    const validationEdges = edges.map((e) => ({
      source: e.source,
      sourceHandle: e.sourceHandle ?? '',
      target: e.target,
      targetHandle: e.targetHandle ?? '',
      sourcePortName: model.port(e.sourceHandle ?? '')?.portName,
      targetPortName: model.port(e.targetHandle ?? '')?.portName,
    }));
    return [...validatePipeline(validationNodes, validationEdges), ...validateEnds(validationNodes, validationEdges)];
  }, [nodes, edges, model, language]);

  // The drawing as the canvas paints it: a node says what it stands for, read off the model so a rename reaches
  // it, and a start node says that placing it is not what starts a run.
  const canvasNodes = useMemo(() => nodes.map((n) => {
    const d = n.data as unknown as PipelineNodeData;
    if (d.kind === 'wait') return { ...n, data: { ...n.data, waitsForName: d.waitsFor ? model.thing(d.waitsFor)?.Name : undefined } };
    if (d.kind === 'relate') return { ...n, data: { ...n.data, relating: relatingLine(model, d.standsForId, language) } };
    if (!d.kind) {
      const lostPorts = lostPortsOf(n, edges, model);
      return lostPorts.length > 0 ? { ...n, data: { ...n.data, lostPorts } } : n;
    }
    if (!d.standsForId) return n;
    const standsFor = model.endInformation(d.standsForId);
    const note = d.kind === 'input' ? t('pipeline.note.startNotCalled') : undefined;
    return { ...n, data: { ...n.data, standsFor, note } };
  }), [nodes, edges, model, t, language]);

  const canvasEdges = useMemo(() => {
    const fail = model.boundTo(ROLE.Fail);
    const choiceNames = new Map(nodes.flatMap((n) =>
      ((n.data as unknown as PipelineNodeData).choices ?? []).map((choice) => [choice.id, choice.name] as const)));
    const portsByNode = labelsAndPortsOf(nodes);
    return edges.map((e) => {
      const data = (e.data as WireData | undefined) ?? {};
      return { ...e, ...wireDrawing(data, takenOnOf(data.takenOn, model), fail, choiceNames, judgeConnection(portsByNode, e).kind === 'accept') };
    });
  }, [edges, nodes, model]);

  const setEdgePath = useCallback((edgeId: string, which: keyof WirePaths, value: string) => {
    recordSnapshot();
    setEdges((es) => es.map((e) => (e.id === edgeId ? { ...e, data: { ...e.data, [which]: value || undefined } } : e)));
    setSavedId(null);
  }, [setEdges, recordSnapshot]);

  const setEdgeTakenOn = useCallback((edgeId: string, takenOn: string[]) => {
    recordSnapshot();
    setEdges((es) => es.map((e) => (e.id === edgeId ? { ...e, data: { ...e.data, takenOn } } : e)));
    setSavedId(null);
  }, [setEdges, recordSnapshot]);

  const place = useCallback((data: PipelineNodeData) => {
    recordSnapshot();
    setNodes((ns) => [
      ...ns,
      {
        id: `n${++nodeSequence}`,
        type: 'pipelineNode',
        position: { x: 80 + ns.length * 60, y: 80 + ns.length * 40 },
        data: data as unknown as Record<string, unknown>,
      },
    ]);
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const addNode = useCallback((c: ConnectionInformation) => {
    place({ label: c.name, connectionId: c.connectionId, subdomain: c.subdomain, ports: c.ports });
  }, [place]);

  // Where the run comes from: a start node standing for the catalyst it was placed from, whose out port
  // is the run's parameter — the message that arrived, the Thing that entered the state or the
  // relationship, or the instant a cadence was due. Placed from nothing, it is a start by hand, filled
  // from the parameters typed above.
  const placeStart = useCallback((row: CatalystRow | undefined) => {
    const portName = row === undefined || row.kind === 'message' ? 'payload' : row.kind === 'cadence' ? 'due' : 'subject';
    place({
      label: row ? (row.who ? `${row.who} · ${row.what}` : row.what) : t('pipeline.boundaryInput'),
      kind: 'input',
      ports: [{ portId: crypto.randomUUID(), portName, direction: 'out', type: 'any', required: false }],
      ...(row ? { standsForId: row.standsForId } : {}),
    });
  }, [place, t]);

  // The rail's words after a hand-over come from the binding the stream delivers, not from the press.
  const handOver = useCallback(async (row: CatalystRow) => {
    setBusy(true);
    setError(null);
    try {
      await handStateToOrchestrator(model, row, relationshipApi);
    } catch (e) {
      setError(refusalInThePageLanguage(e, t('pipeline.catalysts.handOverFailed'), t));
    } finally {
      setBusy(false);
    }
  }, [model, setError, t]);

  const placeOutput = useCallback((row: OutputRow) => {
    if (row.kind === 'answer')
      place({
        label: t('pipeline.boundaryOutput'),
        kind: 'output',
        ports: [{ portId: crypto.randomUUID(), portName: 'value', direction: 'in', type: 'any', required: true }],
      });
    else if (row.kind === 'stop')
      place({ label: t('pipeline.outputs.stop'), kind: 'stop', ports: model.resolvePorts(model.boundTo(ROLE.PipelineStop)!) });
    else
      place({
        label: row.name,
        kind: row.kind === 'pipeline' ? 'followOn' : 'tell',
        ports: passedOn(row.kind === 'pipeline' ? 'subject' : 'payload'),
        standsForId: row.id,
      });
  }, [place, model, t]);

  const setDeclaredPorts = useCallback((nodeId: string, ports: PortInformation[]) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, ports } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const setStandsFor = useCallback((nodeId: string, standsForId: string) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, standsForId } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const onConnect = useCallback((c: Connection) => {
    const verdict = judgeConnection(labelsAndPortsOf(nodes), c);
    if (verdict.kind === 'ignore') return;
    if (verdict.kind === 'incompatible') {
      setError(t('pipeline.incompatibleWire', { from: verdict.from, to: verdict.to }));
      return;
    }
    setError(null);
    recordSnapshot();
    setEdges((es) => addEdge(c, es));
    setSavedId(null);
  }, [nodes, setEdges, recordSnapshot, setError, t]);

  const onReconnect = useCallback((wire: Edge, c: Connection) => {
    const verdict = judgeConnection(labelsAndPortsOf(nodes), c);
    if (verdict.kind === 'ignore') return;
    if (verdict.kind === 'incompatible') {
      setError(t('pipeline.incompatibleWire', { from: verdict.from, to: verdict.to }));
      return;
    }
    const joinsTheSame = (e: Edge) =>
      e.source === c.source && e.sourceHandle === c.sourceHandle && e.target === c.target && e.targetHandle === c.targetHandle;
    if (edges.some(joinsTheSame)) return;
    setError(null);
    recordSnapshot();
    const choicesBefore = (nodes.find((n) => n.id === wire.source)?.data as PipelineNodeData | undefined)?.choices ?? [];
    const leftChoices = new Set(wire.source === c.source ? [] : choicesBefore.map((choice) => choice.id));
    const [kept] = withoutChoices([edges.find((e) => e.id === wire.id)!], wire.source, leftChoices);
    setEdges((es) => es.map((e) => (e.id === wire.id
      ? { ...kept, source: c.source, sourceHandle: c.sourceHandle, target: c.target, targetHandle: c.targetHandle }
      : e)));
    setSavedId(null);
  }, [nodes, edges, setEdges, recordSnapshot, setError, t]);

  const servicesFor = useCallback((nodeId: string) => {
    const node = nodes.find((n) => n.id === nodeId);
    if (!node) return [];
    return servicesOffered({ ...(node.data as unknown as PipelineNodeData), id: nodeId }, { nodes: labelsAndPortsOf(nodes), edges }, connections, model);
  }, [nodes, edges, connections, model]);

  const giveAnotherService = useCallback((nodeId: string, change: ServiceChange<Edge>) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, ...change.settings } } : n)));
    setEdges(change.edges);
    setSavedId(null);
  }, [setNodes, setEdges, recordSnapshot]);

  const toEditorNodes = (): EditorNode[] =>
    nodes.map((n) => {
      const d = n.data as unknown as PipelineNodeData;
      return { id: n.id, connectionId: d.connectionId ?? '', label: d.label, x: n.position.x, y: n.position.y, ports: d.ports, parameterBindings: d.parameterBindings, kind: d.kind, standsForId: d.standsForId, standsForIds: d.standsForIds, choices: d.choices, chosen: d.chosen, rule: d.rule, waitsFor: d.waitsFor, follows: d.follows, waitsAtMostMinutes: d.waitsAtMostMinutes, waitsAtMostRealMinutes: d.waitsAtMostRealMinutes, retry: d.retry, onItemError: d.onItemError, itemsAtOnce: d.itemsAtOnce, failureRules: d.failureRules, fixedValues: d.fixedValues, awaitsThrough: d.awaitsThrough, revises: d.revises };
    });

  const toEditorEdges = (): EditorEdge[] =>
    edges.map((e) => ({
      id: e.id,
      source: e.source,
      sourceHandle: e.sourceHandle ?? '',
      target: e.target,
      targetHandle: e.targetHandle ?? '',
      fromPath: (e.data as WireData | undefined)?.fromPath,
      itemTransform: (e.data as WireData | undefined)?.itemTransform,
      listTransform: (e.data as WireData | undefined)?.listTransform,
      toPath: (e.data as WireData | undefined)?.toPath,
      takenOn: (e.data as WireData | undefined)?.takenOn,
    }));

  const showDrawing = useCallback(({ nodes: drawnNodes, edges: drawnEdges }: Drawing) => {
    const canvasNodes: Node[] = drawnNodes.map((n) => ({
      id: n.id,
      type: 'pipelineNode',
      position: { x: n.x, y: n.y },
      data: { label: n.label, kind: n.kind, connectionId: n.connectionId, subdomain: connections.find((c) => c.connectionId === n.connectionId)?.subdomain ?? '', ports: n.ports, parameterBindings: n.parameterBindings, standsForId: n.standsForId, standsForIds: n.standsForIds, choices: n.choices, chosen: n.chosen, rule: n.rule, waitsFor: n.waitsFor, follows: n.follows, waitsAtMostMinutes: n.waitsAtMostMinutes, waitsAtMostRealMinutes: n.waitsAtMostRealMinutes, retry: n.retry, onItemError: n.onItemError, itemsAtOnce: n.itemsAtOnce, failureRules: n.failureRules, fixedValues: n.fixedValues, awaitsThrough: n.awaitsThrough, revises: n.revises } as unknown as Record<string, unknown>,
    }));
    const canvasEdges: Edge[] = drawnEdges.map((e) => ({ id: e.id, source: e.source, sourceHandle: e.sourceHandle, target: e.target, targetHandle: e.targetHandle, data: { fromPath: e.fromPath, toPath: e.toPath, itemTransform: e.itemTransform, listTransform: e.listTransform, takenOn: e.takenOn } }));
    setNodes(canvasNodes);
    setEdges(canvasEdges);
    markSaved();
  }, [connections, setNodes, setEdges, markSaved]);

  const liveNodeOf = (canvasId: string) => {
    const thingId = thingIdByCanvasId[canvasId] ?? canvasId;
    return model.isOf(thingId, ROLE.PipelineNode) ? thingId : undefined;
  };

  /** Answers the saved pipeline's identifier, or null when the save was refused. */
  const save = useCallback(async () => {
    setBusy(true);
    setError(null);
    try {
      const drawn = { nodes: toEditorNodes(), edges: toEditorEdges() };
      // An edit to a live pipeline is saved as its draft, so the live pipeline keeps running as it was.
      const live = editingPipelineId && model.isPublished(editingPipelineId) ? editingPipelineId : undefined;
      const unfinished = unfinishedSave.current;
      const draft = live ? draftCopy(drawn, liveNodeOf, (id) => unfinished.identifierFor(id)) : undefined;
      const saved = draft
        ? await savePipeline(name, draft.nodes, draft.edges, model, undefined, { revises: live, unfinished })
        : await savePipeline(name, drawn.nodes, drawn.edges, model, editingPipelineId ?? undefined, { thingIdByCanvasId, unfinished });
      unfinishedSave.current = new UnfinishedSave();
      setEditingPipelineId(saved.pipelineId);
      setSavedId(saved.pipelineId);
      setThingIdByCanvasId(saved.nodeIdMap);
      if (draft) {
        showDrawing(draft);
      } else {
        setNodes((ns) => ns.map((n) => ({ ...n, data: { ...n.data, status: undefined, progress: undefined } })));
        markSaved();
      }
      return saved.pipelineId;
    } catch (e) {
      setError(refusalInThePageLanguage(e, t('pipeline.saveFailed'), t));
      return null;
    } finally {
      setBusy(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [name, nodes, edges, model, editingPipelineId, thingIdByCanvasId, showDrawing, markSaved, setError, t]);

  /** Answers whether the model holds the pipeline, so the canvas now shows it. */
  const load = useCallback((pipelineId: string) => {
    const loadedPipeline = loadPipeline(pipelineId, model);
    if (!loadedPipeline) return false;
    unfinishedSave.current = new UnfinishedSave();
    setName(loadedPipeline.name);
    setSavedId(pipelineId);
    setEditingPipelineId(pipelineId);
    setThingIdByCanvasId(Object.fromEntries(loadedPipeline.nodes.map((n) => [n.id, n.id])));
    showDrawing(loadedPipeline);
    return true;
  }, [model, showDrawing]);

  const startNew = useCallback((newName?: string) => {
    unfinishedSave.current = new UnfinishedSave();
    setNodes([]);
    setEdges([]);
    setName(newName ?? t('pipeline.newPipelineName'));
    setSavedId(null);
    setEditingPipelineId(null);
    setThingIdByCanvasId({});
    setError(null);
    markSaved();
  }, [setNodes, setEdges, markSaved, setError, t]);

  /** Answers the pipeline shown once published, or null when publishing was refused. */
  const publish = useCallback(async () => {
    if (!editingPipelineId) return null;
    setBusy(true);
    setError(null);
    try {
      if (!livePipelineId) {
        await publishPipeline(editingPipelineId, name);
        return editingPipelineId;
      }
      // The live pipeline is written first: if the draft's retraction then fails, what is left is a harmless copy.
      const unfinished = unfinishedSave.current;
      const onLive = onToTheLivePipeline({ nodes: toEditorNodes(), edges: toEditorEdges() }, model, (id) => unfinished.identifierFor(id));
      const saved = await savePipeline(name, onLive.nodes, onLive.edges, model, livePipelineId, { unfinished });
      unfinishedSave.current = new UnfinishedSave();
      await retractPipeline(editingPipelineId, model);
      setEditingPipelineId(saved.pipelineId);
      setSavedId(saved.pipelineId);
      setThingIdByCanvasId(saved.nodeIdMap);
      showDrawing(onLive);
      return saved.pipelineId;
    } catch (e) {
      setError(refusalInThePageLanguage(e, t('pipeline.publishFailed'), t));
      return null;
    } finally {
      setBusy(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [name, nodes, edges, model, editingPipelineId, livePipelineId, showDrawing, setError, t]);

  /** Answers the live pipeline shown once the draft is gone, or null when that was refused. */
  const discardDraft = useCallback(async () => {
    if (!editingPipelineId || !livePipelineId) return null;
    setBusy(true);
    setError(null);
    try {
      await retractPipeline(editingPipelineId, model);
      load(livePipelineId);
      return livePipelineId;
    } catch (e) {
      setError(refusalInThePageLanguage(e, t('pipeline.discardDraftFailed'), t));
      return null;
    } finally {
      setBusy(false);
    }
  }, [model, editingPipelineId, livePipelineId, load, setError, t]);

  const setBinding = useCallback((nodeId: string, port: string, parameterKey: string) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => {
      if (n.id !== nodeId) return n;
      const d = n.data as unknown as PipelineNodeData;
      const next = { ...(d.parameterBindings ?? {}) };
      if (parameterKey.trim()) next[port] = parameterKey.trim();
      else delete next[port];
      return { ...n, data: { ...n.data, parameterBindings: next } };
    }));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const setChosen = useCallback((nodeId: string, chosen: Record<string, string>) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, chosen } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const setChoices = useCallback((nodeId: string, choices: ChoiceInformation[]) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, choices } } : n)));
    const kept = new Set(choices.map((choice) => choice.id));
    const removed = new Set(((nodes.find((n) => n.id === nodeId)?.data as PipelineNodeData | undefined)?.choices ?? [])
      .map((choice) => choice.id).filter((id) => !kept.has(id)));
    if (removed.size > 0) setEdges((es) => withoutChoices(es, nodeId, removed));
    setSavedId(null);
  }, [nodes, setNodes, setEdges, recordSnapshot]);

  const setRule = useCallback((nodeId: string, rule: string | undefined) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, rule } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const placeWait = useCallback(() => {
    place({ label: t('pipeline.outputs.wait'), kind: 'wait', ports: model.resolvePorts(model.boundTo(ROLE.PipelineWait)!) });
  }, [place, model, t]);

  const placeRelate = useCallback(() => {
    place({ label: t('pipeline.outputs.relate'), kind: 'relate', ports: model.resolvePorts(model.boundTo(ROLE.PipelineRelate)!) });
  }, [place, model, t]);

  const setWait = useCallback((nodeId: string, wait: WaitSetting) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, ...wait } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const setRetry = useCallback((nodeId: string, retry: RetrySettings) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, retry } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const setItemSettings = useCallback((nodeId: string, settings: ItemSettings) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, ...settings } } : n)));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  const removeFixedValue = useCallback((nodeId: string, name: string) => {
    recordSnapshot();
    setNodes((ns) => ns.map((n) => {
      const fixedValues = (n.data as unknown as PipelineNodeData).fixedValues;
      if (n.id !== nodeId || !fixedValues?.[name]) return n;
      return { ...n, data: { ...n.data, fixedValues: { ...fixedValues, [name]: { ...fixedValues[name], value: null } } } };
    }));
    setSavedId(null);
  }, [setNodes, recordSnapshot]);

  // Recorded once when a node drag starts, not on every move, and before a delete, so undo restores the canvas
  // as it was. A delete also marks the canvas changed since the last save.
  const onNodeDragStart = useCallback(() => recordSnapshot(), [recordSnapshot]);
  const onNodesDelete = useCallback(() => { recordSnapshot(); setSavedId(null); }, [recordSnapshot]);
  const onEdgesDelete = useCallback(() => { recordSnapshot(); setSavedId(null); }, [recordSnapshot]);

  const currentNodes = useCallback(() => current().nodes, [current]);

  return {
    nodes, edges, setNodes, onNodesChange, onEdgesChange, canvasNodes, canvasEdges, validationIssues,
    name, setName, savedId, editingPipelineId, livePipelineId, published, busy, thingIdByCanvasId, currentNodes,
    canUndo: history.canUndo, dirty: history.dirty, onUndo: history.onUndo,
    save, load, startNew, publish, discardDraft, place, addNode, placeStart, placeOutput, placeWait, placeRelate, handOver,
    setEdgePath, setEdgeTakenOn, setDeclaredPorts, setStandsFor, onConnect, onReconnect, servicesFor, giveAnotherService,
    setBinding, setChosen, setChoices, setRule, setWait, setRetry, setItemSettings, removeFixedValue,
    onNodeDragStart, onNodesDelete, onEdgesDelete,
  };
}

function labelsAndPortsOf(nodes: Node[]): { id: string; label: string; ports: PortInformation[] }[] {
  return nodes.map((n) => {
    const { label, ports } = n.data as unknown as PipelineNodeData;
    return { id: n.id, label, ports };
  });
}

/** The ports of an earlier service that wires still hang on. */
function lostPortsOf(node: Node, edges: Edge[], model: PipelineModel): PortInformation[] {
  const held = new Set((node.data as unknown as PipelineNodeData).ports.map((port) => port.portId));
  const wired = edges.flatMap((e) => [e.source === node.id ? e.sourceHandle : null, e.target === node.id ? e.targetHandle : null]);
  return [...new Set(wired)].flatMap((portId) => (portId && !held.has(portId) ? model.port(portId) ?? [] : []));
}

function refusalInThePageLanguage(error: unknown, failed: string, t: TFunction): string {
  if (error instanceof ApiError)
    return error.status === 403 ? t('pipeline.mayNotMakePartOfThisChange') : t('pipeline.changeRefused', { reason: error.message });
  return error instanceof Error ? error.message : failed;
}
