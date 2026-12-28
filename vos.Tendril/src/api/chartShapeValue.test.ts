import { describe, it, expect } from 'vitest';
import type { VosThing } from '../types/vos';
import { unwrapThing } from '../utils/propertyMapper';
import type { ModelReads } from './modelReads';
import { buildModelIndex, resolveBinding, type ResolveContext } from './dashboardApi';

const polygon = { type: 'Polygon', coordinates: [[[20, 40], [24, 40], [24, 60], [20, 40]]] };

const studyHolding = (text: string): ResolveContext => ({
  index: buildModelIndex(
    [unwrapThing({ Id: 'study1', Name: 'Study', Properties: { summerZone: { typeInfo: 'vos.ChartShape', value: text } } } as VosThing)], []),
  scopeId: 'study1',
  reads: {} as ModelReads,
});

describe('a value declared a shape in a chart\'s units', () => {
  it('is read as its geometry in chart units, which no map takes for a shape on the ground', async () => {
    expect(await resolveBinding({ kind: 'value', property: 'summerZone' }, studyHolding(JSON.stringify(polygon)))).toEqual({ inChartUnits: polygon });
  });

  it('is read as nothing where its text is not a shape', async () => {
    expect(await resolveBinding({ kind: 'value', property: 'summerZone' }, studyHolding('not a shape'))).toBeNull();
  });
});
