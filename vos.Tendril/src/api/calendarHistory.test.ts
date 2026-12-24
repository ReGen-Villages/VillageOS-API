import { describe, it, expect } from 'vitest';
import type { Binding } from '../types/dashboard';
import type { VosThing } from '../types/vos';
import type { ModelReads } from './modelReads';
import { buildModelIndex, resolveBindingOrRefusal } from './dashboardApi';

const lastTenYears: Binding = {
  kind: 'history', property: 'temperatureCelsius', calendarYears: 10,
  steps: [{ fold: 'day', function: 'Max' }, { fold: 'monthOfYear', function: 'Average' }],
};

async function resolvedOn(siteProperties: Record<string, unknown>, binding = lastTenYears) {
  const asked: unknown[] = [];
  const site = { Id: 'site', Name: 'Hill site', IsArchetype: false, Properties: siteProperties } as unknown as VosThing;
  const result = await resolveBindingOrRefusal(binding, {
    index: buildModelIndex([site], []),
    scopeId: 'site',
    reads: {
      reduce: async (request: unknown) => {
        asked.push(request);
        return { Groups: [{ Key: '1', Value: 21 }], Samples: 1, UnusableSamples: 0, CountedYears: [2024, 2025] };
      },
    } as unknown as ModelReads,
  });
  return { result, asked };
}

describe('a chart over the last calendar years', () => {
  it('asks nothing and resolves to nothing while the site has no offset from universal time', async () => {
    const { result, asked } = await resolvedOn({});

    expect(asked).toEqual([]);
    expect(result).toBeNull();
  });

  it('asks with the site offset once the site has one', async () => {
    const { result, asked } = await resolvedOn({ utcOffsetSeconds: 3600 });

    expect(asked).toEqual([expect.objectContaining({ calendarYears: 10, utcOffsetSeconds: 3600 })]);
    expect(result).toEqual([{ key: '1', value: 21 }]);
  });

  it('answers the years the platform counted to a binding that asks for them', async () => {
    const { result } = await resolvedOn({ utcOffsetSeconds: 3600 }, { ...lastTenYears, answer: 'countedYears' });

    expect(result).toEqual([2024, 2025]);
  });

  it('asks each step to leave out the groups it counts too few readings in, and only a step that says so', async () => {
    const { asked } = await resolvedOn({ utcOffsetSeconds: 3600 }, {
      ...lastTenYears,
      steps: [{ fold: 'day', function: 'Average', minimumCount: 20 }, { fold: 'year', function: 'Average' }],
    });

    expect(asked).toEqual([expect.objectContaining({
      steps: [{ fold: 'day', function: 'Average', minimumCount: 20 }, { fold: 'year', function: 'Average' }],
    })]);
  });
});
