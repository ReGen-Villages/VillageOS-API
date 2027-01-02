import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, renderHook } from '@testing-library/react';

vi.mock('../pipeline/serialize', async (importOriginal) => {
  const original = await importOriginal<typeof import('../pipeline/serialize')>();
  return {
    ...original,
    loadPipeline: vi.fn(original.loadPipeline),
    savePipeline: vi.fn(),
    publishPipeline: vi.fn(),
    retractPipeline: vi.fn(),
  };
});

import { catalystFixture } from '../pipeline/catalysts.test.fixture';
import { liveAndDraft } from '../pipeline/drafts.test.fixture';
import { modelWithServices } from '../pipeline/services.test.fixture';
import { loadPipeline, publishPipeline, retractPipeline, savePipeline } from '../pipeline/serialize';
import { catalystRail, type OutputRow } from '../pipeline/catalysts';
import type { PipelineNodeData } from '../components/pipeline/PipelineNodeView';
import { usePipelineDrawing } from './usePipelineDrawing';
import { ApiError } from '../api/client';
import i18n from '../i18n';

function drawing() {
  const { model, id } = catalystFixture();
  const setError = vi.fn();
  const { result } = renderHook(() => usePipelineDrawing({ model, connections: model.connections(), setError }));
  return { result, setError, id };
}

const STOP = { kind: 'stop' } as OutputRow;
const portOf = (data: unknown, portName: string) => (data as PipelineNodeData).ports.find((port) => port.portName === portName)!.portId;

describe('usePipelineDrawing', () => {
  it('records an undo step at the start of a drag but keeps the saved pipeline, and undoing the drag marks it unsaved', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    expect(result.current.savedId).toBe(id.readingsArrive);

    act(() => result.current.onNodeDragStart());
    expect(result.current.canUndo).toBe(true);
    expect(result.current.dirty).toBe(true);
    expect(result.current.savedId).toBe(id.readingsArrive);

    act(() => result.current.onUndo());
    expect(result.current.savedId).toBeNull();
  });

  it('records an undo step before a node or a wire is deleted, and marks the canvas unsaved', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    act(() => result.current.onNodesDelete());
    expect(result.current.canUndo).toBe(true);
    expect(result.current.savedId).toBeNull();

    act(() => { result.current.load(id.readingsArrive); });
    act(() => result.current.onEdgesDelete());
    expect(result.current.canUndo).toBe(true);
    expect(result.current.savedId).toBeNull();
  });

  it('places a start node standing for a cadence whose one out port is the instant the run was due', () => {
    const { model, id } = catalystFixture();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: model.connections(), setError: vi.fn() }));
    const cadence = catalystRail(model, 'en').flatMap((group) => group.rows).find((row) => row.standsForId === id.everyHour)!;

    act(() => result.current.placeStart(cadence));

    const [start] = result.current.nodes;
    expect((start.data as PipelineNodeData).ports.map((port) => [port.portName, port.direction])).toEqual([['due', 'out']]);
    expect((start.data as PipelineNodeData).standsForId).toBe(id.everyHour);
  });

  it('places a relate box with its kind\'s ports, which needs a predicate until the person chooses one the orchestrator accepts', () => {
    const { model, id } = catalystFixture({ bindsRelate: true });
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: model.connections(), setError: vi.fn() }));

    act(() => result.current.placeRelate());
    const [relate] = result.current.nodes;
    expect((relate.data as PipelineNodeData).ports.map((port) => [port.portName, port.direction]))
      .toEqual([['thing', 'in'], ['thing', 'out'], ['written', 'out']]);
    expect(result.current.validationIssues.map((issue) => issue.kind)).toContain('relate-without-predicate');
    expect((result.current.canvasNodes[0].data as PipelineNodeData).relating).toBe('relates along no predicate yet');

    act(() => result.current.setStandsFor(relate.id, id.overflows));
    expect(result.current.validationIssues.map((issue) => issue.kind)).not.toContain('relate-without-predicate');
    expect(result.current.validationIssues.map((issue) => issue.kind)).not.toContain('relate-refused');
    expect((result.current.canvasNodes[0].data as PipelineNodeData).relating).toBe('relates along overflows, then waits for overflowing');
  });

  it('says why the orchestrator would refuse a relate box standing for a connection', () => {
    const { model, id } = catalystFixture({ bindsRelate: true });
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: model.connections(), setError: vi.fn() }));

    act(() => result.current.placeRelate());
    act(() => result.current.setStandsFor(result.current.nodes[0].id, id.overflowsCalled));

    const refused = result.current.validationIssues.find((issue) => issue.kind === 'relate-refused')!;
    expect(refused.message).toContain("'overflows called' is a connection");
  });

  it('draws a wire between compatible ports, refuses one between incompatible ports saying why, and ignores one to nowhere', () => {
    const { result, setError } = drawing();
    act(() => result.current.placeStart(undefined));
    act(() => result.current.placeOutput(STOP));
    act(() => result.current.placeOutput(STOP));
    const [start, firstStop, secondStop] = result.current.nodes;

    act(() => result.current.onConnect({ source: 'nowhere', sourceHandle: null, target: firstStop.id, targetHandle: null }));
    expect(result.current.edges).toHaveLength(0);
    expect(setError).not.toHaveBeenCalled();

    act(() => result.current.onConnect({
      source: firstStop.id, sourceHandle: portOf(firstStop.data, 'requested'),
      target: secondStop.id, targetHandle: portOf(secondStop.data, 'reason'),
    }));
    expect(result.current.edges).toHaveLength(0);
    expect(setError).toHaveBeenLastCalledWith('Incompatible wire: number → string');

    act(() => result.current.onConnect({
      source: start.id, sourceHandle: portOf(start.data, 'payload'),
      target: firstStop.id, targetHandle: portOf(firstStop.data, 'things'),
    }));
    expect(result.current.edges).toHaveLength(1);
    expect(setError).toHaveBeenLastCalledWith(null);
    expect(result.current.savedId).toBeNull();
  });

  it('sets and clears a wire’s paths and what it is taken on, each as an undo step', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    const wireId = result.current.edges[0].id;

    act(() => result.current.setEdgePath(wireId, 'fromPath', 'reading.level'));
    expect(result.current.edges[0].data?.fromPath).toBe('reading.level');
    expect(result.current.savedId).toBeNull();
    act(() => result.current.setEdgePath(wireId, 'fromPath', ''));
    expect(result.current.edges[0].data?.fromPath).toBeUndefined();

    act(() => result.current.setEdgeTakenOn(wireId, [id.success]));
    expect(result.current.edges[0].data?.takenOn).toEqual([id.success]);
    expect(result.current.canUndo).toBe(true);
  });

  it('keeps a node’s retry settings on the node as an undo step, and marks the pipeline unsaved', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    const nodeId = result.current.nodes[0].id;

    act(() => result.current.setRetry(nodeId, { attempts: 3, pauseMinutes: 2 }));

    expect((result.current.nodes[0].data as PipelineNodeData).retry).toEqual({ attempts: 3, pauseMinutes: 2 });
    expect(result.current.savedId).toBeNull();
    act(() => result.current.onUndo());
    expect((result.current.nodes[0].data as PipelineNodeData).retry).toBeUndefined();
  });

  it('sets one item setting of a node and keeps the other, as an undo step, and refuses a number of items below one', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    const nodeId = result.current.nodes[0].id;
    const settings = () => {
      const { onItemError, itemsAtOnce } = result.current.nodes[0].data as PipelineNodeData;
      return { onItemError, itemsAtOnce };
    };

    act(() => result.current.setItemSettings(nodeId, { onItemError: 'continue' }));
    act(() => result.current.setItemSettings(nodeId, { itemsAtOnce: 0 }));
    expect(settings()).toEqual({ onItemError: 'continue', itemsAtOnce: 0 });
    expect(result.current.savedId).toBeNull();
    expect(result.current.validationIssues.map((issue) => issue.kind)).toContain('items-at-once-out-of-range');

    act(() => result.current.onUndo());
    expect(settings()).toEqual({ onItemError: 'continue', itemsAtOnce: undefined });
  });

  it('carries what a loaded node states on to the canvas and into the save, a removed fixed value as empty', async () => {
    const { result } = drawing();
    const region = { typeInfo: 'vos.String' as const, value: 'north' };
    const season = { typeInfo: 'vos.String' as const, value: 'dry' };
    vi.mocked(loadPipeline).mockReturnValueOnce({
      name: 'Spring readings', edges: [],
      nodes: [{
        id: 'READ', label: 'Read each spring', connectionId: '', x: 0, y: 0, ports: [],
        onItemError: 'continue', itemsAtOnce: 1, fixedValues: { region, season }, failureRules: [],
      }],
    });
    vi.mocked(savePipeline).mockResolvedValue({ pipelineId: 'saved', nodeIdMap: {} });
    act(() => { result.current.load('any'); });

    act(() => result.current.removeFixedValue('READ', 'season'));
    await act(async () => { await result.current.save(); });

    expect(vi.mocked(savePipeline).mock.lastCall![1][0]).toMatchObject({
      onItemError: 'continue', itemsAtOnce: 1, failureRules: [],
      fixedValues: { region, season: { typeInfo: 'vos.String', value: null } },
    });
  });

  it('leaves the canvas as it is when asked to open a pipeline the model does not hold', () => {
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    let opened = true;
    act(() => { opened = result.current.load('not-in-the-model'); });
    expect(opened).toBe(false);
    expect(result.current.savedId).toBe(id.readingsArrive);
    expect(result.current.nodes).toHaveLength(2);
  });
});

describe('usePipelineDrawing — a box given another service', () => {
  function copyThenFetch() {
    const model = modelWithServices();
    const connections = model.connections();
    const setError = vi.fn();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections, setError }));
    const add = (name: string) => act(() => result.current.addNode(connections.find((each) => each.connectionId === name)!));
    add('CopyReading');
    add('FetchReading');
    const [copy, fetch] = result.current.nodes.map((n) => n.id);
    act(() => result.current.onConnect({ source: copy, sourceHandle: 'CopyReading.out.call', target: fetch, targetHandle: 'FetchReading.in.call' }));
    const give = (name: string) =>
      act(() => result.current.giveAnotherService(copy, result.current.servicesFor(copy).find((offer) => offer.connection.connectionId === name)!));
    const dataOf = (nodeId: string) => result.current.canvasNodes.find((n) => n.id === nodeId)!.data as unknown as PipelineNodeData;
    return { result, setError, add, give, copy, fetch, dataOf };
  }

  it('keeps a wire that no longer fits, marked, on the crossed-out port, and holds back a run with its name', () => {
    const { result, give, copy, dataOf } = copyThenFetch();
    const wireId = result.current.edges[0].id;

    give('MeasureSpring');

    expect(dataOf(copy).connectionId).toBe('MeasureSpring');
    expect(dataOf(copy).lostPorts!.map((port) => port.portName)).toEqual(['call']);
    expect(result.current.canvasEdges.map((e) => [e.id, e.label, e.style?.stroke])).toEqual([[wireId, '⚠', '#dc2626']]);
    expect(result.current.validationIssues.map((issue) => issue.message))
      .toEqual(['This wire is not attached at both ends: MeasureSpring.call → FetchReading.call']);
  });

  it('is undone with its wires and settings in one step', () => {
    const { result, give, copy, dataOf } = copyThenFetch();
    act(() => result.current.setBinding(copy, 'copy', 'source'));
    const before = structuredClone({ data: dataOf(copy), edges: result.current.edges });
    give('MeasureSpring');
    expect(dataOf(copy).parameterBindings).toEqual({});

    act(() => result.current.onUndo());

    expect({ data: dataOf(copy), edges: result.current.edges }).toEqual(before);
    expect(result.current.validationIssues).toEqual([]);
  });

  it('lets the loose end be dragged to another port, the wire keeping what it maps', () => {
    const { result, give, copy, fetch, dataOf } = copyThenFetch();
    const wireId = result.current.edges[0].id;
    act(() => result.current.setEdgePath(wireId, 'fromPath', 'reading.level'));
    give('MeasureSpring');

    act(() => result.current.onReconnect(result.current.canvasEdges[0],
      { source: copy, sourceHandle: 'MeasureSpring.out.subject', target: fetch, targetHandle: 'FetchReading.in.call' }));

    expect(result.current.edges).toHaveLength(1);
    expect(result.current.edges[0]).toMatchObject({ id: wireId, sourceHandle: 'MeasureSpring.out.subject', data: { fromPath: 'reading.level' } });
    expect(dataOf(copy).lostPorts).toBeUndefined();
    expect(result.current.validationIssues).toEqual([]);
  });

  it('leaves a wire where it was when it is dragged to a port whose type does not fit, or on to another wire', () => {
    const { result, setError, add, copy, fetch } = copyThenFetch();
    add('CountReadings');
    const count = result.current.nodes[2].id;
    act(() => result.current.onConnect({ source: copy, sourceHandle: 'CopyReading.out.outcome', target: fetch, targetHandle: 'FetchReading.in.call' }));
    const before = result.current.edges;

    act(() => result.current.onReconnect(before[0], { source: copy, sourceHandle: 'CopyReading.out.call', target: count, targetHandle: 'CountReadings.in.subject' }));
    expect(setError).toHaveBeenLastCalledWith('Incompatible wire: object → number');
    act(() => result.current.onReconnect(before[0], { source: copy, sourceHandle: 'CopyReading.out.outcome', target: fetch, targetHandle: 'FetchReading.in.call' }));

    expect(result.current.edges).toBe(before);
  });

  it('takes a wire moved to another box off the choices of the box it left', () => {
    const { result, add, copy, fetch } = copyThenFetch();
    add('MeasureSpring');
    const measure = result.current.nodes[2].id;
    act(() => result.current.setChoices(copy, [{ id: 'dry', name: 'dry', when: 'true', comparesWith: [] }]));
    act(() => result.current.setEdgeTakenOn(result.current.edges[0].id, ['dry', 'fail']));

    act(() => result.current.onReconnect(result.current.edges[0],
      { source: measure, sourceHandle: 'MeasureSpring.out.subject', target: fetch, targetHandle: 'FetchReading.in.call' }));

    expect(result.current.edges[0].source).toBe(measure);
    expect(result.current.edges[0].data?.takenOn).toEqual(['fail']);
  });
});

describe('usePipelineDrawing — a save sent again', () => {
  beforeEach(() => vi.clearAllMocks());

  it('copies a live pipeline into the same draft Things until a save succeeds, and into new ones after', async () => {
    const model = liveAndDraft();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: [], setError: vi.fn() }));
    act(() => { result.current.load('L'); });
    vi.mocked(savePipeline).mockRejectedValueOnce(new Error('connection lost'));
    vi.mocked(savePipeline).mockResolvedValue({ pipelineId: 'new-draft', nodeIdMap: {} });

    await act(async () => { await result.current.save(); });
    await act(async () => { await result.current.save(); });
    act(() => { result.current.load('L'); });
    await act(async () => { await result.current.save(); });

    const [first, second, third] = vi.mocked(savePipeline).mock.calls;
    expect(second[1]).toEqual(first[1]);
    expect(second[5]?.unfinished).toBe(first[5]?.unfinished);
    expect(third[1].map((n) => n.id)).not.toEqual(first[1].map((n) => n.id));
  });
});

describe('usePipelineDrawing — drafts', () => {
  beforeEach(() => vi.clearAllMocks());
  const opened = (pipelineId: string) => {
    const model = liveAndDraft();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: [], setError: vi.fn() }));
    act(() => { result.current.load(pipelineId); });
    return { result, model };
  };

  it('says which live pipeline an open draft revises, and whether the open pipeline is published', () => {
    expect([opened('D').result.current.livePipelineId, opened('D').result.current.published]).toEqual(['L', false]);
    expect([opened('L').result.current.livePipelineId, opened('L').result.current.published]).toEqual([undefined, true]);
    expect([opened('Q').result.current.livePipelineId, opened('Q').result.current.published]).toEqual([undefined, false]);
  });

  it('saves the first edit to a live pipeline as a new draft revising it, and moves the canvas to the draft', async () => {
    vi.mocked(savePipeline).mockImplementation(async (_name, nodes) =>
      ({ pipelineId: 'new-draft', nodeIdMap: Object.fromEntries(nodes.map((n) => [n.id, `thing-${n.id}`])) }));
    const { result, model } = opened('L');

    await act(async () => { await result.current.save(); });

    const [name, nodes, , passedModel, existing, options] = vi.mocked(savePipeline).mock.calls[0];
    expect([name, existing, options?.revises]).toEqual(['Readings arrive', undefined, 'L']);
    expect(passedModel).toBe(model);
    expect(nodes.map((n) => n.revises)).toEqual(['S', 'N']);
    expect(nodes.map((n) => n.id)).not.toContain('S');
    expect(result.current.editingPipelineId).toBe('new-draft');
    expect(result.current.nodes.map((n) => n.id)).toEqual(nodes.map((n) => n.id));
  });

  it('saves a draft\'s service step with what the live step stands for', async () => {
    vi.mocked(savePipeline).mockResolvedValue({ pipelineId: 'new-draft', nodeIdMap: {} });
    const model = liveAndDraft({ checkStandsForRanges: true });
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: [], setError: vi.fn() }));
    act(() => { result.current.load('L'); });

    await act(async () => { await result.current.save(); });

    const [, nodes] = vi.mocked(savePipeline).mock.calls[0];
    expect(nodes.map((n) => [n.revises, n.standsForIds])).toEqual([['S', undefined], ['N', ['ranges']]]);
  });

  it('saves a new draft a second time into the Things its first save wrote', async () => {
    vi.mocked(savePipeline).mockImplementation(async (_name, nodes) =>
      ({ pipelineId: 'new-draft', nodeIdMap: Object.fromEntries(nodes.map((n) => [n.id, `thing-${n.id}`])) }));
    const { result } = opened('L');

    await act(async () => { await result.current.save(); });
    await act(async () => { await result.current.save(); });

    const [, nodes, , , existing, options] = vi.mocked(savePipeline).mock.calls[1];
    expect(existing).toBe('new-draft');
    expect(options?.thingIdByCanvasId).toEqual(Object.fromEntries(nodes.map((n) => [n.id, `thing-${n.id}`])));
  });

  it('saves a draft in place, its nodes still revising the live nodes', async () => {
    vi.mocked(savePipeline).mockResolvedValue({ pipelineId: 'D', nodeIdMap: { 'D.S': 'D.S' } });
    const { result } = opened('D');

    await act(async () => { await result.current.save(); });

    const [, nodes, , , existing] = vi.mocked(savePipeline).mock.calls[0];
    expect(existing).toBe('D');
    expect(nodes.map((n) => n.revises)).toEqual(['S']);
  });

  it('publishes a draft onto its live pipeline, then retracts the draft and shows the live pipeline', async () => {
    vi.mocked(savePipeline).mockResolvedValue({ pipelineId: 'L', nodeIdMap: { S: 'S' } });
    const { result, model } = opened('D');
    let shown: string | null = null;

    await act(async () => { shown = await result.current.publish(); });

    const [, nodes, , , existing] = vi.mocked(savePipeline).mock.calls[0];
    expect([nodes.map((n) => n.id), existing]).toEqual([['S'], 'L']);
    expect(vi.mocked(retractPipeline)).toHaveBeenCalledWith('D', model);
    expect(vi.mocked(savePipeline).mock.invocationCallOrder[0]).toBeLessThan(vi.mocked(retractPipeline).mock.invocationCallOrder[0]);
    expect(shown).toBe('L');
    expect(result.current.editingPipelineId).toBe('L');
  });

  it('publishes a pipeline never published by stating it published, and saves nothing', async () => {
    const { result } = opened('Q');

    await act(async () => { await result.current.publish(); });

    expect(vi.mocked(publishPipeline)).toHaveBeenCalledWith('Q', 'Refill');
    expect(vi.mocked(savePipeline)).not.toHaveBeenCalled();
  });

  it('discards a draft and opens its live pipeline', async () => {
    const { result, model } = opened('D');
    let shown: string | null = null;

    await act(async () => { shown = await result.current.discardDraft(); });

    expect(vi.mocked(retractPipeline)).toHaveBeenCalledWith('D', model);
    expect(shown).toBe('L');
    expect(result.current.editingPipelineId).toBe('L');
    expect(result.current.nodes.map((n) => n.id)).toEqual(['S', 'N']);
  });

  it('says why a publish failed and keeps the draft open', async () => {
    vi.mocked(savePipeline).mockRejectedValue(new Error('The live pipeline could not be written.'));
    const setError = vi.fn();
    const model = liveAndDraft();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: [], setError }));
    act(() => { result.current.load('D'); });

    await act(async () => { await result.current.publish(); });

    expect(setError).toHaveBeenLastCalledWith('The live pipeline could not be written.');
    expect(vi.mocked(retractPipeline)).not.toHaveBeenCalled();
    expect(result.current.editingPipelineId).toBe('D');
  });

  it('says why a discard failed and keeps the draft open', async () => {
    vi.mocked(retractPipeline).mockRejectedValueOnce(new Error('The draft could not be removed.'));
    const setError = vi.fn();
    const model = liveAndDraft();
    const { result } = renderHook(() => usePipelineDrawing({ model, connections: [], setError }));
    act(() => { result.current.load('D'); });
    let shown: string | null | undefined;

    await act(async () => { shown = await result.current.discardDraft(); });

    expect(setError).toHaveBeenLastCalledWith('The draft could not be removed.');
    expect(shown).toBeNull();
    expect(result.current.editingPipelineId).toBe('D');
  });
});

describe('usePipelineDrawing — a wait limited in real minutes', () => {
  it('carries a loaded box\'s real-minute limit onto the canvas, and refuses a model-minute limit set beside it', () => {
    const { result } = renderHook(() => usePipelineDrawing({ model: liveAndDraft(), connections: [], setError: vi.fn() }));
    vi.mocked(loadPipeline).mockReturnValueOnce({
      name: 'Climate', edges: [],
      nodes: [{ id: 'WAIT', label: 'Wait until the climate is worked out', connectionId: '', x: 0, y: 0, kind: 'wait', ports: [], waitsAtMostRealMinutes: 10 }],
    });
    act(() => { result.current.load('L'); });
    const kinds = () => result.current.validationIssues.map((issue) => issue.kind);

    expect((result.current.nodes[0].data as PipelineNodeData).waitsAtMostRealMinutes).toBe(10);
    expect(kinds()).not.toContain('wait-limit-on-both-clocks');
    act(() => result.current.setWait('WAIT', { waitsAtMostMinutes: 5 }));
    expect(kinds()).toContain('wait-limit-on-both-clocks');
  });
});

describe('usePipelineDrawing — a required input filled by a choice', () => {
  it('finds nothing wrong with a loaded node that chose a Thing for it, until the choice is taken off', () => {
    const { result } = renderHook(() => usePipelineDrawing({ model: liveAndDraft(), connections: [], setError: vi.fn() }));
    vi.mocked(loadPipeline).mockReturnValueOnce({
      name: 'Climate', edges: [],
      nodes: [{
        id: 'MEASURE', label: 'Measure', connectionId: '', x: 0, y: 0, chosen: { 'measure.in.method': 'S2' },
        ports: [{ portId: 'measure.in.method', portName: 'method', direction: 'in', type: '', required: true }],
      }],
    });
    act(() => { result.current.load('L'); });

    expect(result.current.validationIssues).toEqual([]);
    act(() => result.current.setChosen('MEASURE', {}));
    expect(result.current.validationIssues.map((issue) => issue.kind)).toEqual(['unbound-required-input']);
  });
});

describe('usePipelineDrawing — a refused change', () => {
  beforeEach(async () => {
    vi.clearAllMocks();
    await i18n.changeLanguage('en');
  });
  const refused = (status: number) =>
    new ApiError(status, JSON.stringify({ error: "Only an admin makes a Thing a 'PipelineRelate', because Phloem writes along the predicate it stands for." }));

  it('keeps the drawing on the canvas, unsaved, when the platform refuses to save a saved pipeline', async () => {
    vi.mocked(savePipeline).mockRejectedValue(refused(403));
    const { result, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });
    act(() => result.current.placeOutput(STOP));
    const drawn = result.current.nodes.map((node) => node.id);

    await act(async () => { await result.current.save(); });

    expect(result.current.nodes.map((node) => node.id)).toEqual(drawn);
    expect(result.current.savedId).toBeNull();
  });

  it('says in the page language that a save was refused', async () => {
    vi.mocked(savePipeline).mockRejectedValue(refused(403));
    await i18n.changeLanguage('de');
    const { result, setError, id } = drawing();
    act(() => { result.current.load(id.readingsArrive); });

    await act(async () => { await result.current.save(); });

    expect(setError).toHaveBeenLastCalledWith(
      'Sie dürfen einen Teil dieser Änderung nicht vornehmen, deshalb wurde sie abgelehnt. Ihre Zeichnung bleibt auf der Arbeitsfläche.');
  });

  it('says in the page language that a publish was refused, giving the platform’s reason', async () => {
    vi.mocked(savePipeline).mockRejectedValue(new ApiError(409, JSON.stringify({ error: 'The live pipeline changed.' })));
    await i18n.changeLanguage('de');
    const setError = vi.fn();
    const { result } = renderHook(() => usePipelineDrawing({ model: liveAndDraft(), connections: [], setError }));
    act(() => { result.current.load('D'); });

    await act(async () => { await result.current.publish(); });

    expect(setError).toHaveBeenLastCalledWith('Die Änderung wurde abgelehnt: The live pipeline changed.');
  });

  it('says in the page language that a discard was refused', async () => {
    vi.mocked(retractPipeline).mockRejectedValueOnce(refused(403));
    await i18n.changeLanguage('de');
    const setError = vi.fn();
    const { result } = renderHook(() => usePipelineDrawing({ model: liveAndDraft(), connections: [], setError }));
    act(() => { result.current.load('D'); });

    await act(async () => { await result.current.discardDraft(); });

    expect(setError).toHaveBeenLastCalledWith(
      'Sie dürfen einen Teil dieser Änderung nicht vornehmen, deshalb wurde sie abgelehnt. Ihre Zeichnung bleibt auf der Arbeitsfläche.');
  });
});
