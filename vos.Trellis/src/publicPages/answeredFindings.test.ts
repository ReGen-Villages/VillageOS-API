import { describe, it, expect, vi } from 'vitest';
import { resolveBinding } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { findingsFrom, type FindingsAnswer } from './answeredFindings';
import type { VosRelationship, VosThing } from '@tendril-ui/tendril';

/**
 * What the intake service answers, read as the resolver reads it. The questions a loaded model
 * cannot answer are why this file exists, so each is asked here the way a widget asks it.
 */
const SITE = 'aaaaaaaa-0000-0000-0000-000000000001';
const STUDY = 'aaaaaaaa-0000-0000-0000-000000000002';
const STUDY_ARCHETYPE = 'aaaaaaaa-0000-0000-0000-000000000003';
const IS = 'aaaaaaaa-0000-0000-0000-000000000004';
const STUDIES = 'aaaaaaaa-0000-0000-0000-000000000005';

/** A Thing in the envelope the broker writes and the service passes on: a value wrapped with its type,
 *  and the write kind that says how it came to be one. */
function thing(
  Id: string,
  Name: string,
  Properties: Record<string, unknown> = {},
  States: string[] = [],
): VosThing & { States: string[] } {
  return { Id, Name, Properties, States };
}

function edge(SubjectId: string, PredicateId: string, TargetId: string): VosRelationship {
  return { Id: `${SubjectId}-${TargetId}`, Name: '', SubjectId, PredicateId, TargetId, Properties: {} };
}

function answered(over: Partial<FindingsAnswer> = {}): FindingsAnswer {
  return {
    specification: '{}',
    scopeId: SITE,
    things: [
      thing(IS, 'is'),
      thing(STUDIES, 'studies'),
      thing(STUDY_ARCHETYPE, 'SiteStudy'),
      thing(SITE, 'Willow Bend', {
        statedAreaHectares: { typeInfo: 'vos.Double', value: 24, writeKind: 'FactOnly' },
      }),
      thing(STUDY, 'Willow Bend Site Study', { percentOfConsumption: { typeInfo: 'vos.Double', value: 118 } }, [
        'EnergyNetPositive',
      ]),
    ],
    relationships: [edge(STUDY, IS, STUDY_ARCHETYPE), edge(STUDY, STUDIES, SITE)],
    ranges: {
      [STUDY]: {
        ThingId: STUDY,
        ThingName: 'Willow Bend Site Study',
        OwnRanges: [
          {
            Name: 'EnergyNetPositive',
            Criteria: 'percentOfConsumption >= 100',
            Comparisons: [{ PropertyName: 'percentOfConsumption', Operator: '>=', Value: 100 }],
          },
        ],
        InheritedRanges: [],
      } as unknown as FindingsAnswer['ranges'][string],
    },
    awaitsDiscovery: false,
    discoveryStopped: false,
    ...over,
  };
}

const reduceNothing = () => Promise.reject(new Error('This test reduces no property series.'));

function contextFor(answer: FindingsAnswer): ResolveContext {
  const findings = findingsFrom(answer, reduceNothing);
  return { index: findings.index, scopeId: findings.scopeId, compareArchetype: 'Site', reads: findings.reads };
}

describe('the findings a submitter is answered with', () => {
  it('resolves a figure the site states, unwrapped from the envelope it travelled in', async () => {
    const value = await resolveBinding(
      { kind: 'property', thing: '$scope', property: 'statedAreaHectares' },
      contextFor(answered()),
    );

    expect(value).toBe(24);
  });

  // A verdict is the one binding on this page that asks both questions the model cannot answer for
  // itself: which Things hold the state, and what the range judging it compared.
  it('resolves a verdict from the states each Thing arrived carrying and the ranges beside them', async () => {
    const rows = (await resolveBinding(
      {
        kind: 'verdict',
        via: [{ predicate: STUDIES, direction: 'in' }],
        states: [{ state: 'EnergyNetPositive', reads: 'the site makes what it uses' }],
      },
      contextFor(answered()),
    )) as Record<string, unknown>[];

    expect(rows).toHaveLength(1);
    expect(rows[0]).toMatchObject({
      state: 'EnergyNetPositive',
      reads: 'the site makes what it uses',
      property: 'percentOfConsumption',
      target: 100,
      value: 118,
    });
  });

  it('counts the Things that arrived holding a state, as the number and not as nought', async () => {
    const count = await resolveBinding(
      { kind: 'stateCount', state: 'EnergyNetPositive' },
      contextFor(answered()),
    );

    expect(count).toBe(1);
  });

  it('draws no verdict row for a state nothing in the answer holds', async () => {
    const rows = (await resolveBinding(
      {
        kind: 'verdict',
        via: [{ predicate: STUDIES, direction: 'in' }],
        states: [{ state: 'EnergyShortOfTarget', reads: 'the site falls short' }],
      },
      contextFor(answered()),
    )) as Record<string, unknown>[];

    expect(rows).toEqual([]);
  });

  it('reduces a property series through whatever the page hands it', async () => {
    const reduce = vi.fn().mockResolvedValue({ Groups: [{ Key: '1', Value: 27.4 }], Samples: 8760, UnusableSamples: 0 });
    const { reads } = findingsFrom(answered(), reduce);
    const question = {
      thingId: 'site-1', property: 'temperature', windowSeconds: 31_536_000,
      steps: [{ fold: 'monthOfYear' as const, function: 'Max' as const }],
    };

    await expect(reads.reduce(question)).resolves.toEqual({ Groups: [{ Key: '1', Value: 27.4 }], Samples: 8760, UnusableSamples: 0 });
    expect(reduce).toHaveBeenCalledWith(question);
  });

  describe('the same reduction asked by several widgets', () => {
    const question = {
      thingId: 'site-1', property: 'temperature', calendarYears: 10,
      steps: [{ fold: 'monthOfYear' as const, function: 'Max' as const }],
    };
    const answer = { Groups: [], Samples: 0, UnusableSamples: 0 };

    it('is asked once while it is being answered', async () => {
      const reduce = vi.fn().mockResolvedValue(answer);
      const { reads } = findingsFrom(answered(), reduce);

      await Promise.all([reads.reduce(question), reads.reduce({ ...question }), reads.reduce({ ...question, calendarYears: 1 })]);

      expect(reduce.mock.calls.map(([asked]) => asked.calendarYears)).toEqual([10, 1]);
    });

    it('is asked again once it has been answered, because the history may have grown', async () => {
      const reduce = vi.fn().mockResolvedValue(answer);
      const { reads } = findingsFrom(answered(), reduce);

      await reads.reduce(question);
      await reads.reduce(question);

      expect(reduce).toHaveBeenCalledTimes(2);
    });

    it('is asked again after it failed', async () => {
      const reduce = vi.fn().mockRejectedValueOnce(new Error('503')).mockResolvedValue(answer);
      const { reads } = findingsFrom(answered(), reduce);

      await expect(reads.reduce(question)).rejects.toThrow('503');
      await expect(reads.reduce(question)).resolves.toEqual(answer);
    });
  });

  it('refuses the two questions a submitter\'s page cannot ask', async () => {
    const { reads } = findingsFrom(answered(), reduceNothing);

    await expect(
      reads.aggregate({
        function: 'Sum',
        memberType: 'Site',
        timestampProperty: 'observedAt',
        windowSeconds: 60,
        bucketSeconds: 60,
      }),
    ).rejects.toThrow();
    await expect(reads.fromService('/api/endpoints/metrics', {})).rejects.toThrow();
  });

  it('cannot press', () => {
    expect(findingsFrom(answered(), reduceNothing).reads.press).toBeUndefined();
  });

  it('answers with nothing for a Thing whose ranges the service could not read', async () => {
    const { reads } = findingsFrom(answered({ ranges: {} }), reduceNothing);

    await expect(reads.thingRanges(STUDY)).resolves.toBeNull();
  });
});
