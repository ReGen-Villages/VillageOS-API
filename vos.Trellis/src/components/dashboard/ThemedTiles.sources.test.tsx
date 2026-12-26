import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import type { Binding, DashboardSection, ModelReads, ResolveContext, SourcesSpecification, VosRelationship, VosThing } from '@tendril-ui/tendril';
import { buildModelIndex } from '@tendril-ui/tendril';

import i18n from '../../i18n';
import { failed, unanswered, values } from '../../testBindingValues';

vi.mock('@tendril-ui/tendril', async (importOriginal) =>
  (await import('../../testBindingValues')).withAnsweredBindings(importOriginal));

const { ThemedTiles } = await import('./ThemedTiles');

const historyOf = (property: string): Binding => ({ kind: 'history', property, calendarYears: 1, steps: [{ fold: 'monthOfYear', function: 'Sum' }] });
const rain = historyOf('precipitationMillimetres');
const temperature = historyOf('temperatureCelsius');
const wind = historyOf('windSpeedMetresPerSecond');

const sections: DashboardSection[] = [
  {
    theme: 'theme-water',
    widgets: [
      { type: 'columns', title: 'Monthly precipitation', series: [{ label: 'Rain', value: rain }] },
      { type: 'columns', title: 'Monthly temperature', series: [{ label: 'Temperature', value: temperature }] },
      { type: 'columns', title: 'Monthly wind', series: [{ label: 'Wind', value: wind }] },
    ],
  },
  {
    theme: 'theme-wind',
    widgets: [{ type: 'columns', title: 'Wind by month', series: [{ label: 'Wind', value: wind }] }],
  },
];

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
const WIND_CREDIT = 'Wind office readings';

const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}): VosThing =>
  ({ Id, Name, Properties }) as unknown as VosThing;
const edge = (SubjectId: string, PredicateId: string, TargetId: string): VosRelationship =>
  ({ Id: `${SubjectId} ${PredicateId} ${TargetId}`, SubjectId, PredicateId, TargetId, Properties: {} }) as VosRelationship;

function contextWhere(windCoverageResolved: boolean): ResolveContext {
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
    thing('climate-coverage', 'Climate coverage', { resolvedAt: '2026-12-01T00:00:00Z' }),
    thing('wind-coverage', 'Wind coverage', windCoverageResolved ? { resolvedAt: '2026-12-02T00:00:00Z' } : {}),
    thing('climate-source', 'Climate Source'),
    thing('wind-source', 'Wind Source', { wording: JSON.stringify({ en: 'Wind readings', de: 'Windmessungen' }) }),
    thing('open-licence', 'Open licence', { creditLine: OPEN_CREDIT }),
    thing('survey-licence', 'Survey licence', { creditLine: SURVEY_CREDIT }),
    thing('wind-licence', 'Wind licence', { creditLine: WIND_CREDIT }),
    thing('temperature', 'Temperature', { propertyName: 'temperatureCelsius' }),
    thing('rain', 'Rain', { propertyName: 'precipitationMillimetres' }),
    thing('wind', 'Wind', { propertyName: 'windSpeedMetresPerSecond' }),
  ];
  const relationships = [
    edge('coverage-role', 'binds', 'first-step'),
    edge('source-role', 'binds', 'second-step'),
    edge('variable-role', 'binds', 'third-step'),
    edge('licence-role', 'binds', 'fourth-step'),
    edge('climate-coverage', 'first-step', 'site'),
    edge('wind-coverage', 'first-step', 'site'),
    edge('climate-coverage', 'second-step', 'climate-source'),
    edge('wind-coverage', 'second-step', 'wind-source'),
    edge('climate-source', 'third-step', 'temperature'),
    edge('climate-source', 'third-step', 'rain'),
    edge('wind-source', 'third-step', 'wind'),
    edge('climate-source', 'fourth-step', 'open-licence'),
    edge('climate-source', 'fourth-step', 'survey-licence'),
    edge('wind-source', 'fourth-step', 'open-licence'),
    edge('wind-source', 'fourth-step', 'wind-licence'),
  ];
  return { index: buildModelIndex(things, relationships), scopeId: 'site', reads: {} as ModelReads };
}

beforeEach(async () => {
  values.clear();
  unanswered.clear();
  failed.clear();
  for (const question of [rain, temperature, wind])
    values.set(JSON.stringify(question), [12, 9, 14, 6, 2, 0, 1, 0, 3, 8, 16, 24].map((value, month) => ({ key: String(month + 1), value })));
  await i18n.changeLanguage('en');
});

function page(context: ResolveContext, written: SourcesSpecification | undefined) {
  return (
    <ThemedTiles
      sections={sections}
      themes={[{ id: 'theme-water', name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 1 }, { id: 'theme-wind', name: 'Wind', colour: '#9AA5B1', icon: 'wind', order: 2 }]}
      wording={{}}
      context={context}
      translate={(text) => text}
      sources={written}
    />
  );
}

function openTopic(name: string, context: ResolveContext, written?: SourcesSpecification) {
  const drawn = render(page(context, written ?? sources));
  fireEvent.click(screen.getByRole('button', { name }));
  return drawn;
}

const tile = (title: string) => screen.getByRole('button', { name: title });

describe('a waiting tile on a page that writes its sources', () => {
  it('names each source its chart waits for by its words, and only those', () => {
    unanswered.add(JSON.stringify(wind));
    unanswered.add(JSON.stringify(rain));
    openTopic('Water', contextWhere(false));

    expect(within(tile('Monthly wind')).getByText('Waiting for Wind readings…')).toBeVisible();
    expect(within(tile('Monthly precipitation')).getByText('Waiting for its figures…')).toBeVisible();
  });

  it('names none once its coverage has resolved', () => {
    unanswered.add(JSON.stringify(wind));
    openTopic('Water', contextWhere(true));

    expect(within(tile('Monthly wind')).getByText('Waiting for its figures…')).toBeVisible();
    expect(within(tile('Monthly wind')).queryByText(/Wind readings/)).toBeNull();
  });
});

describe("an opened topic's credit line", () => {
  it('lists the credit line of each licence a resolved source its charts ask needs', () => {
    openTopic('Water', contextWhere(false));

    expect(screen.getAllByText(`Data: ${OPEN_CREDIT} and ${SURVEY_CREDIT}`)).toHaveLength(1);
    expect(screen.queryByText(new RegExp(WIND_CREDIT))).toBeNull();
  });

  it('lists each licence once however many resolved sources its charts ask need it', () => {
    openTopic('Water', contextWhere(true));

    expect(screen.getByText(`Data: ${OPEN_CREDIT}, ${SURVEY_CREDIT}, and ${WIND_CREDIT}`)).toBeVisible();
  });

  it('is not drawn when no source its charts ask has resolved', () => {
    openTopic('Wind', contextWhere(false));

    expect(screen.queryByText(/^Data:/)).toBeNull();
  });

  it("is worded in the page language, as is a waiting tile naming its source by the source's words in that language", async () => {
    await i18n.changeLanguage('de');
    unanswered.add(JSON.stringify(wind));
    openTopic('Water', contextWhere(false));

    expect(screen.getByText(`Daten: ${OPEN_CREDIT} und ${SURVEY_CREDIT}`)).toBeVisible();
    expect(within(tile('Monthly wind')).getByText('Warten auf Windmessungen…')).toBeVisible();
  });
});

describe('a page that writes no sources part', () => {
  it('draws no credit line, and a waiting tile reads its plain words', () => {
    unanswered.add(JSON.stringify(wind));
    render(page(contextWhere(false), undefined));
    fireEvent.click(screen.getByRole('button', { name: 'Water' }));

    expect(screen.queryByText(/^Data:/)).toBeNull();
    expect(within(tile('Monthly wind')).getByText('Waiting for its figures…')).toBeVisible();
  });
});
