import { describe, it, expect } from 'vitest';
import { validatePipeline, validateEnds, holdsARehearsal, type ValidationNode, type ValidationEdge } from './validate';
import type { NodeKind } from './model';

const port = (portName: string, direction: 'in' | 'out', required = false, portId = portName): ValidationNode['ports'][number] => ({
  portId,
  portName,
  direction,
  type: '',
  required,
});

const node = (id: string, ports: ValidationNode['ports'], parameterBindings?: Record<string, string>): ValidationNode => ({
  id,
  label: id,
  ports,
  parameterBindings,
});

describe('validatePipeline', () => {
  it('reports a required input that is neither wired nor param-bound', () => {
    const nodes = [node('a', [port('in1', 'in', true)])];
    const issues = validatePipeline(nodes, []);
    expect(issues).toHaveLength(1);
    expect(issues[0]).toMatchObject({ kind: 'unbound-required-input', nodeId: 'a', port: 'in1' });
  });

  it('accepts a required input satisfied by a wire', () => {
    const nodes = [node('src', [port('out1', 'out')]), node('dst', [port('in1', 'in', true)])];
    const edges: ValidationEdge[] = [{ source: 'src', sourceHandle: 'out1', target: 'dst', targetHandle: 'in1' }];
    expect(validatePipeline(nodes, edges)).toEqual([]);
  });

  it('accepts a required input filled by the Thing the node chose for that port', () => {
    const nodes = [{ ...node('measure', [port('method', 'in', true, 'measure.in.method')]), chosen: { 'measure.in.method': 'S2' } }];
    expect(validatePipeline(nodes, [])).toEqual([]);
  });

  it('still reports a required input when the node chose a Thing for another of its ports', () => {
    const ports = [port('method', 'in', true, 'measure.in.method'), port('unit', 'in', false, 'measure.in.unit')];
    const nodes = [{ ...node('measure', ports), chosen: { 'measure.in.unit': 'S2' } }];
    expect(validatePipeline(nodes, [])).toEqual([
      expect.objectContaining({ kind: 'unbound-required-input', nodeId: 'measure', port: 'method' }),
    ]);
  });

  it('accepts a wire from an out port whose node also has an in port of that name, telling the two apart by identifier', () => {
    const nodes = [
      node('upper', [port('text', 'in', true, 'upper.in.text'), port('text', 'out', false, 'upper.out.text')]),
      node('rev', [port('text', 'in', true, 'rev.in.text')]),
    ];
    const edges: ValidationEdge[] = [{ source: 'upper', sourceHandle: 'upper.out.text', target: 'rev', targetHandle: 'rev.in.text' }];
    expect(validatePipeline(nodes, edges)).toEqual([
      expect.objectContaining({ kind: 'unbound-required-input', nodeId: 'upper', port: 'text' }),
    ]);
  });

  it('reports a wire whose port is gone by the node and the port name it still finds', () => {
    const nodes = [node('src', [port('out1', 'out', false, 'port-7')]), node('dst', [port('in1', 'in', false, 'port-8')])];
    const edges: ValidationEdge[] = [{ source: 'src', sourceHandle: 'port-7', target: 'dst', targetHandle: 'removed-port' }];
    expect(validatePipeline(nodes, edges)).toEqual([
      expect.objectContaining({ kind: 'dangling-wire', message: expect.stringContaining('src.out1') }),
    ]);
  });

  it('accepts a required input satisfied by a param binding', () => {
    const nodes = [node('a', [port('in1', 'in', true)], { in1: 'myParam' })];
    expect(validatePipeline(nodes, [])).toEqual([]);
  });

  it('does not flag optional inputs', () => {
    const nodes = [node('a', [port('in1', 'in', false)])];
    expect(validatePipeline(nodes, [])).toEqual([]);
  });

  it('names a port its box no longer has, rather than showing an identifier', () => {
    const nodes = [node('gather', [port('levels', 'out')]), node('measure', [])];
    const edges: ValidationEdge[] = [{ source: 'gather', sourceHandle: 'levels', target: 'measure', targetHandle: 'port-9', targetPortName: 'copy' }];
    expect(validatePipeline(nodes, edges).map((issue) => issue.message))
      .toEqual(['This wire is not attached at both ends: gather.levels → measure.copy']);
  });

  it('reports a wire between two types that do not fit, and still counts the input as filled', () => {
    const typed = (portName: string, direction: 'in' | 'out', type: string) => ({ ...port(portName, direction, direction === 'in'), type });
    const nodes = [node('gather', [typed('level', 'out', 'number')]), node('measure', [typed('subject', 'in', 'object')])];
    const edges: ValidationEdge[] = [{ source: 'gather', sourceHandle: 'level', target: 'measure', targetHandle: 'subject' }];
    expect(validatePipeline(nodes, edges).map((issue) => [issue.kind, issue.message])).toEqual([
      ['wire-types-do-not-fit', 'The types of this wire do not fit: gather.level gives number, measure.subject takes object'],
    ]);
  });

  it('reports a dangling wire whose target node does not exist', () => {
    const nodes = [node('src', [port('out1', 'out')])];
    const edges: ValidationEdge[] = [{ source: 'src', sourceHandle: 'out1', target: 'ghost', targetHandle: 'in1' }];
    const issues = validatePipeline(nodes, edges);
    expect(issues).toHaveLength(1);
    expect(issues[0].kind).toBe('dangling-wire');
  });

  it('reports a dangling wire whose port does not exist on an existing node', () => {
    const nodes = [node('src', [port('out1', 'out')]), node('dst', [port('in1', 'in')])];
    const edges: ValidationEdge[] = [{ source: 'src', sourceHandle: 'nope', target: 'dst', targetHandle: 'in1' }];
    expect(validatePipeline(nodes, edges).some((i) => i.kind === 'dangling-wire')).toBe(true);
  });

  it('returns no issues for a fully-wired valid pipeline', () => {
    const nodes = [node('src', [port('out1', 'out')]), node('dst', [port('in1', 'in', true)])];
    const edges: ValidationEdge[] = [{ source: 'src', sourceHandle: 'out1', target: 'dst', targetHandle: 'in1' }];
    expect(validatePipeline(nodes, edges)).toEqual([]);
  });
});

describe('validateEnds', () => {
  const node = (id: string, kind: NodeKind, standsFor?: NonNullable<ValidationNode['standsFor']>) =>
    ({ id, label: id, ports: [], kind, standsFor });

  it('refuses a start standing for something a run cannot come from', () => {
    const issues = validateEnds([node('start', 'input', { name: 'Reporting office', kind: 'externalSystem', mayStart: false, mayEnd: false })], []);
    expect(issues).toEqual([{ kind: 'start-cannot-start', nodeId: 'start', named: 'Reporting office', message: expect.stringContaining('Reporting office') }]);
  });

  it('refuses an end standing for something a run cannot leave behind', () => {
    const issues = validateEnds([node('end', 'output', { name: 'running low', kind: 'state', mayStart: true, mayEnd: false })], []);
    expect(issues).toEqual([{ kind: 'end-cannot-end', nodeId: 'end', named: 'running low', message: expect.stringContaining('running low') }]);
  });

  it.each([
    ['an external system', 'externalSystem', "'end' is the Output node and stands for 'Reporting office'; a tell node wired on to it tells a system"],
    ['a pipeline', 'pipeline', "'end' is the Output node and stands for 'Refill'; a follow-on node wired on to it starts a pipeline"],
  ] as const)('refuses an end standing for %s in the words Phloem refuses it in', (_, kind, message) => {
    const named = kind === 'pipeline' ? 'Refill' : 'Reporting office';
    const issues = validateEnds([node('end', 'output', { name: named, kind, mayStart: kind === 'pipeline', mayEnd: false })], []);
    expect(issues).toEqual([{ kind: 'end-cannot-end', nodeId: 'end', named, message }]);
  });

  it('accepts an end standing for a kind of message a system is told, a boundary node standing for nothing, and every other kind of node', () => {
    expect(validateEnds([
      node('end', 'output', { name: 'daily digest', kind: 'messageKind', mayStart: false, mayEnd: true }),
      node('start', 'input'),
      node('tell', 'tell', { name: 'Reporting office', kind: 'externalSystem', mayStart: false, mayEnd: false }),
      node('follow', 'followOn', { name: 'Refill', kind: 'pipeline', mayStart: true, mayEnd: false }),
      node('stop', 'stop'),
      { id: 'service', label: 'Echo', ports: [] },
    ], [])).toEqual([]);
  });

  it('finds a follow-on node standing for a pipeline not yet published, whose run Phloem refuses, naming the pipeline', () => {
    const issues = validateEnds([node('next', 'followOn', { name: 'Refill', kind: 'pipeline', mayStart: true, mayEnd: false, published: false })], []);
    expect(issues).toEqual([{ kind: 'follows-on-to-a-draft', nodeId: 'next', named: 'Refill', message: expect.stringContaining('Refill') }]);
  });

  it('finds nothing once the pipeline the follow-on node stands for is published', () => {
    expect(validateEnds([node('next', 'followOn', { name: 'Refill', kind: 'pipeline', mayStart: true, mayEnd: false, published: true })], [])).toEqual([]);
  });

  it('holds back a rehearsal for every finding but a follow-on to a draft, since a rehearsal starts no other pipeline', () => {
    expect(holdsARehearsal({ kind: 'follows-on-to-a-draft' })).toBe(false);
    expect(holdsARehearsal({ kind: 'end-cannot-end' })).toBe(true);
    expect(holdsARehearsal({})).toBe(true);
  });
});

describe('a wait box before a run', () => {
  const wait = (waitsFor?: string): ValidationNode => ({
    id: 'wait', label: 'Wait until discovered', kind: 'wait', ports: [port('thing', 'in'), port('thing', 'out', false, 'thing.out')], waitsFor,
  });
  const intoTheWait: ValidationEdge = { source: 'start', sourceHandle: 'subject', target: 'wait', targetHandle: 'thing' };
  const start = node('start', [port('subject', 'out')]);

  it('reports a wait box that names no state', () => {
    expect(validatePipeline([start, wait()], [intoTheWait]).map((issue) => issue.kind)).toEqual(['wait-without-state']);
  });

  it('reports a wait box with nothing wired into its port, even one bound to a run parameter', () => {
    const bound = { ...wait('discovered'), parameterBindings: { thing: 'site' } };
    expect(validatePipeline([start, bound], []).map((issue) => issue.kind)).toEqual(['wait-without-thing']);
  });

  it('accepts a wait box that names a state and is wired', () => {
    expect(validatePipeline([start, wait('discovered')], [intoTheWait])).toEqual([]);
  });

  it.each([0, -5, 1.5])('reports a wait box that waits at most %s minutes, which is not a whole number above zero', (minutes) => {
    const limited = { ...wait('discovered'), waitsAtMostMinutes: minutes };
    expect(validatePipeline([start, limited], [intoTheWait]).map((issue) => issue.kind)).toEqual(['wait-limit-not-whole-minutes']);
  });

  it.each([0, -5, 1.5])('reports a wait box that waits at most %s real minutes, which is not a whole number above zero', (minutes) => {
    const limited = { ...wait('discovered'), waitsAtMostRealMinutes: minutes };
    expect(validatePipeline([start, limited], [intoTheWait]).map((issue) => [issue.kind, issue.message])).toEqual([[
      'wait-limit-not-whole-minutes',
      `“Wait until discovered” waits at most ${minutes} real minutes, which is not a whole number of minutes above zero.`,
    ]]);
  });

  it('accepts a wait box that waits at most a whole number of minutes', () => {
    expect(validatePipeline([start, { ...wait('discovered'), waitsAtMostMinutes: 1 }], [intoTheWait])).toEqual([]);
  });

  it('refuses a limit in model minutes on a wait box that holds one in real minutes, as the orchestrator does', () => {
    const both = { ...wait('discovered'), waitsAtMostMinutes: 5, waitsAtMostRealMinutes: 10 };

    expect(validatePipeline([start, both], [intoTheWait]).map((issue) => [issue.kind, issue.message])).toEqual([[
      'wait-limit-on-both-clocks',
      '“Wait until discovered” waits at most both model minutes and real minutes; a wait counts on one clock.',
    ]]);
    expect(validatePipeline([start, { ...wait('discovered'), waitsAtMostRealMinutes: 10 }], [intoTheWait])).toEqual([]);
  });
});

describe('a relate box before a run', () => {
  const relate = (relates?: ValidationNode['relates']): ValidationNode => ({
    id: 'relate', label: 'Work it out', kind: 'relate', ports: [port('thing', 'in'), port('thing', 'out', false, 'thing.out')],
    ...(relates ? { relates } : {}),
  });
  const intoTheRelate: ValidationEdge = { source: 'start', sourceHandle: 'subject', target: 'relate', targetHandle: 'thing' };
  const start = node('start', [port('subject', 'out')]);

  it('reports a relate box that stands for no predicate', () => {
    expect(validatePipeline([start, relate()], [intoTheRelate]).map((issue) => issue.kind)).toEqual(['relate-without-predicate']);
  });

  it('reports a relate box whose predicate the orchestrator would refuse, with the reason', () => {
    const issues = validatePipeline([start, relate({ refusal: 'it names no connection along notifies' })], [intoTheRelate]);
    expect(issues).toEqual([expect.objectContaining({ kind: 'relate-refused', nodeId: 'relate' })]);
    expect(issues[0].message).toContain('it names no connection along notifies');
  });

  it('reports a relate box with nothing wired into its port', () => {
    expect(validatePipeline([start, relate({})], []).map((issue) => issue.kind)).toEqual(['relate-without-thing']);
  });

  it('reports a relate box that waits at most a time that is not a whole number of minutes', () => {
    const limited = { ...relate({}), waitsAtMostMinutes: 1.5 };
    expect(validatePipeline([start, limited], [intoTheRelate]).map((issue) => issue.kind)).toEqual(['wait-limit-not-whole-minutes']);
  });

  it('accepts a relate box standing for a predicate the orchestrator accepts, wired, with a whole limit', () => {
    expect(validatePipeline([start, { ...relate({}), waitsAtMostMinutes: 30 }], [intoTheRelate])).toEqual([]);
  });
});

describe('the retry settings a node carries', () => {
  const retrying = (retry: ValidationNode['retry']): ValidationNode => ({ id: 'fetch', label: 'Fetch', ports: [], retry });
  const retryIssues = (retry: ValidationNode['retry']) =>
    validatePipeline([retrying(retry)], []).filter((issue) => issue.kind === 'retry-out-of-range');

  it.each([
    ['no attempt', { attempts: 0 }],
    ['part of an attempt', { attempts: 2.5 }],
    ['a pause below nothing', { attempts: 3, pauseMinutes: -1 }],
    ['a pause that shrinks', { attempts: 3, pauseGrowth: 0.5 }],
    ['a spread below nothing', { attempts: 3, pauseSpread: -0.1 }],
    ['no time to try in', { attempts: 3, tryingMinutes: 0 }],
    ['text that is no number', { attempts: 3, pauseMinutes: Number.NaN }],
  ])('reports %s, which the orchestrator refuses before anything runs', (_, retry) => {
    expect(retryIssues(retry)).toEqual([expect.objectContaining({ nodeId: 'fetch', message: expect.stringContaining('Fetch') })]);
  });

  it('accepts the bounds themselves', () => {
    expect(retryIssues({ attempts: 1, pauseMinutes: 0, pauseGrowth: 1, pauseSpread: 0, tryingMinutes: 0.5 })).toEqual([]);
  });

  it('judges no other number while the count is empty, because the orchestrator then reads none of them', () => {
    expect(retryIssues({ pauseGrowth: 0.5 })).toEqual([]);
  });
});

describe('the number of items a node runs at once', () => {
  const issuesFor = (itemsAtOnce: number | null | undefined) =>
    validatePipeline([{ id: 'fetch', label: 'Fetch', ports: [], itemsAtOnce }], [])
      .filter((issue) => issue.kind === 'items-at-once-out-of-range');

  it.each([['none', 0], ['part of an item', 1.5], ['text that is no number', Number.NaN]])(
    'reports %s, which the orchestrator refuses before anything runs', (_, itemsAtOnce) => {
      expect(issuesFor(itemsAtOnce)).toEqual([expect.objectContaining({ nodeId: 'fetch', message: expect.stringContaining('Fetch') })]);
    });

  it('accepts one, a node that states none and one whose number was cleared', () => {
    expect(issuesFor(1)).toEqual([]);
    expect(issuesFor(null)).toEqual([]);
    expect(issuesFor(undefined)).toEqual([]);
  });
});
