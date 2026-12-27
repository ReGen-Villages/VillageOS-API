import { describe, it, expect, vi } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';
import type { Edge, Node } from '@xyflow/react';
import type { VosRelationship, VosThing } from '@tendril-ui/tendril';

vi.mock('./useSse', async (importOriginal) => {
  const stream = { connection: 'live', on: () => () => {} };
  return {
    ...(await importOriginal<typeof import('./useSse')>()), useSse: () => stream,
    addToSubscription: vi.fn().mockResolvedValue(null), removeFromSubscription: vi.fn().mockResolvedValue(undefined),
  };
});
import { catalystFixture } from '../pipeline/catalysts.test.fixture';
import { PipelineModel, ROLE } from '../pipeline/model';
import { playing, withRoles } from '../pipeline/roles.test.fixture';
import { NAMES_SHOWN_FOR_A_CHOICE, usePipelineSelection } from './usePipelineSelection';
import { addToSubscription, removeFromSubscription } from './useSse';
import { useModelStore } from '../stores/modelStore';

const node = (id: string, ports: { portId: string; portName: string }[], choices: { id: string; name: string }[] = []): Node =>
  ({ id, position: { x: 0, y: 0 }, data: { label: id, ports: ports.map((port) => ({ ...port, direction: 'out', type: 'any', required: false })), choices } });

describe('usePipelineSelection', () => {
  it('names a selected wire’s ports, offers the results it may be taken on, and closes its inspector', () => {
    const { model, id } = catalystFixture();
    const nodes = [
      node('checker', [{ portId: 'checker.out', portName: 'verdict' }], [{ id: 'too-high', name: 'Too high' }]),
      node('recorder', [{ portId: 'recorder.in', portName: 'level' }]),
    ];
    const edges: Edge[] = [{ id: 'wire', source: 'checker', sourceHandle: 'checker.out', target: 'recorder', targetHandle: 'recorder.in' }];
    const { result } = renderHook(() => usePipelineSelection({ model, nodes, edges, outputs: [], currentNodes: () => nodes }));

    act(() => result.current.selectEdge('wire'));

    expect(result.current.selectedEdge?.id).toBe('wire');
    expect(result.current.portNameOf('checker', 'checker.out')).toBe('verdict');
    expect(result.current.portNameOf('recorder', 'not-a-port')).toBe('');
    expect(result.current.resultsOf('checker')).toEqual([
      { id: id.success, name: 'success' },
      { id: id.fail, name: 'fail' },
      { id: 'too-high', name: 'Too high' },
    ]);

    act(() => result.current.closeWireInspector());
    expect(result.current.selectedEdge).toBeUndefined();
  });

  it('selecting a node lets go of the selected wire, and the other way round', () => {
    const { model } = catalystFixture();
    const nodes = [node('checker', [])];
    const edges: Edge[] = [{ id: 'wire', source: 'checker', target: 'checker' }];
    const { result } = renderHook(() => usePipelineSelection({ model, nodes, edges, outputs: [], currentNodes: () => nodes }));

    act(() => result.current.selectEdge('wire'));
    act(() => result.current.selectNode('checker'));
    expect(result.current.selectedEdge).toBeUndefined();
    expect(result.current.selectedNode?.id).toBe('checker');

    act(() => result.current.selectEdge('wire'));
    expect(result.current.selectedNode).toBeUndefined();
  });

  it('explains the selected node\'s service, asks for only the first few Things a choice applies to, and counts them all', async () => {
    const catchments = Array.from({ length: NAMES_SHOWN_FOR_A_CHOICE + 2 }, (_, index) => `catchment-${String(index).padStart(3, '0')}`);
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'runs', Name: 'runs', Properties: playing(ROLE.RunsOn) },
      { Id: 'offers', Name: 'offers', Properties: playing(ROLE.Choice) },
      { Id: 'suits', Name: 'suits', Properties: playing(ROLE.ChoiceAppliesTo) },
      { Id: 'service-kind', Name: 'Service', Properties: playing(ROLE.Service) },
      { Id: 'sizes', Name: 'sizes', Properties: {} },
      { Id: 'sizer', Name: 'sizer', Properties: { explanation: JSON.stringify({ en: 'Sizes the reservoir.' }) } },
      { Id: 'method', Name: 'method', Properties: {} },
      { Id: 'driest', Name: 'Driest year', Properties: { whenToUse: JSON.stringify({ en: 'No other supply.' }) } },
      { Id: 'average', Name: 'Average year', Properties: {} },
      { Id: catchments[0], Name: 'North catchment', Properties: {} },
    ];
    const relate = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
      ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });
    const model = new PipelineModel(...withRoles(things, [
      relate('sizer', 'is', 'service-kind'), relate('sizes', 'runs', 'sizer'),
      relate('method', 'offers', 'driest'), relate('method', 'offers', 'average'),
      ...catchments.map((catchment) => relate('driest', 'suits', catchment)),
    ]));
    const sizing: Node = {
      id: 'sizing', position: { x: 0, y: 0 },
      data: { label: 'Size', connectionId: 'sizes', ports: [{ portId: 'method', portName: 'method', direction: 'in', type: 'any', required: false }] },
    };
    const nodes = [sizing];
    const { result } = renderHook(() => usePipelineSelection({ model, nodes, edges: [], outputs: [], currentNodes: () => nodes }));
    expect(addToSubscription).not.toHaveBeenCalled();

    act(() => result.current.selectNode('sizing'));

    expect(result.current.explanations.service).toEqual({ explanation: 'Sizes the reservoir.' });
    expect(result.current.explanations.textsOf('driest')).toEqual({ whenToUse: 'No other supply.' });
    expect(result.current.explanations.appliesTo).toEqual({ driest: { names: ['North catchment'], count: catchments.length } });
    await waitFor(() => expect(addToSubscription).toHaveBeenCalledExactlyOnceWith({ ids: catchments.slice(0, NAMES_SHOWN_FOR_A_CHOICE) }));
  });

  it('names a Thing by the words the page gives it, or by its name when it has none', () => {
    const model = new PipelineModel(...withRoles([
      { Id: 'nearest', Name: 'NearestFirst', Properties: { wording: JSON.stringify({ en: 'Nearest first' }) } },
      { Id: 'unworded', Name: 'Unworded', Properties: {} },
    ], []));
    const { result } = renderHook(() => usePipelineSelection({ model, nodes: [], edges: [], outputs: [], currentNodes: () => [] }));

    expect(result.current.nameOf('nearest')).toBe('Nearest first');
    expect(result.current.nameOf('unworded')).toBe('Unworded');
  });

  describe('a Thing that the wider list holds and a choice applies to', () => {
    const relate = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
      ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });
    const wettest: VosThing = { Id: 'wettest', Name: 'Wettest year', Properties: {} };
    const modelWhereDriest = (...appliesTo: VosRelationship[]) => new PipelineModel(...withRoles([
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'offers', Name: 'offers', Properties: playing(ROLE.Choice) },
      { Id: 'suits', Name: 'suits', Properties: playing(ROLE.ChoiceAppliesTo) },
      { Id: 'year', Name: 'Year', Properties: {}, IsArchetype: true },
      { Id: 'method', Name: 'method', Properties: {} },
      { Id: 'driest', Name: 'Driest year', Properties: {} },
      wettest,
    ], [relate('method', 'offers', 'driest'), relate('driest', 'is', 'year'), relate('wettest', 'is', 'year'), ...appliesTo]));
    const applying = modelWhereDriest(relate('driest', 'suits', 'wettest'));
    const nodes: Node[] = [{
      id: 'sizing', position: { x: 0, y: 0 },
      data: { label: 'Size', ports: [{ portId: 'method', portName: 'method', direction: 'in', type: 'any', required: false }] },
    }];
    const heldIds = () => useModelStore.getState().things.map((thing) => thing.Id);

    const applyingToNone = modelWhereDriest();
    const everyRequestIsAnswered = () => act(async () => { await new Promise((resolve) => { setTimeout(resolve); }); });

    /** Whichever of the two asks first brings the Thing to the page; the other finds it there. */
    async function selectedAndWidened(broughtBy: 'the wider list' | 'the choice') {
      useModelStore.getState().clear();
      vi.mocked(removeFromSubscription).mockClear();
      vi.mocked(addToSubscription).mockReset().mockImplementation(async () =>
        ({ things: [wettest], relationships: [], thingStates: new Map(), watermark: 1 }));
      const rendered = renderHook(
        ({ model }) => usePipelineSelection({ model, nodes, edges: [], outputs: [], currentNodes: () => nodes }),
        { initialProps: { model: broughtBy === 'the choice' ? applying : applyingToNone } },
      );
      act(() => rendered.result.current.selectNode('sizing'));
      await everyRequestIsAnswered();
      act(() => rendered.result.current.setWidened(true));
      await everyRequestIsAnswered();
      rendered.rerender({ model: applying });
      await everyRequestIsAnswered();
      expect(addToSubscription).toHaveBeenCalledTimes(2);
      expect(heldIds()).toEqual(['wettest']);
      return rendered;
    }

    it.each(['the wider list', 'the choice'] as const)('stays when the wider list closes, brought by %s', async (broughtBy) => {
      const { result } = await selectedAndWidened(broughtBy);

      act(() => result.current.setWidened(false));
      await everyRequestIsAnswered();

      expect(result.current.widerList).toEqual([]);
      expect(heldIds()).toEqual(['wettest']);
      expect(removeFromSubscription).not.toHaveBeenCalled();
    });

    it.each(['the wider list', 'the choice'] as const)('stays when the choice no longer applies to it, brought by %s', async (broughtBy) => {
      const { result, rerender } = await selectedAndWidened(broughtBy);

      rerender({ model: applyingToNone });
      await everyRequestIsAnswered();

      expect(result.current.explanations.appliesTo).toEqual({});
      expect(heldIds()).toEqual(['wettest']);
      expect(removeFromSubscription).not.toHaveBeenCalled();
    });

    it.each(['the wider list', 'the choice'] as const)('goes when the node is let go while the wider list is open, brought by %s', async (broughtBy) => {
      const { result } = await selectedAndWidened(broughtBy);

      act(() => result.current.clearSelection());
      await everyRequestIsAnswered();

      expect(heldIds()).toEqual([]);
      expect(removeFromSubscription).toHaveBeenCalledExactlyOnceWith(['wettest']);
    });
  });
});
