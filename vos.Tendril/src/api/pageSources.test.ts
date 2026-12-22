import { describe, it, expect } from 'vitest';
import type { VosRelationship, VosThing } from '../types/vos';
import type { SourcesSpecification, Widget } from '../types/dashboard';
import { buildModelIndex } from './dashboardApi';
import { creditsFor, pageSourcesOf, propertiesShownBy, sourcesWaitedFor } from './pageSources';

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
  const { things, relationships } = partsOfTheModelWhere(waitingCoverageResolved);
  return buildModelIndex(things, relationships);
}

function partsOfTheModelWhere(waitingCoverageResolved: boolean) {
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
  return { things, relationships };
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

// A source called once for each assessment or horizon a site has keeps a coverage on each of them, never on the site.
describe('the sources of what the subject holds', () => {
  const GRADING_CREDIT = 'Hazard grading, open licence';
  const SOIL_CREDIT = 'Soil grid, open licence';
  const holding = { ...sources, held: 'held-role' };

  function modelOfHeldThings(secondGradingResolved: boolean) {
    const resolvedAt = { resolvedAt: '2026-12-03T00:00:00Z' };
    const base = partsOfTheModelWhere(true);
    const things = [
      ...base.things,
      thing('held-role', 'HeldRole'),
      thing('holds-step', 'keeps'),
      thing('assessment-1', 'Flood assessment'),
      thing('assessment-2', 'Heat assessment'),
      thing('horizon-1', 'Topsoil'),
      thing('assessment-3', 'Flood assessment of another site'),
      thing('grading-1', 'Grading coverage 1', resolvedAt),
      thing('grading-2', 'Grading coverage 2', secondGradingResolved ? resolvedAt : {}),
      thing('soil-1', 'Soil coverage', resolvedAt),
      thing('grading-3', 'Grading coverage of another site', resolvedAt),
      thing('source-grading', 'Hazard grading'),
      thing('source-soil', 'Soil grid'),
      thing('source-elsewhere', 'Another site\'s grading'),
      thing('grading-licence', 'Grading licence', { creditLine: GRADING_CREDIT }),
      thing('soil-licence', 'Soil licence', { creditLine: SOIL_CREDIT }),
      thing('hazard-level', 'Hazard level', { propertyName: 'hazardLevel' }),
      thing('clay', 'Clay', { propertyName: 'clayPercent' }),
    ];
    const relationships = [
      ...base.relationships,
      edge('held-role', 'binds', 'holds-step'),
      edge('site', 'holds-step', 'assessment-1'),
      edge('site', 'holds-step', 'assessment-2'),
      edge('site', 'holds-step', 'horizon-1'),
      edge('other-site', 'holds-step', 'assessment-3'),
      edge('grading-1', 'first-step', 'assessment-1'),
      edge('grading-2', 'first-step', 'assessment-2'),
      edge('soil-1', 'first-step', 'horizon-1'),
      edge('grading-3', 'first-step', 'assessment-3'),
      edge('grading-1', 'second-step', 'source-grading'),
      edge('grading-2', 'second-step', 'source-grading'),
      edge('soil-1', 'second-step', 'source-soil'),
      edge('grading-3', 'second-step', 'source-elsewhere'),
      edge('source-grading', 'third-step', 'hazard-level'),
      edge('source-soil', 'third-step', 'clay'),
      edge('source-elsewhere', 'third-step', 'hazard-level'),
      edge('source-grading', 'fourth-step', 'grading-licence'),
      edge('source-soil', 'fourth-step', 'soil-licence'),
      edge('source-elsewhere', 'fourth-step', 'grading-licence'),
    ];
    return buildModelIndex(things, relationships);
  }

  it('lists each source called about a Thing the subject holds once, with the credit line of its licence', () => {
    const rows = pageSourcesOf(holding, 'site', modelOfHeldThings(true), 'en');

    expect(byName(rows).map((row) => row.name)).toEqual(['Hazard grading', 'Soil grid', 'Source A', 'Wind readings']);
    expect(creditsFor(rows, ['hazardLevel', 'clayPercent'])).toEqual([GRADING_CREDIT, SOIL_CREDIT]);
  });

  it('waits for such a source while any one of its coverages has not resolved, and credits it only once all have', () => {
    const rows = pageSourcesOf(holding, 'site', modelOfHeldThings(false), 'en');

    expect(sourcesWaitedFor(rows, ['hazardLevel', 'clayPercent'])).toEqual(['Hazard grading']);
    expect(creditsFor(rows, ['hazardLevel', 'clayPercent'])).toEqual([SOIL_CREDIT]);
  });

  it('leaves out a source called about a Thing another site holds', () => {
    const rows = pageSourcesOf(holding, 'site', modelOfHeldThings(true), 'en');

    expect(rows.map((row) => row.name)).not.toContain('Another site\'s grading');
  });

  it('looks only on the subject when the sources part names no held step', () => {
    const rows = pageSourcesOf(sources, 'site', modelOfHeldThings(true), 'en');

    expect(byName(rows).map((row) => row.name)).toEqual(['Source A', 'Wind readings']);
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

describe('the properties a page shows whose sources it credits', () => {
  it("reads every history question the widgets hold, a paired reading's included, each once", () => {
    const widgets: Widget[] = [
      {
        type: 'columns',
        title: 'Monthly precipitation',
        series: [{ label: 'Rain', value: { kind: 'history', property: 'precipitationMillimetres', steps: [{ fold: 'monthOfYear', function: 'Sum' }] } }],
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

    expect(propertiesShownBy(widgets)).toEqual(['precipitationMillimetres', 'windSpeedMetresPerSecond']);
  });

  it('reads a history asked by the full path of the kind that declares it as the name a source provides', () => {
    const widgets = [
      {
        type: 'heatmap',
        title: 'Wind by temperature',
        value: {
          kind: 'history',
          property: '{station-kind}.windSpeedMetresPerSecond',
          steps: [{ fold: 'cell', function: 'Count' }],
          bins: { width: 1 },
          pairedWith: { property: '{station-kind}.temperatureCelsius', bins: { width: 1 } },
        },
      },
    ] as Widget[];

    expect(propertiesShownBy(widgets)).toEqual(['windSpeedMetresPerSecond', 'temperatureCelsius']);
  });

  it("reads each cell a list with detail shows, whichever way its key names the property, and no figure's or listed Thing's", () => {
    const widgets = [
      {
        type: 'listDetail',
        title: 'Springs assessed',
        rows: { kind: 'thingList', archetype: 'spring-kind' },
        label: { key: 'name' },
        detail: [
          { key: 'hazardLevel', label: 'Graded' },
          { key: '{spring-kind}.recommendation' },
          { wording: '{days} days', figures: { days: { kind: 'property', thing: '$scope', property: 'floodDaysPerYear' } } },
          { label: 'Keepers', rows: { kind: 'thingList', archetype: 'keeper-kind' }, nameKey: 'name', lines: [{ key: 'webAddress' }] },
        ],
      },
    ] as Widget[];

    expect(propertiesShownBy(widgets)).toEqual(['hazardLevel', 'recommendation']);
  });
});
