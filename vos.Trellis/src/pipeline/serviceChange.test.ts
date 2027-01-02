import { describe, it, expect } from 'vitest';
import type { PortInformation } from './model';
import { modelWithServices } from './services.test.fixture';
import { serviceChange, servicesOffered } from './serviceChange';

const model = modelWithServices();
const connections = model.connections();
const connection = (name: string) => connections.find((candidate) => candidate.connectionId === name)!;
const boxCalling = (name: string, changes: Partial<Parameters<typeof serviceChange>[0]> = {}) =>
  ({ id: 'box', label: name, connectionId: name, ports: connection(name).ports, ...changes });
const port = (portId: string, portName: string, direction: 'in' | 'out', type = 'object'): PortInformation =>
  ({ portId, portName, direction, type, required: false });
const PLAN = { id: 'plan', label: 'Plan calls', ports: [port('plan.copies', 'copies', 'out')] };
const RECORD = { id: 'record', label: 'Record results', ports: [port('record.resolved', 'resolved', 'in'), port('record.call', 'call', 'in')] };
const wire = (id: string, source: string, sourceHandle: string, target: string, targetHandle: string) => ({ id, source, sourceHandle, target, targetHandle });

const changeTo = (name: string, box: ReturnType<typeof boxCalling>, edges: ReturnType<typeof wire>[] = []) =>
  serviceChange(box, { nodes: [PLAN, box, RECORD], edges }, connection(box.connectionId), connection(name), model);

describe('the wires of a box given another service', () => {
  const copies = [
    wire('into-copy', 'plan', 'plan.copies', 'box', 'CopyReading.in.copy'),
    wire('outcome', 'box', 'CopyReading.out.outcome', 'record', 'record.resolved'),
    wire('call', 'box', 'CopyReading.out.call', 'record', 'record.call'),
  ];

  it('stay on a port of the same name and direction, and come loose where the new service has none', () => {
    const change = changeTo('FetchReading', boxCalling('CopyReading'), copies);

    expect(change.edges.map((edge) => [edge.id, edge.sourceHandle, edge.targetHandle])).toEqual([
      ['into-copy', 'plan.copies', 'CopyReading.in.copy'],
      ['outcome', 'FetchReading.out.outcome', 'record.resolved'],
      ['call', 'CopyReading.out.call', 'record.call'],
    ]);
    expect(change.wiresKept).toBe(1);
    expect(change.looseWires).toEqual([
      { id: 'into-copy', from: 'Plan calls.copies', to: 'CopyReading.copy' },
      { id: 'call', from: 'CopyReading.call', to: 'Record results.call' },
    ]);
  });

  it('all stay between two services with the same inputs and outputs', () => {
    const edges = [
      wire('in', 'plan', 'plan.copies', 'box', 'MeasureSpring.in.subject'),
      wire('out', 'box', 'MeasureSpring.out.subject', 'record', 'record.resolved'),
    ];
    const change = changeTo('MeasureReservoir', boxCalling('MeasureSpring'), edges);

    expect(change.edges.map((edge) => [edge.sourceHandle, edge.targetHandle])).toEqual([
      ['plan.copies', 'MeasureReservoir.in.subject'], ['MeasureReservoir.out.subject', 'record.resolved'],
    ]);
    expect(change.looseWires).toEqual([]);
  });

  it('come loose where the name matches and the type does not', () => {
    const change = changeTo('CountReadings', boxCalling('MeasureSpring'), [wire('in', 'plan', 'plan.copies', 'box', 'MeasureSpring.in.subject')]);

    expect(change.edges[0].targetHandle).toBe('CountReadings.in.subject');
    expect(change.looseWires.map((loose) => loose.id)).toEqual(['in']);
  });

  it('attach again when a later service has the port an earlier change lost', () => {
    const first = changeTo('FetchReading', boxCalling('CopyReading'), copies);
    const between = { ...boxCalling('FetchReading'), ...first.settings };
    const back = serviceChange(between, { nodes: [PLAN, between, RECORD], edges: first.edges }, connection('FetchReading'), connection('CopyReading'), model);

    expect(back.edges).toEqual(copies);
    expect(back.looseWires).toEqual([]);
  });

  it('leave every wire between other boxes as it was', () => {
    const elsewhere = wire('elsewhere', 'plan', 'plan.copies', 'record', 'record.resolved');

    expect(changeTo('FetchReading', boxCalling('CopyReading'), [elsewhere]).edges[0]).toBe(elsewhere);
  });
});

describe('the settings of a box given another service', () => {
  const settled = boxCalling('MeasureSpring', {
    parameterBindings: { subject: 'spring', method: 'how' },
    standsForIds: ['ranges'],
    fixedValues: { region: { typeInfo: 'vos.String', value: 'north' }, wording: { typeInfo: 'vos.String', value: '{"de":"Messen"}' } },
    choices: [{ id: 'dry', name: 'dry', when: 'outputs.subject.level = 0', comparesWith: [] }, { id: 'any', name: 'any', when: ' ', comparesWith: [] }],
  });

  it('keep a run parameter of an input the new service has, and name each one removed', () => {
    const change = changeTo('CountReadings', settled);

    expect(change.settings.parameterBindings).toEqual({ subject: 'spring' });
    expect(change.removed).toContainEqual({ kind: 'parameter', port: 'method', value: 'how' });
  });

  it('keep a chosen Thing only where the new service offers it', () => {
    const chose = (thingId: string) => changeTo('MeasureReservoir', boxCalling('MeasureSpring', { chosen: { 'MeasureSpring.in.method': thingId } }));

    expect(chose('by-gauge').settings.chosen).toEqual({ 'MeasureReservoir.in.method': 'by-gauge' });
    expect(chose('by-gauge').removed).toEqual([]);
    expect(chose('by-hand').settings.chosen).toEqual({});
    expect(chose('by-hand').removed).toEqual([{ kind: 'chosen', port: 'method', thingId: 'by-hand' }]);
  });

  it('lose what the old service worked by and the values sent with its calls, but not the box\'s own label in other languages', () => {
    const change = changeTo('MeasureReservoir', settled);

    expect(change.settings.standsForIds).toBeUndefined();
    expect(change.settings.fixedValues).toEqual({
      region: { typeInfo: 'vos.String', value: null }, wording: { typeInfo: 'vos.String', value: '{"de":"Messen"}' },
    });
    expect(change.removed).toEqual([{ kind: 'worksBy', thingId: 'ranges' }, { kind: 'fixedValue', name: 'region' }]);
  });

  it('keep a state waited for through an input the new service has, with its limit', () => {
    const waiting = { waitsFor: 'flowing', awaitsThrough: 'MeasureSpring.in.method', fixedValues: { waitsAtMostMinutes: { typeInfo: 'vos.Integer' as const, value: 30 } } };
    const kept = changeTo('MeasureReservoir', boxCalling('MeasureSpring', waiting));
    const lost = changeTo('CountReadings', boxCalling('MeasureSpring', waiting));

    expect([kept.settings.waitsFor, kept.settings.awaitsThrough]).toEqual(['flowing', 'MeasureReservoir.in.method']);
    expect(kept.settings.fixedValues!.waitsAtMostMinutes.value).toBe(30);
    expect(kept.removed).toEqual([]);
    expect([lost.settings.waitsFor, lost.settings.awaitsThrough]).toEqual([undefined, undefined]);
    expect(lost.removed).toEqual([{ kind: 'waitsFor', thingId: 'flowing' }, { kind: 'fixedValue', name: 'waitsAtMostMinutes' }]);
  });

  it('all stay when the same service is called through another connection', () => {
    const change = changeTo('MeasureSpringSlowly', settled);

    expect(change.removed).toEqual([]);
    expect(change.settings.standsForIds).toEqual(['ranges']);
    expect(change.choicesToCheck).toEqual([]);
    expect(change.settings.connectionId).toBe('MeasureSpringSlowly');
  });

  it('name each choice whose rule may speak of the old service', () => {
    expect(changeTo('MeasureReservoir', settled).choicesToCheck).toEqual(['dry']);
  });

  it('give the box the new name only where nobody typed one', () => {
    expect(changeTo('MeasureReservoir', settled).settings.label).toBe('MeasureReservoir');
    expect(changeTo('MeasureReservoir', { ...settled, label: 'North spring' }).settings.label).toBe('North spring');
  });
});

describe('the services offered to a box', () => {
  it('are every other connection, those that keep every wire first', () => {
    const box = boxCalling('MeasureSpring');
    const edges = [
      wire('in', 'plan', 'plan.copies', 'box', 'MeasureSpring.in.subject'),
      wire('out', 'box', 'MeasureSpring.out.subject', 'record', 'record.resolved'),
    ];
    const offered = servicesOffered(box, { nodes: [PLAN, box, RECORD], edges }, connections, model);

    expect(offered.map((change) => [change.connection.connectionId, change.looseWires.length])).toEqual([
      ['MeasureReservoir', 0], ['MeasureSpringSlowly', 0], ['CountReadings', 1], ['CopyReading', 2], ['FetchReading', 2],
    ]);
  });
});
