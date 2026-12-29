import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import type { FormOptions } from '../api/intakeApi';
import { refusalIn } from '../api/refusals';

vi.mock('../api/intakeApi', () => ({
  intakeApi: {
    askForCode: vi.fn(),
    exchangeTicket: vi.fn(),
    formOptions: vi.fn(),
    searchPlaces: vi.fn(),
    borderElevation: vi.fn(),
    submitWithTicket: vi.fn(),
    readFile: vi.fn(),
    sendDocument: vi.fn(),
  },
}));

vi.mock('../api/findingsApi', () => ({
  findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() },
}));

vi.mock('../api/studyStepsApi', () => ({
  studyStepsApi: { readWithTicket: vi.fn() },
}));

vi.mock('./VillagePage', () => ({
  VillagePage: ({ page, submissionId }: { page: string; submissionId: string }) => <p>{`Village page ${page} of ${submissionId}`}</p>,
}));

vi.mock('./LayoutPage', () => ({
  LayoutPage: ({ page, submissionId }: { page: string; submissionId: string }) => <p>{`Layout page ${page} of ${submissionId}`}</p>,
}));

const shown = vi.hoisted(() => ({ onEdit: null as null | ((edit: unknown) => void) }));
vi.mock('../components/map/MapView', () => ({
  MapView: ({ borderEditing }: { borderEditing?: { onEdit: (edit: unknown) => void } }) => {
    shown.onEdit = borderEditing?.onEdit ?? null;
    return <div data-testid="map" />;
  },
}));

import { findingsApi } from '../api/findingsApi';
import { intakeApi } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { studyStepsApi } from '../api/studyStepsApi';
import { StudyPage } from './StudyPage';

const LAST_ADDRESS_KEY = 'studyLastEmailAddress';

const CHAINS: Record<string, { wording: Record<string, string>; steps: [string, string | null][] }> = {
  [LAND_INTAKE_ROLE.SubmitterLiteStudyEdition]: {
    wording: { en: 'Lite' },
    steps: [
      ['Location', LAND_INTAKE_ROLE.SubmitterLocationPage],
      ['Data', LAND_INTAKE_ROLE.SubmitterLiteDataPage],
      ['Village and layout', null],
      ['Timeline', null],
    ],
  },
  [LAND_INTAKE_ROLE.SubmitterProStudyEdition]: {
    wording: { en: 'Pro' },
    steps: [
      ['Location', LAND_INTAKE_ROLE.SubmitterLocationPage],
      ['Data', LAND_INTAKE_ROLE.SubmitterProDataPage],
      ['Village', null],
      ['Layout', null],
      ['Timeline', null],
    ],
  },
};

// As the model answers once the confirmed site has its border: every step opens.
function chained(edition: string, submissionId: string | null) {
  const chain = CHAINS[edition];
  return {
    wording: chain.wording,
    steps: chain.steps.map(([english, pageRole], index) => ({
      pageRole, wording: { en: english }, opens: index === 0 || submissionId !== null,
    })),
  };
}

// The card's reading is what shows that the Data page has its answers.
function answerThePagesWith(rainfallMillimetres: number, topic: object) {
  const card = { reading: { kind: 'property', thing: '$scope', property: 'rainfallMillimetres' }, format: 'integer' };
  vi.mocked(findingsApi.readWithTicket).mockImplementation(async (_submissionId, _emailAddress, page) => ({
    findings: {
      specification: JSON.stringify(
        page === LAND_INTAKE_ROLE.SubmitterLocationPage
          ? { title: 'Location findings', sections: [] }
          : { title: 'Site data', sections: [{ ...topic, card }] },
      ),
      scopeId: 'site-1',
      things: [{
        Id: 'site-1',
        Name: 'Willow Bend',
        Properties: { utcOffsetSeconds: 0, rainfallMillimetres: { typeInfo: 'vos.Double', value: rainfallMillimetres } },
      }] as unknown as VosThing[],
      relationships: [],
      ranges: {},
      awaitsDiscovery: false,
      discoveryStopped: false,
    },
    ticket: 'ticket-5',
  }));
}

async function theDataPageIsDrawn(reading = '640') {
  await screen.findByRole('heading', { name: 'Site data' });
  await screen.findAllByText(reading);
}

async function theLocationPageIsDrawn() {
  await screen.findByRole('heading', { name: 'Location findings' });
  await waitFor(() => expect(screen.queryByText(i18n.t('study.location.loading'))).toBeNull());
}

beforeEach(async () => {
  vi.clearAllMocks();
  localStorage.clear();
  await i18n.changeLanguage('en');
  vi.mocked(intakeApi.askForCode).mockResolvedValue(undefined);
  vi.mocked(intakeApi.exchangeTicket).mockResolvedValue('ticket-1');
  vi.mocked(intakeApi.formOptions).mockResolvedValue({
    basemapSources: [],
    parcelLookup: false,
    placeSearch: true,
    areaMethod: 'meanSphereAreaMethod',
    boundarySources: { drawn: 'source-drawn', imported: 'source-imported' },
    themes: [],
    layerKinds: [],
    wording: {},
    lookups: [],
    mostSitesStudiedTogether: 10,
  } as unknown as FormOptions);
  vi.mocked(intakeApi.searchPlaces).mockResolvedValue({
    places: [{ name: 'Willow Bend Farm, Alentejo', latitude: 38.5, longitude: -7.9 }],
    attribution: null,
    ticket: 'ticket-2',
  });
  vi.mocked(intakeApi.borderElevation).mockResolvedValue({ elevation: null, ticket: 'ticket-3' });
  vi.mocked(intakeApi.submitWithTicket).mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-4' });
  answerThePagesWith(640, { theme: 'theme-water', widgets: [] });
  vi.mocked(studyStepsApi.readWithTicket).mockImplementation(async (edition, _emailAddress, submissionId, ticket) => (
    { answer: chained(edition, submissionId), ticket }
  ));
});

async function findDrawAndConfirm() {
  fireEvent.change(await screen.findByRole('searchbox', { name: 'Address or coordinates' }), { target: { value: 'Willow Bend' } });
  fireEvent.click(screen.getByRole('button', { name: 'Find' }));
  await screen.findByRole('button', { name: 'Draw border' });
  fireEvent.click(screen.getByRole('button', { name: 'Draw border' }));
  const corners = [
    { latitude: 38.5, longitude: -7.9 },
    { latitude: 38.5, longitude: -7.89 },
    { latitude: 38.51, longitude: -7.89 },
  ];
  corners.forEach((corner) => act(() => shown.onEdit!({ kind: 'place', corner })));
  act(() => shown.onEdit!({ kind: 'close' }));
  fireEvent.click(await screen.findByRole('button', { name: 'Confirm site' }));
}

async function findAndConfirmSite() {
  await findDrawAndConfirm();
  await screen.findByRole('heading', { name: 'Location findings' });
}

function typeInto(label: string, value: string) {
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
}

async function signIn() {
  typeInto('Email', 'ana.ferreira@example.pt');
  typeInto('Project name', 'Willow Bend');
  fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
  fireEvent.change(await screen.findByLabelText('Code'), { target: { value: '314159' } });
  fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));
  await screen.findByRole('navigation', { name: 'Study steps' });
}

function elementColouringBothThemes(text: HTMLElement) {
  return text.closest('.bg-zinc-50.text-zinc-900.dark\\:bg-zinc-950.dark\\:text-zinc-100');
}

describe('signing in', () => {
  it('asks for the address and the project name before anything else', () => {
    render(<StudyPage />);

    expect(screen.getByLabelText('Email')).toBeInTheDocument();
    expect(screen.getByLabelText('Project name')).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Study steps' })).not.toBeInTheDocument();
  });

  it('draws the sign-in in the colours of the light and the dark theme', () => {
    render(<StudyPage />);

    expect(elementColouringBothThemes(screen.getByRole('heading', { name: 'Sign in' }))).not.toBeNull();
  });

  it('says each thing wrong in a lighter red in the dark theme', async () => {
    vi.mocked(intakeApi.askForCode).mockRejectedValue(new Error('No code can be sent now.'));
    render(<StudyPage />);

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    expect(screen.getByText('Enter your email.')).toHaveClass('dark:text-red-400');
    expect(screen.getByText('Enter a project name.')).toHaveClass('dark:text-red-400');

    typeInto('Email', 'ana.ferreira');
    expect(screen.getByText('Enter a valid email address.')).toHaveClass('dark:text-red-400');

    typeInto('Email', 'ana.ferreira@example.pt');
    typeInto('Project name', 'Willow Bend');
    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    expect(await screen.findByRole('alert')).toHaveClass('dark:text-red-400');
  });

  it('starts with the address this browser signed in with last', () => {
    localStorage.setItem(LAST_ADDRESS_KEY, 'ana.ferreira@example.pt');

    render(<StudyPage />);

    expect(screen.getByLabelText('Email')).toHaveValue('ana.ferreira@example.pt');
  });

  it('starts with an empty address where the browser keeps nothing', () => {
    localStorage.setItem(LAST_ADDRESS_KEY, 'ana.ferreira@example.pt');
    // The whole object is replaced, because a property set on a browser's storage is stored as an item.
    vi.stubGlobal('localStorage', {
      getItem: () => {
        throw new Error('storage is off');
      },
      setItem: () => {
        throw new Error('storage is off');
      },
    });
    try {
      render(<StudyPage />);

      expect(screen.getByLabelText('Email')).toHaveValue('');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('says what is missing and sends nothing', () => {
    render(<StudyPage />);

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));

    expect(screen.getByText('Enter your email.')).toBeInTheDocument();
    expect(screen.getByText('Enter a project name.')).toBeInTheDocument();
    expect(intakeApi.askForCode).not.toHaveBeenCalled();
  });

  it('refuses an address that is not one', () => {
    render(<StudyPage />);
    typeInto('Email', 'ana.ferreira');
    typeInto('Project name', 'Willow Bend');

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));

    expect(screen.getByText('Enter a valid email address.')).toBeInTheDocument();
    expect(intakeApi.askForCode).not.toHaveBeenCalled();
  });

  it('sends a code to the address, asks for it, and remembers the address for this browser', async () => {
    render(<StudyPage />);
    typeInto('Email', ' ana.ferreira@example.pt ');
    typeInto('Project name', 'Willow Bend');

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));

    expect(await screen.findByLabelText('Code')).toBeInTheDocument();
    expect(intakeApi.askForCode).toHaveBeenCalledWith('ana.ferreira@example.pt');
    expect(localStorage.getItem(LAST_ADDRESS_KEY)).toBe('ana.ferreira@example.pt');
  });

  it('shows what the service said when it refuses to send a code', async () => {
    vi.mocked(intakeApi.askForCode).mockRejectedValue(new Error('That address has been sent as many codes as it can be for now.'));
    render(<StudyPage />);
    typeInto('Email', 'ana.ferreira@example.pt');
    typeInto('Project name', 'Willow Bend');

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));

    expect(await screen.findByText('That address has been sent as many codes as it can be for now.')).toBeInTheDocument();
    expect(screen.queryByLabelText('Code')).not.toBeInTheDocument();
  });

  it('spends the code on a ticket and opens the study under the project name', async () => {
    render(<StudyPage />);

    await signIn();

    expect(intakeApi.exchangeTicket).toHaveBeenCalledWith('ana.ferreira@example.pt', '314159');
    expect(screen.getByRole('banner')).toHaveTextContent('Willow Bend');
  });

  it('shows what the service said when it does not accept the code', async () => {
    vi.mocked(intakeApi.exchangeTicket).mockRejectedValue(new Error('That code is not the one sent, or it has expired.'));
    render(<StudyPage />);
    typeInto('Email', 'ana.ferreira@example.pt');
    typeInto('Project name', 'Willow Bend');
    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    fireEvent.change(await screen.findByLabelText('Code'), { target: { value: '000000' } });

    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText('That code is not the one sent, or it has expired.')).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Study steps' })).not.toBeInTheDocument();
  });
});

describe('the steps', () => {
  function stepNames() {
    return screen.getAllByRole('listitem').map((step) => step.textContent);
  }

  it('walks Lite through its steps until Pro is chosen', async () => {
    render(<StudyPage />);
    await signIn();

    expect(stepNames()).toEqual(['Location', 'Data', 'Village and layout', 'Timeline']);
  });

  it('walks Pro through its steps once chosen, and keeps the choice for this browser', async () => {
    render(<StudyPage />);
    await signIn();

    fireEvent.click(screen.getByRole('button', { name: 'Pro' }));

    await waitFor(() => expect(stepNames()).toEqual(['Location', 'Data', 'Village', 'Layout', 'Timeline']));
    expect(localStorage.getItem('studyEdition')).toBe('pro');
  });

  it('marks Location as the step in hand', async () => {
    render(<StudyPage />);
    await signIn();

    expect(screen.getByRole('button', { name: 'Location' })).toHaveAttribute('aria-current', 'step');
  });

  it('keeps Next waiting until a location is confirmed', async () => {
    render(<StudyPage />);
    await signIn();

    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  });

  it('says a location is needed when a later step is opened first, and stays on Location', async () => {
    render(<StudyPage />);
    await signIn();

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));

    expect(screen.getByText('Location needed')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Location' })).toHaveAttribute('aria-current', 'step');
  });

  it('shows the site’s address in the header once it is found', async () => {
    render(<StudyPage />);
    await signIn();

    fireEvent.change(await screen.findByRole('searchbox', { name: 'Address or coordinates' }), { target: { value: 'Willow Bend' } });
    fireEvent.click(screen.getByRole('button', { name: 'Find' }));

    await waitFor(() => expect(screen.getByRole('banner')).toHaveTextContent('Willow Bend Farm, Alentejo'));
  });

  it('no longer says a location is needed once the site is confirmed', async () => {
    render(<StudyPage />);
    await signIn();
    await findAndConfirmSite();

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));

    await theDataPageIsDrawn();
    expect(screen.queryByText('Location needed')).not.toBeInTheDocument();
  });
});

describe('the Data step', () => {
  async function confirmedIn(edition: 'Lite' | 'Pro') {
    render(<StudyPage />);
    await signIn();
    fireEvent.click(screen.getByRole('button', { name: edition }));
    await findAndConfirmSite();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Next' })).toBeEnabled());
  }

  it('opens in Pro once the site is confirmed, as the step in hand', async () => {
    await confirmedIn('Pro');

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));

    await theDataPageIsDrawn();
    expect(screen.getByRole('button', { name: 'Data' })).toHaveAttribute('aria-current', 'step');
    expect(screen.getByRole('button', { name: 'Location' })).not.toHaveAttribute('aria-current');
    expect(findingsApi.readWithTicket).toHaveBeenCalledWith(
      vi.mocked(intakeApi.submitWithTicket).mock.calls[0][0].submissionId,
      'ana.ferreira@example.pt',
      LAND_INTAKE_ROLE.SubmitterProDataPage,
      expect.any(String),
    );
  });

  it('is what Next opens in Pro', async () => {
    await confirmedIn('Pro');

    fireEvent.click(screen.getByRole('button', { name: 'Next' }));

    await theDataPageIsDrawn();
  });

  it('opens in Lite on the page its step shows', async () => {
    await confirmedIn('Lite');

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));

    await theDataPageIsDrawn();
    expect(findingsApi.readWithTicket).toHaveBeenCalledWith(
      expect.any(String), 'ana.ferreira@example.pt', LAND_INTAKE_ROLE.SubmitterLiteDataPage, expect.any(String),
    );
  });

  it('keeps a step that shows no page closed, with the site confirmed', async () => {
    await confirmedIn('Pro');

    fireEvent.click(screen.getByRole('button', { name: 'Village' }));

    expect(screen.getByRole('button', { name: 'Location' })).toHaveAttribute('aria-current', 'step');
  });

  it('gives way to Location when Lite is chosen while it is open', async () => {
    await confirmedIn('Pro');
    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn();

    fireEvent.click(screen.getByRole('button', { name: 'Lite' }));

    await waitFor(() => expect(screen.getByRole('button', { name: 'Location' })).toHaveAttribute('aria-current', 'step'));
    await theLocationPageIsDrawn();
    expect(screen.queryByRole('heading', { name: 'Site data' })).toBeNull();
  });

  it('hands the ticket its read answered with back to Location', async () => {
    await confirmedIn('Pro');
    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn();

    fireEvent.click(screen.getByRole('button', { name: 'Location' }));

    await waitFor(() => expect(vi.mocked(intakeApi.borderElevation).mock.lastCall?.[1]).toBe('ticket-5'));
    await theLocationPageIsDrawn();
  });

  async function twoSitesConfirmedInPro() {
    const border = (longitude: number) => [
      { latitude: 38.5, longitude },
      { latitude: 38.5, longitude: longitude + 0.01 },
      { latitude: 38.51, longitude: longitude + 0.01 },
    ];
    vi.mocked(intakeApi.readFile).mockResolvedValue({
      areas: [
        { name: 'Upper meadow', part: null, boundary: border(-7.9), hectares: 48.2 },
        { name: 'Lower terrace', part: null, boundary: border(-7.8), hectares: 33.04 },
      ],
      shapeNames: [],
      ticket: 'ticket-2',
    });
    let posts = 0;
    vi.mocked(intakeApi.submitWithTicket).mockImplementation(async () => ({
      accepted: { reference: `reference-${++posts}` },
      ticket: 'ticket-4',
    }));
    vi.mocked(intakeApi.sendDocument).mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-4' });
    render(<StudyPage />);
    await signIn();
    fireEvent.click(screen.getByRole('button', { name: 'Pro' }));
    fireEvent.change(await screen.findByLabelText('Parcel file'), { target: { files: [new File(['<kml/>'], 'sites.kml')] } });
    fireEvent.click(await screen.findByRole('button', { name: 'Choose all' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm 2 sites' }));
    await screen.findByRole('heading', { name: 'Location findings' });
    return vi.mocked(intakeApi.submitWithTicket).mock.calls.map(([posted]) => posted.submissionId);
  }

  it('reads the form’s options once for the study, under the ticket, however many steps and sites are opened', async () => {
    await twoSitesConfirmedInPro();
    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn();
    answerThePagesWith(710, { theme: 'theme-water', widgets: [] });
    fireEvent.click(screen.getByRole('button', { name: 'Lower terrace' }));
    await theDataPageIsDrawn('710');
    fireEvent.click(screen.getByRole('button', { name: 'Location' }));
    await theLocationPageIsDrawn();
    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn('710');

    expect(vi.mocked(intakeApi.formOptions).mock.calls).toEqual([['ticket-1']]);
  });

  it('asks for the form’s options again on the next step when they were refused on Location', async () => {
    vi.mocked(intakeApi.formOptions).mockRejectedValueOnce(new Error('The intake cannot read the model.'));
    render(<StudyPage />);
    await signIn();
    fireEvent.click(screen.getByRole('button', { name: 'Pro' }));
    expect(await screen.findByText('The intake cannot read the model.')).toBeVisible();
    await findDrawAndConfirm();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Next' })).toBeEnabled());

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));

    await theDataPageIsDrawn();
  });

  it('names each site of a file confirmed together, shows the first, and shows the one pressed', async () => {
    const proDataReadFor = () =>
      vi
        .mocked(findingsApi.readWithTicket)
        .mock.calls.filter(([, , page]) => page === LAND_INTAKE_ROLE.SubmitterProDataPage)
        .at(-1)?.[0];
    const [first, second] = await twoSitesConfirmedInPro();

    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn();

    const sites = screen.getByRole('list', { name: 'Sites studied' });
    expect(within(sites).getByRole('button', { pressed: true })).toHaveTextContent('Upper meadow');
    expect(screen.getByRole('banner')).toHaveTextContent('Upper meadow');
    expect(proDataReadFor()).toBe(first);

    answerThePagesWith(710, { theme: 'theme-water', widgets: [] });
    fireEvent.click(within(sites).getByRole('button', { name: 'Lower terrace' }));

    await waitFor(() => expect(proDataReadFor()).toBe(second));
    await theDataPageIsDrawn('710');
    expect(within(sites).getByRole('button', { pressed: true })).toHaveTextContent('Lower terrace');
    expect(screen.getByRole('banner')).toHaveTextContent('Lower terrace');
  });
});

describe('a ticket that has lapsed', () => {
  const RAN_OUT = 'Your sign-in has run out. Confirm your address again to go on where you were.';
  const precipitation = {
    theme: 'theme-water',
    widgets: [
      {
        type: 'columns',
        title: 'Monthly precipitation',
        unit: 'mm',
        format: 'integer',
        series: [{
          label: 'Precipitation',
          value: {
            kind: 'history',
            property: 'precipitationMillimetres',
            calendarYears: 1,
            minimumDaysPerYear: 365,
            steps: [{ fold: 'monthOfYear', function: 'Sum' }],
          },
        }],
      },
    ],
  };

  beforeEach(() => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({
      basemapSources: [],
      parcelLookup: false,
      placeSearch: true,
      areaMethod: 'meanSphereAreaMethod',
      boundarySources: { drawn: 'source-drawn' },
      themes: [{ id: 'theme-water', name: 'Water', colour: '#3B7DE0', icon: 'droplet', order: 1 }],
      layerKinds: [],
      wording: {},
      lookups: [],
    } as unknown as FormOptions);
    answerThePagesWith(640, precipitation);
    vi.mocked(findingsApi.reduceWithTicket)
      .mockRejectedValueOnce(refusalIn({ code: 'ticketExpired', error: 'The ticket has expired.' }, 403))
      .mockResolvedValue({ answer: { Groups: [], Samples: 0, UnusableSamples: 0 }, ticket: 'ticket-7' });
  });

  async function openTheWaterTopic() {
    render(<StudyPage />);
    await signIn();
    fireEvent.click(screen.getByRole('button', { name: 'Pro' }));
    await findAndConfirmSite();
    fireEvent.click(screen.getByRole('button', { name: 'Data' }));
    await theDataPageIsDrawn();
    fireEvent.click(screen.getByRole('button', { name: 'Water' }));
  }

  it('brings back the sign-in when a tile read is refused for its ticket, not "Press to ask again"', async () => {
    await openTheWaterTopic();

    expect(await screen.findByText(RAN_OUT)).toBeVisible();
    expect(screen.getByLabelText('Email')).toHaveValue('ana.ferreira@example.pt');
    expect(screen.getByLabelText('Project name')).toHaveValue('Willow Bend');
    expect(screen.queryByText('Press to ask again.')).toBeNull();
  });

  it('draws the sign-in it brings back in the colours of the light and the dark theme', async () => {
    await openTheWaterTopic();

    expect(elementColouringBothThemes(await screen.findByText(RAN_OUT))).not.toBeNull();
  });

  it('keeps the step and the topic, and asks the tile again under the new ticket once signed in', async () => {
    await openTheWaterTopic();
    await screen.findByText(RAN_OUT);
    vi.mocked(intakeApi.exchangeTicket).mockResolvedValue('ticket-6');

    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    fireEvent.change(await screen.findByLabelText('Code'), { target: { value: '271828' } });
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));

    const tile = await screen.findByRole('button', { name: 'Monthly precipitation' });
    expect(tile).toBeVisible();
    expect(screen.queryByText(RAN_OUT)).toBeNull();
    expect(screen.getByRole('button', { name: 'Data' })).toHaveAttribute('aria-current', 'step');
    await waitFor(() => expect(vi.mocked(findingsApi.reduceWithTicket).mock.lastCall?.[1]).toBe('ticket-6'));
    expect(await within(tile).findByText('Not assessed')).toBeVisible();
    expect(within(tile).queryByText('Press to ask again.')).toBeNull();
  });
});

describe('the steps the model chains', () => {
  const CHAIN = {
    wording: { en: 'Lite' },
    steps: [
      { pageRole: LAND_INTAKE_ROLE.SubmitterLocationPage, wording: { en: 'Place' }, opens: true },
      { pageRole: LAND_INTAKE_ROLE.SubmitterLiteDataPage, wording: { en: 'Figures' }, opens: false },
      { pageRole: null, wording: { en: 'Plan' }, opens: false },
    ],
  };
  const OPENED = { ...CHAIN, steps: CHAIN.steps.map((step) => ({ ...step, opens: true })) };

  beforeEach(() => {
    vi.mocked(studyStepsApi.readWithTicket).mockResolvedValue({ answer: CHAIN, ticket: 'ticket-6' });
  });

  async function signedIn() {
    render(<StudyPage />);
    await signIn();
    await screen.findByRole('button', { name: 'Figures' });
  }

  it('draws the steps the service answers for the chosen edition, in its order', async () => {
    await signedIn();

    expect(screen.getAllByRole('listitem').map((step) => step.textContent)).toEqual(['Place', 'Figures', 'Plan']);
    expect(studyStepsApi.readWithTicket).toHaveBeenCalledWith(
      LAND_INTAKE_ROLE.SubmitterLiteStudyEdition, 'ana.ferreira@example.pt', null, expect.any(String),
    );
  });

  it('asks for the Pro chain once Pro is chosen', async () => {
    await signedIn();

    fireEvent.click(screen.getByRole('button', { name: 'Pro' }));

    await waitFor(() => expect(studyStepsApi.readWithTicket).toHaveBeenLastCalledWith(
      LAND_INTAKE_ROLE.SubmitterProStudyEdition, 'ana.ferreira@example.pt', null, expect.any(String),
    ));
  });

  it.each([
    ['Village', LAND_INTAKE_ROLE.SubmitterProVillagePage],
    ['Layout', LAND_INTAKE_ROLE.SubmitterProLayoutPage],
  ])('opens the %s page on the step that shows it, for the confirmed submission', async (name, pageRole) => {
    vi.mocked(studyStepsApi.readWithTicket).mockResolvedValue({
      answer: {
        ...OPENED,
        steps: [...OPENED.steps, { pageRole, wording: { en: 'Homes' }, opens: true }],
      },
      ticket: 'ticket-6',
    });
    await signedIn();
    await findAndConfirmSite();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Next' })).toBeEnabled());

    fireEvent.click(screen.getByRole('button', { name: 'Homes' }));

    const { submissionId } = vi.mocked(intakeApi.submitWithTicket).mock.calls[0][0];
    expect(await screen.findByText(`${name} page ${pageRole} of ${submissionId}`)).toBeInTheDocument();
  });

  it('marks a step that shows no page as coming soon, and only that one', async () => {
    await signedIn();

    expect(screen.getByRole('button', { name: 'Plan' })).toHaveAttribute('title', 'Coming soon');
    expect(screen.getByRole('button', { name: 'Figures' })).not.toHaveAttribute('title');
  });

  it('keeps Next waiting while the service answers the next step as closed', async () => {
    await signedIn();

    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  });

  it('asks again for the confirmed submission, and lets Next open the step the answer opens', async () => {
    await signedIn();
    vi.mocked(studyStepsApi.readWithTicket).mockResolvedValue({ answer: OPENED, ticket: 'ticket-7' });

    await findAndConfirmSite();

    await waitFor(() => expect(studyStepsApi.readWithTicket).toHaveBeenLastCalledWith(
      LAND_INTAKE_ROLE.SubmitterLiteStudyEdition,
      'ana.ferreira@example.pt',
      vi.mocked(intakeApi.submitWithTicket).mock.calls[0][0].submissionId,
      expect.any(String),
    ));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Next' })).toBeEnabled());
  });

  it('says what the service said when it cannot answer the steps', async () => {
    vi.mocked(studyStepsApi.readWithTicket).mockRejectedValue(new Error('This service cannot answer at the moment.'));
    render(<StudyPage />);
    typeInto('Email', 'ana.ferreira@example.pt');
    typeInto('Project name', 'Willow Bend');
    fireEvent.click(screen.getByRole('button', { name: 'Continue' }));
    fireEvent.change(await screen.findByLabelText('Code'), { target: { value: '314159' } });
    fireEvent.click(screen.getByRole('button', { name: 'Confirm' }));

    expect(await screen.findByText('This service cannot answer at the moment.')).toBeInTheDocument();
  });
});

describe('in another page language', () => {
  it('words the sign-in in the reader language', async () => {
    await i18n.changeLanguage('de');
    render(<StudyPage />);

    fireEvent.click(screen.getByRole('button', { name: i18n.t('study.signIn.continue') }));

    expect(screen.getByText(i18n.t('study.signIn.emailMissing'))).toBeInTheDocument();
    expect(i18n.t('study.signIn.emailMissing')).not.toBe('Enter your email.');
  });
});

describe('the page document', () => {
  it('sets the tab title, language and reading direction itself, since the study page is served with no application shell', async () => {
    await i18n.changeLanguage('ar');
    render(<StudyPage />);

    await waitFor(() => expect(document.title).toBe('دراسة الموقع'));
    expect(document.documentElement.getAttribute('lang')).toBe('ar');
    expect(document.documentElement.getAttribute('dir')).toBe('rtl');
  });
});
