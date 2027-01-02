import { describe, it, expect, vi, beforeEach } from 'vitest';

vi.mock('../api/modelApi', () => ({ modelApi: { applyFragment: vi.fn().mockResolvedValue({}) } }));
vi.mock('../api/thingApi', () => ({ thingApi: { remove: vi.fn().mockResolvedValue({}) } }));

import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { PipelineModel, ROLE } from './model';
import { playing, withRoles } from './roles.test.fixture';
import { savePipeline, loadPipeline, publishPipeline, retractPipeline, type EditorNode } from './serialize';
import { draftCopy, onToTheLivePipeline } from './drafts';
import { serviceChange } from './serviceChange';
import { UnfinishedSave } from './unfinishedSave';
import { liveAndDraft } from './drafts.test.fixture';
import { modelApi } from '../api/modelApi';
import { thingApi } from '../api/thingApi';

const applyFragment = vi.mocked(modelApi.applyFragment);
const thingRemove = vi.mocked(thingApi.remove);

// The starting graph every fixture below builds on: `is`, and each archetype and predicate named as some model
// chose and bound to the role it plays. A fixture that resolves at all therefore proves nothing
// here is found by name. `T` and `R` add Things and relationships to it.
function graphWithVocabulary() {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  let n = 0;
  const T = (id: string, name: string, props: Record<string, unknown> = {}) => {
    things.push({ Id: id, Name: name, Properties: props });
  };
  const R = (s: string, p: string, t: string, props: Record<string, unknown> = {}) =>
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: props });

  T('is', 'is'); T('carries', 'carries', playing(ROLE.WirePredicate));
  T('contains-box', 'containsBox', playing(ROLE.HoldsBox));
  T('contains-port', 'containsPort', playing(ROLE.HoldsPort));
  T('dials-through', 'dialsThrough', playing(ROLE.CallsThrough));
  T('served-by', 'servedBy', playing(ROLE.RunsOn));
  T('contains-wire', 'containsWire', playing(ROLE.HoldsWire));
  T('contains-path', 'containsPath', playing(ROLE.HoldsPath));
  T('arch-pipeline', 'Workflow', playing(ROLE.Pipeline));
  T('arch-node', 'Step', playing(ROLE.PipelineNode));
  T('arch-connection', 'Endpoint', playing(ROLE.Connection));
  T('arch-service', 'Capability', playing(ROLE.Service));
  T('arch-port', 'Socket', playing(ROLE.Port));
  T('arch-wire', 'Link', playing(ROLE.PipelineWire));
  T('input-connector', 'takesFrom', playing(ROLE.InputConnector));
  T('output-connector', 'deliversTo', playing(ROLE.OutputConnector));
  // Boundary-node archetypes; each is-a pipeline node so the node collection picks its instances up.
  T('arch-input', 'Start', playing(ROLE.PipelineInput)); R('arch-input', 'is', 'arch-node');
  T('arch-output', 'Finish', playing(ROLE.PipelineOutput)); R('arch-output', 'is', 'arch-node');
  T('taken-on', 'firesOn', playing(ROLE.TakenOn));
  T('success', 'Worked', playing(ROLE.Success));
  T('fail', 'Broke', playing(ROLE.Fail));
  T('arch-choice', 'Branch', playing(ROLE.DecisionPath));
  T('offers', 'proposes', playing(ROLE.Choice));
  T('compares-with', 'weighs', playing(ROLE.ComparesWith));
  T('stands-for', 'speaksFor', playing(ROLE.StandsFor));
  T('arch-tell', 'Herald', playing(ROLE.PipelineTell)); R('arch-tell', 'is', 'arch-node');
  T('arch-follow-on', 'Relay', playing(ROLE.PipelineFollowOn)); R('arch-follow-on', 'is', 'arch-node');
  T('arch-stop', 'Halt', playing(ROLE.PipelineStop)); R('arch-stop', 'is', 'arch-node');

  const port = (id: string, portName: string, direction: 'in' | 'out', owner: string) => {
    T(id, portName, { portName, direction, type: 'any', required: 'false' });
    R(id, 'is', 'arch-port'); R(owner, 'contains-port', id);
  };
  const heldWire = (id: string, from: string, outPort: string, to: string, inPort: string, values: Record<string, unknown> = {}) => {
    T(id, `${outPort} to ${inPort}`, { fromPath: '', toPath: '', itemTransform: '', listTransform: '', ...values });
    R(id, 'is', 'arch-wire'); R(from, 'contains-wire', id); R(id, 'carries', to);
    R(id, 'input-connector', outPort); R(id, 'output-connector', inPort);
    R(id, 'taken-on', 'success');
  };

  return { T, R, port, heldWire, things, relationships };
}

// One connection whose service has an out port `out` and an in port `in`, and a saved pipeline P with nodes N1
// and N2 and a wire from N1.out to N2.in, which is enough to test an update in place.
function buildModel(): PipelineModel {
  const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();

  T('svc', 'svc'); R('svc', 'is', 'arch-service');
  port('svc.out', 'out', 'out', 'svc'); port('svc.in', 'in', 'in', 'svc');
  T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');

  T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
  T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
  T('N2', 'Node2'); R('N2', 'is', 'arch-node'); R('N2', 'dials-through', 'conn'); R('P', 'contains-box', 'N2');
  heldWire('W0', 'N1', 'svc.out', 'N2', 'svc.in');

  return new PipelineModel(...withRoles(things, relationships));
}

// The same pipeline wired twice between one pair, which relationships between the nodes could not carry, because
// the model refuses a second relationship on one subject, predicate and target.
function buildModelWithHeldWires(): PipelineModel {
  const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();

  T('svc', 'svc'); R('svc', 'is', 'arch-service');
  port('svc.out', 'out', 'out', 'svc'); port('svc.in', 'in', 'in', 'svc');
  port('svc.trace', 'trace', 'out', 'svc'); port('svc.context', 'context', 'in', 'svc');
  T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');

  T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
  T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
  T('N2', 'Node2'); R('N2', 'is', 'arch-node'); R('N2', 'dials-through', 'conn'); R('P', 'contains-box', 'N2');
  heldWire('W1', 'N1', 'svc.out', 'N2', 'svc.in');
  heldWire('W2', 'N1', 'svc.trace', 'N2', 'svc.context');

  return new PipelineModel(...withRoles(things, relationships));
}

const node = (id: string, label: string, connectionId = 'conn'): EditorNode =>
  ({ id, label, connectionId, x: 10, y: 20, ports: [] });

const wire = (outPortId: string, inPortId: string) =>
  ({ id: `e-${outPortId}`, source: 'N1', sourceHandle: outPortId, target: 'N2', targetHandle: inPortId });

interface Frag {
  Things: { Id: string; Name: string; Properties: Record<string, { typeInfo: string; value: unknown }> }[];
  Relationships: { Name: string; Subject: string; Predicate: string; Target: string }[];
  Retractions?: { Id: string }[];
}

const lastFragment = (): Frag => JSON.parse(applyFragment.mock.calls.at(-1)![0]);
const related = () => lastFragment().Relationships.map((r) => [r.Subject, r.Predicate, r.Target]);
const retracted = () => (lastFragment().Retractions ?? []).map((r) => r.Id);
const removedThings = () => thingRemove.mock.calls.map((call) => call[0]);

const wireValues = (wireId: string) => Object.fromEntries(
  Object.entries(lastFragment().Things.find((t) => t.Id === wireId)?.Properties ?? {}).map(([name, stated]) => [name, stated.value]));
const newWires = () => related().filter(([, predicate, target]) => predicate === 'is' && target === 'arch-wire').map(([id]) => ({
  id,
  heldBy: related().filter(([, predicate, target]) => predicate === 'contains-wire' && target === id).map(([holder]) => holder),
  reaches: Object.fromEntries(related().filter(([subject, predicate]) => subject === id && predicate !== 'is').map(([, predicate, target]) => [predicate, target])),
  values: wireValues(id),
}));

beforeEach(() => vi.clearAllMocks());

describe('savePipeline — create (no existing pipeline id)', () => {
  it('upserts a new pipeline via one fragment and deletes nothing', async () => {
    const model = buildModel();
    const saved = await savePipeline('Fresh', [node('n1', 'A')], [], model);

    expect(applyFragment).toHaveBeenCalledOnce();
    const frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.some((t: { Name: string }) => t.Name === 'Fresh')).toBe(true);
    expect(frag.Things.some((t: { Name: string }) => t.Name === 'A')).toBe(true);
    expect(thingRemove).not.toHaveBeenCalled();
    expect(saved.pipelineId).not.toBe('P');
    // …and `is` the archetype this model binds to the pipeline role, whatever that archetype is called.
    expect(frag.Relationships.some((r: { Subject: string; Name: string; Target: string }) =>
      r.Subject === saved.pipelineId && r.Name === 'is' && r.Target === 'arch-pipeline')).toBe(true);
  });

  it('saves a node calling a connection under the archetype bound as node, since it has no kind of its own', async () => {
    const model = buildModel();
    await savePipeline('Fresh', [node('n1', 'A')], [], model);

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const nodeThing = frag.Things.find((t) => t.Name === 'A')!;
    expect(frag.Relationships.filter((r) => r.Subject === nodeThing.Id && r.Name === 'is').map((r) => r.Target))
      .toEqual(['arch-node']);
  });

  it('saves a new pipeline unpublished, and leaves a saved pipeline’s published value as it stands', async () => {
    const model = buildModel();
    await savePipeline('Fresh', [node('n1', 'A')], [], model);
    await savePipeline('Kept', [node('n1', 'A')], [], model, 'P');

    const [fresh, kept] = applyFragment.mock.calls.map((call) => (JSON.parse(call[0]) as Frag).Things[0]);
    expect(fresh.Properties.published).toEqual({ typeInfo: 'vos.Boolean', value: false });
    expect(kept.Properties).not.toHaveProperty('published');
  });

  it('persists a node’s parameter bindings under the property spelled in full', async () => {
    const model = buildModel();
    await savePipeline('Fresh', [{ ...node('n1', 'A'), parameterBindings: { message: 'greeting' } }], [], model);

    const frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const a = frag.Things.find((t: { Name: string }) => t.Name === 'A');
    expect(a.Properties.parameterBindings.value).toBe('{"message":"greeting"}');
    expect(Object.keys(a.Properties)).toEqual(['x', 'y', 'parameterBindings']);
  });

  it('refuses a model that binds no archetype, saying so rather than writing a pipeline nothing can find', async () => {
    const model = new PipelineModel(
      [{ Id: 'is', Name: 'is', Properties: {} }],
      [],
    );
    await expect(savePipeline('Fresh', [node('n1', 'A')], [], model)).rejects.toThrow(/does not declare: .*pipeline.*node.*wire/);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

describe('savePipeline — each join along the predicate its role binds', () => {
  it('writes each join of a new pipeline along the predicate its role binds, named as that predicate is', async () => {
    const model = buildModel();
    const caller: EditorNode = { ...node('n1', 'A'), choices: [{ id: 'C9', name: 'Any', when: 'true', comparesWith: [] }] };
    const start: EditorNode = {
      id: 'n2', label: 'Start', connectionId: '', x: 0, y: 0, kind: 'input',
      ports: [{ portId: 'seed-port', portName: 'seed', direction: 'out', type: 'any', required: false }],
    };

    const saved = await savePipeline('Fresh', [caller, start], [], model);

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const joins = frag.Relationships.filter((r) => r.Name !== 'is').map((r) => [r.Subject, r.Name, r.Predicate, r.Target]);
    const [called, started] = [saved.nodeIdMap.n1, saved.nodeIdMap.n2];
    expect(joins).toEqual(expect.arrayContaining([
      [saved.pipelineId, 'containsBox', 'contains-box', called],
      [saved.pipelineId, 'containsBox', 'contains-box', started],
      [called, 'dialsThrough', 'dials-through', 'conn'],
      [called, 'containsPath', 'contains-path', 'C9'],
      [started, 'containsPort', 'contains-port', 'seed-port'],
    ]));
    expect(frag.Relationships.map((r) => r.Name)).not.toContain('has');
  });

  it('leaves a box joined to the pipeline along a predicate named has that no role binds out of a load, a save and a retraction', async () => {
    const { T, R, things, relationships } = graphWithVocabulary();
    T('has', 'has');
    T('svc', 'svc'); R('svc', 'is', 'arch-service');
    T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
    T('N3', 'Node3'); R('N3', 'is', 'arch-node'); R('N3', 'dials-through', 'conn'); R('P', 'has', 'N3');
    const model = new PipelineModel(...withRoles(things, relationships));

    const loaded = loadPipeline('P', model)!;
    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'P');
    await retractPipeline('P', model);

    expect(loaded.nodes.map((n) => n.id)).toEqual(['N1']);
    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['N1', 'P']);
  });

  it.each([
    ['contains-box', /holds-box role/],
    ['contains-port', /holds-port role/],
    ['dials-through', /calls-through role/],
    ['served-by', /runs-on role/],
    ['contains-wire', /holds-wire role/],
    ['contains-path', /holds-path role/],
  ])('refuses a save in a model that leaves the role %s plays unbound, naming that role, and writes nothing', async (missing, named) => {
    const { things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === missing), 1);

    await expect(savePipeline('First', [node('N1', 'A')], [], new PipelineModel(...withRoles(things, relationships))))
      .rejects.toThrow(named);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

describe('savePipeline — update in place (existing pipeline id)', () => {
  it('reuses the pipeline id and keeps an existing node’s Thing id (no duplicate)', async () => {
    const model = buildModel();
    // Keep only N1 (its canvas id is its Thing id), moved; drop N2.
    const saved = await savePipeline('MyPipeline', [{ ...node('N1', 'Node1'), x: 99 }], [], model, 'P');

    expect(saved.pipelineId).toBe('P');
    const frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const pipeline = frag.Things.find((t: { Id: string }) => t.Id === 'P');
    expect(pipeline).toBeDefined();
    const n1 = frag.Things.find((t: { Id: string }) => t.Id === 'N1');
    expect(n1).toBeDefined();
    expect(n1.Properties.x.value).toBe(99);
  });

  it('retracts a node removed from the canvas', async () => {
    const model = buildModel();
    await savePipeline('MyPipeline', [node('N1', 'Node1')], [], model, 'P');
    expect(thingRemove).toHaveBeenCalledWith('N2');
  });

  it('removes a wire that is gone by removing its Thing', async () => {
    const model = buildModel();
    await savePipeline('MyPipeline', [node('N1', 'Node1'), node('N2', 'Node2')], [], model, 'P');
    expect(removedThings()).toEqual(['W0']);
  });

  it('takes a removed box and its wires out of the pipeline in the one write, so a run that starts before they are removed reaches neither', async () => {
    const model = buildModel();
    await savePipeline('MyPipeline', [node('N1', 'Node1')], [], model, 'P');

    expect(applyFragment).toHaveBeenCalledOnce();
    expect(retracted().sort()).toEqual([
      ...model.relationshipsReaching('N2', ROLE.HoldsBox), ...model.relationshipsReaching('W0', ROLE.HoldsWire),
    ].sort());
    expect(retracted()).toHaveLength(2);
    expect(applyFragment.mock.invocationCallOrder[0]).toBeLessThan(thingRemove.mock.invocationCallOrder[0]);
    expect(removedThings().sort()).toEqual(['N2', 'W0']);
  });

  it('creates a new wire as a Thing related to the out port it takes from and the in port it delivers to', async () => {
    const model = buildModel();
    const edges = [{ id: 'e1', source: 'N2', sourceHandle: 'svc.out', target: 'N1', targetHandle: 'svc.in' }];
    await savePipeline('MyPipeline', [node('N1', 'Node1'), node('N2', 'Node2')], edges, model, 'P');
    const [drawn] = newWires();
    expect(drawn.heldBy).toEqual(['N2']);
    expect(drawn.reaches).toEqual({ carries: 'N1', 'input-connector': 'svc.out', 'output-connector': 'svc.in', 'taken-on': 'success' });
    expect(drawn.values).not.toHaveProperty('fromPort');
    expect(lastFragment().Things.find((t) => t.Id === drawn.id)!.Name).toBe('out to in');
  });
});

describe('savePipeline — boundary nodes', () => {
  it('persists an Input node under the archetype bound as input alone, with its declared output port and no connection', async () => {
    const model = buildModel();
    const inputNode: EditorNode = {
      id: 'nin', label: 'Input', connectionId: '', x: 0, y: 0, kind: 'input',
      ports: [{ portId: 'seed-port', portName: 'seed', direction: 'out', type: 'any', required: false }],
    };

    await savePipeline('B', [inputNode], [], model);

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const nodeThing = frag.Things.find((t) => t.Name === 'Input')!;
    const isTargets = frag.Relationships.filter((r) => r.Subject === nodeThing.Id && r.Name === 'is').map((r) => r.Target);
    expect(isTargets).toEqual(['arch-input']);

    const portThing = frag.Things.find((t) => t.Name === 'seed')!;
    expect(portThing.Id).toBe('seed-port');
    expect(frag.Relationships.some((r) => r.Subject === portThing.Id && r.Name === 'is' && r.Target === 'arch-port')).toBe(true);
    expect(frag.Relationships.some((r) => r.Subject === nodeThing.Id && r.Predicate === 'contains-port' && r.Target === portThing.Id)).toBe(true);
    expect(frag.Relationships.some((r) => r.Subject === nodeThing.Id && r.Target === 'conn')).toBe(false);
  });

  it('renames a boundary node’s port in place, so the wire related to it stays', async () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    T('BP', 'Boundary'); R('BP', 'is', 'arch-pipeline');
    T('IN', 'Start'); R('IN', 'is', 'arch-input'); R('BP', 'contains-box', 'IN');
    T('OUT', 'Finish'); R('OUT', 'is', 'arch-output'); R('BP', 'contains-box', 'OUT');
    port('IN.subject', 'subject', 'out', 'IN'); port('OUT.result', 'result', 'in', 'OUT');
    heldWire('W', 'IN', 'IN.subject', 'OUT', 'OUT.result');
    const model = new PipelineModel(...withRoles(things, relationships));
    const loaded = loadPipeline('BP', model)!;
    const renamed = loaded.nodes.map((n) => (n.id === 'IN' ? { ...n, ports: n.ports.map((p) => ({ ...p, portName: 'topic' })) } : n));

    await savePipeline(loaded.name, renamed, loaded.edges, model, 'BP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'IN.subject')!.Properties.portName).toEqual({ typeInfo: 'vos.String', value: 'topic' });
    expect(thingRemove).not.toHaveBeenCalled();
    expect(newWires()).toEqual([]);
  });

  it('retracts a port removed from a boundary node and keeps the one still declared', async () => {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('BP', 'Boundary'); R('BP', 'is', 'arch-pipeline');
    T('IN', 'Start'); R('IN', 'is', 'arch-input'); R('BP', 'contains-box', 'IN');
    port('IN.subject', 'subject', 'out', 'IN'); port('IN.topic', 'topic', 'out', 'IN');
    const model = new PipelineModel(...withRoles(things, relationships));
    const loaded = loadPipeline('BP', model)!;
    const trimmed = loaded.nodes.map((n) => ({ ...n, ports: n.ports.filter((p) => p.portId !== 'IN.topic') }));

    await savePipeline(loaded.name, trimmed, [], model, 'BP');

    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['IN.topic']);
  });

  it('saves a node placed on the page into the same Thing on a second save, keeping its port', async () => {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('BP', 'Boundary'); R('BP', 'is', 'arch-pipeline');
    T('first-save', 'Start'); R('first-save', 'is', 'arch-input'); R('BP', 'contains-box', 'first-save');
    port('seed-port', 'seed', 'out', 'first-save');
    const model = new PipelineModel(...withRoles(things, relationships));
    const placed: EditorNode = {
      id: 'n1', label: 'Start', connectionId: '', x: 0, y: 0, kind: 'input',
      ports: [{ portId: 'seed-port', portName: 'seed', direction: 'out', type: 'any', required: false }],
    };

    const saved = await savePipeline('Boundary', [placed], [], model, 'BP', { thingIdByCanvasId: { n1: 'first-save' } });

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.filter((t) => t.Name === 'Start').map((t) => t.Id)).toEqual(['first-save']);
    expect(saved.nodeIdMap).toEqual({ n1: 'first-save' });
    expect(thingRemove).not.toHaveBeenCalled();
  });
});

// Drawn as land intake draws "Wait until the site is discovered": the box's ports are its kind's, and it names its
// state along the completion-range predicate and its in port along the awaits-through predicate.
function buildModelWithAWaitBox(limits: Record<string, number> = {}): PipelineModel {
  const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
  T('arch-wait', 'Pause', playing(ROLE.PipelineWait)); R('arch-wait', 'is', 'arch-node');
  port('wait.thing.in', 'thing', 'in', 'arch-wait');
  port('wait.thing.out', 'thing', 'out', 'arch-wait');
  port('wait.reached', 'reached', 'out', 'arch-wait');
  T('proven-by', 'settledBy', playing('8855f3e8-6717-542a-9d49-2d91880d2751'));
  T('awaits-through', 'heldAt', playing('4dd13e97-1305-566e-a922-7333e514aa64'));
  T('reached-along', 'handsOnAlong', playing(ROLE.ReachedAlong));
  T('discovered', 'SiteDiscovered');
  T('reviewed', 'SiteReviewed');
  T('decided-by', 'decidedBy');

  T('SP', 'A submission'); R('SP', 'is', 'arch-pipeline');
  T('IN', 'A submission arrives'); R('IN', 'is', 'arch-input'); R('SP', 'contains-box', 'IN');
  port('IN.subject', 'subject', 'out', 'IN');
  T('WAIT', 'Wait until the site is discovered', limits);
  R('WAIT', 'is', 'arch-wait'); R('SP', 'contains-box', 'WAIT');
  R('WAIT', 'proven-by', 'discovered'); R('WAIT', 'awaits-through', 'wait.thing.in');
  T('OUT', 'Discovered'); R('OUT', 'is', 'arch-output'); R('SP', 'contains-box', 'OUT');
  port('OUT.site', 'site', 'in', 'OUT');
  heldWire('INTO-WAIT', 'IN', 'IN.subject', 'WAIT', 'wait.thing.in');
  heldWire('OUT-OF-WAIT', 'WAIT', 'wait.thing.out', 'OUT', 'OUT.site');
  return new PipelineModel(...withRoles(things, relationships));
}

describe('a box the orchestrator runs itself, opened and saved unchanged', () => {
  it('keeps a wait box, its ports, what it waits for and both its wires', async () => {
    const model = buildModelWithAWaitBox();
    const loaded = loadPipeline('SP', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'SP');

    expect(removedThings()).toEqual([]);
    expect(retracted()).toEqual([]);
    expect(newWires()).toEqual([]);
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Relationships.filter((r) => r.Subject === 'WAIT' && r.Predicate === 'contains-port')).toEqual([]);
    expect(loaded.nodes.find((n) => n.id === 'WAIT')!.ports.map((p) => p.portId))
      .toEqual(['wait.thing.in', 'wait.thing.out', 'wait.reached']);
  });

  it('saves a new wait box with the state it waits for, the in port it waits through and the predicate it follows', async () => {
    const model = buildModelWithAWaitBox();
    const placed: EditorNode = {
      id: 'placed', label: 'Wait for a review', connectionId: '', x: 0, y: 0, kind: 'wait',
      ports: model.resolvePorts('arch-wait'), waitsFor: 'reviewed', follows: 'decided-by',
    };

    const saved = await savePipeline('A review', [placed], [], model);

    const wait = saved.nodeIdMap.placed;
    expect(related()).toEqual(expect.arrayContaining([
      [wait, 'proven-by', 'reviewed'], [wait, 'awaits-through', 'wait.thing.in'], [wait, 'reached-along', 'decided-by'],
    ]));
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.map((t) => t.Id)).not.toContain('wait.thing.in');
  });

  it('keeps the most minutes a loaded wait box waits through a load and a save', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostMinutes: 90 });
    const loaded = loadPipeline('SP', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'SP');

    expect(loaded.nodes.find((n) => n.id === 'WAIT')!.waitsAtMostMinutes).toBe(90);
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'WAIT')!.Properties.waitsAtMostMinutes).toEqual({ typeInfo: 'vos.Integer', value: 90 });
  });

  it('writes the limit of a loaded wait box empty once the field is cleared, so the box waits with no limit', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostMinutes: 90 });
    const loaded = loadPipeline('SP', model)!;
    const cleared = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsAtMostMinutes: undefined } : n));

    await savePipeline(loaded.name, cleared, loaded.edges, model, 'SP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'WAIT')!.Properties.waitsAtMostMinutes).toEqual({ typeInfo: 'vos.Integer', value: null });
  });

  it('writes no limit for a wait box that carries none of its own', async () => {
    const model = buildModelWithAWaitBox();
    const loaded = loadPipeline('SP', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'SP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'WAIT')!.Properties).not.toHaveProperty('waitsAtMostMinutes');
  });

  it('reads the real minutes a loaded wait box waits, and writes them as the page holds them', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostRealMinutes: 10 });
    const loaded = loadPipeline('SP', model)!;
    const changed = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsAtMostRealMinutes: 15 } : n));

    await savePipeline(loaded.name, changed, loaded.edges, model, 'SP');

    expect(loaded.nodes.find((n) => n.id === 'WAIT')!.waitsAtMostRealMinutes).toBe(10);
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const written = frag.Things.find((t) => t.Id === 'WAIT')!.Properties;
    expect(written.waitsAtMostRealMinutes).toEqual({ typeInfo: 'vos.Integer', value: 15 });
    expect(written).not.toHaveProperty('waitsAtMostMinutes');
  });

  it('writes the real minutes of a loaded wait box empty when the box moves to model minutes, so it holds one clock', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostRealMinutes: 10 });
    const loaded = loadPipeline('SP', model)!;
    const moved = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsAtMostMinutes: 10, waitsAtMostRealMinutes: undefined } : n));

    await savePipeline(loaded.name, moved, loaded.edges, model, 'SP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const written = frag.Things.find((t) => t.Id === 'WAIT')!.Properties;
    expect(written.waitsAtMostRealMinutes).toEqual({ typeInfo: 'vos.Integer', value: null });
    expect(written.waitsAtMostMinutes).toEqual({ typeInfo: 'vos.Integer', value: 10 });
  });

  it('writes the model minutes of a loaded wait box empty when the box moves to real minutes', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostMinutes: 90 });
    const loaded = loadPipeline('SP', model)!;
    const moved = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsAtMostMinutes: undefined, waitsAtMostRealMinutes: 90 } : n));

    await savePipeline(loaded.name, moved, loaded.edges, model, 'SP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const written = frag.Things.find((t) => t.Id === 'WAIT')!.Properties;
    expect(written.waitsAtMostMinutes).toEqual({ typeInfo: 'vos.Integer', value: null });
    expect(written.waitsAtMostRealMinutes).toEqual({ typeInfo: 'vos.Integer', value: 90 });
  });

  it('writes the real minutes of a loaded wait box empty once the field is cleared, so the box waits with no limit', async () => {
    const model = buildModelWithAWaitBox({ waitsAtMostRealMinutes: 10 });
    const loaded = loadPipeline('SP', model)!;
    const cleared = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsAtMostRealMinutes: undefined } : n));

    await savePipeline(loaded.name, cleared, loaded.edges, model, 'SP');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const written = frag.Things.find((t) => t.Id === 'WAIT')!.Properties;
    expect(written.waitsAtMostRealMinutes).toEqual({ typeInfo: 'vos.Integer', value: null });
    expect(written).not.toHaveProperty('waitsAtMostMinutes');
  });

  it('saves the most minutes a new wait box waits as a whole number', async () => {
    const model = buildModelWithAWaitBox();
    const placed: EditorNode = {
      id: 'placed', label: 'Wait for a review', connectionId: '', x: 0, y: 0, kind: 'wait',
      ports: model.resolvePorts('arch-wait'), waitsFor: 'reviewed', waitsAtMostMinutes: 45,
    };

    await savePipeline('A review', [placed], [], model);

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Name === 'Wait for a review')!.Properties.waitsAtMostMinutes)
      .toEqual({ typeInfo: 'vos.Integer', value: 45 });
  });

  it('moves a loaded wait box to another state by replacing its one state relationship', async () => {
    const model = buildModelWithAWaitBox();
    const loaded = loadPipeline('SP', model)!;
    const waitingFor = model.waitOf('WAIT').state!.relationshipId;
    const moved = loaded.nodes.map((n) => (n.id === 'WAIT' ? { ...n, waitsFor: 'reviewed' } : n));

    await savePipeline(loaded.name, moved, loaded.edges, model, 'SP');

    expect(loaded.nodes.find((n) => n.id === 'WAIT')!.waitsFor).toBe('discovered');
    expect(retracted()).toEqual([waitingFor]);
    expect(related().filter(([subject, predicate]) => subject === 'WAIT' && predicate !== 'is')).toEqual([['WAIT', 'proven-by', 'reviewed']]);
  });

  it('refuses to save a wait box that follows a predicate in a model binding no role to save that with', async () => {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('arch-wait', 'Pause', playing(ROLE.PipelineWait)); R('arch-wait', 'is', 'arch-node');
    port('wait.thing.in', 'thing', 'in', 'arch-wait');
    T('proven-by', 'settledBy', playing(ROLE.CompletionRange));
    T('awaits-through', 'heldAt', playing(ROLE.AwaitsThrough));
    const model = new PipelineModel(...withRoles(things, relationships));
    const placed: EditorNode = {
      id: 'placed', label: 'Wait', connectionId: '', x: 0, y: 0, kind: 'wait', ports: model.resolvePorts('arch-wait'),
      waitsFor: 'some state', follows: 'some predicate',
    };

    await expect(savePipeline('A review', [placed], [], model)).rejects.toThrow(/wait box/);
    expect(applyFragment).not.toHaveBeenCalled();
  });

  it('keeps a relate box, its ports and what it stands for, even a connection the orchestrator would now refuse', async () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    T('arch-relate', 'Link up', playing(ROLE.PipelineRelate)); R('arch-relate', 'is', 'arch-node');
    port('relate.thing.in', 'thing', 'in', 'arch-relate');
    port('relate.thing.out', 'thing', 'out', 'arch-relate');
    port('relate.written', 'written', 'out', 'arch-relate');
    T('works-out', 'worksOut connection'); R('works-out', 'is', 'arch-connection');
    T('DP', 'Discover a site'); R('DP', 'is', 'arch-pipeline');
    T('IN', 'A site awaits discovery'); R('IN', 'is', 'arch-input'); R('DP', 'contains-box', 'IN');
    port('IN.subject', 'subject', 'out', 'IN');
    T('RELATE', 'Work the climate out'); R('RELATE', 'is', 'arch-relate'); R('DP', 'contains-box', 'RELATE');
    R('RELATE', 'stands-for', 'works-out');
    heldWire('INTO-RELATE', 'IN', 'IN.subject', 'RELATE', 'relate.thing.in');
    const model = new PipelineModel(...withRoles(things, relationships));
    const loaded = loadPipeline('DP', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'DP');

    expect(thingRemove).not.toHaveBeenCalled();
    expect(retracted()).toEqual([]);
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Relationships.filter((r) => r.Subject === 'RELATE' && r.Predicate === 'contains-port')).toEqual([]);
    const relate = loaded.nodes.find((n) => n.id === 'RELATE')!;
    expect(relate.standsForId).toBe('works-out');
    expect(relate.ports.map((p) => p.portId)).toEqual(['relate.thing.in', 'relate.thing.out', 'relate.written']);
  });

  it('reads back the most minutes a relate box waits, and writes it on save', async () => {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('arch-relate', 'Link up', playing(ROLE.PipelineRelate)); R('arch-relate', 'is', 'arch-node');
    port('relate.thing.in', 'thing', 'in', 'arch-relate');
    T('DP', 'Discover a site'); R('DP', 'is', 'arch-pipeline');
    T('RELATE', 'Work the climate out', { waitsAtMostMinutes: 30 }); R('RELATE', 'is', 'arch-relate'); R('DP', 'contains-box', 'RELATE');
    const model = new PipelineModel(...withRoles(things, relationships));
    const loaded = loadPipeline('DP', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'DP');

    expect(loaded.nodes.find((n) => n.id === 'RELATE')!.waitsAtMostMinutes).toBe(30);
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'RELATE')!.Properties.waitsAtMostMinutes).toEqual({ typeInfo: 'vos.Integer', value: 30 });
  });
});

describe('loadPipeline — boundary nodes', () => {
  it('reconstructs a boundary node kind and its declared ports', () => {
    // A pipeline BP → an Output boundary node OUT that declares an input port `result`.
    const { T, R, things, relationships } = graphWithVocabulary();

    T('BP', 'Boundary'); R('BP', 'is', 'arch-pipeline');
    T('OUT', 'Output'); R('OUT', 'is', 'arch-output'); R('BP', 'contains-box', 'OUT');
    T('OUT.result', 'result', { portName: 'result', direction: 'in', type: 'any', required: 'true' });
    R('OUT.result', 'is', 'arch-port'); R('OUT', 'contains-port', 'OUT.result');

    const loaded = loadPipeline('BP', new PipelineModel(...withRoles(things, relationships)))!;
    const out = loaded.nodes.find((node) => node.id === 'OUT')!;
    expect(out.kind).toBe('output');
    expect(out.connectionId).toBe('');
    expect(out.ports.map((p) => p.portName)).toContain('result');
    expect(out.ports.find((p) => p.portName === 'result')!.direction).toBe('in');
  });
});

describe('savePipeline — wire field-paths', () => {
  it('persists a new wire’s fromPath and toPath', async () => {
    const model = buildModel();
    const edges = [{ id: 'e', source: 'na', sourceHandle: 'svc.out', target: 'nb', targetHandle: 'svc.in', fromPath: 'user.id', toPath: 'a' }];
    await savePipeline('FM', [node('na', 'A'), node('nb', 'B')], edges, model);
    expect(newWires()[0].values).toMatchObject({ fromPath: 'user.id', toPath: 'a' });
  });

  it('declares an empty field-path rather than leaving it out, so adding one later is an update', async () => {
    const model = buildModel();
    const edges = [{ id: 'e', source: 'na', sourceHandle: 'svc.out', target: 'nb', targetHandle: 'svc.in' }];
    await savePipeline('FM', [node('na', 'A'), node('nb', 'B')], edges, model);
    expect(newWires()[0].values).toMatchObject({ fromPath: '', toPath: '' });
  });
});

describe('loadPipeline — wire field-paths', () => {
  it('reconstructs a wire’s fromPath and toPath', () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();

    T('FP', 'FieldPipe'); R('FP', 'is', 'arch-pipeline');
    T('N1', 'N1'); R('N1', 'is', 'arch-node'); R('FP', 'contains-box', 'N1');
    T('N2', 'N2'); R('N2', 'is', 'arch-node'); R('FP', 'contains-box', 'N2');
    port('N1.out', 'out', 'out', 'N1'); port('N2.in', 'in', 'in', 'N2');
    heldWire('W', 'N1', 'N1.out', 'N2', 'N2.in', { fromPath: 'user.id', toPath: 'a' });

    const loaded = loadPipeline('FP', new PipelineModel(...withRoles(things, relationships)))!;
    const edge = loaded.edges[0];
    expect(edge.fromPath).toBe('user.id');
    expect(edge.toPath).toBe('a');
  });
});

describe('savePipeline / loadPipeline — wire transforms', () => {
  it.each(['itemTransform', 'listTransform'] as const)('persists a new wire’s %s', async (which) => {
    const model = buildModel();
    const edges = [{ id: 'e', source: 'na', sourceHandle: 'svc.out', target: 'nb', targetHandle: 'svc.in', [which]: '{"name": firstName}' }];
    await savePipeline('T', [node('na', 'A'), node('nb', 'B')], edges, model);
    expect(newWires()[0].values[which]).toBe('{"name": firstName}');
  });

  it.each(['itemTransform', 'listTransform'] as const)('reconstructs a wire’s %s on load', (which) => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();

    T('TP', 'TransformPipe'); R('TP', 'is', 'arch-pipeline');
    T('N1', 'N1'); R('N1', 'is', 'arch-node'); R('TP', 'contains-box', 'N1');
    T('N2', 'N2'); R('N2', 'is', 'arch-node'); R('TP', 'contains-box', 'N2');
    port('N1.out', 'out', 'out', 'N1'); port('N2.in', 'in', 'in', 'N2');
    heldWire('W', 'N1', 'N1.out', 'N2', 'N2.in', { [which]: '{"x": y}' });

    const loaded = loadPipeline('TP', new PipelineModel(...withRoles(things, relationships)))!;
    expect(loaded.edges[0][which]).toBe('{"x": y}');
  });
});

describe('a wire held as a Thing', () => {
  it('draws every wire a node holds, including two between one pair', () => {
    const loaded = loadPipeline('P', buildModelWithHeldWires())!;

    expect(loaded.edges.map((e) => [e.source, e.sourceHandle, e.target, e.targetHandle])).toEqual([
      ['N1', 'svc.out', 'N2', 'svc.in'],
      ['N1', 'svc.trace', 'N2', 'svc.context'],
    ]);
  });

  it('saves a new wire as a Thing the source node holds, pointing at its target', async () => {
    // A third wire between the same pair, beside the two the fixture already holds.
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')],
      [wire('svc.out', 'svc.in'), wire('svc.trace', 'svc.context'), wire('svc.out', 'svc.context')],
      buildModelWithHeldWires(), 'P');

    const drawn = newWires();
    expect(drawn).toHaveLength(1);
    expect(drawn[0].heldBy).toEqual(['N1']);
    expect(drawn[0].reaches).toMatchObject({ carries: 'N2', 'input-connector': 'svc.out', 'output-connector': 'svc.context' });
  });

  it('declares every path on a new wire, empty where unset, so a later edit is an update', async () => {
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')],
      [wire('svc.out', 'svc.in'), wire('svc.trace', 'svc.context'), wire('svc.out', 'svc.context')],
      buildModelWithHeldWires(), 'P');

    expect(newWires()[0].values).toEqual({ fromPath: '', toPath: '', itemTransform: '', listTransform: '' });
  });

  it('skips a wire that points at nothing, or at only one of its ports, because an editor writes one a piece at a time', () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('P', 'contains-box', 'N1');
    T('N2', 'Node2'); R('N2', 'is', 'arch-node'); R('P', 'contains-box', 'N2');
    port('N1.out', 'out', 'out', 'N1'); port('N2.in', 'in', 'in', 'N2');
    heldWire('W1', 'N1', 'N1.out', 'N2', 'N2.in');
    T('W-half', 'w.half'); R('W-half', 'is', 'arch-wire'); R('N1', 'contains-wire', 'W-half');
    T('W-one-end', 'w.one-end'); R('W-one-end', 'is', 'arch-wire'); R('N1', 'contains-wire', 'W-one-end');
    R('W-one-end', 'carries', 'N2'); R('W-one-end', 'input-connector', 'N1.out');
    T('W-other-end', 'w.other-end'); R('W-other-end', 'is', 'arch-wire'); R('N1', 'contains-wire', 'W-other-end');
    R('W-other-end', 'carries', 'N2'); R('W-other-end', 'output-connector', 'N2.in');

    const loaded = loadPipeline('P', new PipelineModel(...withRoles(things, relationships)))!;

    expect(loaded.edges.map((e) => e.id)).toEqual(['W1']);
  });

  it('skips a wire whose Thing the page does not hold', () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('P', 'contains-box', 'N1');
    T('N2', 'Node2'); R('N2', 'is', 'arch-node'); R('P', 'contains-box', 'N2');
    port('N1.out', 'out', 'out', 'N1'); port('N2.in', 'in', 'in', 'N2');
    heldWire('W1', 'N1', 'N1.out', 'N2', 'N2.in');
    R('N1', 'contains-wire', 'W-gone'); R('W-gone', 'carries', 'N2');

    const loaded = loadPipeline('P', new PipelineModel(...withRoles(things, relationships)))!;

    expect(loaded.edges.map((e) => e.id)).toEqual(['W1']);
  });

  it('leaves two wires between one node pair alone when neither changed', async () => {
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')],
      [wire('svc.out', 'svc.in'), wire('svc.trace', 'svc.context')], buildModelWithHeldWires(), 'P');

    expect(lastFragment().Things.map((t) => t.Id).sort()).toEqual(['N1', 'N2', 'P']);
    expect(related().filter(([subject]) => ['W1', 'W2'].includes(subject))).toEqual([]);
    expect(thingRemove).not.toHaveBeenCalled();
    expect(retracted()).toEqual([]);
  });

  it('removes a held wire by removing its Thing', async () => {
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')], [wire('svc.out', 'svc.in')],
      buildModelWithHeldWires(), 'P');

    expect(removedThings()).toEqual(['W2']);
  });

  it('re-writes a changed field-path on the wire Thing', async () => {
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')],
      [{ ...wire('svc.out', 'svc.in'), fromPath: 'body.id' }, wire('svc.trace', 'svc.context')],
      buildModelWithHeldWires(), 'P');

    expect(wireValues('W1')).toEqual({ fromPath: 'body.id' });
    expect(wireValues('W2')).toEqual({});
  });

  it('re-writes a changed to-path and both transforms on the wire Thing', async () => {
    await savePipeline('P', [node('N1', 'Node1'), node('N2', 'Node2')],
      [wire('svc.out', 'svc.in'), { ...wire('svc.trace', 'svc.context'), toPath: 'trace', itemTransform: '$uppercase($)', listTransform: '$count($)' }],
      buildModelWithHeldWires(), 'P');

    expect(wireValues('W2')).toEqual({ toPath: 'trace', itemTransform: '$uppercase($)', listTransform: '$count($)' });
    expect(lastFragment().Things.find((t) => t.Id === 'W2')!.Name).toBe('svc.trace to svc.context');
  });
});

describe('savePipeline / loadPipeline — what a boundary node stands for', () => {
  it('reconstructs the Thing a boundary node stands for on load', async () => {
    const { catalystFixture } = await import('./catalysts.test.fixture');
    const { model, id } = catalystFixture();
    const loaded = loadPipeline(id.readingsArrive, model)!;
    expect(loaded.nodes.find((node) => node.id === id.readingsStart)?.standsForId).toBe(id.hourlyReading);
    expect(loaded.nodes.find((node) => node.id === id.readingsEnd)?.standsForId).toBeUndefined();
  });

  it('writes the stands-for relationship through the predicate bound to that role, and retracts the one it replaces', async () => {
    const { catalystFixture } = await import('./catalysts.test.fixture');
    const { model, id } = catalystFixture();
    const loaded = loadPipeline(id.readingsArrive, model)!;
    const nodes = loaded.nodes.map((node) => (node.id === id.readingsStart ? { ...node, standsForId: id.intakeConnection } : node));
    await savePipeline(loaded.name, nodes, loaded.edges, model, id.readingsArrive);

    const fragment = JSON.parse(vi.mocked(modelApi.applyFragment).mock.calls[0][0]);
    const written = fragment.Relationships.filter((relationship: { Predicate: string }) => relationship.Predicate === id.standsFor);
    expect(written).toEqual([{ Name: 'standsFor', Subject: id.readingsStart, Predicate: id.standsFor, Target: id.intakeConnection }]);
    expect(retracted()).toEqual([model.standsFor(id.readingsStart)!.relationshipId]);
  });

  it('refuses a node standing for something when the model binds no predicate to that role', async () => {
    const { catalystFixture } = await import('./catalysts.test.fixture');
    const { model, things, relationships, id } = catalystFixture();
    const unbound = relationships.filter((relationship) => relationship.SubjectId !== ROLE.StandsFor);
    const loaded = loadPipeline(id.readingsArrive, model)!;
    await expect(savePipeline(loaded.name, loaded.nodes, loaded.edges, new PipelineModel(things, unbound), id.readingsArrive))
      .rejects.toThrow(/stands for/);
  });
});

describe('loadPipeline — a saved pipeline whose ports are stated in the override store', () => {
  it('returns the wire attached at both ends', () => {
    const { T, R, things, relationships } = graphWithVocabulary();
    const stated = (values: Record<string, unknown>) => ({
      'arch-port': { SourceId: 'arch-port', SourceName: 'Socket', Properties: values },
    });
    T('BP', 'Decided'); R('BP', 'is', 'arch-pipeline');
    T('IN', 'Start'); R('IN', 'is', 'arch-input'); R('BP', 'contains-box', 'IN');
    T('OUT', 'Submitter'); R('OUT', 'is', 'arch-output'); R('BP', 'contains-box', 'OUT');
    things.push({ Id: 'IN.subject', Name: 'subject', Properties: {}, InheritedOverrides: stated({ portName: 'subject', direction: 'out', type: 'any', required: 'false' }) });
    R('IN.subject', 'is', 'arch-port'); R('IN', 'contains-port', 'IN.subject');
    things.push({ Id: 'OUT.payload', Name: 'payload', Properties: {}, InheritedOverrides: stated({ portName: 'payload', direction: 'in', type: 'any', required: 'true' }) });
    R('OUT.payload', 'is', 'arch-port'); R('OUT', 'contains-port', 'OUT.payload');
    T('W', 'subject to payload', { fromPath: '', toPath: '', itemTransform: '', listTransform: '' });
    R('W', 'is', 'arch-wire'); R('IN', 'contains-wire', 'W'); R('W', 'carries', 'OUT');
    R('W', 'input-connector', 'IN.subject'); R('W', 'output-connector', 'OUT.payload');

    const loaded = loadPipeline('BP', new PipelineModel(...withRoles(things, relationships)))!;

    const start = loaded.nodes.find((node) => node.id === 'IN')!;
    expect(start.ports).toEqual([{ portId: 'IN.subject', portName: 'subject', direction: 'out', type: 'any', required: false }]);
    expect(loaded.edges).toEqual([expect.objectContaining({ source: 'IN', sourceHandle: 'IN.subject', target: 'OUT', targetHandle: 'OUT.payload' })]);
  });
});

// A model built from templates declares the wire predicate and draws nothing, so the first pipeline is saved
// along a predicate nothing has used yet.
describe('savePipeline — the first pipeline in a model with no wire yet', () => {
  function modelWithNoWire(): PipelineModel {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('svc', 'svc'); R('svc', 'is', 'arch-service');
    port('svc.out', 'out', 'out', 'svc'); port('svc.in', 'in', 'in', 'svc');
    T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    return new PipelineModel(...withRoles(things, relationships));
  }

  it('writes the pipeline and its wire through the predicate the model declares', async () => {
    const model = modelWithNoWire();

    const saved = await savePipeline('First', [node('N1', 'A'), node('N2', 'B')], [wire('svc.out', 'svc.in')], model);

    expect(applyFragment).toHaveBeenCalledOnce();
    expect(saved.pipelineId).toBeTruthy();
    expect(newWires()[0].reaches.carries).toBe(saved.nodeIdMap.N2);
  });

  it.each([
    ['arch-wire', /wire role/],
    ['carries', /wire predicate role/],
  ])('names what it did not find when the model lacks %s', async (missing, named) => {
    const { T, R, things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === missing), 1);
    T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection');

    await expect(savePipeline('First', [node('N1', 'A')], [], new PipelineModel(...withRoles(things, relationships))))
      .rejects.toThrow(named);
    expect(applyFragment).not.toHaveBeenCalled();
  });

  it.each([
    ['input-connector', /input connector role/],
    ['output-connector', /output connector role/],
  ])('names the connector it did not find when the model binds no predicate to that role (%s)', async (connector, named) => {
    const { things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === connector), 1);

    await expect(savePipeline('First', [node('N1', 'A')], [], new PipelineModel(...withRoles(things, relationships))))
      .rejects.toThrow(named);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

describe('savePipeline / loadPipeline — what a wire is taken on', () => {
  it('saves a new wire taken on success when nothing else was chosen', async () => {
    const model = buildModelWithHeldWires();

    await savePipeline('MyPipeline', [node('N1', 'A'), node('N2', 'B')], [wire('svc.out', 'svc.in'), wire('svc.trace', 'svc.in')], model, 'P');

    expect(newWires()[0].reaches['taken-on']).toBe('success');
  });

  it('saves a new wire taken on what the person chose', async () => {
    const model = buildModelWithHeldWires();

    await savePipeline('MyPipeline', [node('N1', 'A'), node('N2', 'B')],
      [wire('svc.out', 'svc.in'), { ...wire('svc.trace', 'svc.in'), takenOn: ['fail'] }], model, 'P');

    const [drawn] = newWires();
    expect(related().filter(([subject, predicate]) => subject === drawn.id && predicate === 'taken-on')).toEqual([[drawn.id, 'taken-on', 'fail']]);
  });

  it('moves an existing wire to the result chosen for it, retracting the one it had', async () => {
    const model = buildModel();
    const [held] = model.outgoingWires('N1');

    await savePipeline('MyPipeline', [node('N1', 'A'), node('N2', 'B')], [{ ...wire('svc.out', 'svc.in'), takenOn: ['fail'] }], model, 'P');

    expect(related()).toContainEqual(['W0', 'taken-on', 'fail']);
    expect(retracted()).toEqual([held.takenOn[0].relationshipId]);
  });

  it('leaves an existing wire alone when what it is taken on did not change', async () => {
    const model = buildModel();

    await savePipeline('MyPipeline', [node('N1', 'A'), node('N2', 'B')], [{ ...wire('svc.out', 'svc.in'), takenOn: ['success'] }], model, 'P');

    expect(related().filter(([subject]) => subject === 'W0')).toEqual([]);
    expect(retracted()).toEqual([]);
  });

  it('reads back what each wire is taken on', () => {
    const loaded = loadPipeline('P', buildModel())!;

    expect(loaded.edges[0].takenOn).toEqual(['success']);
  });

  it('names what it did not find when the model binds nothing to the taken-on role or to success', async () => {
    for (const missing of ['taken-on', 'success']) {
      const { things, relationships } = graphWithVocabulary();
      things.splice(things.findIndex((t) => t.Id === missing), 1);

      await expect(savePipeline('First', [node('N1', 'A')], [], new PipelineModel(...withRoles(things, relationships))))
        .rejects.toThrow(missing === 'taken-on' ? /taken-on role/ : /success role/);
    }
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

describe('savePipeline / loadPipeline — a node\'s choices and the Output node\'s rule', () => {
  function modelWithAChoice(): PipelineModel {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    T('svc', 'svc'); R('svc', 'is', 'arch-service');
    port('svc.out', 'out', 'out', 'svc'); port('svc.in', 'in', 'in', 'svc');
    T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
    T('N2', 'Node2'); R('N2', 'is', 'arch-node'); R('N2', 'dials-through', 'conn'); R('P', 'contains-box', 'N2');
    T('C1', 'Large', { when: 'outputs.out > 10' }); R('C1', 'is', 'arch-choice'); R('N1', 'contains-path', 'C1');
    heldWire('W0', 'N1', 'svc.out', 'N2', 'svc.in');
    T('END', 'Finish', { when: '$count(failures) = 0' }); R('END', 'is', 'arch-output'); R('P', 'contains-box', 'END');
    return new PipelineModel(...withRoles(things, relationships));
  }

  const fragment = () => JSON.parse(applyFragment.mock.calls[0][0]) as {
    Things: Array<{ Id: string; Name: string; Properties: Record<string, { value: unknown }> }>;
    Relationships: Array<{ Subject: string; Predicate: string; Target: string }>;
  };

  it('reads back a node\'s choices and the Output node\'s rule', () => {
    const loaded = loadPipeline('P', modelWithAChoice())!;

    expect(loaded.nodes.find((n) => n.id === 'N1')!.choices).toEqual([{ id: 'C1', name: 'Large', when: 'outputs.out > 10', comparesWith: [] }]);
    expect(loaded.nodes.find((n) => n.id === 'END')!.rule).toBe('$count(failures) = 0');
    expect(loaded.nodes.find((n) => n.id === 'N2')!.choices).toEqual([]);
  });

  it('writes each choice as a Thing the node holds, of the archetype bound to the choice role, with its rule', async () => {
    const model = modelWithAChoice();
    const nodes = [{ ...node('N1', 'A'), choices: [{ id: 'C1', name: 'Large', when: 'outputs.out > 10', comparesWith: [] }, { id: 'C2', name: 'Small', when: 'outputs.out <= 10', comparesWith: [] }] }, node('N2', 'B')];

    await savePipeline('MyPipeline', nodes, [], model, 'P');

    const written = fragment();
    expect(written.Things.find((t) => t.Id === 'C2')).toMatchObject({ Name: 'Small', Properties: { when: { value: 'outputs.out <= 10' } } });
    expect(written.Relationships).toContainEqual(expect.objectContaining({ Subject: 'C2', Predicate: 'is', Target: 'arch-choice' }));
    expect(written.Relationships).toContainEqual(expect.objectContaining({ Subject: 'N1', Predicate: 'contains-path', Target: 'C2' }));
    expect(thingRemove).not.toHaveBeenCalledWith('C1');
  });

  it('retracts a choice the node no longer holds', async () => {
    await savePipeline('MyPipeline', [{ ...node('N1', 'A'), choices: [] }, node('N2', 'B')], [], modelWithAChoice(), 'P');

    expect(thingRemove).toHaveBeenCalledWith('C1');
  });

  it('writes the Output node\'s rule, and an empty one when the rule is taken away', async () => {
    const model = modelWithAChoice();
    const end = (rule?: string): EditorNode => ({ ...node('END', 'Finish', ''), kind: 'output', rule });

    await savePipeline('MyPipeline', [node('N1', 'A'), end('$count(failures) < 2')], [], model, 'P');
    await savePipeline('MyPipeline', [node('N1', 'A'), end(undefined)], [], model, 'P');

    const [withRule, without] = applyFragment.mock.calls.map((call) => JSON.parse(call[0]).Things.find((t: { Id: string }) => t.Id === 'END'));
    expect(withRule.Properties.when.value).toBe('$count(failures) < 2');
    expect(without.Properties.when.value).toBe('');
  });

  it('names what it did not find when a node holds a choice and the model binds nothing to the choice role', async () => {
    const { things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === 'arch-choice'), 1);

    await expect(savePipeline('First', [{ ...node('N1', 'A'), choices: [{ id: 'C9', name: 'Any', when: 'true', comparesWith: [] }] }], [],
      new PipelineModel(...withRoles(things, relationships)))).rejects.toThrow(/choice role/);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

describe('savePipeline / loadPipeline — what a choice compares with, and what a node chose', () => {
  // The service's in port offers three strategies; Node1 chose the second, and its choice compares with the first.
  function modelWithOffers(): PipelineModel {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('svc', 'svc'); R('svc', 'is', 'arch-service');
    port('svc.out', 'out', 'out', 'svc'); port('svc.strategy', 'strategy', 'in', 'svc');
    T('conn', 'conn', { Subdomain: 'decide' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    T('S1', 'Nearest first'); T('S2', 'Cheapest first'); T('S3', 'Soonest first'); T('SITE', 'North field');
    for (const offered of ['S1', 'S2', 'S3']) R('svc.strategy', 'offers', offered);
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
    R('N1', 'offers', 'S2');
    T('C1', 'Accept', { when: 'inputs.strategy.id in $things.id' }); R('C1', 'is', 'arch-choice'); R('N1', 'contains-path', 'C1');
    R('C1', 'compares-with', 'S1');
    return new PipelineModel(...withRoles(things, relationships));
  }

  const accept = (comparesWith: string[]) => ({ id: 'C1', name: 'Accept', when: 'inputs.strategy.id in $things.id', comparesWith });
  const decide = (changes: Partial<EditorNode>): EditorNode =>
    ({ ...node('N1', 'Node1'), chosen: { 'svc.strategy': 'S2' }, choices: [accept(['S1'])], ...changes });
  const linkFrom = (model: PipelineModel, subjectId: string, roleId: string, targetId: string) =>
    model.relationshipsAndTargetsAlong(subjectId, roleId).find((held) => held.thingId === targetId)!.relationshipId;

  it('reads back what each choice compares with and the Thing the node chose for each in port', () => {
    const [loaded] = loadPipeline('P', modelWithOffers())!.nodes;

    expect(loaded.choices).toEqual([accept(['S1'])]);
    expect(loaded.chosen).toEqual({ 'svc.strategy': 'S2' });
  });

  it('relates a choice to a Thing it now compares with, including one no port offers', async () => {
    await savePipeline('MyPipeline', [decide({ choices: [accept(['S1', 'SITE'])] })], [], modelWithOffers(), 'P');

    expect(related().filter(([, predicate]) => predicate === 'compares-with')).toEqual([['C1', 'compares-with', 'SITE']]);
  });

  it('retracts the relationship to a Thing a choice no longer compares with', async () => {
    const model = modelWithOffers();

    await savePipeline('MyPipeline', [decide({ choices: [accept([])] })], [], model, 'P');

    expect(retracted()).toEqual([linkFrom(model, 'C1', ROLE.ComparesWith, 'S1')]);
  });

  it('relates a new choice to what it compares with in the write that makes the choice', async () => {
    await savePipeline('MyPipeline', [decide({ choices: [accept(['S1']), { id: 'C2', name: 'Refuse', when: '', comparesWith: ['S3'] }] })],
      [], modelWithOffers(), 'P');

    expect(applyFragment).toHaveBeenCalledOnce();
    expect(related()).toContainEqual(['C2', 'compares-with', 'S3']);
    expect(lastFragment().Things.map((t) => t.Id)).toContain('C2');
  });

  it('moves a node to the offered Thing chosen for it, retracting the one it chose before', async () => {
    const model = modelWithOffers();

    await savePipeline('MyPipeline', [decide({ chosen: { 'svc.strategy': 'S3' } })], [], model, 'P');

    expect(related()).toContainEqual(['N1', 'offers', 'S3']);
    expect(retracted()).toEqual([linkFrom(model, 'N1', ROLE.Choice, 'S2')]);
  });

  it('retracts what a node chose when the choice is cleared', async () => {
    const model = modelWithOffers();

    await savePipeline('MyPipeline', [decide({ chosen: {} })], [], model, 'P');

    expect(retracted()).toEqual([linkFrom(model, 'N1', ROLE.Choice, 'S2')]);
    expect(related().filter(([, predicate]) => predicate === 'offers')).toEqual([]);
  });

  it('writes nothing more when neither what a choice compares with nor what the node chose changed', async () => {
    await savePipeline('MyPipeline', [decide({})], [], modelWithOffers(), 'P');

    expect(related().filter(([, predicate]) => ['offers', 'compares-with'].includes(predicate))).toEqual([]);
    expect(retracted()).toEqual([]);
  });

  it('names what it did not find when a choice compares with a Thing and the model binds nothing to the compares-with role', async () => {
    const { T, things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === 'compares-with'), 1);
    T('SITE', 'North field');

    await expect(savePipeline('First', [{ ...node('N1', 'A'), choices: [{ id: 'C9', name: 'Any', when: 'true', comparesWith: ['SITE'] }] }], [],
      new PipelineModel(...withRoles(things, relationships)))).rejects.toThrow(/compares-with role/);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

// A pipeline drawn as the playground's generator writes one: each node of a kind the orchestrator runs is only of its
// kind, a tell and a follow-on node declare an in and an out port for each value they pass on, and a stop node's
// ports are its kind's.
function modelWithNodesTheOrchestratorRuns(): PipelineModel {
  const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
  for (const [name, direction] of [['things', 'in'], ['reason', 'in'], ['requested', 'out']] as const)
    port(`arch-stop.${name}`, name, direction, 'arch-stop');
  T('OFFICE', 'Reporting office');
  T('NEXT', 'Next pipeline'); R('NEXT', 'is', 'arch-pipeline');

  T('P', 'Hands on'); R('P', 'is', 'arch-pipeline');
  T('TELL', 'The office is told'); R('TELL', 'is', 'arch-tell'); R('P', 'contains-box', 'TELL'); R('TELL', 'stands-for', 'OFFICE');
  port('TELL.in.payload', 'payload', 'in', 'TELL'); port('TELL.out.payload', 'payload', 'out', 'TELL');
  T('FOLLOW', 'Next follows'); R('FOLLOW', 'is', 'arch-follow-on'); R('P', 'contains-box', 'FOLLOW'); R('FOLLOW', 'stands-for', 'NEXT');
  port('FOLLOW.in.payload', 'payload', 'in', 'FOLLOW'); port('FOLLOW.out.payload', 'payload', 'out', 'FOLLOW');
  T('STOP', 'Stop their runs'); R('STOP', 'is', 'arch-stop'); R('P', 'contains-box', 'STOP');
  heldWire('W', 'TELL', 'TELL.out.payload', 'FOLLOW', 'FOLLOW.in.payload');

  return new PipelineModel(...withRoles(things, relationships));
}

describe('nodes the orchestrator runs', () => {
  it('loads a tell, a follow-on and a stop node as their kinds, with the ports each has and what each stands for', () => {
    const loaded = loadPipeline('P', modelWithNodesTheOrchestratorRuns())!;
    const read = (id: string) => loaded.nodes.find((node) => node.id === id)!;
    const portsOf = (id: string) => read(id).ports.map((port) => `${port.direction} ${port.portName}`).sort();

    expect(read('TELL')).toMatchObject({ kind: 'tell', connectionId: '', standsForId: 'OFFICE' });
    expect(portsOf('TELL')).toEqual(['in payload', 'out payload']);
    expect(read('FOLLOW')).toMatchObject({ kind: 'followOn', connectionId: '', standsForId: 'NEXT' });
    expect(read('STOP')).toMatchObject({ kind: 'stop', connectionId: '' });
    expect(portsOf('STOP')).toEqual(['in reason', 'in things', 'out requested']);
    expect(loaded.edges).toEqual([expect.objectContaining({ source: 'TELL', sourceHandle: 'TELL.out.payload', target: 'FOLLOW', targetHandle: 'FOLLOW.in.payload' })]);
  });

  it('saves a loaded pipeline as it found it: each node under its kind, binding no connection, and the stop node writing no port of its own', async () => {
    const model = modelWithNodesTheOrchestratorRuns();
    const loaded = loadPipeline('P', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'P');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const kindOf = (id: string) => frag.Relationships.filter((r) => r.Subject === id && r.Name === 'is').map((r) => r.Target).sort();
    expect(kindOf('TELL')).toEqual(['arch-tell']);
    expect(kindOf('FOLLOW')).toEqual(['arch-follow-on']);
    expect(kindOf('STOP')).toEqual(['arch-stop']);
    expect(frag.Relationships.filter((r) => ['TELL', 'FOLLOW', 'STOP'].includes(r.Subject) && r.Predicate === 'contains-port').map((r) => r.Target).sort())
      .toEqual(['FOLLOW.in.payload', 'FOLLOW.out.payload', 'TELL.in.payload', 'TELL.out.payload']);
    expect(frag.Things.some((t) => t.Id.startsWith('arch-stop.'))).toBe(false);
    expect(thingRemove).not.toHaveBeenCalled();
    expect(retracted()).toEqual([]);
  });

  it('saves a new tell node standing for the system it tells, with an in and an out port for what it passes on', async () => {
    const model = modelWithNodesTheOrchestratorRuns();
    const tell: EditorNode = {
      id: 'n1', label: 'Tell the office', connectionId: '', x: 0, y: 0, kind: 'tell', standsForId: 'OFFICE',
      ports: [
        { portId: 'p.in', portName: 'payload', direction: 'in', type: 'any', required: true },
        { portId: 'p.out', portName: 'payload', direction: 'out', type: 'any', required: false },
      ],
    };

    await savePipeline('Fresh', [tell], [], model);

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    const id = frag.Things.find((t) => t.Name === 'Tell the office')!.Id;
    expect(frag.Relationships.filter((r) => r.Subject === id).map((r) => [r.Name, r.Target]).sort()).toEqual([
      ['containsPort', 'p.in'], ['containsPort', 'p.out'], ['is', 'arch-tell'], ['standsFor', 'OFFICE'],
    ]);
    expect(frag.Things.find((t) => t.Id === 'p.in')!.Properties.required).toEqual({ typeInfo: 'vos.String', value: 'true' });
  });

  it('refuses a node of a kind the model binds nothing to, naming the roles a seed must bind', async () => {
    const { things, relationships } = graphWithVocabulary();
    things.splice(things.findIndex((t) => t.Id === 'arch-stop'), 1);
    const stop: EditorNode = { id: 'n1', label: 'Stop', connectionId: '', x: 0, y: 0, kind: 'stop', ports: [] };

    await expect(savePipeline('Fresh', [stop], [], new PipelineModel(...withRoles(things, relationships)))).rejects.toThrow(/binds no archetype/);
    expect(applyFragment).not.toHaveBeenCalled();
  });
});

function buildModelWithRetries(retry: Record<string, unknown>): PipelineModel {
  const { T, R, port, things, relationships } = graphWithVocabulary();
  T('svc', 'svc'); R('svc', 'is', 'arch-service');
  port('svc.in', 'in', 'in', 'svc');
  T('conn', 'conn', { Subdomain: 'fetch' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
  T('P', 'Fetch the forecast'); R('P', 'is', 'arch-pipeline');
  T('FETCH', 'Fetch', retry); R('FETCH', 'is', 'arch-node'); R('FETCH', 'dials-through', 'conn'); R('P', 'contains-box', 'FETCH');
  return new PipelineModel(...withRoles(things, relationships));
}

describe('the retry settings of a node that calls a service', () => {
  const stated = { attempts: '4', pauseMinutes: '2', pauseGrowth: '1.5', pauseSpread: '0.25', tryingMinutes: '120' };

  it('keeps each retry number through a load and a save, the count whole and the rest decimal', async () => {
    const model = buildModelWithRetries(stated);
    const loaded = loadPipeline('P', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'P');

    expect(loaded.nodes[0].retry).toEqual({ attempts: 4, pauseMinutes: 2, pauseGrowth: 1.5, pauseSpread: 0.25, tryingMinutes: 120 });
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'FETCH')!.Properties).toMatchObject({
      attempts: { typeInfo: 'vos.Integer', value: 4 },
      pauseMinutes: { typeInfo: 'vos.Double', value: 2 },
      pauseGrowth: { typeInfo: 'vos.Double', value: 1.5 },
      pauseSpread: { typeInfo: 'vos.Double', value: 0.25 },
      tryingMinutes: { typeInfo: 'vos.Double', value: 120 },
    });
  });

  it('writes a cleared retry number empty, so the orchestrator falls back to its default', async () => {
    const model = buildModelWithRetries(stated);
    const loaded = loadPipeline('P', model)!;
    const cleared = loaded.nodes.map((n) => ({ ...n, retry: { ...n.retry, pauseGrowth: undefined } }));

    await savePipeline(loaded.name, cleared, loaded.edges, model, 'P');

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things.find((t) => t.Id === 'FETCH')!.Properties.pauseGrowth).toEqual({ typeInfo: 'vos.Double', value: null });
  });

  it('writes no retry number for a node that carries none', async () => {
    const model = buildModelWithRetries({});
    const loaded = loadPipeline('P', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'P');

    expect(loaded.nodes[0].retry).toBeUndefined();
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(Object.keys(frag.Things.find((t) => t.Id === 'FETCH')!.Properties).sort()).toEqual(['x', 'y']);
  });
});

describe('a draft states what its live box states', () => {
  const LIVE_BOX = { onItemError: 'continue', itemsAtOnce: 1, region: 'north', catchments: 12 };
  const TYPES = { onItemError: 'vos.String', itemsAtOnce: 'vos.LongInteger', region: 'vos.String', catchments: 'vos.LongInteger' };

  function springReadings(
    { draftBox, holdsRule = false, holdsChoice = false, waitsForState = false }:
    { draftBox?: Record<string, unknown>; holdsRule?: boolean; holdsChoice?: boolean; waitsForState?: boolean } = {},
  ): PipelineModel {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('revises', 'reworks', playing(ROLE.Revises));
    T('holds-failure-rule', 'triesAgainBy', playing(ROLE.HoldsFailureRule));
    T('of-failure-kind', 'answersTo', playing(ROLE.OfFailureKind));
    T('not-reached', 'Not reached');
    T('svc', 'svc'); R('svc', 'is', 'arch-service');
    port('svc.in', 'in', 'in', 'svc');
    T('conn', 'conn', { Subdomain: 'fetch' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    const box = (id: string, pipelineId: string, stated: Record<string, unknown>) => {
      T(id, 'Read each spring', stated); things.at(-1)!.PropertyTypes = TYPES;
      R(id, 'is', 'arch-node'); R(id, 'dials-through', 'conn'); R(pipelineId, 'contains-box', id);
      if (!holdsRule) return;
      T(`${id}.rule`, 'Spring not reached', { attempts: 5, pauseSeconds: 2.5 });
      things.at(-1)!.PropertyTypes = { attempts: 'vos.LongInteger', pauseSeconds: 'vos.Double' };
      R(id, 'holds-failure-rule', `${id}.rule`); R(`${id}.rule`, 'of-failure-kind', 'not-reached');
      R(`${id}.rule`, 'is', 'arch-rule');
    };
    T('arch-rule', 'Patience');
    T('L', 'Spring readings', { published: true }); R('L', 'is', 'arch-pipeline');
    box('READ', 'L', waitsForState ? { ...LIVE_BOX, waitsAtMostMinutes: 30 } : LIVE_BOX);
    if (waitsForState) {
      things.at(-1)!.PropertyTypes = { ...TYPES, waitsAtMostMinutes: 'vos.LongInteger' };
      T('until', 'until', playing(ROLE.CompletionRange));
      T('judged-through', 'judgedThrough', playing(ROLE.AwaitsThrough));
      T('flowing', 'Flowing');
      R('READ', 'until', 'flowing'); R('READ', 'judged-through', 'svc.in');
    }
    if (holdsChoice) {
      T('READ.dry', 'dry', { when: 'level = 0' }); R('READ.dry', 'is', 'arch-choice'); R('READ', 'contains-path', 'READ.dry');
    }
    if (draftBox) {
      T('D', 'Spring readings', { published: false }); R('D', 'is', 'arch-pipeline'); R('D', 'revises', 'L');
      box('D.READ', 'D', draftBox); R('D.READ', 'revises', 'READ');
    }
    return new PipelineModel(...withRoles(things, relationships));
  }

  const savedFragment = (): Frag => JSON.parse(applyFragment.mock.calls[0][0]);
  const saveADraft = async (model: PipelineModel) => {
    const loaded = loadPipeline('L', model)!;
    const draft = draftCopy(loaded, (canvasId) => canvasId);
    const saved = await savePipeline(loaded.name, draft.nodes, draft.edges, model, undefined, { revises: 'L' });
    return saved.nodeIdMap[draft.nodes[0].id];
  };
  const publishTheDraft = async (model: PipelineModel, changed: Partial<EditorNode> = {}) => {
    const loaded = loadPipeline('D', model)!;
    const live = onToTheLivePipeline({ ...loaded, nodes: loaded.nodes.map((n) => ({ ...n, ...changed })) }, model);
    await savePipeline(loaded.name, live.nodes, live.edges, model, 'L');
    return savedFragment().Things.find((t) => t.Id === 'READ')!.Properties;
  };

  it('copies what happens after a failed item, the items at once and every value the page does not know, each under its own type', async () => {
    const draftBoxId = await saveADraft(springReadings());

    expect(savedFragment().Things.find((t) => t.Id === draftBoxId)!.Properties).toMatchObject({
      onItemError: { typeInfo: 'vos.String', value: 'continue' },
      itemsAtOnce: { typeInfo: 'vos.Integer', value: 1 },
      region: { typeInfo: 'vos.String', value: 'north' },
      catchments: { typeInfo: 'vos.LongInteger', value: 12 },
    });
  });

  it('leaves the live box\'s values alone when a draft that never held them is published', async () => {
    const written = await publishTheDraft(springReadings({ draftBox: {} }));

    expect(Object.keys(written).sort()).toEqual(['x', 'y']);
  });

  it('writes what the draft changed on to the live box', async () => {
    const written = await publishTheDraft(springReadings({ draftBox: LIVE_BOX }), { onItemError: 'fail', itemsAtOnce: 3 });

    expect(written.onItemError).toEqual({ typeInfo: 'vos.String', value: 'fail' });
    expect(written.itemsAtOnce).toEqual({ typeInfo: 'vos.Integer', value: 3 });
    expect(written).not.toHaveProperty('region');
  });

  it('writes a cleared number of items at once empty, so the orchestrator falls back to its own', async () => {
    const written = await publishTheDraft(springReadings({ draftBox: LIVE_BOX }), { itemsAtOnce: null });

    expect(written.itemsAtOnce).toEqual({ typeInfo: 'vos.Integer', value: null });
  });

  it('writes a value the draft removed empty on the live box, and keeps the others', async () => {
    const written = await publishTheDraft(springReadings({ draftBox: { ...LIVE_BOX, region: null } }));

    expect(written.region).toEqual({ typeInfo: 'vos.String', value: null });
    expect(written).not.toHaveProperty('catchments');
  });

  it('copies each rule for a kind of failure as a Thing of the draft\'s own, naming the same kind', async () => {
    const draftBoxId = await saveADraft(springReadings({ holdsRule: true }));

    const { Things, Relationships } = savedFragment();
    const copied = Relationships.find((r) => r.Subject === draftBoxId && r.Predicate === 'holds-failure-rule')!.Target;
    expect(copied).not.toBe('READ.rule');
    expect(Things.find((t) => t.Id === copied)).toMatchObject({
      Name: 'Spring not reached',
      Properties: { attempts: { typeInfo: 'vos.LongInteger', value: 5 }, pauseSeconds: { typeInfo: 'vos.Double', value: 2.5 } },
    });
    expect(Relationships.filter((r) => r.Subject === copied).map((r) => [r.Predicate, r.Target]).sort())
      .toEqual([['is', 'arch-rule'], ['of-failure-kind', 'not-reached']]);
  });

  it('copies the state the box waits for, the input it waits through and its limit, and leaves the live box\'s alone', async () => {
    const waiting = { waitsForState: true };
    const draftBoxId = await saveADraft(springReadings(waiting));

    const { Things, Relationships } = savedFragment();
    expect(Relationships.filter((r) => r.Subject === draftBoxId && ['until', 'judged-through'].includes(r.Predicate)).map((r) => [r.Predicate, r.Target]))
      .toEqual([['until', 'flowing'], ['judged-through', 'svc.in']]);
    expect(Things.find((t) => t.Id === draftBoxId)!.Properties).toMatchObject({ waitsAtMostMinutes: { typeInfo: 'vos.LongInteger', value: 30 } });

    applyFragment.mockClear();
    await publishTheDraft(springReadings({ ...waiting, draftBox: {} }));
    expect(savedFragment().Relationships.filter((r) => ['until', 'judged-through'].includes(r.Predicate))).toEqual([]);
    expect(retracted()).toEqual([]);
  });

  it('leaves the live box its own rules when the draft is published, and removes the draft\'s with it', async () => {
    const model = springReadings({ draftBox: LIVE_BOX, holdsRule: true });
    await publishTheDraft(model);
    await retractPipeline('D', model);

    expect(savedFragment().Relationships.filter((r) => r.Predicate === 'holds-failure-rule')).toEqual([]);
    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['D.READ.rule', 'D.READ', 'D']);
  });

  it('removes the draft\'s rules and none of the live box\'s when the draft is discarded', async () => {
    await retractPipeline('D', springReadings({ draftBox: LIVE_BOX, holdsRule: true }));

    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['D.READ.rule', 'D.READ', 'D']);
    expect(applyFragment).not.toHaveBeenCalled();
  });

  it('removes a box\'s rules and choices with the box when it is taken off the canvas', async () => {
    await savePipeline('Spring readings', [], [], springReadings({ holdsRule: true, holdsChoice: true }), 'L');

    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['READ.dry', 'READ.rule', 'READ']);
  });

  it('reads the draft\'s rules back as the live box\'s, so both try again alike', () => {
    const model = springReadings({ draftBox: LIVE_BOX, holdsRule: true });
    const rulesOf = (pipelineId: string) => loadPipeline(pipelineId, model)!.nodes[0].failureRules!.map((rule) => ({ ...rule, id: 'any' }));

    expect(rulesOf('L')).toHaveLength(1);
    expect(rulesOf('D')).toEqual(rulesOf('L'));
  });
});

describe('what a step that calls a service stands for', () => {
  function liveCheck({ copied = false, standingFor = ['RANGES', 'LIMITS'] } = {}): PipelineModel {
    const { T, R, things, relationships } = graphWithVocabulary();
    T('revises', 'reworks', playing(ROLE.Revises));
    T('reads', 'reads');
    for (const table of ['RANGES', 'LIMITS', 'HISTORY']) T(table, table);
    T('L', 'Readings arrive', { published: true }); R('L', 'is', 'arch-pipeline');
    T('CHECK', 'Check the reading'); R('CHECK', 'is', 'arch-node'); R('L', 'contains-box', 'CHECK');
    for (const table of standingFor) R('CHECK', 'stands-for', table);
    R('CHECK', 'reads', 'HISTORY');
    if (copied) {
      T('D', 'Readings arrive', { published: false }); R('D', 'is', 'arch-pipeline'); R('D', 'revises', 'L');
      T('D.CHECK', 'Check the reading'); R('D.CHECK', 'is', 'arch-node'); R('D', 'contains-box', 'D.CHECK');
      R('D.CHECK', 'revises', 'CHECK');
    }
    return new PipelineModel(...withRoles(things, relationships));
  }
  const written = () => {
    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    return frag.Relationships.filter((r) => r.Predicate === 'stands-for').map((r) => [r.Subject, r.Target]);
  };

  it('is loaded whole, along the predicate the role binds alone', () => {
    expect(loadPipeline('L', liveCheck())!.nodes[0].standsForIds).toEqual(['RANGES', 'LIMITS']);
    expect(loadPipeline('L', liveCheck({ standingFor: [] }))!.nodes[0].standsForIds).toBeUndefined();
  });

  it('is loaded once for a Thing the step is related to twice', () => {
    expect(loadPipeline('L', liveCheck({ standingFor: ['RANGES', 'RANGES'] }))!.nodes[0].standsForIds).toEqual(['RANGES']);
  });

  it('is written on the draft\'s own step', async () => {
    const model = liveCheck();
    const loaded = loadPipeline('L', model)!;
    const draft = draftCopy(loaded, (canvasId) => canvasId);

    const saved = await savePipeline(loaded.name, draft.nodes, draft.edges, model, undefined, { revises: 'L' });

    const step = saved.nodeIdMap[draft.nodes[0].id];
    expect(step).not.toBe('CHECK');
    expect(written()).toEqual([[step, 'RANGES'], [step, 'LIMITS']]);
  });

  it('is neither added nor removed by saving a live drawing without a change', async () => {
    const model = liveCheck();
    const loaded = loadPipeline('L', model)!;

    await savePipeline(loaded.name, loaded.nodes, loaded.edges, model, 'L');

    expect(written()).toEqual([]);
    expect(retracted()).toEqual([]);
  });

  it('stays on the live step when a draft whose step stands for nothing is published', async () => {
    const model = liveCheck({ copied: true });
    const loaded = loadPipeline('D', model)!;
    const live = onToTheLivePipeline(loaded, model);

    await savePipeline(loaded.name, live.nodes, live.edges, model, 'L');

    expect(live.nodes.map((n) => n.id)).toEqual(['CHECK']);
    expect(written()).toEqual([]);
    expect(retracted()).toEqual([]);
  });

  it('is written once each where the live step holds only a part of it', async () => {
    const model = liveCheck({ standingFor: ['RANGES'] });
    const loaded = loadPipeline('L', model)!;
    const nodes = loaded.nodes.map((n) => ({ ...n, standsForIds: ['RANGES', 'LIMITS'] }));

    await savePipeline(loaded.name, nodes, loaded.edges, model, 'L');

    expect(written()).toEqual([['CHECK', 'LIMITS']]);
  });
});

describe('drafts of a live pipeline', () => {
  function liveWithRevises(bindsRevises = true): PipelineModel {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    if (bindsRevises) T('revises', 'reworks', playing(ROLE.Revises));
    T('L', 'Readings arrive', { published: true }); R('L', 'is', 'arch-pipeline');
    T('S', 'A reading arrives'); R('S', 'is', 'arch-input'); R('L', 'contains-box', 'S');
    port('S.seed', 'seed', 'out', 'S');
    return new PipelineModel(...withRoles(things, relationships));
  }
  const copiedStart: EditorNode = {
    id: 'c1', label: 'A reading arrives', connectionId: '', x: 0, y: 0, kind: 'input', revises: 'S',
    ports: [{ portId: 'copied-seed', portName: 'seed', direction: 'out', type: 'any', required: false }],
  };

  it('saves a draft unpublished, revising the live pipeline, and each node revising the live node it copies', async () => {
    const saved = await savePipeline('Readings arrive', [copiedStart], [], liveWithRevises(), undefined, { revises: 'L' });

    const frag: Frag = JSON.parse(applyFragment.mock.calls[0][0]);
    expect(frag.Things[0].Properties.published).toEqual({ typeInfo: 'vos.Boolean', value: false });
    expect(frag.Relationships.filter((r) => r.Predicate === 'revises').map((r) => [r.Subject, r.Target])).toEqual([
      [saved.pipelineId, 'L'],
      [saved.nodeIdMap.c1, 'S'],
    ]);
  });

  it('refuses to save a draft in a model that binds no revises role, naming the role, and writes nothing', async () => {
    await expect(savePipeline('Readings arrive', [copiedStart], [], liveWithRevises(false), undefined, { revises: 'L' }))
      .rejects.toThrow('revises role');

    expect(applyFragment).not.toHaveBeenCalled();
  });

  it('loads each node of a draft with the live node it revises', () => {
    const loaded = loadPipeline('D', liveAndDraft())!;

    expect(loaded.nodes.map((n) => [n.id, n.revises])).toEqual([['D.S', 'S']]);
  });

  it('publishes a pipeline never published by stating it published, and writes nothing else', async () => {
    await publishPipeline('Q', 'Refill');

    expect(JSON.parse(applyFragment.mock.calls[0][0])).toEqual({
      Name: 'Refill',
      Things: [{ Id: 'Q', Name: 'Refill', Properties: { published: { typeInfo: 'vos.Boolean', value: true } } }],
      Relationships: [],
    });
    expect(thingRemove).not.toHaveBeenCalled();
  });

  it('retracts a pipeline with its wires, the ports its nodes declare, its nodes, and then the pipeline itself', async () => {
    await retractPipeline('P', buildModel());
    await retractPipeline('D', liveAndDraft());

    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['W0', 'N1', 'N2', 'P', 'D.S.seed', 'D.S', 'D']);
  });

  it('retracts the choices a node holds with it', async () => {
    const model = liveAndDraft();
    await retractPipeline('L', model);

    expect(thingRemove.mock.calls.map((call) => call[0])).toEqual(['S.seed', 'S', 'N.high', 'N', 'L']);
  });
});

// Two pipelines each measure a spring through one connection. A reservoir is measured by another service with an
// input `subject` too, but no output `level`.
function springsAndReservoirs({ draft = false } = {}): PipelineModel {
  const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
  T('revises', 'reworks', playing(ROLE.Revises));
  T('ranges', 'Accepted ranges');
  for (const service of ['spring', 'reservoir']) {
    T(service, service); R(service, 'is', 'arch-service');
    port(`${service}.subject`, 'subject', 'in', service);
    T(`measure-${service}`, `Measure a ${service}`, { Subdomain: service });
    R(`measure-${service}`, 'is', 'arch-connection'); R(`measure-${service}`, 'served-by', service);
  }
  port('spring.level', 'level', 'out', 'spring');
  port('reservoir.volume', 'volume', 'out', 'reservoir');
  const pipeline = (id: string, prefix: string, published: boolean) => {
    T(id, 'Readings', { published }); R(id, 'is', 'arch-pipeline');
    T(`${prefix}START`, 'Start'); R(`${prefix}START`, 'is', 'arch-input'); R(id, 'contains-box', `${prefix}START`);
    port(`${prefix}START.seed`, 'seed', 'out', `${prefix}START`);
    T(`${prefix}BOX`, 'Measure', { parameterBindings: '{"subject":"spring"}' });
    R(`${prefix}BOX`, 'is', 'arch-node'); R(`${prefix}BOX`, 'dials-through', 'measure-spring'); R(id, 'contains-box', `${prefix}BOX`);
    R(`${prefix}BOX`, 'stands-for', 'ranges');
    T(`${prefix}END`, 'End'); R(`${prefix}END`, 'is', 'arch-output'); R(id, 'contains-box', `${prefix}END`);
    port(`${prefix}END.value`, 'value', 'in', `${prefix}END`);
    heldWire(`${prefix}IN`, `${prefix}START`, `${prefix}START.seed`, `${prefix}BOX`, 'spring.subject');
    heldWire(`${prefix}OUT`, `${prefix}BOX`, 'spring.level', `${prefix}END`, `${prefix}END.value`);
  };
  pipeline('L', '', true);
  pipeline('OTHER', 'OTHER.', true);
  if (draft) {
    pipeline('D', 'D.', false); R('D', 'revises', 'L');
    for (const box of ['START', 'BOX', 'END']) R(`D.${box}`, 'revises', box);
  }
  return new PipelineModel(...withRoles(things, relationships));
}

describe('savePipeline — a box given another service', () => {
  const measuringAReservoir = (pipelineId: string, model: PipelineModel) => {
    const { name, nodes, edges } = loadPipeline(pipelineId, model)!;
    const connections = model.connections();
    const before = connections.find((each) => each.connectionId === 'measure-spring')!;
    const after = connections.find((each) => each.connectionId === 'measure-reservoir')!;
    const box = nodes.find((n) => n.connectionId === 'measure-spring')!;
    const change = serviceChange(box, { nodes, edges }, before, after, model);
    return { name, nodes: nodes.map((n) => (n === box ? { ...n, ...change.settings } : n)), edges: change.edges };
  };
  const callsOf = (model: PipelineModel, boxId: string) => {
    const gone = new Set(retracted());
    return [
      ...model.relationshipsAndTargetsAlong(boxId, ROLE.CallsThrough).filter((held) => !gone.has(held.relationshipId)).map((held) => held.thingId),
      ...related().filter(([subject, predicate]) => subject === boxId && predicate === 'dials-through').map(([, , target]) => target),
    ];
  };

  it('leaves the live box calling exactly one connection once the draft is published, in the write that moves its wires', async () => {
    const model = springsAndReservoirs({ draft: true });
    const changed = measuringAReservoir('D', model);
    const live = onToTheLivePipeline(changed, model);

    await savePipeline(changed.name, live.nodes, live.edges, model, 'L');

    expect(applyFragment).toHaveBeenCalledOnce();
    expect(callsOf(model, 'BOX')).toEqual(['measure-reservoir']);
    expect(newWires().map((drawn) => [drawn.heldBy, drawn.reaches.carries, drawn.reaches['output-connector']])).toEqual([[['START'], 'BOX', 'reservoir.subject']]);
    expect(retracted()).toEqual(expect.arrayContaining(model.relationshipsReaching('IN', ROLE.HoldsWire)));
  });

  it('touches no box of another pipeline that calls the first service, and neither connection', async () => {
    const model = springsAndReservoirs();
    const changed = measuringAReservoir('L', model);

    await savePipeline(changed.name, changed.nodes, changed.edges, model, 'L');

    const untouched = (id: string) => id.startsWith('OTHER') || id.startsWith('measure-');
    expect(lastFragment().Things.filter((t) => untouched(t.Id))).toEqual([]);
    expect(related().filter(([subject]) => untouched(subject))).toEqual([]);
    expect(callsOf(model, 'OTHER.BOX')).toEqual(['measure-spring']);
  });

  it('takes what the first service worked by off the box', async () => {
    const model = springsAndReservoirs();
    const changed = measuringAReservoir('L', model);

    await savePipeline(changed.name, changed.nodes, changed.edges, model, 'L');

    expect(retracted()).toContain(model.relationshipsAndTargetsAlong('BOX', ROLE.StandsFor)[0].relationshipId);
    expect(retracted()).not.toContain(model.relationshipsAndTargetsAlong('OTHER.BOX', ROLE.StandsFor)[0].relationshipId);
  });

  it('keeps a wire that hangs on an output the new service lacks, also in a new draft', async () => {
    const model = springsAndReservoirs();
    const changed = measuringAReservoir('L', model);
    const draft = draftCopy(changed, (canvasId) => canvasId);

    const saved = await savePipeline(changed.name, draft.nodes, draft.edges, model, undefined, { revises: 'L' });

    const box = saved.nodeIdMap[draft.nodes.find((n) => n.revises === 'BOX')!.id];
    const loose = newWires().find((drawn) => drawn.heldBy[0] === box)!;
    expect(loose.reaches['input-connector']).toBe('spring.level');
  });

  it('opens a draft saved with such a wire with the wire still on it', () => {
    const { T, R, port, heldWire, things, relationships } = graphWithVocabulary();
    for (const service of ['spring', 'reservoir']) { T(service, service); R(service, 'is', 'arch-service'); port(`${service}.subject`, 'subject', 'in', service); }
    port('spring.level', 'level', 'out', 'spring');
    T('measure', 'Measure', { Subdomain: 'reservoir' }); R('measure', 'is', 'arch-connection'); R('measure', 'served-by', 'reservoir');
    T('D', 'Readings'); R('D', 'is', 'arch-pipeline');
    T('BOX', 'Measure'); R('BOX', 'is', 'arch-node'); R('BOX', 'dials-through', 'measure'); R('D', 'contains-box', 'BOX');
    T('END', 'End'); R('END', 'is', 'arch-output'); R('D', 'contains-box', 'END'); port('END.value', 'value', 'in', 'END');
    heldWire('LOOSE', 'BOX', 'spring.level', 'END', 'END.value');

    const loaded = loadPipeline('D', new PipelineModel(...withRoles(things, relationships)))!;

    expect(loaded.edges.map((edge) => [edge.id, edge.sourceHandle])).toEqual([['LOOSE', 'spring.level']]);
    expect(loaded.nodes[0].ports.map((p) => p.portId)).toEqual(['reservoir.subject']);
  });
});

describe('savePipeline — what a save leaves behind', () => {
  const choiceHeldBy = (...holders: string[]) => {
    const { T, R, things, relationships } = graphWithVocabulary();
    T('P', 'Readings'); R('P', 'is', 'arch-pipeline');
    for (const box of ['GONE', 'KEPT']) { T(box, box); R(box, 'is', 'arch-node'); R('P', 'contains-box', box); }
    T('dry', 'dry', { when: 'level = 0' }); R('dry', 'is', 'arch-choice');
    for (const holder of holders) R(holder, 'contains-path', 'dry');
    return new PipelineModel(...withRoles(things, relationships));
  };
  const withoutTheBox = async (model: PipelineModel) => {
    const { name, nodes, edges } = loadPipeline('P', model)!;
    await savePipeline(name, nodes.filter((n) => n.id !== 'GONE'), edges, model, 'P');
  };

  it('removes the choices of a box taken off the canvas', async () => {
    await withoutTheBox(choiceHeldBy('GONE'));

    expect(removedThings()).toEqual(['dry', 'GONE']);
  });

  it('keeps a choice another box also holds, and only lets go of it', async () => {
    const model = choiceHeldBy('GONE', 'KEPT');

    await withoutTheBox(model);

    expect(removedThings()).toEqual(['GONE']);
    expect(retracted()).toContain(model.relationshipsAndTargetsAlong('GONE', ROLE.HoldsPath)[0].relationshipId);
    expect(retracted()).not.toContain(model.relationshipsAndTargetsAlong('KEPT', ROLE.HoldsPath)[0].relationshipId);
  });

  it('empties the run parameters of a saved box when the last one is taken away, and writes none on a box that never had any', async () => {
    const model = springsAndReservoirs();
    const { name, nodes, edges } = loadPipeline('L', model)!;

    await savePipeline(name, nodes.map((n) => ({ ...n, parameterBindings: {} })), edges, model, 'L');

    const stated = (id: string) => lastFragment().Things.find((t) => t.Id === id)!.Properties;
    expect(stated('BOX').parameterBindings).toEqual({ typeInfo: 'vos.String', value: null });
    expect(stated('START')).not.toHaveProperty('parameterBindings');
  });

  it('removes a port taken off a box saved since the pipeline was opened', async () => {
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('P', 'Readings'); R('P', 'is', 'arch-pipeline');
    T('SAVED', 'Start'); R('SAVED', 'is', 'arch-input'); R('P', 'contains-box', 'SAVED');
    port('kept', 'seed', 'out', 'SAVED'); port('taken-off', 'extra', 'out', 'SAVED');
    const model = new PipelineModel(...withRoles(things, relationships));
    const start: EditorNode = { id: 'n1', label: 'Start', connectionId: '', x: 0, y: 0, kind: 'input', ports: model.ownPortRelationships('SAVED').map((held) => held.port).filter((p) => p.portId === 'kept') };

    await savePipeline('Readings', [start], [], model, 'P', { thingIdByCanvasId: { n1: 'SAVED' } });

    expect(removedThings()).toEqual(['taken-off']);
  });
});

describe('savePipeline — sent again because its answer was lost', () => {
  const boxes = [node('a', 'A'), node('b', 'B')];
  const between = [{ id: 'e', source: 'a', sourceHandle: 'svc.out', target: 'b', targetHandle: 'svc.in' }];

  it('writes a new pipeline into the same Things', async () => {
    const unfinished = new UnfinishedSave();
    applyFragment.mockRejectedValueOnce(new Error('connection lost'));
    await expect(savePipeline('Fresh', boxes, between, buildModel(), undefined, { unfinished })).rejects.toThrow('connection lost');
    await savePipeline('Fresh', boxes, between, buildModel(), undefined, { unfinished });

    const [first, second] = applyFragment.mock.calls.map((call) => call[0]);
    expect(second).toBe(first);
  });

  it('still removes what the first try took out of the pipeline, though the model no longer shows it there', async () => {
    const unfinished = new UnfinishedSave();
    applyFragment.mockRejectedValueOnce(new Error('connection lost'));
    await expect(savePipeline('MyPipeline', [node('N1', 'Node1')], [], buildModel(), 'P', { unfinished })).rejects.toThrow('connection lost');
    const { T, R, port, things, relationships } = graphWithVocabulary();
    T('svc', 'svc'); R('svc', 'is', 'arch-service'); port('svc.out', 'out', 'out', 'svc'); port('svc.in', 'in', 'in', 'svc');
    T('conn', 'conn', { Subdomain: 'echo' }); R('conn', 'is', 'arch-connection'); R('conn', 'served-by', 'svc');
    T('P', 'MyPipeline'); R('P', 'is', 'arch-pipeline');
    T('N1', 'Node1'); R('N1', 'is', 'arch-node'); R('N1', 'dials-through', 'conn'); R('P', 'contains-box', 'N1');
    T('N2', 'Node2'); R('N2', 'is', 'arch-node'); T('W0', 'out to in'); R('W0', 'is', 'arch-wire');
    const written = new PipelineModel(...withRoles(things, relationships));
    expect(thingRemove).not.toHaveBeenCalled();

    await savePipeline('MyPipeline', [node('N1', 'Node1')], [], written, 'P', { unfinished });

    expect(removedThings().sort()).toEqual(['N2', 'W0']);
  });

  it('removes nothing the person put back before sending it again', async () => {
    const unfinished = new UnfinishedSave();
    applyFragment.mockRejectedValueOnce(new Error('refused'));
    await expect(savePipeline('MyPipeline', [node('N1', 'Node1')], [], buildModel(), 'P', { unfinished })).rejects.toThrow('refused');

    await savePipeline('MyPipeline', [node('N1', 'Node1'), node('N2', 'Node2')], [wire('svc.out', 'svc.in')], buildModel(), 'P', { unfinished });

    expect(thingRemove).not.toHaveBeenCalled();
  });
});
