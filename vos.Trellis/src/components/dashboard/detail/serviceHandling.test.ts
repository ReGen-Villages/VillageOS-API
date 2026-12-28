import { describe, it, expect } from 'vitest';
import { buildModelIndex } from '@tendril-ui/tendril';
import { CALL_RECORD_ROLE_ID, NOTIFIED_CONNECTION_ROLE_ID } from '@tendril-ui/tendril';
import { ROLE } from '../../../pipeline/model';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { serviceEdgesOn, serviceCallsFrom, mayBeRetried, CALL_STATES } from './serviceHandling';

function thing(Id: string, Name: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing {
  return { Id, Name, Properties, IsArchetype };
}
function relationship(
  Id: string,
  SubjectId: string,
  PredicateId: string,
  TargetId: string,
  Properties: Record<string, unknown> = {},
): VosRelationship {
  return { Id, Name: Id, SubjectId, PredicateId, TargetId, Properties };
}

/**
 * A site whose wiring is named nothing like the platform's own words: the connection archetype
 * is `Wiring`, the service archetype is `Daemon`, and the predicate binding one to the other is
 * `runs`, so only the roles can say which is which.
 *
 * `measures` is a handled predicate: it names `measures connection` through `tells`, so a relationship on it
 * calls the metering daemon there. `spring when
 * dry` is a state connection, reached by the record relationship the platform writes along `answered by`.
 * `review` is a node run waiting on the well: it is a `Stage`, and `Stage` names that same connection through `tells`,
 * so the platform answers it there.
 */
function site() {
  return buildModelIndex(
    [
      thing('is', 'is'),
      thing('binds', 'binds'),
      thing(ROLE.Connection, 'connection role'),
      thing(ROLE.Service, 'service role'),
      thing('runs', 'runs'),
      thing(ROLE.RunsOn, 'runs on role'),
      thing(NOTIFIED_CONNECTION_ROLE_ID, 'notified connection role'),
      thing(CALL_RECORD_ROLE_ID, 'call record role'),
      thing('tells', 'tells'),
      thing('wiring', 'Wiring', {}, true),
      thing('daemon', 'Daemon', {}, true),
      thing('stage', 'Stage', {}, true),
      thing('record', 'answered by'),

      thing('measures', 'measures'),
      thing('measuresConnection', 'measures connection'),
      thing('meteringService', 'metering service'),
      thing('springWhenDry', 'spring when dry'),
      thing('springService', 'spring service'),
      thing('unbound', 'nothing is bound here'),
      thing('review', 'NodeRun Review'),

      thing('catchment', 'CATCHMENT-1'),
      thing('reservoir', 'RESERVOIR-1'),
      thing('spring', 'SPRING-1'),
      thing('well', 'WELL-1'),
    ],
    [
      relationship('b1', ROLE.Connection, 'binds', 'wiring'),
      relationship('b2', ROLE.Service, 'binds', 'daemon'),
      relationship('b3', ROLE.RunsOn, 'binds', 'runs'),
      relationship('b4', NOTIFIED_CONNECTION_ROLE_ID, 'binds', 'tells'),
      relationship('b5', CALL_RECORD_ROLE_ID, 'binds', 'record'),
      relationship('w0', 'measures', 'tells', 'measuresConnection'),
      relationship('w1', 'measuresConnection', 'is', 'wiring'),
      relationship('w2', 'measuresConnection', 'runs', 'meteringService'),
      relationship('w3', 'meteringService', 'is', 'daemon'),
      relationship('w4', 'springWhenDry', 'is', 'wiring'),
      relationship('w5', 'springWhenDry', 'runs', 'springService'),
      relationship('w6', 'springService', 'is', 'daemon'),
      relationship('w7', 'unbound', 'is', 'wiring'),
      relationship('w8', 'review', 'is', 'stage'),
      relationship('w9', 'stage', 'tells', 'springWhenDry'),

      relationship('e1', 'catchment', 'measures', 'reservoir', {
        __CallState: 'Completed',
        __CallLastAttemptAt: '2026-08-27T08:09:32Z',
      }),
      relationship('e2', 'spring', 'record', 'springWhenDry', {
        __CallState: 'Failed',
        __CallLastAttemptAt: '2026-08-27T08:10:00Z',
        __CallLastError: 'no reading came back',
      }),
      relationship('e3', 'spring', 'record', 'unbound'),
      relationship('e4', 'well', 'record', 'review', {
        __CallState: 'Completed',
        __CallLastAttemptAt: '2026-08-27T08:11:00Z',
      }),
    ],
  );
}

/** The stamps as the platform hands them back, keyed the way the hook keys its reads. */
function stampsFrom(index: ReturnType<typeof site>): Map<string, VosRelationship> {
  return new Map(index.relationships.map((edge) => [edge.Id, edge]));
}

describe('serviceEdgesOn', () => {
  it('names the service a handled edge reaches, from the subject the platform called it for', () => {
    const [edge] = serviceEdgesOn('catchment', site());

    expect(edge.serviceName).toBe('metering service');
    expect(edge.serviceId).toBe('meteringService');
    expect(edge.connectionName).toBe('measures connection');
    expect(edge.relationshipId).toBe('e1');
  });

  it('names the service the connection runs on, not another Service the connection reaches first', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('has', 'has'), thing('displayService', 'display service')],
      [relationship('w16', 'displayService', 'is', 'daemon'), relationship('w17', 'measuresConnection', 'has', 'displayService'),
        ...base.relationships],
    );

    expect(serviceEdgesOn('catchment', index).map((edge) => edge.serviceId)).toEqual(['meteringService']);
  });

  it('follows a handled predicate to the connection its archetype names', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('meter', 'Meter', {}, true)],
      [...base.relationships.filter((edge) => edge.Id !== 'w0'), relationship('w13', 'measures', 'is', 'meter'),
        relationship('w14', 'meter', 'tells', 'measuresConnection')],
    );

    expect(serviceEdgesOn('catchment', index).map((edge) => edge.connectionName)).toEqual(['measures connection']);
  });

  it('calls a handled predicate that names no connection through itself, as the platform does', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values()],
      [...base.relationships.filter((edge) => edge.Id !== 'w0'), relationship('w15', 'measures', 'is', 'wiring')],
    );

    expect(serviceEdgesOn('catchment', index).map((edge) => edge.connectionName)).toEqual(['measures']);
  });

  it('leaves the other end of a handled edge out: the work was done on the subject alone', () => {
    expect(serviceEdgesOn('reservoir', site())).toEqual([]);
  });

  it('reads a state service call through the connection the record edge points at', () => {
    const found = serviceEdgesOn('spring', site());

    expect(found.map((edge) => edge.serviceName)).toEqual(['spring service', 'nothing is bound here']);
    expect(found[0].connectionName).toBe('spring when dry');
  });

  it('follows a record edge targeting a watching Thing to the connection its archetype names', () => {
    const [edge] = serviceEdgesOn('well', site());

    expect(edge.serviceName).toBe('spring service');
    expect(edge.connectionName).toBe('spring when dry');
    expect(edge.relationshipId).toBe('e4');
  });

  it('calls a connection binding no service by its own name, rather than leaving the row nameless', () => {
    const unbound = serviceEdgesOn('spring', site()).find((edge) => edge.relationshipId === 'e3');

    expect(unbound?.serviceName).toBe('nothing is bound here');
    expect(unbound?.serviceId).toBeUndefined();
  });

  it('leaves the connection itself out: its target is the wiring, not something worked on', () => {
    expect(serviceEdgesOn('springWhenDry', site())).toEqual([]);
  });

  it('finds nothing where the model binds no connection archetype, rather than guessing at one', () => {
    const index = buildModelIndex(
      [thing('is', 'is'), thing('measures', 'measures'), thing('catchment', 'CATCHMENT-1'), thing('reservoir', 'RESERVOIR-1')],
      [relationship('e1', 'catchment', 'measures', 'reservoir', { __CallState: 'Completed' })],
    );
    expect(serviceEdgesOn('catchment', index)).toEqual([]);
  });

  it('follows a record edge to the connection the watching Thing names itself before any its archetype names', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('elsewhere', 'elsewhere when dry')],
      [...base.relationships, relationship('w10', 'elsewhere', 'is', 'wiring'), relationship('w11', 'review', 'tells', 'elsewhere')],
    );

    expect(serviceEdgesOn('well', index).map((edge) => edge.connectionName)).toEqual(['elsewhere when dry']);
  });

  it('follows an archetype chain to the connection an ancestor names', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('reviewStage', 'Review stage', {}, true)],
      [...base.relationships.filter((edge) => edge.Id !== 'w8'), relationship('w8', 'review', 'is', 'reviewStage'),
        relationship('w12', 'reviewStage', 'is', 'stage')],
    );

    expect(serviceEdgesOn('well', index).map((edge) => edge.connectionName)).toEqual(['spring when dry']);
  });

  it('lists no row for a record edge whose watching Thing names no connection', () => {
    const base = site();
    const index = buildModelIndex([...base.byId.values()], base.relationships.filter((edge) => edge.Id !== 'w9'));

    expect(serviceEdgesOn('well', index)).toEqual([]);
  });

  it('reads nothing from the marks the platform once found its service call wiring by', () => {
    const base = site();
    const marked: Record<string, Record<string, unknown>> = {
      tells: { __IsNotifiedConnectionPredicate: true },
      record: { __IsDispatchRecordPredicate: true },
    };
    const unbound = new Set([NOTIFIED_CONNECTION_ROLE_ID, CALL_RECORD_ROLE_ID]);
    const index = buildModelIndex(
      [...base.byId.values()].map((each) => (marked[each.Id] ? { ...each, Properties: marked[each.Id] } : each)),
      base.relationships.filter((edge) => !unbound.has(edge.SubjectId)),
    );

    expect(serviceEdgesOn('well', index)).toEqual([]);
    expect(serviceEdgesOn('spring', index)).toEqual([]);
  });

  it('reads the connection role from its binding, not from another relationship the role Thing holds', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('configuration', 'Configuration', {}, true)],
      [relationship('r0', ROLE.Connection, 'is', 'configuration'), ...base.relationships],
    );

    expect(serviceEdgesOn('catchment', index).map((edge) => edge.serviceName)).toEqual(['metering service']);
  });

  it('finds nothing where the connection role binds two archetypes, as neither can be the one', () => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('rival', 'Rival', {}, true)],
      [...base.relationships, relationship('b6', ROLE.Connection, 'binds', 'rival')],
    );

    expect(serviceEdgesOn('catchment', base)).not.toEqual([]);
    expect(serviceEdgesOn('catchment', index)).toEqual([]);
  });

  it.each([
    ['call record', CALL_RECORD_ROLE_ID, 'spring'],
    ['notified connection', NOTIFIED_CONNECTION_ROLE_ID, 'well'],
  ])('a role bound twice wires nothing: the %s role', (_role, roleId, subjectId) => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values(), thing('rival', 'rival predicate')],
      [...base.relationships, relationship('b6', roleId, 'binds', 'rival')],
    );

    expect(serviceEdgesOn(subjectId, base)).not.toEqual([]);
    expect(serviceEdgesOn(subjectId, index)).toEqual([]);
  });

  it.each([
    ['call record', 'record', 'spring'],
    ['notified connection', 'tells', 'well'],
  ])('a role bound to a Thing the model does not hold wires nothing: the %s role', (_role, predicateId, subjectId) => {
    const base = site();
    const index = buildModelIndex(
      [...base.byId.values()].filter((each) => each.Id !== predicateId),
      base.relationships,
    );

    expect(serviceEdgesOn(subjectId, base)).not.toEqual([]);
    expect(serviceEdgesOn(subjectId, index)).toEqual([]);
  });
});

describe('serviceCallsFrom', () => {
  it('carries the instant, the state and the words a service refused with', () => {
    const index = site();
    const [call] = serviceCallsFrom(serviceEdgesOn('spring', index).slice(0, 1), stampsFrom(index));

    expect(call.at).toBe('2026-08-27T08:10:00Z');
    expect(call.state).toBe('Failed');
    expect(call.error).toBe('no reading came back');
  });

  it('orders by when the platform last ran each, oldest first', () => {
    const index = site();
    const edges = [...serviceEdgesOn('spring', index), ...serviceEdgesOn('catchment', index)];

    expect(serviceCallsFrom(edges, stampsFrom(index)).map((d) => d.at)).toEqual([
      '2026-08-27T08:09:32Z',
      '2026-08-27T08:10:00Z',
      undefined,
    ]);
  });

  it('leaves a service call the platform holds no stamp for undated rather than inventing a time', () => {
    const [call] = serviceCallsFrom(serviceEdgesOn('catchment', site()), new Map());

    expect(call.at).toBeUndefined();
    expect(call.state).toBeUndefined();
    expect(call.serviceName).toBe('metering service');
  });
});

describe('mayBeRetried', () => {
  const call = (state?: string) => ({ relationshipId: 'record', serviceName: 'rainfall-estimator', connectionName: 'Estimate-Rainfall', state });

  it('offers a retry for a failed or blocked call and for no other state', () => {
    expect(CALL_STATES.filter((state) => mayBeRetried(call(state)))).toEqual(['Failed', 'Blocked']);
  });

  it('offers no retry for a call the platform holds no state for', () => {
    expect(mayBeRetried(call())).toBe(false);
  });
});
