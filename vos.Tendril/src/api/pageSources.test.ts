import { describe, it, expect } from 'vitest';
import type { VosRelationship, VosThing } from '../types/vos';
import type { SourcesSpecification, Widget } from '../types/dashboard';
import { buildModelIndex } from './dashboardApi';
import { creditsFor, historyPropertiesOf, pageSourcesOf, sourcesWaitedFor } from './pageSources';

const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing =>
  ({ Id, Name, Properties }) as unknown as VosThing;
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;

const sources: SourcesSpecification = {
  coverage: 'coverage-role',
  source: 'source-role',
  variable: 'variable-role',
  licence: 'licence-role',
  resolvedAt: 'resolvedAt',
  name: 'wording',
  propertyName: 'propertyName',
  credit: 'creditLine',
};

const OPEN_CREDIT = 'Contains open data';
const SURVEY_CREDIT = 'Survey office, reproduced with permission';

// The predicates carry words no reader here knows, so only the roles can find them.
function modelWhere(waitingCoverageResolved: boolean) {
  const things = [
    thing('binds', 'binds'),
    thing('coverage-role', 'CoverageRole'),
    thing('source-role', 'SourceRole'),
    thing('variable-role', 'VariableRole'),
    thing('licence-role', 'LicenceRole'),
    thing('first-step', 'reachesTheSite'),
    thing('second-step', 'isReadFrom'),
    thing('third-step', 'offers'),
    thing('fourth-step', 'isGrantedUnder'),
    thing('site', 'SITE-1'),
    thing('other-site', 'SITE-2'),
    thing('resolved-coverage', 'Coverage A', { resolvedAt: '2026-12-01T00:00:00Z' }),
    thing('waiting-coverage', 'Coverage B', waitingCoverageResolved ? { resolvedAt: '2026-12-02T00:00:00Z' } : {}),
    thing('other-coverage', 'Coverage C', { resolvedAt: '2026-12-01T00:00:00Z' }),
    thing('source-a', 'Source A'),
    thing('source-b', 'Source B', { wording: JSON.stringify({ en: 'Wind readings', de: 'Windmessungen' }) }),
    thing('source-c', 'Source C'),
    thing('open-licence', 'Open licence', { creditLine: OPEN_CREDIT }),
    thing('survey-licence', 'Survey licence', { creditLine: SURVEY_CREDIT }),
    thing('temperature', 'Temperature', { propertyName: 'temperatureCelsius' }),
    thing('rain', 'Rain', { propertyName: 'precipitationMillimetres' }),
    thing('wind', 'Wind', { propertyName: 'windSpeedMetresPerSecond' }),
  ];
  const relationships = [
    edge('coverage-role', 'binds', 'first-step'),
    edge('source-role', 'binds', 'second-step'),
    edge('variable-role', 'binds', 'third-step'),
    edge('licence-role', 'binds', 'fourth-step'),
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
    edge('source-a', 'fourth-step', 'open-licence'),
    edge('source-a', 'fourth-step', 'survey-licence'),
    edge('source-b', 'fourth-step', 'open-licence'),
    edge('source-c', 'fourth-step', 'survey-licence'),
  ];
  return buildModelIndex(things, relationships);
}

const byName = <Row extends { name: string }>(rows: Row[]) => [...rows].sort((left, right) => left.name.localeCompare(right.name));

describe("the rows of a page's sources part", () => {
  it("answers each coverage of the subject with its source's name, the credit line of each licence it needs, whether it resolved, and the property names the source provides", () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false), 'en');

    expect(byName(rows)).toMatchObject([
      { name: 'Source A', credits: [OPEN_CREDIT, SURVEY_CREDIT], resolved: true, propertyNames: ['temperatureCelsius', 'precipitationMillimetres'] },
      { name: 'Wind readings', credits: [OPEN_CREDIT], resolved: false, propertyNames: ['windSpeedMetresPerSecond'] },
    ]);
  });

  it('answers each licence a source needs with its words in the page language and each field the sources part names', () => {
    const named = { ...sources, termsAddress: 'termsAddress', commercialUseAllowed: 'commercialUseAllowed', creditRequired: 'creditRequired' };
    const index = modelWhere(true);
    Object.assign(index.byId.get('open-licence')!.Properties, {
      wording: JSON.stringify({ en: 'Open licence', de: 'Offene Lizenz' }),
      termsAddress: 'https://open.example/terms',
      commercialUseAllowed: true,
      creditRequired: true,
    });

    const sourceB = pageSourcesOf(named, 'site', index, 'de').find((row) => row.name === 'Windmessungen')!;

    expect(sourceB.licences).toEqual([{
      name: 'Offene Lizenz',
      creditLine: OPEN_CREDIT,
      termsAddress: 'https://open.example/terms',
      commercialUseAllowed: true,
      creditRequired: true,
    }]);
  });

  it('answers a licence field the sources part does not name, or the licence does not state, as absent', () => {
    const [survey] = pageSourcesOf(sources, 'site', modelWhere(false), 'en').find((row) => row.name === 'Source A')!.licences
      .filter((licence) => licence.name === 'Survey licence');

    expect(survey).toEqual({
      name: 'Survey licence', creditLine: SURVEY_CREDIT, termsAddress: null, commercialUseAllowed: null, creditRequired: null,
    });
  });

  it("names a source by its words in the page language, the base language's where it has none in that language, and by its name where it has no words", () => {
    const namesIn = (language: string) => byName(pageSourcesOf(sources, 'site', modelWhere(false), language)).map((row) => row.name);

    expect(namesIn('de')).toEqual(['Source A', 'Windmessungen']);
    expect(namesIn('de-CH')).toEqual(['Source A', 'Windmessungen']);
    expect(namesIn('fr')).toEqual(['Source A', 'Wind readings']);
  });

  it('answers nothing for a page with no sources part or no subject', () => {
    expect(pageSourcesOf(undefined, 'site', modelWhere(false), 'en')).toEqual([]);
    expect(pageSourcesOf(sources, null, modelWhere(false), 'en')).toEqual([]);
  });

  it('answers nothing where a role binds no predicate', () => {
    expect(pageSourcesOf({ ...sources, coverage: 'a-role-the-model-lacks' }, 'site', modelWhere(false), 'en')).toEqual([]);
  });

  it('credits nothing where the licence role binds no predicate', () => {
    const rows = pageSourcesOf({ ...sources, licence: 'a-role-the-model-lacks' }, 'site', modelWhere(false), 'en');

    expect(rows.map((row) => row.credits)).toEqual([[], []]);
  });
});

describe('the sources a chart waits for', () => {
  it('names each source that provides one of the properties and whose coverage has not resolved', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false), 'en');

    expect(sourcesWaitedFor(rows, ['windSpeedMetresPerSecond', 'temperatureCelsius'])).toEqual(['Wind readings']);
    expect(sourcesWaitedFor(rows, ['temperatureCelsius'])).toEqual([]);
  });

  it('names none once every such coverage has resolved', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(true), 'en');

    expect(sourcesWaitedFor(rows, ['windSpeedMetresPerSecond'])).toEqual([]);
  });
});

describe('the credit lines a topic shows', () => {
  it('lists the credit line of each licence a resolved source providing one of the properties needs', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(false), 'en');

    expect(creditsFor(rows, ['temperatureCelsius', 'precipitationMillimetres', 'windSpeedMetresPerSecond']))
      .toEqual([OPEN_CREDIT, SURVEY_CREDIT]);
    expect(creditsFor(rows, ['windSpeedMetresPerSecond'])).toEqual([]);
  });

  it('credits a licence once however many resolved sources need it', () => {
    const rows = pageSourcesOf(sources, 'site', modelWhere(true), 'en');

    expect(creditsFor(rows, ['temperatureCelsius', 'windSpeedMetresPerSecond'])).toEqual([OPEN_CREDIT, SURVEY_CREDIT]);
    expect(creditsFor([...rows, ...rows], ['windSpeedMetresPerSecond'])).toEqual([OPEN_CREDIT]);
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
