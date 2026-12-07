import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useParams, type NavigateOptions } from 'react-router-dom';
import { ReactFlow, Background, Controls, type NodeTypes } from '@xyflow/react';
import '@xyflow/react/dist/style.css';
import { useModelStore } from '../stores/modelStore';
import { outsideEditorLinks } from '../api/outsideEditors';
import { useThemeStore } from '../stores/themeStore';
import { useSubscription } from '../hooks/useSse';
import { usePipelineDrawing } from '../hooks/usePipelineDrawing';
import { usePipelineRun } from '../hooks/usePipelineRun';
import { usePipelineSelection } from '../hooks/usePipelineSelection';
import { PIPELINE_PAGE } from '../pipeline/subscription';
import { PipelineModel, ROLE } from '../pipeline/model';
import { pipelineAddress, traceAddress } from '../pipeline/address';
import { requestStop } from '../pipeline/stop';
import type { TracedRun } from '../pipeline/model';
import { TracePanel } from '../components/pipeline/TracePanel';
import { takenOnOf } from '../pipeline/serialize';
import type { WireData } from '../pipeline/wireDrawing';
import { catalystRail, outputRail } from '../pipeline/catalysts';
import { relateChoicesOf } from '../pipeline/relate';
import { useTranslation } from 'react-i18next';
import { PipelineNodeView, type PipelineNodeData } from '../components/pipeline/PipelineNodeView';
import { CatalystRail } from '../components/pipeline/CatalystRail';
import { OutputRail } from '../components/pipeline/OutputRail';
import { PipelineRoster } from '../components/pipeline/PipelineRoster';
import { NodeInspector } from '../components/pipeline/NodeInspector';
import { WireInspector } from '../components/pipeline/WireInspector';
import { PipelineToolbar } from '../components/pipeline/PipelineToolbar';
import { RunParametersBar } from '../components/pipeline/RunParametersBar';
import { EmptyCanvasHint } from '../components/pipeline/EmptyCanvasHint';
import { FindingsAndRunPanel } from '../components/pipeline/FindingsAndRunPanel';
import { ConnectionSettingsPanel } from '../components/pipeline/ConnectionSettingsPanel';
import { useAuthentication } from '../hooks/useAuthentication';
import { mayChangeData } from '../utils/mayChangeData';

const nodeTypes: NodeTypes = { pipelineNode: PipelineNodeView };

/** A pipeline is model data, so this page works on Things and relationships with a canvas over them; a boundary
 *  node stands for the catalyst or the outcome it was placed from. */
export function PipelinePage() {
  useSubscription(PIPELINE_PAGE);
  const things = useModelStore((s) => s.things);
  const relationships = useModelStore((s) => s.relationships);
  const loaded = useModelStore((s) => s.loaded);
  // The canvas paints its own controls and background and has to be told which lighting it is in.
  const theme = useThemeStore((s) => s.theme);
  const model = useMemo(() => new PipelineModel(things, relationships), [things, relationships]);
  const connections = useMemo(() => model.connections(), [model]);
  const offersWait = useMemo(() => model.boundTo(ROLE.PipelineWait) !== undefined, [model]);
  const offersRelate = useMemo(() => model.boundTo(ROLE.PipelineRelate) !== undefined, [model]);
  const { t, i18n } = useTranslation();
  const relateChoices = useMemo(() => relateChoicesOf(model, i18n.language), [model, i18n.language]);
  const waitChoices = useMemo(
    () => ({ states: model.declaredStates(), predicatesFrom: (kindId: string | undefined) => model.predicatesFollowedFrom(kindId) }),
    [model],
  );
  const pipelines = useMemo(
    () => model.thingsOf(ROLE.Pipeline)
      .map((pipeline) => ({
        id: pipeline.Id,
        name: pipeline.Name,
        nodeCount: model.outgoing(pipeline.Id, 'has').filter((held) => model.isOf(held.Id, ROLE.PipelineNode)).length,
      }))
      .sort((a, b) => a.name.localeCompare(b.name)),
    [model],
  );

  const [error, setError] = useState<string | null>(null);
  const [settingsOfConnectionId, setSettingsOfConnectionId] = useState<string | null>(null);
  const settingsOfConnection = settingsOfConnectionId ? model.thing(settingsOfConnectionId) : undefined;
  const { role } = useAuthentication();
  const drawing = usePipelineDrawing({ model, connections, setError });
  const { nodes, edges, setNodes, savedId, editingPipelineId, thingIdByCanvasId, currentNodes, load, save, startNew } = drawing;
  const run = usePipelineRun({ model, savedId, nodes, setNodes, thingIdByCanvasId, setError });
  const { forgetRun, onSelectRun } = run;

  // Everything that sets a run off and everything one may leave behind, read again on every model flush,
  // because each group is a walk of the model.
  const catalysts = useMemo(() => catalystRail(model), [model]);
  const outputs = useMemo(() => outputRail(model, editingPipelineId), [model, editingPipelineId]);
  const selection = usePipelineSelection({ model, nodes, edges, outputs, currentNodes });
  const { selectedNode, selectedEdge, clearSelection } = selection;

  const { pipelineId: addressedPipelineId, tracedThingId } = useParams();
  const navigate = useNavigate();
  const tracedThings = useMemo(() => model.tracedThings(), [model]);
  const trace = useMemo(() => (tracedThingId ? model.traceOf(tracedThingId) : []), [model, tracedThingId]);
  const addressedPipelineNotFound = loaded && addressedPipelineId !== undefined && editingPipelineId === null
    && !model.isOf(addressedPipelineId, ROLE.Pipeline);
  // Set before each change of address the page makes itself, so only an address the person changed is judged.
  const onCanvas = useRef<{ pipelineId: string | undefined } | null>(null);
  const { dirty } = drawing;
  const mayDiscardTheDrawing = useCallback(
    () => !dirty || window.confirm(t('pipeline.discardUnsavedChanges')),
    [dirty, t],
  );

  const putOnCanvas = useCallback((pipelineId: string | undefined, newName?: string) => {
    const held = pipelineId !== undefined && load(pipelineId);
    if (!held) startNew(newName);
    forgetRun();
    clearSelection();
    onCanvas.current = { pipelineId };
  }, [load, startNew, forgetRun, clearSelection]);

  const showAddressOf = useCallback((pipelineId: string | undefined, options?: NavigateOptions) => {
    onCanvas.current = { pipelineId };
    void navigate(pipelineAddress(pipelineId), options);
  }, [navigate]);

  const openPipeline = useCallback((pipelineId: string) => {
    if (pipelineId === editingPipelineId || !mayDiscardTheDrawing()) return;
    putOnCanvas(pipelineId);
    showAddressOf(pipelineId);
  }, [editingPipelineId, mayDiscardTheDrawing, putOnCanvas, showAddressOf]);

  const onSave = useCallback(async () => {
    const savedPipelineId = await save();
    if (!savedPipelineId) return;
    forgetRun();
    if (savedPipelineId !== addressedPipelineId) showAddressOf(savedPipelineId, { replace: true });
  }, [save, forgetRun, addressedPipelineId, showAddressOf]);

  const openTrace = useCallback((thingId: string) => {
    void navigate(traceAddress(thingId));
  }, [navigate]);

  // The drawing stays while a trace is shown, so unsaved changes are asked about only when a run replaces it.
  const openTracedRun = useCallback((traced: TracedRun) => {
    if (!traced.pipelineId) return;
    if (traced.pipelineId !== editingPipelineId) {
      if (!mayDiscardTheDrawing()) return;
      putOnCanvas(traced.pipelineId);
    }
    showAddressOf(traced.pipelineId);
    onSelectRun(traced.runId);
  }, [editingPipelineId, mayDiscardTheDrawing, putOnCanvas, showAddressOf, onSelectRun]);

  const stopTracedRuns = useCallback(async () => {
    if (!tracedThingId) return;
    setError(null);
    try {
      await requestStop(tracedThingId, t('pipeline.trace.stopReason'), model);
    } catch (e) {
      setError(e instanceof Error ? e.message : t('pipeline.trace.stopFailed'));
    }
  }, [tracedThingId, model, t]);

  const onNew = useCallback((newName?: string) => {
    if (!mayDiscardTheDrawing()) return;
    putOnCanvas(undefined, newName);
    showAddressOf(undefined);
  }, [mayDiscardTheDrawing, putOnCanvas, showAddressOf]);

  // The router applies a change of address after the page's own state, so the address is judged only when it changed.
  const judgedAddress = useRef<{ pipelineId: string | undefined } | null>(null);
  useEffect(() => {
    if (!loaded || tracedThingId !== undefined) return;
    if (judgedAddress.current && judgedAddress.current.pipelineId === addressedPipelineId) return;
    const shown = onCanvas.current;
    if (!shown && addressedPipelineId === undefined) {
      // A model holding no pipeline leaves the empty canvas, and the first to arrive opens.
      if (pipelines.length === 0) return;
      judgedAddress.current = { pipelineId: undefined };
      putOnCanvas(pipelines[0].id);
      showAddressOf(pipelines[0].id, { replace: true });
      return;
    }
    judgedAddress.current = { pipelineId: addressedPipelineId };
    if (shown && shown.pipelineId === addressedPipelineId) return;
    if (shown && !mayDiscardTheDrawing()) {
      showAddressOf(shown.pipelineId, { replace: true });
      return;
    }
    putOnCanvas(addressedPipelineId);
  }, [loaded, tracedThingId, addressedPipelineId, pipelines, mayDiscardTheDrawing, putOnCanvas, showAddressOf]);

  return (
    <div className="flex h-full flex-col md:flex-row">
      {!tracedThingId && (
        <CatalystRail groups={catalysts} onPlace={drawing.placeStart} onOpenPipeline={openPipeline} onHandOver={drawing.handOver} onShowSettings={setSettingsOfConnectionId} />
      )}
      <PipelineRoster
        pipelines={pipelines} openedPipelineId={tracedThingId ? null : editingPipelineId} onOpen={openPipeline} onCreate={onNew}
        tracedThings={tracedThings} onTrace={openTrace}
      />
      {tracedThingId ? (
        <TracePanel
          thingName={model.thing(tracedThingId)?.Name ?? tracedThingId}
          runs={trace}
          error={error}
          onOpenRun={openTracedRun}
          onStop={() => void stopTracedRuns()}
        />
      ) : (
      <div className="flex-1 min-w-0 min-h-0 flex flex-col">
        <PipelineToolbar
          name={drawing.name}
          onNameChange={drawing.setName}
          canUndo={drawing.canUndo}
          dirty={drawing.dirty}
          busy={drawing.busy}
          nodeCount={nodes.length}
          savedId={savedId}
          findings={drawing.validationIssues}
          runActive={run.runActive}
          runs={run.runs}
          runId={run.runId}
          chosenRunRequest={run.chosenRunRequest}
          error={error ?? (addressedPipelineNotFound ? t('pipeline.addressedPipelineNotFound') : null)}
          onNew={onNew}
          onUndo={drawing.onUndo}
          onSave={onSave}
          onRun={run.onRun}
          onCancel={run.onCancel}
          onSelectRun={run.onSelectRun}
        />
        <RunParametersBar parameterKeys={run.parameterKeys} values={run.runParameterValues} onChange={run.setRunParameter} />
        <div className="flex-1 relative">
          <ReactFlow
            nodes={drawing.canvasNodes}
            edges={drawing.canvasEdges}
            onNodesChange={drawing.onNodesChange}
            onEdgesChange={drawing.onEdgesChange}
            onConnect={drawing.onConnect}
            onNodeDragStart={drawing.onNodeDragStart}
            onNodesDelete={drawing.onNodesDelete}
            onEdgesDelete={drawing.onEdgesDelete}
            onNodeClick={(_, node) => selection.selectNode(node.id)}
            onEdgeClick={(_, edge) => selection.selectEdge(edge.id)}
            onPaneClick={clearSelection}
            nodeTypes={nodeTypes}
            colorMode={theme}
            fitView
          >
            <Background />
            <Controls />
          </ReactFlow>
          {selectedNode && (
            <NodeInspector
              key={selectedNode.id}
              nodeId={selectedNode.id}
              data={selectedNode.data as unknown as PipelineNodeData}
              wiredInputs={selection.wiredInputs}
              offeredByPort={selection.offeredByPort}
              widerList={selection.widerList}
              onWiden={selection.setWidened}
              nameOf={selection.nameOf}
              standsForOptions={selection.standsForOptions}
              onSetStandsFor={drawing.setStandsFor}
              onSetPorts={drawing.setDeclaredPorts}
              onSetBinding={drawing.setBinding}
              onSetChosen={drawing.setChosen}
              onSetChoices={drawing.setChoices}
              onSetRule={drawing.setRule}
              waitChoices={waitChoices}
              onSetWait={drawing.setWait}
              relateChoices={relateChoices}
              onSetRetry={drawing.setRetry}
              attempts={run.runId ? model.attemptsOf(run.runId, thingIdByCanvasId[selectedNode.id] ?? selectedNode.id) : undefined}
              outsideEditorLinksOf={(thingId) => outsideEditorLinks(thingId, model, i18n.language)}
              onClose={selection.closeNodeInspector}
            />
          )}
          {selectedEdge && (
            <WireInspector
              wireId={selectedEdge.id}
              fromPortName={selection.portNameOf(selectedEdge.source, selectedEdge.sourceHandle)}
              toPortName={selection.portNameOf(selectedEdge.target, selectedEdge.targetHandle)}
              paths={(selectedEdge.data as WireData | undefined) ?? {}}
              onSetPath={drawing.setEdgePath}
              results={selection.resultsOf(selectedEdge.source)}
              takenOn={takenOnOf((selectedEdge.data as WireData | undefined)?.takenOn, model)}
              onSetTakenOn={drawing.setEdgeTakenOn}
              onClose={selection.closeWireInspector}
            />
          )}
          {settingsOfConnection && (
            <ConnectionSettingsPanel
              key={settingsOfConnection.Id}
              model={model}
              connection={settingsOfConnection}
              mayChange={mayChangeData(role)}
              onClose={() => setSettingsOfConnectionId(null)}
            />
          )}
          {nodes.length === 0 && <EmptyCanvasHint hasServices={connections.length > 0} />}
        </div>
        <FindingsAndRunPanel
          findings={drawing.validationIssues}
          runId={run.runId}
          liveRunStatus={run.liveRunStatus}
          runActive={run.runActive}
          nodes={nodes}
        />
      </div>
      )}
      {!tracedThingId && (
        <OutputRail
          outputs={outputs} connections={connections} onPlaceOutput={drawing.placeOutput} onAddService={drawing.addNode}
          offersWait={offersWait} onPlaceWait={drawing.placeWait}
          offersRelate={offersRelate} onPlaceRelate={drawing.placeRelate}
        />
      )}
    </div>
  );
}
