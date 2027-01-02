import { describe, it, expect } from 'vitest';
import { draftCopy, onToTheLivePipeline, rosterOf } from './drafts';
import { liveAndDraft } from './drafts.test.fixture';
import { outputRail } from './catalysts';
import type { PipelineModel } from './model';
import type { EditorEdge, EditorNode } from './serialize';

const sequence = () => {
  let n = 0;
  return () => `new-${++n}`;
};

const start: EditorNode = {
  id: 'S', label: 'A reading arrives', connectionId: '', x: 0, y: 0, kind: 'input',
  ports: [{ portId: 'S.seed', portName: 'seed', direction: 'out', type: 'any', required: false }],
};
const check: EditorNode = {
  id: 'N', label: 'Check the reading', connectionId: 'conn', x: 200, y: 0,
  ports: [
    { portId: 'svc.in', portName: 'in', direction: 'in', type: 'any', required: false },
    { portId: 'svc.out', portName: 'out', direction: 'out', type: 'any', required: false },
  ],
  choices: [{ id: 'N.high', name: 'high', when: 'value > 3', comparesWith: [] }],
};
const stop: EditorNode = {
  id: 'placed', label: 'Stop', connectionId: '', x: 400, y: 0, kind: 'stop',
  ports: [{ portId: 'stop-kind.in', portName: 'runs', direction: 'in', type: 'any', required: false }],
};
const wires: EditorEdge[] = [
  { id: 'w1', source: 'S', sourceHandle: 'S.seed', target: 'N', targetHandle: 'svc.in' },
  { id: 'w2', source: 'N', sourceHandle: 'svc.out', target: 'placed', targetHandle: 'stop-kind.in', takenOn: ['N.high'] },
];

describe('draftCopy', () => {
  const liveNodeOf = (canvasId: string) => (canvasId === 'placed' ? undefined : canvasId);

  it('gives every node, every port a node declares itself and every choice a new identifier, each node revising the live node it copies', () => {
    const copy = draftCopy({ nodes: [start, check, stop], edges: wires }, liveNodeOf, sequence());

    expect(copy.nodes.map((n) => [n.id, n.revises])).toEqual([['new-1', 'S'], ['new-3', 'N'], ['new-5', undefined]]);
    expect(copy.nodes[0].ports.map((p) => p.portId)).toEqual(['new-2']);
    expect(copy.nodes[1].choices!.map((choice) => [choice.id, choice.name])).toEqual([['new-4', 'high']]);
  });

  it('asks for each new identifier by the one it replaces, so a copy made again can be given the same ones', () => {
    const askedFor: string[] = [];
    draftCopy({ nodes: [start, check, stop], edges: wires }, liveNodeOf, (copiedFrom) => { askedFor.push(copiedFrom); return `${copiedFrom}'`; });

    expect(askedFor).toEqual(['S', 'S.seed', 'N', 'N.high', 'placed']);
  });

  it('keeps the ports a service node takes from its connection and a stop node from its kind', () => {
    const copy = draftCopy({ nodes: [start, check, stop], edges: wires }, liveNodeOf, sequence());

    expect(copy.nodes[1].ports.map((p) => p.portId)).toEqual(['svc.in', 'svc.out']);
    expect(copy.nodes[2].ports.map((p) => p.portId)).toEqual(['stop-kind.in']);
  });

  it('rewrites each wire onto the copied nodes, ports and choices', () => {
    const copy = draftCopy({ nodes: [start, check, stop], edges: wires }, liveNodeOf, sequence());

    expect(copy.edges.map((e) => [e.source, e.sourceHandle, e.target, e.targetHandle, e.takenOn])).toEqual([
      ['new-1', 'new-2', 'new-3', 'svc.in', undefined],
      ['new-3', 'svc.out', 'new-5', 'stop-kind.in', ['new-4']],
    ]);
  });

  it('leaves the drawing it copied unchanged', () => {
    draftCopy({ nodes: [start, check, stop], edges: wires }, liveNodeOf, sequence());

    expect(start.id).toBe('S');
    expect(start.ports[0].portId).toBe('S.seed');
    expect(wires[1].takenOn).toEqual(['N.high']);
  });
});

describe('onToTheLivePipeline', () => {
  const draftStart: EditorNode = {
    id: 'c1', label: 'A reading arrives', connectionId: '', x: 0, y: 0, kind: 'input', revises: 'S',
    ports: [
      { portId: 'D.S.seed', portName: 'seed', direction: 'out', type: 'any', required: false },
      { portId: 'D.S.extra', portName: 'extra', direction: 'out', type: 'any', required: false },
    ],
  };
  const draftCheck: EditorNode = {
    ...check, id: 'c2', revises: 'N',
    choices: [
      { id: 'D.N.high', name: 'high', when: 'value > 4', comparesWith: [] },
      { id: 'D.N.low', name: 'low', when: 'value < 1', comparesWith: [] },
    ],
  };
  const added: EditorNode = { ...stop, id: 'c3' };
  const draftWires: EditorEdge[] = [
    { id: 'w1', source: 'c1', sourceHandle: 'D.S.seed', target: 'c2', targetHandle: 'svc.in' },
    { id: 'w2', source: 'c2', sourceHandle: 'svc.out', target: 'c3', targetHandle: 'stop-kind.in', takenOn: ['D.N.low'] },
  ];

  it('puts each node that revises a live node onto it, matching ports by name and direction and choices by name', () => {
    const drawing = onToTheLivePipeline({ nodes: [draftStart, draftCheck, added], edges: draftWires }, liveAndDraft(), sequence());

    expect(drawing.nodes[0].id).toBe('S');
    expect(drawing.nodes[0].ports.map((p) => p.portId)).toEqual(['S.seed', 'new-1']);
    expect(drawing.nodes[1].id).toBe('N');
    expect(drawing.nodes[1].choices!.map((choice) => [choice.id, choice.when])).toEqual([['N.high', 'value > 4'], ['new-2', 'value < 1']]);
  });

  it('adds a node the draft placed as a new one, and the nodes it hands on revise nothing', () => {
    const drawing = onToTheLivePipeline({ nodes: [draftStart, draftCheck, added], edges: draftWires }, liveAndDraft(), sequence());

    expect(drawing.nodes[2].id).toBe('new-3');
    expect(drawing.nodes.map((n) => n.revises)).toEqual([undefined, undefined, undefined]);
  });

  it('rewrites each wire onto the live nodes, ports and choices', () => {
    const drawing = onToTheLivePipeline({ nodes: [draftStart, draftCheck, added], edges: draftWires }, liveAndDraft(), sequence());

    expect(drawing.edges.map((e) => [e.source, e.sourceHandle, e.target, e.targetHandle, e.takenOn])).toEqual([
      ['S', 'S.seed', 'N', 'svc.in', undefined],
      ['N', 'svc.out', 'new-3', 'stop-kind.in', ['new-2']],
    ]);
  });

  it('adds a node as new when the live node it revises has gone', () => {
    const drawing = onToTheLivePipeline({ nodes: [draftStart], edges: [] }, liveAndDraft({ liveRetracted: true }), sequence());

    expect(drawing.nodes[0].id).toBe('new-1');
  });
});

describe('rosterOf', () => {
  it('lists a live pipeline once, marked when it has a draft, and marks a pipeline never published', () => {
    expect(rosterOf(liveAndDraft())).toEqual([
      { id: 'P', name: 'Digest', nodeCount: 0, draft: false },
      { id: 'L', name: 'Readings arrive', nodeCount: 2, draft: true },
      { id: 'Q', name: 'Refill', nodeCount: 0, draft: true },
    ]);
  });

  it('counts a pipeline\'s nodes along the predicate that holds a box, never along a predicate named has that no role binds', () => {
    const digest = rosterOf(liveAndDraft({ digestHoldsAStepAlongHas: true })).find((row) => row.id === 'P');
    expect(digest?.nodeCount).toBe(0);
  });

  it('lists a draft whose live pipeline has gone as a pipeline never published', () => {
    expect(rosterOf(liveAndDraft({ liveRetracted: true })).map((row) => [row.id, row.draft]))
      .toEqual([['P', false], ['D', true], ['Q', true]]);
  });
});

describe('PipelineModel — drafts', () => {
  it('reads a pipeline as published only where it states so', () => {
    const model = liveAndDraft();

    expect(['L', 'P', 'D', 'Q', 'missing'].map((id) => model.isPublished(id))).toEqual([true, true, false, false, false]);
  });

  it('finds the draft of a live pipeline, the live pipeline of a draft, and the live node a draft node copies', () => {
    const model = liveAndDraft();

    expect(model.draftOf('L')).toBe('D');
    expect(model.draftOf('P')).toBeUndefined();
    expect(model.liveOf('D')).toBe('L');
    expect(model.liveOf('Q')).toBeUndefined();
    expect(model.revisedNode('D.S')).toBe('S');
  });

  it('reads a draft whose live pipeline has gone as a draft of nothing', () => {
    expect(liveAndDraft({ liveRetracted: true }).liveOf('D')).toBeUndefined();
  });

  it('reads nothing as a draft where the model binds no revises role', () => {
    const model = liveAndDraft({ bindsRevises: false });

    expect(model.draftOf('L')).toBeUndefined();
    expect(model.liveOf('D')).toBeUndefined();
  });

  it('marks a run the orchestrator wrote as a rehearsal', () => {
    const model = liveAndDraft();

    expect(model.runsOf('D')).toMatchObject([{ runId: 'rehearsal-run', rehearsal: true }]);
    expect(model.runsOf('L')[0].rehearsal).toBeFalsy();
  });

  it('says whether a pipeline a follow-on node stands for is published, so publishing it clears the finding', () => {
    const model = liveAndDraft();

    expect(['L', 'P', 'Q'].map((id) => model.endInformation(id).published)).toEqual([true, true, false]);
  });
});

describe('the follow-on options — drafts', () => {
  const offered = (model: PipelineModel, opened: string | null) =>
    outputRail(model, opened, 'en').filter((row) => row.kind === 'pipeline').map((row) => row.id);

  it('offers a live pipeline and a pipeline never published, and not the draft of a live pipeline, which Publish retracts', () => {
    expect(offered(liveAndDraft(), null)).toEqual(['P', 'L', 'Q']);
  });

  it('offers a draft whose live pipeline has gone, which is read as never published', () => {
    expect(offered(liveAndDraft({ liveRetracted: true }), null)).toEqual(['P', 'D', 'Q']);
  });

  it('does not offer an open draft the live pipeline it revises, which Publish would make start itself', () => {
    expect(offered(liveAndDraft(), 'D')).toEqual(['P', 'Q']);
  });
});
