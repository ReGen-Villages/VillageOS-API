import { StrictMode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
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
      theme: 'theme-temperature',
      widgets: [],
      card: { reading: ofTheSite('meanTemperatureCelsius'), format: 'decimal1', unit: '°C' },
    },
  ],
  translations: {
    de: { 'Site data': 'Standortdaten', Latitude: 'Breitengrad', '°C': 'Grad Celsius' },
  },
};

function answered(
  specification: string = JSON.stringify(SPECIFICATION),
  {
    awaitsDiscovery = false,
    discoveryStopped = false,
    distanceKilometres,
  }: { awaitsDiscovery?: boolean; discoveryStopped?: boolean; distanceKilometres?: number } = {},
): FindingsAnswer {
  const site: VosThing = {
    Id: SITE,
    Name: 'Willow Bend',
    Properties: {
      dataLatitude: held(38.5012),
      dataElevationMetres: held(87.4),
      meanTemperatureCelsius: held(21.44),
      ...(distanceKilometres === undefined ? {} : { dataDistanceKilometres: held(distanceKilometres) }),
    },
  } as unknown as VosThing;
  return { specification, scopeId: SITE, things: [site], relationships: [], ranges: {}, awaitsDiscovery, discoveryStopped };
}

const reads = (...answers: FindingsAnswer[]) => {
  const read = vi.mocked(findingsApi.readWithTicket);
  answers.forEach((findings, at) =>
    at === answers.length - 1
      ? read.mockResolvedValue({ findings, ticket: 'ticket-5' })
      : read.mockResolvedValueOnce({ findings, ticket: 'ticket-5' }),
  );
};
const awaiting = (distanceKilometres?: number) => answered(undefined, { awaitsDiscovery: true, distanceKilometres });
const discovered = (distanceKilometres?: number) => answered(undefined, { awaitsDiscovery: false, distanceKilometres });
const stopped = (distanceKilometres?: number) =>
  answered(undefined, { awaitsDiscovery: true, discoveryStopped: true, distanceKilometres });
const DISCOVERY_RUNNING = 'Discovery is still running. Values appear here as they arrive.';
const DISCOVERY_STOPPED =
  'Discovery has stopped because some sources did not answer. Missing values appear once someone asks for discovery again.';
const distance = () => screen.getByText('Distance from the site').nextElementSibling;
const fifteenSeconds = () => act(() => vi.advanceTimersByTimeAsync(15_000));
function showTheTab(hidden: boolean) {
  Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden });
  return act(async () => {
    document.dispatchEvent(new Event('visibilitychange'));
  });
}

const FORM = {
  themes: [{ id: 'theme-temperature', name: 'Temperature', colour: '#F0A840', icon: 'thermometer', order: 1 }],
  wording: { Temperature: { en: 'Temperature and comfort', de: 'Temperatur und Behaglichkeit' } },
  basemapSources: [],
} as unknown as FormOptions;

const readForm = () => intakeApi.formOptions('ticket-4');

function draw(ticket = { current: 'ticket-4' }) {
  render(
    <StrictMode>
      <DataPage
        session={SESSION}
        submissionId="submission-1"
        page={LAND_INTAKE_ROLE.SubmitterProDataPage}
        ticket={ticket}
        readForm={readForm}
      />
    </StrictMode>,
  );
  return ticket;
}

// The facts, the card's reading and the card's icon each arrive on their own after the heading.
async function drawWhole(ticket?: { current: string }) {
  const held = draw(ticket);
  await screen.findByText('87 m');
  const card = screen.getByRole('group');
  await within(card).findByText(/^21[.,]4$/);
  await waitFor(() => expect(card.querySelector('svg')).toBeInTheDocument());
  return held;
}

beforeEach(async () => {
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
  vi.mocked(intakeApi.formOptions).mockResolvedValue(FORM);
  vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: answered(), ticket: 'ticket-5' });
});

describe('the Data step', () => {
  it('reads the Pro Data page once under the ticket it is handed, and keeps the ticket the read answers with', async () => {
    const ticket = await drawWhole();

    expect(screen.getByRole('heading', { name: 'Site data' })).toBeInTheDocument();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);
    expect(findingsApi.readWithTicket).toHaveBeenCalledWith(
      'submission-1', 'ana.ferreira@example.pt', LAND_INTAKE_ROLE.SubmitterProDataPage, 'ticket-4',
    );
    expect(ticket.current).toBe('ticket-5');
  });

  it('opens Sources and credits from the bottom right of the page, and closes it again', async () => {
    await drawWhole();

    fireEvent.click(screen.getByRole('button', { name: 'Sources and credits' }));
    const dialog = screen.getByRole('dialog', { name: 'Sources and credits' });
    expect(within(dialog).getByRole('region', { name: 'Software' })).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('credits under Map tiles each map tile source the form declares', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({
      ...FORM,
      basemapSources: [{ id: 'streets', name: 'Streets', attribution: '© Street map', kind: 'raster', tileUrl: 'x', maximumZoom: 19 }],
    } as unknown as FormOptions);
    await drawWhole();

    fireEvent.click(screen.getByRole('button', { name: 'Sources and credits' }));
    const tiles = within(screen.getByRole('dialog', { name: 'Sources and credits' })).getByRole('region', { name: 'Map tiles' });

    expect(within(tiles).getByRole('listitem', { name: 'Streets' })).toHaveTextContent('© Street map');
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
    await drawWhole();
    const facts = within(screen.getByRole('region', { name: 'Climate data point' }));

    expect(facts.getByText('38.50° N')).toBeInTheDocument();
    expect(facts.getByText('87 m')).toBeInTheDocument();
    expect(facts.getAllByRole('term').map((title) => title.textContent)).toEqual([
      'Latitude', 'Elevation', 'Distance from the site',
    ]);
  });

  it('shows a fact with no answer as a dash without its unit', async () => {
    await drawWhole();
    const facts = within(screen.getByRole('region', { name: 'Climate data point' }));

    expect(facts.getAllByRole('definition').map((value) => value.textContent)).toEqual(['38.50° N', '87 m', '—']);
  });

  it('draws the themed sections as cards in the themes the form declares, and the facts among none of them', async () => {
    await drawWhole();
    const card = screen.getByRole('group', { name: 'Temperature and comfort' });

    expect(card).toHaveStyle({ backgroundColor: '#F0A840' });
    expect(within(card).getByText('21.4')).toBeInTheDocument();
    expect(screen.getAllByRole('group')).toHaveLength(1);
  });

  it('reads in the page language chosen: the title, a fact\'s title, the topic\'s words and the card\'s unit', async () => {
    await i18n.changeLanguage('de');
    await drawWhole();

    expect(screen.getByRole('heading', { name: 'Standortdaten' })).toBeInTheDocument();
    expect(screen.getByText('Breitengrad')).toBeInTheDocument();
    const card = screen.getByRole('group', { name: 'Temperatur und Behaglichkeit' });
    expect(within(card).getByText('Grad Celsius')).toBeInTheDocument();
  });
});

describe('the Data step while the site awaits discovery', () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
  });

  afterEach(async () => {
    await showTheTab(false);
    vi.useRealTimers();
  });

  it('shows a value written after the step opened, 15 seconds later and without leaving the step', async () => {
    reads(awaiting(), awaiting(4.26));
    await drawWhole();
    expect(distance()).toHaveTextContent('—');

    await fifteenSeconds();

    expect(distance()).toHaveTextContent('4.3 km');
    expect(findingsApi.readWithTicket).toHaveBeenLastCalledWith(
      'submission-1', 'ana.ferreira@example.pt', LAND_INTAKE_ROLE.SubmitterProDataPage, 'ticket-5',
    );
  });

  it('says discovery is still running while the answer says so, in the page language', async () => {
    reads(awaiting());
    await drawWhole();

    expect(screen.getByRole('status')).toHaveTextContent(DISCOVERY_RUNNING);

    await act(() => i18n.changeLanguage('de'));
    expect(screen.getByRole('status')).toHaveTextContent('Der Abruf läuft noch.');
  });

  it('says nothing of discovery and reads once when the first answer says the site does not await it', async () => {
    reads(discovered());
    await drawWhole();

    await fifteenSeconds();
    await fifteenSeconds();

    expect(screen.queryByRole('status')).toBeNull();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);
  });

  it('drops the line and reads no more once an answer says the site no longer awaits discovery', async () => {
    reads(awaiting(), discovered(4.26));
    await drawWhole();
    expect(screen.getByRole('status')).toBeInTheDocument();

    await fifteenSeconds();
    expect(screen.queryByRole('status')).toBeNull();
    expect(distance()).toHaveTextContent('4.3 km');

    await fifteenSeconds();
    await fifteenSeconds();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
  });

  it('says nothing of discovery running and reads once when the first answer says discovery has stopped', async () => {
    reads(stopped());
    await drawWhole();

    await fifteenSeconds();
    await fifteenSeconds();

    expect(screen.queryByText(DISCOVERY_RUNNING)).toBeNull();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);
  });

  it('drops the running line and reads no more once an answer says discovery has stopped', async () => {
    reads(awaiting(), stopped(4.26));
    await drawWhole();
    expect(screen.getByText(DISCOVERY_RUNNING)).toBeInTheDocument();

    await fifteenSeconds();
    expect(screen.queryByText(DISCOVERY_RUNNING)).toBeNull();
    expect(distance()).toHaveTextContent('4.3 km');

    await fifteenSeconds();
    await fifteenSeconds();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
  });

  it('says discovery has stopped and that someone must ask for it again once an answer says so', async () => {
    reads(awaiting(), stopped());
    await drawWhole();
    expect(screen.getByText(DISCOVERY_RUNNING)).toBeInTheDocument();

    await fifteenSeconds();

    expect(screen.getByRole('status')).toHaveTextContent(DISCOVERY_STOPPED);
  });

  it('makes no read while the tab is hidden, and one at once when it is shown again', async () => {
    reads(awaiting(), awaiting(4.26));
    await drawWhole();
    expect(screen.getByRole('status')).toBeInTheDocument();

    await showTheTab(true);
    await fifteenSeconds();
    await fifteenSeconds();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);

    await showTheTab(false);
    await act(() => vi.advanceTimersByTimeAsync(0));
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
    expect(distance()).toHaveTextContent('4.3 km');

    await act(() => vi.advanceTimersByTimeAsync(14_000));
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
    await act(() => vi.advanceTimersByTimeAsync(1_000));
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(3);
  });

  it('keeps what is drawn and reads no more when a repeated read is refused', async () => {
    vi.mocked(findingsApi.readWithTicket)
      .mockResolvedValueOnce({ findings: awaiting(), ticket: 'ticket-5' })
      .mockRejectedValue(new Error('Too many requests.'));
    await drawWhole();
    expect(screen.getByRole('status')).toBeInTheDocument();

    await fifteenSeconds();
    await fifteenSeconds();
    await fifteenSeconds();

    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByRole('heading', { name: 'Site data' })).toBeInTheDocument();
    expect(screen.getByText('Latitude')).toBeInTheDocument();
    expect(screen.queryByRole('status')).toBeNull();
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
  });
});
