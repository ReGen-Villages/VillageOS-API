import { describe, it, expect } from 'vitest';
import type { VosRelationship, VosThing } from '../types/vos';
import type { SourcesSpecification, Widget } from '../types/dashboard';
import { buildModelIndex } from './dashboardApi';
import { attributionsToCredit, historyPropertiesOf, pageSourcesOf, sourcesWaitedFor } from './pageSources';

const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing =>
  ({ Id, Name, Properties }) as unknown as VosThing;
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;

const sources: SourcesSpecification = {
  coverage: 'coverage-role',
  source: 'source-role',
  variable: 'variable-role',
  resolvedAt: 'resolvedAt',
  attribution: 'attribution',
  propertyName: 'propertyName',
};

// The predicates carry words no reader here knows, so only the roles can find them.
function modelWhere(waitingCoverageResolved: boolean) {
  const things = [
    thing('binds', 'binds'),
    thing('coverage-role', 'CoverageRole'),
    thing('source-role', 'SourceRole'),
    thing('variable-role', 'VariableRole'),
    thing('first-step', 'reachesTheSite'),
    thing('second-step', 'isReadFrom'),
    thing('third-step', 'offers'),
    thing('site', 'SITE-1'),
    thing('other-site', 'SITE-2'),
    thing('resolved-coverage', 'Coverage A', { resolvedAt: '2026-12-01T00:00:00Z' }),
    thing('waiting-coverage', 'Coverage B', waitingCoverageResolved ? { resolvedAt: '2026-12-02T00:00:00Z' } : {}),
    thing('other-coverage', 'Coverage C', { resolvedAt: '2026-12-01T00:00:00Z' }),
    thing('source-a', 'Source A', { attribution: 'Source A, open licence' }),
    thing('source-b', 'Source B', { attribution: 'Source B, open licence' }),
    thing('source-c', 'Source C', { attribution: 'Source C, open licence' }),
    thing('temperature', 'Temperature', { propertyName: 'temperatureCelsius' }),
    thing('rain', 'Rain', { propertyName: 'precipitationMillimetres' }),
    thing('wind', 'Wind', { propertyName: 'windSpeedMetresPerSecond' }),
  ];
  const relationships = [
    edge('coverage-role', 'binds', 'first-step'),
    edge('source-role', 'binds', 'second-step'),
    edge('variable-role', 'binds', 'third-step'),
    edge('resolved-coverage', 'first-step', 'site'),
    edge('waiting-coverage', 'first-step', 'site'),
    edge('other-coverage', 'first-step', 'other-site'),
    edge('resolved-coverage', 'second-step', 'source-a'),
    edge('waiting-coverage', 'second-step', 'source-b'),
    edge('other-coverage', 'second-step', 'source-c'),
    edge('source-a', 'third-step', 'temperature'),
    edge('source-a', 'third-step', 'rain'),
    edge('source-b', 'third-step', 'wind'),
    edge('source-c', 'third-step', 'temperature'),
  ];
  return buildModelIndex(things, relationships);
}

const byName = <Row extends { name: string }>(rows: Row[]) => [...rows].sort((left, right) => left.name.localeCompare(right.name));

describe("the rows of a page's sources part", () => {
  it("answers each coverage of the subject with its source's name and attribution, whether it resolved, and the property names the source provides", () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false));

    expect(byName(rows)).toEqual([
      { name: 'Source A', attribution: 'Source A, open licence', resolved: true, propertyNames: ['temperatureCelsius', 'precipitationMillimetres'] },
      { name: 'Source B', attribution: 'Source B, open licence', resolved: false, propertyNames: ['windSpeedMetresPerSecond'] },
    ]);
  });

  it('answers nothing for a page with no sources part or no subject', () => {
    expect(pageSourcesOf(undefined, 'site', modelWhere(false))).toEqual([]);
    expect(pageSourcesOf(sources, null, modelWhere(false))).toEqual([]);
  });

  it('answers nothing where a role binds no predicate', () => {
    expect(pageSourcesOf({ ...sources, coverage: 'a-role-the-model-lacks' }, 'site', modelWhere(false))).toEqual([]);
  });
});

describe('the sources a chart waits for', () => {
  it('names each source that provides one of the properties and whose coverage has not resolved', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false));

    expect(sourcesWaitedFor(rows, ['windSpeedMetresPerSecond', 'temperatureCelsius'])).toEqual(['Source B']);
    expect(sourcesWaitedFor(rows, ['temperatureCelsius'])).toEqual([]);
  });

  it('names none once every such coverage has resolved', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(true));

    expect(sourcesWaitedFor(rows, ['windSpeedMetresPerSecond'])).toEqual([]);
  });
});

describe('the attributions a topic credits', () => {
  it('lists the attribution of each resolved source that provides one of the properties, each once', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false));

    expect(attributionsToCredit(rows, ['temperatureCelsius', 'precipitationMillimetres', 'windSpeedMetresPerSecond']))
      .toEqual(['Source A, open licence']);
    expect(attributionsToCredit(rows, ['windSpeedMetresPerSecond'])).toEqual([]);
  });

  it('credits a source once however many of its coverages resolved', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false));
    const twice = [...rows, ...rows];

    expect(attributionsToCredit(twice, ['temperatureCelsius'])).toEqual(['Source A, open licence']);
  });
});

describe('the properties a chart asks the history of', () => {
  it("reads every history question the widgets hold, a paired reading's included, each once", () => {
    const widgets: Widget[] = [
      {
        type: 'columns',
        title: 'Monthly precipitation',
        value: { kind: 'history', property: 'precipitationMillimetres', steps: [{ fold: 'monthOfYear', function: 'Sum' }] },
      },
      {
        type: 'heatmap',
        title: 'Wind by temperature',
        value: {
          kind: 'history',
          property: 'windSpeedMetresPerSecond',
          steps: [{ fold: 'cell', function: 'Count' }],
          bins: { width: 1 },
          pairedWith: { property: 'precipitationMillimetres', bins: { width: 1 } },
        },
      },
      { type: 'kpi', title: 'Wet days', value: { kind: 'const', value: 41 } },
    ] as Widget[];

    expect(historyPropertiesOf(widgets)).toEqual(['precipitationMillimetres', 'windSpeedMetresPerSecond']);
  });
});
