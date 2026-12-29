import { describe, it, expect, vi } from 'vitest';
import { act, renderHook } from '@testing-library/react';
import type { Node } from '@xyflow/react';

vi.mock('../api/pipelineApi', () => ({ pipelineApi: { spawnAsync: vi.fn(), cancel: vi.fn() } }));
vi.mock('../pipeline/stop', () => ({ requestStop: vi.fn() }));

import { PipelineModel, ROLE } from '../pipeline/model';
import { catalystFixture } from '../pipeline/catalysts.test.fixture';
import { liveAndDraft } from '../pipeline/drafts.test.fixture';
import { pipelineApi } from '../api/pipelineApi';
import { requestStop } from '../pipeline/stop';
import { usePipelineRun } from './usePipelineRun';

const node = (id: string, label: string): Node => ({ id, position: { x: 0, y: 0 }, data: { label, ports: [] } });

describe('usePipelineRun', () => {
  it('runs nothing before the pipeline is saved, and cancels nothing before a run is chosen', async () => {
    const { model } = catalystFixture();
    const { result } = renderHook(() => usePipelineRun({
      model, savedId: null, nodes: [], setNodes: vi.fn(), thingIdByCanvasId: {}, setError: vi.fn(),
    }));

    await act(() => result.current.onRun());
    await act(() => result.current.onCancel());

    expect(vi.mocked(pipelineApi.spawnAsync)).not.toHaveBeenCalled();
    expect(vi.mocked(requestStop)).not.toHaveBeenCalled();
  });

  function paintedFromARunHeldUpAtTheEnd(attemptsAtTheEnd = 0) {
    const { things, relationships, id } = catalystFixture();
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    things.push(
      { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
      { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
      { Id: 'held-up', Name: 'run 3', Properties: { status: 'waiting', startedUtc: '2026-10-15T09:00:00Z' } },
      { Id: 'held-up-at-the-end', Name: 'The office is told run', Properties: { status: 'waiting' } },
      { Id: 'attempt-kind', Name: 'Try', IsArchetype: true, Properties: {} },
      { Id: ROLE.Attempt, Name: 'attempt role', Properties: {} },
    );
    relate(ROLE.PipelineRun, id.binds, 'run-kind');
    relate(ROLE.Attempt, id.binds, 'attempt-kind');
    relate('held-up', id.is, 'run-kind');
    relate('held-up', id.runs, id.digest);
    relate('held-up', id.logsStep, 'held-up-at-the-end');
    relate('held-up-at-the-end', id.runsBox, id.digestEnd);
    for (let number = 1; number <= attemptsAtTheEnd; number++) {
      things.push({ Id: `attempt-${number}`, Name: `Attempt ${number}`, Properties: { number: String(number), status: 'failed' } });
      relate(`attempt-${number}`, id.is, 'attempt-kind');
      relate('held-up-at-the-end', id.logsTry, `attempt-${number}`);
    }
    const model = new PipelineModel(things, relationships);
    const nodes = [node(id.digestEnd, 'The office is told'), node('untouched', 'A node the run never reached')];
    const setNodes = vi.fn();
    const { result } = renderHook(() => usePipelineRun({
      model, savedId: id.digest, nodes, setNodes, thingIdByCanvasId: {}, setError: vi.fn(),
    }));

    act(() => result.current.onSelectRun('held-up'));
    const paint = setNodes.mock.calls.at(-1)![0] as (current: Node[]) => Node[];
    return { nodes, painted: paint(nodes) };
  }

  it('paints the status the run holds for a node, and leaves a node the run holds nothing for as it was', () => {
    const { nodes, painted } = paintedFromARunHeldUpAtTheEnd();

    expect(painted[0].data.status).toBe('waiting');
    expect(painted[1]).toBe(nodes[1]);
  });

  it('paints how many attempts the run has made at a node', () => {
    const { painted } = paintedFromARunHeldUpAtTheEnd(2);

    expect(painted[0].data.attemptsMade).toBe(2);
  });
});

describe('usePipelineRun on a draft', () => {
  const onTheDraft = (setNodes = vi.fn()) => renderHook(() => usePipelineRun({
    model: liveAndDraft(), savedId: 'D', livePipelineId: 'L', nodes: [node('c1', 'A reading arrives')], setNodes,
    thingIdByCanvasId: { c1: 'D.S' }, setError: vi.fn(),
  }));

  it('tries the pipeline as a rehearsal, and runs it for real only from Run', async () => {
    vi.mocked(pipelineApi.spawnAsync).mockResolvedValue({ runId: 'started' } as never);
    const { result } = onTheDraft();

    await act(() => result.current.onTry());
    expect(vi.mocked(pipelineApi.spawnAsync)).toHaveBeenLastCalledWith('D', {}, true);

    await act(() => result.current.onRun());
    expect(vi.mocked(pipelineApi.spawnAsync)).toHaveBeenLastCalledWith('D', {});
  });

  it('lists the draft’s rehearsals and the live pipeline’s runs, newest first, each live run labelled', () => {
    const { result } = onTheDraft();

    expect(result.current.runs.map((run) => [run.runId, run.rehearsal ?? false, run.live ?? false])).toEqual([
      ['rehearsal-run', true, false],
      ['live-run', false, true],
    ]);
  });

  it('paints a live run on the draft’s nodes through the live node each revises, and a rehearsal directly', () => {
    const setNodes = vi.fn();
    const { result } = onTheDraft(setNodes);
    const nodes = [node('c1', 'A reading arrives')];

    act(() => result.current.onSelectRun('live-run'));
    expect((setNodes.mock.calls.at(-1)![0] as (current: Node[]) => Node[])(nodes)[0].data.status).toBe('succeeded');

    act(() => result.current.onSelectRun('rehearsal-run'));
    expect((setNodes.mock.calls.at(-1)![0] as (current: Node[]) => Node[])(nodes)[0].data.status).toBe('rehearsed');
  });
});
