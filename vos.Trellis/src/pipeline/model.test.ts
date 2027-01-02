/// <reference types="node" />
import { describe, it, expect } from 'vitest';
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { basename, join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { PREDICATE_ROLE_ID } from '@tendril-ui/tendril';
import { PipelineModel, ROLE, judgeConnection, portOf, typesCompatible, wireEnds } from './model';
import { loadPipeline } from './serialize';
import { playing, withRoles } from './roles.test.fixture';
import { outsideEditorLinks } from '../api/outsideEditors';
import { modelWithOutsideEditors } from '../api/outsideEditors.test.fixture';

// Every archetype here has a name the editor has never seen and says what it is through its role Thing, so a
// fixture that resolves at all shows that nothing is found by name.
function demoModel({ anotherService = false } = {}): {
  model: PipelineModel; pipelineId: string; pipelineArchetypeId: string;
  echoConnectionId: string; echoServiceId: string; echoBindingId: string;
} {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  let n = 0;
  const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
    const t = { Id: `t${++n}`, Name: name, Properties: props };
    things.push(t);
    return t;
  };
  const R = (s: string, p: string, t: string, props: Record<string, unknown> = {}) =>
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: props });

  const is = T('is'), carries = T('carries', playing(ROLE.WirePredicate));
  const containsBox = T('containsBox', playing(ROLE.HoldsBox)),
    containsPort = T('containsPort', playing(ROLE.HoldsPort)),
    dialsThrough = T('dialsThrough', playing(ROLE.CallsThrough)),
    servedBy = T('servedBy', playing(ROLE.RunsOn)),
    containsWire = T('containsWire', playing(ROLE.HoldsWire));
  const pipelineA = T('Workflow', playing(ROLE.Pipeline)),
    nodeA = T('Step', playing(ROLE.PipelineNode)),
    connA = T('Endpoint', playing(ROLE.Connection)),
    serviceA = T('Capability', playing(ROLE.Service)),
    portA = T('Socket', playing(ROLE.Port)),
    wireA = T('Link', playing(ROLE.PipelineWire)),
    takesFrom = T('takesFrom', playing(ROLE.InputConnector)),
    deliversTo = T('deliversTo', playing(ROLE.OutputConnector));

  const proto = T('EchoProto');
  R(proto.Id, is.Id, serviceA.Id);
  const pIn = T('p.in', { direction: 'in', type: 'string', portName: 'message', required: 'true' });
  const pOut = T('p.out', { direction: 'out', type: 'string', portName: 'echo' });
  R(pIn.Id, is.Id, portA.Id);
  R(pOut.Id, is.Id, portA.Id);
  R(proto.Id, containsPort.Id, pIn.Id);
  R(proto.Id, containsPort.Id, pOut.Id);

  const generatorService = T('genSvc'), echoService = T('echSvc');
  R(generatorService.Id, is.Id, proto.Id);
  R(echoService.Id, is.Id, proto.Id);
  const genConn = T('genConn', { Subdomain: 'generate' });
  const echConn = T('echConn', { Subdomain: 'echo', wording: JSON.stringify({ en: 'Echo back', de: 'Zurückgeben' }) });
  R(genConn.Id, is.Id, connA.Id);
  R(echConn.Id, is.Id, connA.Id);
  R(genConn.Id, servedBy.Id, generatorService.Id);
  if (anotherService) {
    const displayProto = T('DisplayProto');
    R(displayProto.Id, is.Id, serviceA.Id);
    const shown = T('d.in', { direction: 'in', type: 'string', portName: 'shown' });
    R(shown.Id, is.Id, portA.Id);
    R(displayProto.Id, containsPort.Id, shown.Id);
    const displayService = T('displaySvc');
    R(displayService.Id, is.Id, displayProto.Id);
    R(echConn.Id, T('has').Id, displayService.Id);
  }
  R(echConn.Id, servedBy.Id, echoService.Id);
  const echoBindingId = relationships[relationships.length - 1].Id;
  const orchestratorService = T('orchestratorSvc'), orchestratorConn = T('runsPipeline', { Subdomain: 'phloem' });
  R(orchestratorService.Id, is.Id, serviceA.Id);
  R(orchestratorConn.Id, is.Id, connA.Id);
  R(orchestratorConn.Id, servedBy.Id, orchestratorService.Id);

  const gen = T('Generate'), ech = T('Echo');
  R(gen.Id, is.Id, nodeA.Id);
  R(ech.Id, is.Id, nodeA.Id);
  R(gen.Id, dialsThrough.Id, genConn.Id);
  R(ech.Id, dialsThrough.Id, echConn.Id);

  const pipe = T('Demo');
  R(pipe.Id, is.Id, pipelineA.Id);
  R(pipe.Id, containsBox.Id, gen.Id);
  R(pipe.Id, containsBox.Id, ech.Id);
  const wire = T('echo to message', { fromPath: '', toPath: '', itemTransform: '', listTransform: '' });
  R(wire.Id, is.Id, wireA.Id);
  R(gen.Id, containsWire.Id, wire.Id);
  R(wire.Id, carries.Id, ech.Id);
  R(wire.Id, takesFrom.Id, pOut.Id);
  R(wire.Id, deliversTo.Id, pIn.Id);

  return {
    model: new PipelineModel(...withRoles(things, relationships)), pipelineId: pipe.Id, pipelineArchetypeId: pipelineA.Id,
    echoConnectionId: echConn.Id, echoServiceId: echoService.Id, echoBindingId,
  };
}

// Wired by Things rather than relationships, and twice, which a relationship cannot express because the model
// refuses a second one on one subject, predicate and target. The wires come before the predicate because a
// snapshot's order is arbitrary and both are of the wire archetype, so taking the first of it takes a wire.
function heldWireModel(): { model: PipelineModel; carriesId: string } {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  let n = 0;
  const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
    const t = { Id: `t${++n}`, Name: name, Properties: props };
    things.push(t);
    return t;
  };
  const R = (s: string, p: string, t: string, props: Record<string, unknown> = {}) =>
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: props });

  const is = T('is'), containsWire = T('containsWire', playing(ROLE.HoldsWire));
  const nodeA = T('Step', playing(ROLE.PipelineNode));
  const wireA = T('Link', playing(ROLE.PipelineWire));

  const wireOne = T('w.echo');
  const wireTwo = T('w.trace');
  const carries = T('carries', playing(ROLE.WirePredicate));

  const gen = T('Generate'), ech = T('Echo');
  R(gen.Id, is.Id, nodeA.Id);
  R(ech.Id, is.Id, nodeA.Id);

  for (const wire of [wireOne, wireTwo]) {
    R(wire.Id, is.Id, wireA.Id);
    R(gen.Id, containsWire.Id, wire.Id);
    R(wire.Id, carries.Id, ech.Id);
  }

  return { model: new PipelineModel(...withRoles(things, relationships)), carriesId: carries.Id };
}

describe('PipelineModel', () => {
  it('lists callable connections with subdomain and resolved ports, leaving out one whose service declares no port', () => {
    const { model } = demoModel();
    const conns = model.connections();
    expect(conns.map((c) => c.subdomain).sort()).toEqual(['echo', 'generate']);
    const gen = conns.find((c) => c.subdomain === 'generate')!;
    expect(gen.ports.find((p) => p.portName === 'message')?.direction).toBe('in');
    expect(gen.ports.find((p) => p.portName === 'echo')?.direction).toBe('out');
  });

  it('shows each callable connection in the palette by its words in the reader\'s language, or by its name when it has none', () => {
    const { model } = demoModel();
    const shown = (language: string) => Object.fromEntries(model.paletteIn(language).map((c) => [c.subdomain, c.name]));
    expect(shown('de')).toEqual({ echo: 'Zurückgeben', generate: 'genConn' });
    expect(shown('fr')).toEqual({ echo: 'Echo back', generate: 'genConn' });
  });

  it('names in the palette the service each connection calls, in the reader\'s language, or by its name when it has no words', () => {
    const namedIn = (model: PipelineModel, language: string) => Object.fromEntries(model.paletteIn(language).map((c) => [c.subdomain, c.serviceName]));
    expect(namedIn(demoModel().model, 'de')).toEqual({ echo: 'echSvc', generate: 'genSvc' });

    const { model, echoServiceId } = demoModel();
    model.thing(echoServiceId)!.Properties.wording = JSON.stringify({ en: 'Echo service', de: 'Echodienst' });
    expect(namedIn(model, 'de')).toEqual({ echo: 'Echodienst', generate: 'genSvc' });
    expect(namedIn(model, 'fr')).toEqual({ echo: 'Echo service', generate: 'genSvc' });
  });

  it('says in the palette what a connection\'s service does, in the reader\'s language, and nothing for a service that does not say', () => {
    const { model, echoServiceId } = demoModel();
    model.thing(echoServiceId)!.Properties.explanation = JSON.stringify({ en: 'Hands back what it was given.', de: 'Gibt zurück, was es bekam.' });
    const said = (language: string) => Object.fromEntries(model.paletteIn(language).map((c) => [c.subdomain, c.explanation]));
    expect(said('de')).toEqual({ echo: 'Gibt zurück, was es bekam.', generate: undefined });
    expect(said('nl')).toEqual({ echo: 'Hands back what it was given.', generate: undefined });
  });

  it('lists a connection with the service it runs on and that service\'s ports, not another Service it has', () => {
    const { model, echoServiceId } = demoModel({ anotherService: true });
    const echo = model.connections().find((c) => c.subdomain === 'echo')!;
    expect(echo.serviceId).toBe(echoServiceId);
    expect(echo.ports.map((p) => p.portName).sort()).toEqual(['echo', 'message']);
  });

  it('shows a catalyst bound to the service its connection runs on, not another Service it has', () => {
    const { model, echoConnectionId, echoServiceId, echoBindingId } = demoModel({ anotherService: true });
    const echo = model.catalystConnections().find((c) => c.connectionId === echoConnectionId)!;
    expect(echo).toMatchObject({ serviceId: echoServiceId, serviceName: 'echSvc', bindingId: echoBindingId });
  });

  it('identifies the wire predicate by the role that binds it, not by name', () => {
    const { model } = demoModel();
    expect(model.boundTo(ROLE.WirePredicate)).toBe(model.predicateIdByName('carries'));
  });

  it('does not mistake a wire held as a Thing for the wire predicate, whichever the model lists first', () => {
    const { model, carriesId } = heldWireModel();
    expect(model.boundTo(ROLE.WirePredicate)).toBe(carriesId);
  });

  it('gives the archetype a save writes its `is` edge to, whatever the model calls it', () => {
    const { model, pipelineArchetypeId } = demoModel();
    expect(model.boundTo(ROLE.Pipeline)).toBe(pipelineArchetypeId);
    expect(model.boundTo('a role nothing binds')).toBeUndefined();
  });

  it('takes neither Thing a role binds when it binds two, rather than whichever the model lists first', () => {
    const is: VosThing = { Id: 'is', Name: 'is', Properties: {} };
    const workflow: VosThing = { Id: 'workflow', Name: 'Workflow', Properties: playing(ROLE.Pipeline) };
    const routine: VosThing = { Id: 'routine', Name: 'Routine', Properties: playing(ROLE.Pipeline) };
    const digest: VosThing = { Id: 'digest', Name: 'Digest', Properties: {} };
    const model = new PipelineModel(...withRoles([is, workflow, routine, digest],
      [{ Id: 'digest is', Name: '', SubjectId: digest.Id, PredicateId: is.Id, TargetId: workflow.Id, Properties: {} }]));

    expect(model.boundTo(ROLE.Pipeline)).toBeUndefined();
    expect(model.isOf(digest.Id, ROLE.Pipeline)).toBe(false);
  });

  it('follows only a predicate named exactly as asked, case included', () => {
    const recased: VosThing = { Id: 'Is', Name: 'Is', Properties: {} };
    const gauge: VosThing = { Id: 'gauge', Name: 'Rain gauge', Properties: {} };
    const kind: VosThing = { Id: 'kind', Name: 'Gauge', Properties: {} };
    const model = new PipelineModel(...withRoles([recased, gauge, kind],
      [{ Id: 'gauge Is kind', Name: '', SubjectId: gauge.Id, PredicateId: recased.Id, TargetId: kind.Id, Properties: {} }]));

    expect(model.outgoing(gauge.Id, 'is')).toEqual([]);
    expect(model.predicateIdByName('is')).toBeUndefined();
  });

  it('does not count an archetype as playing its own role, so the picker lists pipelines and not the archetype', () => {
    const { model, pipelineId, pipelineArchetypeId } = demoModel();
    expect(model.isOf(pipelineId, ROLE.Pipeline)).toBe(true);
    expect(model.isOf(pipelineArchetypeId, ROLE.Pipeline)).toBe(false);
  });

  it('reaches the bound ancestor by either route, and gives up on an `is` cycle instead of walking forever', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const is = T('is');
    const relationship = (s: string, t: string) =>
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: is.Id, TargetId: t, Properties: {} });

    // A node under two archetypes that share one bound ancestor: it is reached twice, answered once.
    const root = T('Step', playing(ROLE.PipelineNode)), left = T('Left'), right = T('Right');
    const node = T('N');
    relationship(left.Id, root.Id);
    relationship(right.Id, root.Id);
    relationship(node.Id, left.Id);
    relationship(node.Id, right.Id);
    // A pair of archetypes that `is` each other, which no reader may follow round.
    const loopA = T('LoopA'), loopB = T('LoopB'), inLoop = T('InLoop');
    relationship(loopA.Id, loopB.Id);
    relationship(loopB.Id, loopA.Id);
    relationship(inLoop.Id, loopA.Id);

    const model = new PipelineModel(...withRoles(things, relationships));
    expect(model.isOf(node.Id, ROLE.PipelineNode)).toBe(true);
    expect(model.isOf(inLoop.Id, ROLE.PipelineNode)).toBe(false);
  });
});

describe('the vocabulary the editor holds', () => {
  const here = dirname(fileURLToPath(import.meta.url));
  // Every source of the editor, found rather than listed, so a file added later is held to this too.
  const editorSources = [
    ...readdirSync(here).filter((file) => file.endsWith('.ts') && !file.endsWith('.test.ts')).map((file) => join(here, file)),
    join(here, '..', 'pages', 'PipelinePage.tsx'),
  ];

  // What the seed tool happens to call these archetypes. A model may call them anything at all, which is
  // why the editor holds none of these words.
  const NAMES_A_MODEL_MAY_CHANGE = [
    'Pipeline', 'PipelineNode', 'PipelineInput', 'PipelineOutput', 'PlatformServiceConnection',
    'Service', 'Port', 'PipelineWire', 'PipelineRun', 'NodeRun', 'CallCompletion',
  ];

  for (const path of editorSources)
    it(`${basename(path)} spells no archetype name`, () => {
      const source = readFileSync(path, 'utf-8');
      const held = NAMES_A_MODEL_MAY_CHANGE.filter((name) => new RegExp(`['"\`]${name}['"\`]`).test(source));
      expect(held).toEqual([]);
    });

  /** Only the page reads these. The range, trigger and judged-Thing roles are the platform's, which the
   *  orchestrator never walks; it does not yet act on a kind of message or what a system sends or is told; its
   *  prototype role is how the page finds the service to bind a state to; a waiting node run's connection is
   *  named by its archetype; when a call is finished is the platform's to judge; what a choice applies to
   *  is shown to a person and decides nothing in a run; and the orchestrator follows any
   *  relationship from a wire to a node, so only the page, which writes new wires, needs the wire predicate. */
  const READ_BY_THE_PAGE_ALONE = new Set<string>([
    ROLE.Range, ROLE.MessageKind, ROLE.Orchestrator,
    ROLE.Trigger, ROLE.HttpTrigger, ROLE.GraphTrigger, ROLE.StateTrigger,
    ROLE.JudgedThing, ROLE.Sends, ROLE.Told, ROLE.ArrivesAt, ROLE.RunResumption,
    ROLE.CallCompletion, ROLE.CompletesWhen, ROLE.WirePredicate, ROLE.Revises, ROLE.ChoiceAppliesTo,
  ]);

  it('reads every shared role under the identifier the orchestrator reads it by', () => {
    const phloem = readFileSync(
      join(here, '..', '..', '..', 'vos.Service.Phloem', 'Model', 'PipelineRoles.cs'),
      'utf-8',
    );
    for (const roleId of Object.values(ROLE))
      if (!READ_BY_THE_PAGE_ALONE.has(roleId)) expect(phloem).toContain(`"${roleId}"`);
  });

  // Phloem reads none of these, so the check above cannot catch a wrong one.
  it.each([
    [ROLE.HttpTrigger, 'httpTrigger'],
    [ROLE.GraphTrigger, 'graphTrigger'],
    [ROLE.StateTrigger, 'stateTrigger'],
    [ROLE.RunResumption, 'runResumption'],
    [ROLE.CallCompletion, 'callCompletion'],
    [ROLE.CompletesWhen, 'completesWhen'],
    [ROLE.WirePredicate, 'wirePredicate'],
    [ROLE.Revises, 'revises'],
    [ROLE.ChoiceAppliesTo, 'choiceAppliesTo'],
  ])('names the role %s by the version 5 identifier of its word, %s', (roleId, word) => {
    expect(roleId).toBe(roleIdentityOf(word));
  });
});

const ROLE_NAMESPACE = 'c33fcf16-6706-4f93-bfa5-8997bfaaf4bd';

function roleIdentityOf(word: string): string {
  const hash = createHash('sha1').update(Buffer.from(ROLE_NAMESPACE.replace(/-/g, ''), 'hex')).update(word, 'utf-8').digest();
  hash[6] = (hash[6] & 0x0f) | 0x50;
  hash[8] = (hash[8] & 0x3f) | 0x80;
  const hex = hash.subarray(0, 16).toString('hex');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

describe('judgeConnection', () => {
  const upper = { id: 'upper', ports: [
    { portId: 'upper.in.text', portName: 'text', direction: 'in' as const, type: 'number', required: true },
    { portId: 'upper.out.text', portName: 'text', direction: 'out' as const, type: 'string', required: false },
  ] };
  const reverse = { id: 'reverse', ports: [
    { portId: 'reverse.in.text', portName: 'text', direction: 'in' as const, type: 'string', required: true },
    { portId: 'reverse.in.count', portName: 'count', direction: 'in' as const, type: 'number', required: false },
  ] };
  const connection = (sourceHandle: string, targetHandle: string) =>
    ({ source: 'upper', sourceHandle, target: 'reverse', targetHandle });

  it('accepts a wire from an out port of the node it leaves to an in port of the node it reaches', () => {
    expect(judgeConnection([upper, reverse], connection('upper.out.text', 'reverse.in.text'))).toEqual({ kind: 'accept' });
  });

  it('names the two types when the ends do not match, read from the source then the target', () => {
    expect(judgeConnection([upper, reverse], connection('upper.out.text', 'reverse.in.count')))
      .toEqual({ kind: 'incompatible', from: 'string', to: 'number' });
  });

  it('ignores a connection whose source end is not an out port, or whose node is gone', () => {
    expect(judgeConnection([upper, reverse], connection('upper.in.text', 'reverse.in.text'))).toEqual({ kind: 'ignore' });
    expect(judgeConnection([reverse], connection('upper.out.text', 'reverse.in.text'))).toEqual({ kind: 'ignore' });
  });
});

describe('portOf', () => {
  const textIn = { portId: 'upper.in.text', portName: 'text', direction: 'in' as const, type: 'string', required: true };
  const textOut = { portId: 'upper.out.text', portName: 'text', direction: 'out' as const, type: 'string', required: false };

  it('finds a wire end by the port identifier in the direction asked, never by name', () => {
    expect(portOf([textIn, textOut], 'upper.out.text', 'out')).toBe(textOut);
    expect(portOf([textIn, textOut], 'upper.out.text', 'in')).toBeUndefined();
    expect(portOf([textIn, textOut], 'text', 'out')).toBeUndefined();
    expect(portOf(undefined, 'upper.out.text', 'out')).toBeUndefined();
  });

  it('takes a wire from an out port of the node it leaves to an in port of the node it reaches', () => {
    const reverseIn = { ...textIn, portId: 'reverse.in.text' };
    expect(wireEnds([textIn, textOut], 'upper.out.text', [reverseIn], 'reverse.in.text')).toEqual({ outPort: textOut, inPort: reverseIn });
    expect(wireEnds([textIn, textOut], 'upper.in.text', [reverseIn], 'reverse.in.text')).toEqual({ outPort: undefined, inPort: reverseIn });
  });
});

describe('typesCompatible', () => {
  it('equal types and wildcards match; different concrete types do not', () => {
    expect(typesCompatible('string', 'string')).toBe(true);
    expect(typesCompatible('', 'string')).toBe(true);
    expect(typesCompatible('any', 'number')).toBe(true);
    expect(typesCompatible('string', 'number')).toBe(false);
  });
});

// A kind that declares the names a run writes stores each value as an override, not among the run's own values.
describe('a run whose kind declares the names it writes', () => {
  const declared = (values: Record<string, unknown>) =>
    ({ InheritedOverrides: { kind: { SourceId: 'kind', SourceName: 'NodeRunKind', Properties: values } } });

  function overriddenRun() {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, overrides: Record<string, unknown>, own: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: own, ...declared(overrides) };
      things.push(t);
      return t;
    };
    const logsStep = T('logsStep', {}, playing(ROLE.HoldsNodeRun));
    const pipeline = T('Discover a site', {});
    const runs = T('runs', {}, playing(ROLE.RunOf));
    const run = T('PipelineRun', { status: 'failed', startedUtc: '2030-06-01T12:00:00Z', error: 'stopped mid-call', requestId: 'request 7' });
    things.push({ Id: 'run-kind', Name: 'RunKind', Properties: playing(ROLE.PipelineRun), IsArchetype: true });
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: run.Id, PredicateId: 'is', TargetId: 'run-kind', Properties: {} });
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: run.Id, PredicateId: runs.Id, TargetId: pipeline.Id, Properties: {} });
    things.push({ Id: 'is', Name: 'is', Properties: {} });
    things.push({ Id: 'runs-box', Name: 'runsBox', Properties: playing(ROLE.NodeRunOf) }, { Id: 'node-fetch', Name: 'Fetch', Properties: {} });
    const aggregate = T('NodeRun Fetch', { status: 'interrupted' });
    const item = T('NodeRun Fetch #0', { status: 'succeeded', index: '0', total: '2' });
    for (const nodeRun of [aggregate, item]) {
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: nodeRun.Id, Properties: {} });
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: nodeRun.Id, PredicateId: 'runs-box', TargetId: 'node-fetch', Properties: {} });
    }
    return { model: new PipelineModel(...withRoles(things, relationships)), run, pipeline };
  }

  it('reads the run, node-run and item values held as overrides', () => {
    const { model, run, pipeline } = overriddenRun();

    expect(model.runStatus(run.Id)).toBe('failed');
    expect(model.nodeRunStatuses(run.Id)).toEqual({ 'node-fetch': 'interrupted' });
    expect(model.nodeRunProgress(run.Id)).toEqual({ 'node-fetch': { done: 1, reached: 1, spreadOver: 2 } });
    expect(model.runsOf(pipeline.Id)).toEqual([{ runId: run.Id, status: 'failed', startedUtc: '2030-06-01T12:00:00Z', requestId: 'request 7' }]);
    expect(model.runsARestartStopped()).toEqual([
      { runId: run.Id, pipelineName: 'Discover a site', startedUtc: '2030-06-01T12:00:00Z', reason: 'stopped mid-call' },
    ]);
  });

  it('takes a live value, filed among own values, over the override it replaces', () => {
    const things: VosThing[] = [
      { Id: 'logs-step', Name: 'logsStep', Properties: playing(ROLE.HoldsNodeRun) },
      { Id: 'run', Name: 'PipelineRun', Properties: {} },
      { Id: 'node-run', Name: 'NodeRun Fetch', Properties: { status: 'succeeded' }, ...declared({ status: 'running' }) },
      { Id: 'runs-box', Name: 'runsBox', Properties: playing(ROLE.NodeRunOf) },
      { Id: 'node-fetch', Name: 'Fetch', Properties: {} },
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: '', SubjectId: 'run', PredicateId: 'logs-step', TargetId: 'node-run', Properties: {} },
      { Id: 'r2', Name: '', SubjectId: 'node-run', PredicateId: 'runs-box', TargetId: 'node-fetch', Properties: {} },
    ];

    expect(new PipelineModel(...withRoles(things, relationships)).nodeRunStatuses('run')).toEqual({ 'node-fetch': 'succeeded' });
  });
});

describe('run animation source', () => {
  it('reads overall run status and per-node status from the live model, leaving out the run of a deleted node', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const logsStep = T('logsStep', playing(ROLE.HoldsNodeRun));
    const run = T('PipelineRun abc', { status: 'running' });
    const runsBox = T('runsBox', playing(ROLE.NodeRunOf)), generate = T('Generate'), echo = T('Echo');
    const nr1 = T('NodeRun Generate', { status: 'succeeded' });
    const nr2 = T('NodeRun Echo', { status: 'running' });
    const ofADeletedNode = T('NodeRun Tidy', { status: 'failed', error: 'its node is deleted' });
    relationships.push({ Id: 'rr3', Name: '', SubjectId: nr1.Id, PredicateId: runsBox.Id, TargetId: generate.Id, Properties: {} });
    relationships.push({ Id: 'rr4', Name: '', SubjectId: nr2.Id, PredicateId: runsBox.Id, TargetId: echo.Id, Properties: {} });
    relationships.push({ Id: 'rr5', Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: ofADeletedNode.Id, Properties: {} });
    relationships.push({ Id: 'rr1', Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: nr1.Id, Properties: {} });
    relationships.push({ Id: 'rr2', Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: nr2.Id, Properties: {} });

    const model = new PipelineModel(...withRoles(things, relationships));
    expect(model.runStatus(run.Id)).toBe('running');
    expect(model.nodeRunStatuses(run.Id)).toEqual({ [generate.Id]: 'succeeded', [echo.Id]: 'running' });
    expect(model.nodeRunErrors(run.Id)).toEqual({});
    expect(model.attemptCounts(run.Id)).toEqual({ [generate.Id]: 0, [echo.Id]: 0 });
    expect(model.runStatus('missing')).toBeUndefined();
    expect(model.nodeRunStatuses('missing')).toEqual({});
  });

  it('separates the aggregate ring status from per-item fan-out progress', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const logsStep = T('logsStep', playing(ROLE.HoldsNodeRun));
    const run = T('PipelineRun', { status: 'running' });
    const runsBox = T('runsBox', playing(ROLE.NodeRunOf)), score = T('Score');
    const agg = T('NodeRun Scorer', { status: 'running' }); // the node's whole record, with no index
    const i0 = T('NodeRun Scorer #0', { status: 'succeeded', index: '0', total: '3' });
    const i1 = T('NodeRun Scorer #1', { status: 'succeeded', index: '1', total: '3' });
    const i2 = T('NodeRun Scorer #2', { status: 'running', index: '2', total: '3' });
    const ofADeletedNode = T('NodeRun Tidy #0', { status: 'succeeded', index: '0', total: '3' });
    for (const nodeRun of [agg, i0, i1, i2, ofADeletedNode])
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: nodeRun.Id, Properties: {} });
    for (const nodeRun of [agg, i0, i1, i2])
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: nodeRun.Id, PredicateId: runsBox.Id, TargetId: score.Id, Properties: {} });

    const model = new PipelineModel(...withRoles(things, relationships));
    expect(model.nodeRunStatuses(run.Id)).toEqual({ [score.Id]: 'running' });        // the ring reads the whole record only
    expect(model.nodeRunProgress(run.Id)).toEqual({ [score.Id]: { done: 2, reached: 3, spreadOver: 3 } });
  });

  it('counts a node\'s progress over the items that reached it, so a node only some items reach can finish', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const logsStep = T('logsStep', playing(ROLE.HoldsNodeRun));
    const run = T('PipelineRun', { status: 'succeeded' });
    const runsBox = T('runsBox', playing(ROLE.NodeRunOf)), record = T('Record level');
    const north = T('NodeRun Record level #0', { status: 'succeeded', index: '0', total: '3' });
    const east = T('NodeRun Record level #2', { status: 'succeeded', index: '2', total: '3' });
    for (const nodeRun of [north, east]) {
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: nodeRun.Id, Properties: {} });
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: nodeRun.Id, PredicateId: runsBox.Id, TargetId: record.Id, Properties: {} });
    }

    const model = new PipelineModel(...withRoles(things, relationships));

    expect(model.nodeRunProgress(run.Id)).toEqual({ [record.Id]: { done: 2, reached: 2, spreadOver: 3 } });
  });

  it('counts an item about to run again as not done, and an item the node did not take again not at all', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: name, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const logsStep = T('logsStep', playing(ROLE.HoldsNodeRun));
    const run = T('PipelineRun', { status: 'running' });
    const runsBox = T('runsBox', playing(ROLE.NodeRunOf)), draw = T('Draw');
    const items = [
      T('NodeRun Draw #0', { status: 'succeeded', index: '0', total: '2' }),
      T('NodeRun Draw #1', { status: 'trying', index: '1', total: '2' }),
      T('NodeRun Draw #2', { status: 'notTaken', index: '2', total: '3' }),
    ];
    for (const item of items) {
      relationships.push({ Id: `held ${item.Id}`, Name: '', SubjectId: run.Id, PredicateId: logsStep.Id, TargetId: item.Id, Properties: {} });
      relationships.push({ Id: `of ${item.Id}`, Name: '', SubjectId: item.Id, PredicateId: runsBox.Id, TargetId: draw.Id, Properties: {} });
    }

    const model = new PipelineModel(...withRoles(things, relationships));

    expect(model.nodeRunProgress(run.Id)).toEqual({ [draw.Id]: { done: 1, reached: 2, spreadOver: 2 } });
  });

  it('lists a pipeline\'s runs newest-first, scoped to that pipeline', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const is = T('is'), runs = T('runs', playing(ROLE.RunOf)), runArchetype = T('Execution', playing(ROLE.PipelineRun));
    const pipeA = T('Pipeline A'), pipeB = T('Pipeline B');
    const relationship = (s: string, p: string, t: string) =>
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });

    // Two runs of A at different times and one of B, which must not appear in A's history.
    const a1 = T('PipelineRun a1', { status: 'succeeded', startedUtc: '2026-06-23T10:00:00Z' });
    const a2 = T('PipelineRun a2', { status: 'failed', startedUtc: '2026-06-23T12:00:00Z', requestId: '01999a2b-0000-7000-8000-000000000001' });
    const b1 = T('PipelineRun b1', { status: 'succeeded', startedUtc: '2026-06-23T11:00:00Z' });
    for (const r of [a1, a2, b1]) relationship(r.Id, is.Id, runArchetype.Id);
    relationship(a1.Id, runs.Id, pipeA.Id);
    relationship(a2.Id, runs.Id, pipeA.Id);
    relationship(b1.Id, runs.Id, pipeB.Id);

    const model = new PipelineModel(...withRoles(things, relationships));
    const history = model.runsOf(pipeA.Id);
    expect(history.map((r) => r.runId)).toEqual([a2.Id, a1.Id]); // newest first, B excluded
    expect(history[0]).toMatchObject({ status: 'failed', startedUtc: '2026-06-23T12:00:00Z' });
    expect(history[0].requestId).toBe('01999a2b-0000-7000-8000-000000000001');
    expect(history[1].requestId).toBeUndefined();
    expect(model.runsOf('missing')).toEqual([]);
  });

  it('lists every run a restart stopped part way through a call, newest first, leaving out one a person started again', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const is = T('is'), runs = T('runs', playing(ROLE.RunOf)), logsStep = T('logsStep', playing(ROLE.HoldsNodeRun)), startedBy = T('startedBy');
    const runArchetype = T('PipelineRun', playing(ROLE.PipelineRun)), repeats = T('repeats', playing(ROLE.RepeatedRun));
    const rainfall = T('Rainfall reading'), reservoir = T('Reservoir level');
    const runsBox = T('runsBox', playing(ROLE.NodeRunOf)), gauge = T('Read the gauge');
    const relationship = (s: string, p: string, t: string) =>
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    const run = (name: string, pipeline: VosThing, startedUtc: string, status: string, nodeStatus: string, item?: string) => {
      const thing = T(name, { status, startedUtc, error: `${name} stopped` });
      relationship(thing.Id, is.Id, runArchetype.Id);
      relationship(thing.Id, runs.Id, pipeline.Id);
      const nodeRun = T(`NodeRun of ${name}`, { status: nodeStatus, ...(item === undefined ? {} : { index: item, total: '2' }) });
      relationship(thing.Id, logsStep.Id, nodeRun.Id);
      relationship(nodeRun.Id, runsBox.Id, gauge.Id);
      return thing;
    };

    const older = run('older', rainfall, '2026-11-04T10:00:00Z', 'failed', 'interrupted');
    const newer = run('newer', reservoir, '2026-11-04T12:00:00Z', 'failed', 'interrupted');
    const followedOn = run('followed on', rainfall, '2026-11-04T11:00:00Z', 'failed', 'interrupted');
    relationship(run('follow-on', reservoir, '2026-11-04T11:01:00Z', 'succeeded', 'succeeded').Id, startedBy.Id, followedOn.Id);
    const repeated = run('repeated', rainfall, '2026-11-04T09:00:00Z', 'failed', 'interrupted');
    relationship(run('again', rainfall, '2026-11-04T13:00:00Z', 'succeeded', 'succeeded').Id, repeats.Id, repeated.Id);
    run('failed on its own', rainfall, '2026-11-04T08:00:00Z', 'failed', 'failed');
    run('being carried on', rainfall, '2026-11-04T07:00:00Z', 'running', 'interrupted');
    run('an item failed', rainfall, '2026-11-04T06:00:00Z', 'failed', 'interrupted', '0');

    const model = new PipelineModel(...withRoles(things, relationships));

    expect(model.runsARestartStopped()).toEqual([
      { runId: newer.Id, pipelineName: 'Reservoir level', startedUtc: '2026-11-04T12:00:00Z', reason: 'newer stopped' },
      { runId: followedOn.Id, pipelineName: 'Rainfall reading', startedUtc: '2026-11-04T11:00:00Z', reason: 'followed on stopped' },
      { runId: older.Id, pipelineName: 'Rainfall reading', startedUtc: '2026-11-04T10:00:00Z', reason: 'older stopped' },
    ]);
  });

  it('lists a run a restart stopped whose pipeline and node have since been deleted, with nothing it does not hold', () => {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} }, { Id: 'logs-step', Name: 'logsStep', Properties: playing(ROLE.HoldsNodeRun) },
      { Id: 'run-kind', Name: 'PipelineRun', Properties: playing(ROLE.PipelineRun) },
      { Id: 'run', Name: 'Run', Properties: { status: 'failed' } },
      { Id: 'node-run', Name: 'NodeRun', Properties: { status: 'interrupted' } },
    ];
    const relationships: VosRelationship[] = [
      { Id: 'r1', Name: '', SubjectId: 'run', PredicateId: 'is', TargetId: 'run-kind', Properties: {} },
      { Id: 'r2', Name: '', SubjectId: 'run', PredicateId: 'logs-step', TargetId: 'node-run', Properties: {} },
    ];

    const model = new PipelineModel(...withRoles(things, relationships));

    expect(model.runsARestartStopped()).toEqual([{ runId: 'run', pipelineName: '', startedUtc: '', reason: '' }]);
  });
});

function modelWithUnboundJoins(): PipelineModel {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  let n = 0;
  const T = (id: string, properties: Record<string, unknown> = {}) => { things.push({ Id: id, Name: id, Properties: properties }); };
  const R = (subject: string, predicate: string, target: string) =>
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
  const port = (id: string, direction: 'in' | 'out') => {
    T(id, { portName: id, direction, type: 'any', required: 'false' });
    R(id, 'is', 'Socket');
  };

  T('is'); T('has'); T('of');
  T('containsBox', playing(ROLE.HoldsBox)); T('containsPort', playing(ROLE.HoldsPort));
  T('dialsThrough', playing(ROLE.CallsThrough)); T('servedBy', playing(ROLE.RunsOn));
  T('containsWire', playing(ROLE.HoldsWire)); T('containsPath', playing(ROLE.HoldsPath));
  T('logsStep', playing(ROLE.HoldsNodeRun)); T('logsTry', playing(ROLE.HoldsAttempt)); T('runs', playing(ROLE.RunOf));
  T('runsBox', playing(ROLE.NodeRunOf));
  T('carries', playing(ROLE.WirePredicate)); T('takesFrom', playing(ROLE.InputConnector)); T('deliversTo', playing(ROLE.OutputConnector));
  T('notifies', playing(ROLE.NotifiedConnection)); T('settledBy', playing(ROLE.CompletionRange)); T('produced', playing(ROLE.ProducedThing));
  T('Workflow', playing(ROLE.Pipeline)); T('Step', playing(ROLE.PipelineNode)); T('Endpoint', playing(ROLE.Connection));
  T('Capability', playing(ROLE.Service)); T('Socket', playing(ROLE.Port)); T('Link', playing(ROLE.PipelineWire));
  T('Branch', playing(ROLE.DecisionPath)); T('Execution', playing(ROLE.PipelineRun)); T('Try', playing(ROLE.Attempt));

  T('gauge service'); R('gauge service', 'is', 'Capability');
  port('gauge.reading', 'out'); R('gauge service', 'containsPort', 'gauge.reading');
  port('gauge.stray', 'out'); R('gauge service', 'has', 'gauge.stray');
  T('settled');
  for (const [connection, along] of [['gauge', 'servedBy'], ['stray', 'has']]) {
    T(connection, { Subdomain: connection }); R(connection, 'is', 'Endpoint');
    R(connection, along, 'gauge service'); R(connection, 'settledBy', 'settled');
    T(`${connection} records`); R(`${connection} records`, 'notifies', connection);
  }

  T('pipeline'); R('pipeline', 'is', 'Workflow');
  T('box'); R('box', 'is', 'Step'); R('pipeline', 'containsBox', 'box'); R('box', 'dialsThrough', 'gauge');
  T('stray box'); R('stray box', 'is', 'Step'); R('pipeline', 'has', 'stray box');
  T('next box'); R('next box', 'is', 'Step');
  port('box.own', 'out'); R('box', 'containsPort', 'box.own');
  port('box.stray', 'out'); R('box', 'has', 'box.stray');
  port('next.in', 'in');
  T('choice'); R('choice', 'is', 'Branch'); R('box', 'containsPath', 'choice');
  T('stray choice'); R('stray choice', 'is', 'Branch'); R('box', 'has', 'stray choice');
  for (const [wire, along] of [['wire', 'containsWire'], ['stray wire', 'has']]) {
    T(wire); R(wire, 'is', 'Link'); R('box', along, wire);
    R(wire, 'carries', 'next box'); R(wire, 'takesFrom', 'box.own'); R(wire, 'deliversTo', 'next.in');
  }

  T('run', { status: 'failed', startedUtc: '2026-12-01T10:00:00Z' }); R('run', 'is', 'Execution'); R('run', 'runs', 'pipeline');
  T('stray run', { status: 'failed', startedUtc: '2026-12-01T11:00:00Z' }); R('stray run', 'is', 'Execution'); R('stray run', 'of', 'pipeline');
  T('box record', { status: 'interrupted' }); R('run', 'logsStep', 'box record'); R('box record', 'runsBox', 'box');
  T('stray record', { status: 'interrupted' }); R('run', 'has', 'stray record'); R('stray record', 'runsBox', 'next box');
  T('record of a stray', { status: 'interrupted' }); R('run', 'logsStep', 'record of a stray'); R('record of a stray', 'of', 'next box');
  T('item record', { status: 'succeeded', index: '0', total: '2' }); R('run', 'logsStep', 'item record'); R('item record', 'runsBox', 'box');
  T('stray item record', { status: 'succeeded', index: '1', total: '2' }); R('run', 'has', 'stray item record'); R('stray item record', 'runsBox', 'box');
  T('attempt', { number: '1', status: 'failed' }); R('attempt', 'is', 'Try'); R('box record', 'logsTry', 'attempt');
  T('stray attempt', { number: '2', status: 'failed' }); R('stray attempt', 'is', 'Try'); R('box record', 'has', 'stray attempt');
  T('reading'); R('box record', 'produced', 'reading'); R('stray run', 'has', 'box record');

  return new PipelineModel(...withRoles(things, relationships));
}

describe('a join along a predicate named has or of that no role binds is not read', () => {
  const model = modelWithUnboundJoins();

  it('reads a pipeline’s boxes along the predicate the box-holding role binds', () => {
    expect(loadPipeline('pipeline', model)!.nodes.map((node) => node.id)).toEqual(['box']);
  });

  it('reads a box’s choices along the predicate the path-holding role binds', () => {
    expect(model.choicesOf('box').map((choice) => choice.id)).toEqual(['choice']);
  });

  it('reads a kind’s ports, and a box’s own, along the predicate the port-holding role binds', () => {
    expect(model.resolvePorts('gauge service').map((port) => port.portId)).toEqual(['gauge.reading']);
    expect(model.ownPortRelationships('box').map((port) => port.portId)).toEqual(['box.own']);
  });

  it('offers only a connection that reaches its service along the predicate the service-reaching role binds', () => {
    expect(model.connections().map((connection) => [connection.connectionId, connection.serviceId])).toEqual([['gauge', 'gauge service']]);
  });

  it('names the service a catalyst row binds only along the predicate the service-reaching role binds', () => {
    const rows = model.catalystConnections();
    expect(rows.map((row) => [row.connectionId, row.serviceName])).toEqual([['gauge', 'gauge service'], ['stray', '']]);
  });

  it('relates through a connection only when it reaches its service along the predicate the service-reaching role binds', () => {
    expect(model.relatingOf('gauge records')).toMatchObject({ accepted: true, serviceId: 'gauge service' });
    expect(model.relatingOf('stray records')).toMatchObject({ accepted: false, refusal: 'connectionBindsNoService' });
  });

  it('draws only a wire the box holds along the predicate the wire-holding role binds', () => {
    expect(model.outgoingWires('box').map((wire) => wire.wireId)).toEqual(['wire']);
  });

  it('reads a run’s box records along the predicate the box-record-holding role binds', () => {
    expect(model.nodeRunStatuses('run')).toEqual({ box: 'interrupted' });
    expect(model.nodeRunProgress('run')).toEqual({ box: { done: 1, reached: 1, spreadOver: 2 } });
  });

  it('reads a box record’s attempts along the predicate the attempt-holding role binds', () => {
    expect(model.attemptsOf('run', 'box').map((attempt) => attempt.number)).toEqual([1]);
    expect(model.attemptCounts('run')).toEqual({ box: 1 });
  });

  it('lists a pipeline’s runs along the predicate the run-of role binds', () => {
    expect(model.runsOf('pipeline').map((run) => run.runId)).toEqual(['run']);
  });

  it('traces a Thing to the runs that hold the record producing it along the predicate the box-record-holding role binds', () => {
    expect(model.traceOf('reading').map((run) => [run.runId, run.pipelineName])).toEqual([['run', 'pipeline']]);
  });

  it('names the pipeline of a run a restart stopped along the predicate the run-of role binds', () => {
    expect(model.runsARestartStopped()).toEqual([
      { runId: 'run', pipelineName: 'pipeline', startedUtc: '2026-12-01T10:00:00Z', reason: '' },
    ]);
  });

  it('offers a wait every predicate a kind’s members follow except `is` and those the reserved roles bind', () => {
    expect(model.predicatesFollowedFrom('Step').map((predicate) => predicate.Name)).toEqual(['has']);
  });
});

describe('loadPipeline', () => {
  it('reconstructs nodes, connections, and the wire from the model', () => {
    const { model, pipelineId } = demoModel();
    const loaded = loadPipeline(pipelineId, model)!;
    expect(loaded.name).toBe('Demo');
    expect(loaded.nodes.map((n) => n.label).sort()).toEqual(['Echo', 'Generate']);
    expect(loaded.edges).toHaveLength(1);
    const portNamed = (label: string, portId: string) =>
      loaded.nodes.find((n) => n.label === label)!.ports.find((p) => p.portId === portId)?.portName;
    expect(portNamed('Generate', loaded.edges[0].sourceHandle)).toBe('echo');
    expect(portNamed('Echo', loaded.edges[0].targetHandle)).toBe('message');
  });

  it('returns null for a non-pipeline thing', () => {
    const { model } = demoModel();
    expect(loadPipeline('does-not-exist', model)).toBeNull();
  });

  it('parses a node\'s parameterBindings property', () => {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (name: string, props: Record<string, unknown> = {}): VosThing => {
      const t = { Id: `t${++n}`, Name: name, Properties: props };
      things.push(t);
      return t;
    };
    const relationship = (s: string, p: string, t: string) =>
      relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    const is = T('is'), dialsThrough = T('dialsThrough', playing(ROLE.CallsThrough)),
      containsBox = T('containsBox', playing(ROLE.HoldsBox)), pipelineArchetype = T('Workflow', playing(ROLE.Pipeline)),
      nodeArchetype = T('Step', playing(ROLE.PipelineNode)),
      connectionArchetype = T('Endpoint', playing(ROLE.Connection));
    const conn = T('conn', { Subdomain: 'x' });
    relationship(conn.Id, is.Id, connectionArchetype.Id);
    const node = T('N', { parameterBindings: '{"message":"greeting"}' });
    relationship(node.Id, is.Id, nodeArchetype.Id);
    relationship(node.Id, dialsThrough.Id, conn.Id);
    const pipe = T('P');
    relationship(pipe.Id, is.Id, pipelineArchetype.Id);
    relationship(pipe.Id, containsBox.Id, node.Id);

    const loaded = loadPipeline(pipe.Id, new PipelineModel(...withRoles(things, relationships)))!;
    expect(loaded.nodes[0].parameterBindings).toEqual({ message: 'greeting' });
  });
});

// A value written for a name the port archetype declares is stored as an override, so reading own properties
// alone loses the saved port's name and direction, and the wire drawn from it matches nothing.
describe('a saved port is read from what it states', () => {
  const overridden = (values: Record<string, unknown>): VosThing['InheritedOverrides'] => ({
    'arch-port': { SourceId: 'arch-port', SourceName: 'Socket', Properties: values },
  });

  function modelWithASavedPort() {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (id: string, name: string, props: Record<string, unknown> = {}, overrides?: VosThing['InheritedOverrides']) =>
      things.push({ Id: id, Name: name, Properties: props, ...(overrides ? { InheritedOverrides: overrides } : {}) });
    const R = (s: string, p: string, t: string) => relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    T('is', 'is'); T('contains-port', 'containsPort', playing(ROLE.HoldsPort));
    T('arch-port', 'Socket', { ...playing(ROLE.Port), portName: '', direction: '', type: '', required: false });
    T('arch-node', 'Step', playing(ROLE.PipelineNode));
    T('N1', 'Start'); R('N1', 'is', 'arch-node');
    T('P1', 'subject', {}, overridden({ portName: 'subject', direction: 'out', type: 'any', required: false }));
    R('P1', 'is', 'arch-port'); R('N1', 'contains-port', 'P1');
    return new PipelineModel(...withRoles(things, relationships));
  }

  it('reads a port name and direction stated in the override store', () => {
    const port = modelWithASavedPort().ownPortRelationships('N1')[0].port;
    expect(port.portName).toBe('subject');
    expect(port.direction).toBe('out');
    expect(port.type).toBe('any');
  });

  it('states nothing for a Thing the model does not hold', () => {
    expect(modelWithASavedPort().stated('nobody')).toEqual({});
  });

  it('takes the archetype a role binds as the archetype, never one of its members', () => {
    const model = modelWithASavedPort();
    expect(model.boundTo(ROLE.Port)).toBe('arch-port');
    expect(model.thingsOf(ROLE.Port).map((t) => t.Id)).toEqual(['P1']);
  });
});

// A model built from templates declares the predicate and draws nothing, so the first wire anyone draws on
// it is saved along a predicate nothing has used yet.
describe('the wire predicate before any wire is drawn', () => {
  function vocabularyAndNoWire(carries: Record<string, unknown>) {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (id: string, name: string, props: Record<string, unknown> = {}) => things.push({ Id: id, Name: name, Properties: props });
    const R = (s: string, p: string, t: string) => relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    T('is', 'is');
    T('arch-wire', 'Link', playing(ROLE.PipelineWire));
    T('carries', 'carries', carries); R('carries', 'is', 'arch-wire');
    return new PipelineModel(...withRoles(things, relationships));
  }

  it('finds the predicate the wire predicate role binds', () => {
    expect(vocabularyAndNoWire(playing(ROLE.WirePredicate)).boundTo(ROLE.WirePredicate)).toBe('carries');
  });

  it('takes nothing of the wire kind for the predicate where the model binds no wire predicate role', () => {
    expect(vocabularyAndNoWire({}).boundTo(ROLE.WirePredicate)).toBeUndefined();
  });
});

describe('what a node chose, and what a choice may compare with', () => {
  function offeringModel(): PipelineModel {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (id: string, name: string, props: Record<string, unknown> = {}) => things.push({ Id: id, Name: name, Properties: props });
    const R = (s: string, p: string, t: string) => relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    T('is', 'is');
    T('offers', 'proposes', playing(ROLE.Choice));
    T('strategy', 'strategy'); T('limit', 'limit');
    T('S1', 'Nearest first'); T('S2', 'Cheapest first'); T('LOOSE', 'Never offered');
    R('strategy', 'offers', 'S1'); R('strategy', 'offers', 'S2');
    T('N1', 'Decide'); R('N1', 'offers', 'S2'); R('N1', 'offers', 'LOOSE');
    T('STRATEGY', 'Strategy'); T('TACTIC', 'Tactic'); T('OTHER', 'Unrelated kind');
    things.find((thing) => thing.Id === 'STRATEGY')!.IsArchetype = true;
    things.find((thing) => thing.Id === 'TACTIC')!.IsArchetype = true;
    R('S1', 'is', 'STRATEGY'); R('S2', 'is', 'STRATEGY'); R('TACTIC', 'is', 'STRATEGY'); R('LOOSE', 'is', 'TACTIC');
    R('N1', 'is', 'OTHER');
    return new PipelineModel(...withRoles(things, relationships));
  }
  const inPort = (portId: string) => ({ portId, portName: portId, direction: 'in' as const, type: 'any', required: false });
  const outPort = (portId: string) => ({ ...inPort(portId), direction: 'out' as const });

  it('keys what the node chose by the in port offering it, and leaves out a Thing no port offers', () => {
    expect(offeringModel().chosenForEachInPort('N1', [inPort('strategy'), inPort('limit')])).toEqual({ strategy: 'S2' });
  });

  it('names the kinds the in ports offer once each, and not what an out port or the node reaches', () => {
    expect(offeringModel().kindsOffered([inPort('strategy'), inPort('limit'), outPort('N1')])).toEqual(['STRATEGY']);
  });

  it('lists every Thing of the kinds through the chain of kinds, never a kind itself', () => {
    expect(offeringModel().thingsOfKinds(['STRATEGY']).map((thing) => thing.Id).sort()).toEqual(['LOOSE', 'S1', 'S2']);
    expect(offeringModel().thingsOfKinds([])).toEqual([]);
  });
});

describe('what a choice does, when to use it and what it applies to', () => {
  function explainedModel(appliesToRole: Record<string, unknown> = playing(ROLE.ChoiceAppliesTo)): PipelineModel {
    const things: VosThing[] = [
      { Id: 'suits', Name: 'suits', Properties: appliesToRole },
      { Id: 'other', Name: 'other', Properties: {} },
      {
        Id: 'driest', Name: 'DriestYear',
        Properties: {
          explanation: JSON.stringify({ en: 'Sizes for the driest year.', nl: 'Rekent met het droogste jaar.' }),
          whenToUse: JSON.stringify({ en: 'The site has no other supply.' }),
          example: 'not words by language',
        },
      },
      { Id: 'average', Name: 'AverageYear', Properties: {} },
      { Id: 'north', Name: 'North catchment', Properties: {} },
    ];
    const relate = (Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
      ({ Id, Name: '', SubjectId, PredicateId, TargetId, Properties: {} });
    return new PipelineModel(...withRoles(things, [
      relate('r1', 'driest', 'suits', 'north'), relate('r2', 'driest', 'suits', 'east'), relate('r3', 'driest', 'other', 'average'),
    ]));
  }

  it('reads each text in the reader\'s language, in English where that language has none, and leaves out what is not worded', () => {
    expect(explainedModel().textsOf('driest', 'nl')).toEqual({
      explanation: 'Rekent met het droogste jaar.', whenToUse: 'The site has no other supply.',
    });
    expect(explainedModel().textsOf('average', 'nl')).toEqual({});
  });

  it('counts every Thing a choice applies to, also one the page does not hold, in the order of their identifiers', () => {
    expect(explainedModel().choiceAppliesTo('driest')).toEqual(['east', 'north']);
    expect(explainedModel().choiceAppliesTo('average')).toEqual([]);
  });

  it('finds nothing a choice applies to where the model binds no such predicate', () => {
    expect(explainedModel({}).choiceAppliesTo('driest')).toEqual([]);
  });
});

describe('what a wait box may wait for and follow', () => {
  function stateModel(): PipelineModel {
    const things: VosThing[] = [];
    const relationships: VosRelationship[] = [];
    let n = 0;
    const T = (id: string, name: string, props: Record<string, unknown> = {}) => things.push({ Id: id, Name: name, Properties: props });
    const R = (s: string, p: string, t: string) => relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
    T('is', 'is');
    T('RANGE', 'Condition', playing(ROLE.Range));
    T('judges', 'appliesTo', playing(ROLE.JudgedThing));
    T('ROOT', 'Verb', playing(PREDICATE_ROLE_ID));
    T('SITE', 'Site'); T('SUBMISSION', 'Submission');
    things.find((thing) => thing.Id === 'RANGE')!.IsArchetype = true;
    things.find((thing) => thing.Id === 'SITE')!.IsArchetype = true;
    things.find((thing) => thing.Id === 'SUBMISSION')!.IsArchetype = true;
    T('DISCOVERED', 'Discovered'); R('DISCOVERED', 'is', 'RANGE'); R('DISCOVERED', 'judges', 'SITE');
    T('AWAITING', 'Awaiting discovery'); R('AWAITING', 'is', 'RANGE'); R('AWAITING', 'judges', 'SITE');
    T('DECIDED', 'Decided'); R('DECIDED', 'is', 'RANGE'); R('DECIDED', 'judges', 'SUBMISSION');
    T('LOOSE', 'Judging nothing'); R('LOOSE', 'is', 'RANGE');
    T('decidedBy', 'decidedBy'); R('decidedBy', 'is', 'ROOT');
    T('locatedIn', 'locatedIn'); R('locatedIn', 'is', 'ROOT');
    T('S1', 'A submission'); R('S1', 'is', 'SUBMISSION'); R('S1', 'decidedBy', 'DECIDED');
    return new PipelineModel(...withRoles(things, relationships));
  }

  it('lists every declared state with the kind it judges, by kind and then name', () => {
    expect(stateModel().declaredStates().map((state) => [state.judgedKindName, state.name])).toEqual([
      ['', 'Judging nothing'], ['Site', 'Awaiting discovery'], ['Site', 'Discovered'], ['Submission', 'Decided'],
    ]);
  });

  it('offers the predicates relationships from Things of the judged kind run along, leaving out is and has', () => {
    expect(stateModel().predicatesFollowedFrom('SUBMISSION').map((predicate) => predicate.Name)).toEqual(['decidedBy']);
  });

  it('offers every Predicate where nothing of the judged kind relates to anything, or no kind is judged', () => {
    const model = stateModel();
    expect(model.predicatesFollowedFrom('SITE').map((predicate) => predicate.Name)).toEqual(['decidedBy', 'locatedIn']);
    expect(model.predicatesFollowedFrom(undefined).map((predicate) => predicate.Name)).toEqual(['decidedBy', 'locatedIn']);
  });
});

describe('how often a cadence comes due', () => {
  function cadences(...held: [string, Partial<VosThing>][]) {
    const things: VosThing[] = [
      { Id: 'is', Name: 'is', Properties: {} },
      { Id: 'arch-cadence', Name: 'Metronome', Properties: playing(ROLE.Cadence), IsArchetype: true },
    ];
    const relationships: VosRelationship[] = [];
    for (const [id, thing] of held) {
      things.push({ Id: id, Name: id, Properties: {}, ...thing });
      relationships.push({ Id: `r-${id}`, Name: '', SubjectId: id, PredicateId: 'is', TargetId: 'arch-cadence', Properties: {} });
    }
    return new PipelineModel(...withRoles(things, relationships)).cadences();
  }

  it('reads the interval a cadence states in its override store, where a value its archetype declares lands', () => {
    expect(cadences(['hourly', {
      InheritedOverrides: { 'arch-cadence': { SourceId: 'arch-cadence', SourceName: 'Metronome', Properties: { intervalMinutes: 60 } } },
    }])).toEqual([{ id: 'hourly', name: 'hourly', everyMinutes: 60 }]);
  });

  it('reads no interval where a cadence states none, or one that is not a positive number', () => {
    expect(cadences(['none', {}], ['zero', { Properties: { intervalMinutes: 0 } }], ['word', { Properties: { intervalMinutes: 'often' } }])
      .map((cadence) => cadence.everyMinutes)).toEqual([0, 0, 0]);
  });
});

describe('the pages that edit a kind outside the console', () => {
  it('are read off the pipeline model as off any other', () => {
    const model = new PipelineModel(...modelWithOutsideEditors(
      [{ Id: 'a note', Name: 'a note', Properties: { address: '/notes/{id}' } }],
      [{ Id: 'r', SubjectId: 'Spring', PredicateId: 'tendedIn', TargetId: 'a note', Properties: {} }],
    ));

    expect(outsideEditorLinks('spring one', model, 'en')).toEqual([
      { pageId: 'SpringLedger', page: 'Spring ledger', address: '/springs/spring%20one' },
    ]);
  });
});
