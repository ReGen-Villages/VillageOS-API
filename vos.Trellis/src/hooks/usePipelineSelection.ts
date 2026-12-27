import { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Edge, Node } from '@xyflow/react';
import { PipelineModel, ROLE } from '../pipeline/model';
import type { OutputRow } from '../pipeline/catalysts';
import type { ChoiceExplanations } from '../components/pipeline/ChoiceExplanations';
import type { PipelineNodeData } from '../components/pipeline/PipelineNodeView';
import { useThingsNamed, useWiderList } from './useWiderList';

export const NAMES_SHOWN_FOR_A_CHOICE = 10;

interface PipelineSelectionInputs {
  model: PipelineModel;
  nodes: Node[];
  edges: Edge[];
  outputs: OutputRow[];
  currentNodes: () => Node[];
}

export function usePipelineSelection({ model, nodes, edges, outputs, currentNodes }: PipelineSelectionInputs) {
  const { t, i18n } = useTranslation();
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null);
  const [selectedEdgeId, setSelectedEdgeId] = useState<string | null>(null);

  const selectedNode = selectedNodeId ? nodes.find((n) => n.id === selectedNodeId) : undefined;
  const selectedEdge = selectedEdgeId ? edges.find((e) => e.id === selectedEdgeId) : undefined;

  const selectNode = useCallback((nodeId: string) => { setSelectedNodeId(nodeId); setSelectedEdgeId(null); }, []);
  const selectEdge = useCallback((edgeId: string) => { setSelectedEdgeId(edgeId); setSelectedNodeId(null); }, []);
  const clearSelection = useCallback(() => { setSelectedNodeId(null); setSelectedEdgeId(null); }, []);
  const closeNodeInspector = useCallback(() => setSelectedNodeId(null), []);
  const closeWireInspector = useCallback(() => setSelectedEdgeId(null), []);

  const resultsOf = useCallback((nodeId: string) => {
    const success = model.boundTo(ROLE.Success);
    const fail = model.boundTo(ROLE.Fail);
    const choices = (nodes.find((n) => n.id === nodeId)?.data as PipelineNodeData | undefined)?.choices ?? [];
    return [
      ...(success ? [{ id: success, name: t('pipeline.resultSuccess') }] : []),
      ...(fail ? [{ id: fail, name: t('pipeline.resultFail') }] : []),
      ...choices.map((choice) => ({ id: choice.id, name: choice.name })),
    ];
  }, [model, nodes, t]);

  const wiredInputs = useMemo(
    () => new Set(selectedNode ? edges.filter((e) => e.target === selectedNode.id).map((e) => e.targetHandle ?? '') : []),
    [selectedNode, edges],
  );

  const offeredByPort = useMemo(() => Object.fromEntries(
    ((selectedNode?.data as PipelineNodeData | undefined)?.ports ?? [])
      .filter((p) => p.direction === 'in')
      .map((p) => [p.portId, model.reachedAlong(p.portId, ROLE.Choice)] as const)),
  [selectedNode, model]);
  const [widened, setWidened] = useState(false);
  const selectedPorts = (selectedNode?.data as PipelineNodeData | undefined)?.ports;
  const kindsOffered = useMemo(
    () => (widened && selectedPorts ? model.kindsOffered(selectedPorts) : null),
    [widened, selectedPorts, model],
  );
  const referencedByTheDrawing = useCallback(() => new Set(currentNodes().flatMap((n) => {
    const d = n.data as unknown as PipelineNodeData;
    return [...Object.values(d.chosen ?? {}), ...(d.choices ?? []).flatMap((choice) => choice.comparesWith)];
  })), [currentNodes]);
  const widerList = useMemo(() => (kindsOffered ? model.thingsOfKinds(kindsOffered) : []), [model, kindsOffered]);
  const nameOf = useCallback((thingId: string) => model.labelOf(thingId, i18n.language), [model, i18n.language]);

  const reachedByChoice = useMemo(() => Object.fromEntries(Object.values(offeredByPort).flat()
    .map((offered) => [offered.Id, model.choiceAppliesTo(offered.Id)] as const)
    .filter(([, reached]) => reached.length > 0)), [offeredByPort, model]);
  const named = useMemo(
    () => [...new Set(Object.values(reachedByChoice).flatMap((reached) => reached.slice(0, NAMES_SHOWN_FOR_A_CHOICE)))],
    [reachedByChoice],
  );
  useWiderList(kindsOffered, () => new Set([...referencedByTheDrawing(), ...named]));
  useThingsNamed(named, () => new Set([...referencedByTheDrawing(), ...widerList.map((listed) => listed.Id)]));
  const selectedConnectionId = (selectedNode?.data as PipelineNodeData | undefined)?.connectionId;
  const explanations: ChoiceExplanations = useMemo(() => {
    const service = selectedConnectionId ? model.serviceOf(selectedConnectionId) : undefined;
    return {
      service: service ? model.textsOf(service.Id, i18n.language) : {},
      textsOf: (thingId) => model.textsOf(thingId, i18n.language),
      appliesTo: Object.fromEntries(Object.entries(reachedByChoice).map(([choiceId, reached]) => [choiceId, {
        names: reached.slice(0, NAMES_SHOWN_FOR_A_CHOICE).filter((id) => model.thing(id)).map(nameOf),
        count: reached.length,
      }])),
    };
  }, [selectedConnectionId, reachedByChoice, model, nameOf, i18n.language]);
  const selectedKind = (selectedNode?.data as PipelineNodeData | undefined)?.kind;
  const standsForOptions = useMemo(() => outputs
    .filter((row) => (selectedKind === 'tell' && row.kind === 'externalSystem') || (selectedKind === 'followOn' && row.kind === 'pipeline'))
    .map((row) => ({ id: row.id, name: row.name })), [outputs, selectedKind]);

  const portNameOf = (nodeId: string, portId: string | null | undefined) =>
    (nodes.find((n) => n.id === nodeId)?.data as PipelineNodeData | undefined)?.ports.find((p) => p.portId === portId)?.portName ?? '';

  return {
    selectedNode, selectedEdge, selectNode, selectEdge, clearSelection, closeNodeInspector, closeWireInspector,
    resultsOf, wiredInputs, offeredByPort, widerList, setWidened, nameOf, explanations, standsForOptions, portNameOf,
  };
}
