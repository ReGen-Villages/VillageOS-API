import { StrictMode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import type { VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import type { FormOptions } from '../api/intakeApi';
import type { FindingsAnswer } from '../publicPages/answeredFindings';

vi.mock('../api/intakeApi', () => ({ intakeApi: { formOptions: vi.fn() } }));
vi.mock('../api/findingsApi', () => ({ findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() } }));

import { findingsApi } from '../api/findingsApi';
import { intakeApi } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { DataPage } from './DataPage';

const SITE = 'aaaaaaaa-0000-0000-0000-000000000001';
const SESSION = { emailAddress: 'ana.ferreira@example.pt', projectName: 'Willow Bend', ticket: 'ticket-1' };

const held = (value: number) => ({ typeInfo: 'vos.Double', value });
const ofTheSite = (property: string) => ({ kind: 'property', thing: '$scope', property });

const SPECIFICATION = {
  title: 'Site data',
  sections: [
    {
      facts: true,
      title: 'Climate data point',
      widgets: [
        { type: 'kpi', title: 'Latitude', value: ofTheSite('dataLatitude'), format: 'latitude' },
        { type: 'kpi', title: 'Elevation', value: ofTheSite('dataElevationMetres'), format: 'integer', unit: 'm' },
        { type: 'kpi', title: 'Distance from the site', value: ofTheSite('dataDistanceKilometres'), format: 'decimal1', unit: 'km' },
      ],
    },
    {
      theme: 'Temperature',
      widgets: [],
      card: { reading: ofTheSite('meanTemperatureCelsius'), format: 'decimal1', unit: '°C' },
    },
  ],
  translations: {
    de: { 'Site data': 'Standortdaten', Latitude: 'Breitengrad', '°C': 'Grad Celsius' },
  },
};

function answered(specification: string = JSON.stringify(SPECIFICATION)): FindingsAnswer {
  const site: VosThing = {
    Id: SITE,
    Name: 'Willow Bend',
    Properties: {
      dataLatitude: held(38.5012),
      dataElevationMetres: held(87.4),
      meanTemperatureCelsius: held(21.44),
    },
  } as unknown as VosThing;
  return { specification, scopeId: SITE, things: [site], relationships: [], ranges: {} };
}

function draw(ticket = { current: 'ticket-4' }) {
  render(
    <StrictMode>
      <DataPage session={SESSION} submissionId="submission-1" ticket={ticket} />
    </StrictMode>,
  );
  return ticket;
}

beforeEach(async () => {
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
  vi.mocked(intakeApi.formOptions).mockResolvedValue({
    themes: [{ name: 'Temperature', colour: '#F0A840', icon: 'thermometer', order: 1 }],
    wording: { Temperature: { en: 'Temperature and comfort', de: 'Temperatur und Behaglichkeit' } },
  } as unknown as FormOptions);
  vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: answered(), ticket: 'ticket-5' });
});

describe('the Data step', () => {
  it('reads the Pro Data page once under the ticket it is handed, and keeps the ticket the read answers with', async () => {
    const ticket = draw();

    expect(await screen.findByRole('heading', { name: 'Site data' })).toBeInTheDocument();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);
    expect(findingsApi.readWithTicket).toHaveBeenCalledWith(
      'submission-1', 'ana.ferreira@example.pt', LAND_INTAKE_ROLE.SubmitterProDataPage, 'ticket-4',
    );
    expect(ticket.current).toBe('ticket-5');
  });

  it('says a refusal in the service\'s words and draws no card', async () => {
    vi.mocked(findingsApi.readWithTicket).mockRejectedValue(new Error('The study has not answered yet.'));
    draw();

    expect(await screen.findByRole('alert')).toHaveTextContent('The study has not answered yet.');
    expect(screen.queryByLabelText('Temperature and comfort')).toBeNull();
    expect(screen.queryByRole('heading', { name: 'Site data' })).toBeNull();
  });

  it('says so where what the service answered is no page', async () => {
    vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: answered('no page'), ticket: 'ticket-5' });
    draw();

    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('draws the section marked facts as one row of its figures, each with its title and its value in its format and unit', async () => {
    draw();
    const facts = within(await screen.findByRole('region', { name: 'Climate data point' }));

    expect(await facts.findByText('38.50° N')).toBeInTheDocument();
    expect(facts.getByText('87 m')).toBeInTheDocument();
    expect(facts.getAllByRole('term').map((title) => title.textContent)).toEqual([
      'Latitude', 'Elevation', 'Distance from the site',
    ]);
  });

  it('shows a fact with no answer as a dash without its unit', async () => {
    draw();
    const facts = within(await screen.findByRole('region', { name: 'Climate data point' }));
    await facts.findByText('87 m');

    expect(facts.getAllByRole('definition').map((value) => value.textContent)).toEqual(['38.50° N', '87 m', '—']);
  });

  it('draws the themed sections as cards in the themes the form declares, and the facts among none of them', async () => {
    draw();
    const card = await screen.findByRole('group', { name: 'Temperature and comfort' });

    expect(card).toHaveStyle({ backgroundColor: '#F0A840' });
    expect(await within(card).findByText('21.4')).toBeInTheDocument();
    expect(screen.getAllByRole('group')).toHaveLength(1);
  });

  it('reads in the page language chosen: the title, a fact\'s title, the topic\'s words and the card\'s unit', async () => {
    await i18n.changeLanguage('de');
    draw();

    expect(await screen.findByRole('heading', { name: 'Standortdaten' })).toBeInTheDocument();
    expect(screen.getByText('Breitengrad')).toBeInTheDocument();
    const card = screen.getByRole('group', { name: 'Temperatur und Behaglichkeit' });
    expect(await within(card).findByText('Grad Celsius')).toBeInTheDocument();
  });
});
