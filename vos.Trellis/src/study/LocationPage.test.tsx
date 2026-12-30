import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { useRef, useState } from 'react';
import type { VosThing } from '@tendril-ui/tendril';
import i18n from '../i18n';
import { findingsApi } from '../api/findingsApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { refusalIn } from '../api/refusals';
import type { FindingsAnswer } from '../publicPages/answeredFindings';
import type { BorderEdit } from '../components/map/borderEdit';
import type { BoundaryPoint } from '../utils/borderGeometry';

interface ShownMap {
  latitude: number;
  longitude: number;
  boundary?: readonly BoundaryPoint[];
  borderEditing?: { placesCorners: boolean; movesCorners: boolean; onEdit: (edit: BorderEdit) => void };
  plots?: readonly (readonly BoundaryPoint[])[];
  chosenPlots?: readonly number[];
  onPlotPress?: (index: number) => void;
  onViewSettle?: (view: object, zoom: number) => void;
  showMarker?: boolean;
  boundaryLabel?: string;
  layerFeatures?: readonly unknown[];
}

const shown = vi.hoisted(() => ({ map: null as ShownMap | null }));

vi.mock('../components/map/MapView', () => ({
  MapView: (props: ShownMap) => {
    shown.map = props;
    return <div data-testid="map" />;
  },
}));

vi.mock('../api/intakeApi', () => ({
  intakeApi: {
    formOptions: vi.fn(),
    searchPlaces: vi.fn(),
    readFile: vi.fn(),
    plotsInView: vi.fn(),
    borderElevation: vi.fn(),
    submitWithTicket: vi.fn(),
    sendDocument: vi.fn(),
    removeDocument: vi.fn(),
  },
}));
vi.mock('../api/findingsApi', () => ({ findingsApi: { readWithTicket: vi.fn(), reduceWithTicket: vi.fn() } }));

import { intakeApi, type FormOptions } from '../api/intakeApi';
import { LocationPage } from './LocationPage';
import type { LocationSite } from './locationSite';

const at = (latitude: number, longitude: number): BoundaryPoint => ({ latitude, longitude });
const BORDER = [at(25.149, 55.55), at(25.149, 55.553), at(25.152, 55.553), at(25.152, 55.55)];
const SESSION = { emailAddress: 'planner@example.org', projectName: 'Oasis', ticket: 'ticket-1' };

const FORM = {
  basemapSources: [],
  parcelLookup: true,
  placeSearch: true,
  areaMethod: 'meanSphereAreaMethod',
  boundarySources: { drawn: 'source-drawn', imported: 'source-imported', register: 'source-register' },
  themes: [],
  layerKinds: [],
  wording: {},
  lookups: [],
  mostSitesStudiedTogether: 10,
} as unknown as FormOptions;

const CONFIRMED_SITE: LocationSite = {
  address: null,
  position: BORDER[0],
  parcelName: null,
  border: BORDER,
  borderSource: 'drawn',
  plotLabel: null,
  givenHectares: null,
};

const confirmed = vi.fn();
const sitesShown: (LocationSite | null)[] = [];
const readForm = () => intakeApi.formOptions(SESSION.ticket);

function Page({
  confirmedAtStart = null,
  siteAtStart = null,
}: {
  confirmedAtStart?: string | null;
  siteAtStart?: LocationSite | null;
}) {
  const [site, setSite] = useState<LocationSite | null>(siteAtStart);
  const [submissionId, setSubmissionId] = useState<string | null>(confirmedAtStart);
  const ticket = useRef(SESSION.ticket);
  return (
    <LocationPage
      session={SESSION}
      ticket={ticket}
      readForm={readForm}
      submissionId={submissionId}
      site={site}
      onSiteChange={(changed) => {
        sitesShown.push(changed);
        setSite(changed);
        setSubmissionId(null);
      }}
      onConfirmed={(confirmedSites) => {
        confirmed(confirmedSites);
        setSubmissionId(confirmedSites[0].submissionId);
      }}
    />
  );
}

const map = () => shown.map!;
const edit = (made: BorderEdit) => act(() => map().borderEditing!.onEdit(made));
const press = (name: string) => fireEvent.click(screen.getByRole('button', { name }));
const fact = (name: string) => screen.getByRole('definition', { name });

async function opened() {
  render(<Page />);
  await screen.findByTestId('map');
}

async function findSiteByCoordinates() {
  fireEvent.change(screen.getByRole('searchbox', { name: 'Address or coordinates' }), { target: { value: '25.150467, 55.551533' } });
  press('Find');
  await screen.findByRole('definition', { name: 'Coordinates' });
}

async function drawBorder(corners = BORDER) {
  press('Draw border');
  corners.forEach((corner) => edit({ kind: 'place', corner }));
  edit({ kind: 'close' });
  await screen.findByRole('button', { name: 'Redraw' });
}

beforeEach(async () => {
  vi.clearAllMocks();
  shown.map = null;
  sitesShown.length = 0;
  await i18n.changeLanguage('en');
  vi.mocked(intakeApi.formOptions).mockResolvedValue(FORM);
  vi.mocked(intakeApi.borderElevation).mockResolvedValue({
    elevation: { siteMetres: 100.4, lowestMetres: 90, highestMetres: 120, attribution: null },
    ticket: 'ticket-elevation',
  });
});

describe('before a site', () => {
  it('asks for an address or coordinates, or a parcel file, over the map', async () => {
    await opened();

    expect(screen.getByRole('heading', { name: 'Location' })).toBeInTheDocument();
    expect(screen.getByText("Search for your site's address, or type its coordinates, to locate it on the map.")).toBeInTheDocument();
    expect(screen.getByText('Or start from a parcel file.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Import file' })).toBeInTheDocument();
    expect(map()).toMatchObject({ latitude: 24, longitude: 47, showMarker: false });
  });

  it('opens the file chooser from Import file, before a site and after one', async () => {
    const chooserOpened = vi.spyOn(HTMLInputElement.prototype, 'click').mockImplementation(() => {});
    try {
      await opened();
      press('Import file');
      await findSiteByCoordinates();
      press('Import file');

      expect(chooserOpened).toHaveBeenCalledTimes(2);
    } finally {
      chooserOpened.mockRestore();
    }
  });

  it('shows what the intake said when it cannot give the form', async () => {
    vi.mocked(intakeApi.formOptions).mockRejectedValue(new Error('The intake cannot read the model.'));
    await opened();

    expect(await screen.findByRole('alert')).toHaveTextContent('The intake cannot read the model.');
  });
});

describe('finding the site', () => {
  it('takes typed coordinates as the site without a search', async () => {
    await opened();

    await findSiteByCoordinates();

    expect(intakeApi.searchPlaces).not.toHaveBeenCalled();
    expect(fact('Coordinates')).toHaveTextContent('25.15047°N, 55.55153°E');
    expect(map()).toMatchObject({ latitude: 25.150467, longitude: 55.551533, showMarker: true });
  });

  it('searches for an address, carrying the ticket, and takes the first place found', async () => {
    vi.mocked(intakeApi.searchPlaces).mockResolvedValue({
      places: [
        { name: 'Al Awir 2, Dubai', latitude: 25.15, longitude: 55.55 },
        { name: 'Al Awir 1, Dubai', latitude: 25.1, longitude: 55.5 },
      ],
      attribution: null,
      ticket: 'ticket-2',
    });
    await opened();

    fireEvent.change(screen.getByRole('searchbox', { name: 'Address or coordinates' }), { target: { value: 'Al Awir' } });
    press('Find');

    await screen.findByRole('definition', { name: 'Address' });
    expect(intakeApi.searchPlaces).toHaveBeenCalledWith('Al Awir', 'ticket-1');
    expect(fact('Address')).toHaveTextContent('Al Awir 2, Dubai');
  });

  it('says what to type when the box is empty', async () => {
    await opened();

    press('Find');

    expect(await screen.findByText('Type an address or coordinates (e.g. 25.1505, 55.5515).')).toBeInTheDocument();
  });

  it('says so when nothing is found, and when the search is unavailable', async () => {
    vi.mocked(intakeApi.searchPlaces).mockResolvedValueOnce({ places: [], attribution: null, ticket: 'ticket-2' }).mockRejectedValueOnce(new Error('down'));
    await opened();
    const box = screen.getByRole('searchbox', { name: 'Address or coordinates' });

    fireEvent.change(box, { target: { value: 'Nowhere' } });
    press('Find');
    expect(await screen.findByText('No match found. Try a town or a street.')).toBeInTheDocument();

    fireEvent.change(box, { target: { value: 'Somewhere' } });
    await waitFor(() => expect(screen.queryByText('No match found. Try a town or a street.')).not.toBeInTheDocument());
    press('Find');
    expect(await screen.findByText('Search is unavailable right now.', {}, { timeout: 3000 })).toBeInTheDocument();
  });
});

describe('drawing the border', () => {
  it('places corners and closes on the first, then measures the border with the form’s method', async () => {
    await opened();
    await findSiteByCoordinates();

    await drawBorder();

    expect(fact('Site area')).toHaveTextContent(/^\d+\.\d ha \(drawn\)$/);
    expect(sitesShown.at(-1)).toMatchObject({ border: BORDER, borderSource: 'drawn' });
  });

  it('refuses a corner that would make the border cross itself', async () => {
    await opened();
    await findSiteByCoordinates();
    press('Draw border');
    [at(0, 0), at(0, 2), at(2, 1)].forEach((corner) => edit({ kind: 'place', corner }));

    edit({ kind: 'place', corner: at(-1, 1) });

    expect(screen.getByRole('alert')).toHaveTextContent('Borders can’t cross themselves');
    expect(map().boundary).toHaveLength(3);
  });

  it('takes back the last corner, finishes on Done from three corners, and cancels on Esc', async () => {
    await opened();
    await findSiteByCoordinates();
    press('Draw border');
    BORDER.slice(0, 2).forEach((corner) => edit({ kind: 'place', corner }));
    expect(screen.getByRole('button', { name: 'Done' })).toBeDisabled();

    press('Undo corner');
    expect(map().boundary).toHaveLength(1);
    fireEvent.keyDown(window, { key: 'Escape' });

    expect(map().borderEditing).toBeUndefined();
    expect(screen.getByRole('button', { name: 'Draw border' })).toBeInTheDocument();
  });

  it('undoes on Backspace and finishes on Enter', async () => {
    await opened();
    await findSiteByCoordinates();
    press('Draw border');
    [...BORDER, at(25.15, 55.549)].forEach((corner) => edit({ kind: 'place', corner }));

    fireEvent.keyDown(window, { key: 'Backspace' });
    fireEvent.keyDown(window, { key: 'Enter' });

    expect(await screen.findByRole('button', { name: 'Redraw' })).toBeInTheDocument();
    expect(sitesShown.at(-1)?.border).toEqual(BORDER);
  });

  it('edits a border by moving corners, with the area following, and finishes on Done', async () => {
    await opened();
    await findSiteByCoordinates();
    await drawBorder();
    const before = fact('Site area').textContent;

    press('Edit border');
    expect(map().borderEditing).toMatchObject({ placesCorners: false, movesCorners: true });
    edit({ kind: 'move', index: 2, to: at(25.16, 55.56) });
    expect(fact('Site area').textContent).not.toBe(before);
    press('Done');

    expect(await screen.findByRole('button', { name: 'Redraw' })).toBeInTheDocument();
    expect(sitesShown.at(-1)?.border[2]).toEqual(at(25.16, 55.56));
  });

  it('finishes editing on Esc, keeping the moved corner', async () => {
    await opened();
    await findSiteByCoordinates();
    await drawBorder();
    press('Edit border');
    edit({ kind: 'move', index: 2, to: at(25.16, 55.56) });

    fireEvent.keyDown(window, { key: 'Escape' });

    expect(await screen.findByRole('button', { name: 'Redraw' })).toBeInTheDocument();
    expect(sitesShown.at(-1)?.border[2]).toEqual(at(25.16, 55.56));
  });

  it('starts a new border on Redraw', async () => {
    await opened();
    await findSiteByCoordinates();
    await drawBorder();

    press('Redraw');

    expect(map().boundary).toEqual([]);
    expect(map().borderEditing).toMatchObject({ placesCorners: true, movesCorners: false });
  });

  it('clears the border', async () => {
    await opened();
    await findSiteByCoordinates();
    await drawBorder();

    press('Clear');

    expect(fact('Site area')).toHaveTextContent('—');
    expect(screen.getByRole('button', { name: 'Draw border' })).toBeInTheDocument();
  });
});

describe('the elevation', () => {
  it('is looked up for a finished border and shows the range within it', async () => {
    await opened();
    await findSiteByCoordinates();

    await drawBorder();

    await waitFor(() => expect(fact('Elevation')).toHaveTextContent('100 m (90–120 m within border)'));
    expect(intakeApi.borderElevation).toHaveBeenCalledWith(BORDER, 'ticket-1');
  });

  it('is never looked up while a border is being drawn, and reads — when the lookup fails', async () => {
    vi.mocked(intakeApi.borderElevation).mockRejectedValue(new Error('down'));
    await opened();
    await findSiteByCoordinates();
    press('Draw border');
    BORDER.forEach((corner) => edit({ kind: 'place', corner }));
    expect(intakeApi.borderElevation).not.toHaveBeenCalled();

    edit({ kind: 'close' });

    await waitFor(() => expect(fact('Elevation')).toHaveTextContent('—'));
  });
});

describe('importing a parcel file', () => {
  const FILE = new File(['<kml/>'], 'site.kml', { type: 'application/vnd.google-earth.kml+xml' });

  function choose(file = FILE) {
    fireEvent.change(screen.getByLabelText('Parcel file'), { target: { files: [file] } });
  }

  it('sends the file with the address and ticket, and takes its one polygon as the border with no list', async () => {
    vi.mocked(intakeApi.readFile).mockResolvedValue({
      areas: [{ name: 'North field', part: null, boundary: BORDER, hectares: 10.14 }],
      shapeNames: ['North field'],
      ticket: 'ticket-2',
    });
    await opened();

    choose();

    expect(await screen.findByRole('definition', { name: 'Site area' })).toHaveTextContent('10.1 ha (from file)');
    expect(intakeApi.readFile).toHaveBeenCalledWith(FILE, 'planner@example.org', 'ticket-1');
    expect(sitesShown.at(-1)).toMatchObject({ parcelName: 'North field', borderSource: 'imported' });
    expect(screen.queryByRole('list', { name: 'Choose the site to study from this file.' })).not.toBeInTheDocument();
    expect(map().plots).toBeUndefined();
  });

  const shifted = (by: number) => BORDER.map((corner) => at(corner.latitude, corner.longitude + by));
  const SEVERAL = [
    { name: 'Upper meadow', part: null, boundary: BORDER, hectares: 48.2 },
    { name: 'Lower terrace', part: null, boundary: shifted(0.01), hectares: 33.04 },
    { name: 'Hillside', part: 2, boundary: shifted(0.02), hectares: 22.26 },
    { name: null, part: null, boundary: shifted(0.03), hectares: 10.68 },
  ];
  const fileSites = () => screen.getByRole('list', { name: 'Choose the site to study from this file.' });

  it('lists every polygon of a file of several by name and area, chooses the largest first, and draws each on the map', async () => {
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: SEVERAL, shapeNames: [], ticket: 'ticket-2' });
    await opened();

    choose();

    expect(await screen.findByRole('definition', { name: 'Site area' })).toHaveTextContent('48.2 ha (from file)');
    expect(within(fileSites()).getAllByRole<HTMLInputElement>('checkbox').map(siteWords)).toEqual([
      'Upper meadow · 48.2 ha',
      'Lower terrace · 33.0 ha',
      'Hillside, part 2 · 22.3 ha',
      'Unnamed area · 10.7 ha',
    ]);
    expect(tickedSites()).toEqual(['Upper meadow · 48.2 ha']);
    expect(map().plots).toEqual(SEVERAL.map((area) => area.boundary));
  });

  const siteWords = (box: HTMLInputElement) => box.labels![0].textContent;
  const tickedSites = () => within(fileSites()).getAllByRole<HTMLInputElement>('checkbox', { checked: true }).map(siteWords);
  const tick = (name: string) => fireEvent.click(within(fileSites()).getByRole('checkbox', { name }));

  async function severalRead(mostSitesStudiedTogether = 10) {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, mostSitesStudiedTogether });
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: SEVERAL, shapeNames: [], ticket: 'ticket-2' });
    await opened();
    choose();
    await screen.findByRole('definition', { name: 'Site area' });
  }

  it('chooses each polygon pressed in the list or on the map beside those chosen and shows it, and leaves out one pressed again', async () => {
    await severalRead();

    tick('Lower terrace · 33.0 ha');

    expect(tickedSites()).toEqual(['Upper meadow · 48.2 ha', 'Lower terrace · 33.0 ha']);
    expect(fact('Site area')).toHaveTextContent('33.0 ha (from file)');
    expect(sitesShown.at(-1)).toMatchObject({ parcelName: 'Lower terrace', border: SEVERAL[1].boundary });
    expect(map().chosenPlots).toEqual([0, 1]);

    tick('Upper meadow · 48.2 ha');
    expect(tickedSites()).toEqual(['Lower terrace · 33.0 ha']);

    tick('Lower terrace · 33.0 ha');
    expect(tickedSites()).toEqual(['Lower terrace · 33.0 ha']);

    act(() => map().onPlotPress!(2));

    expect(tickedSites()).toEqual(['Lower terrace · 33.0 ha', 'Hillside, part 2 · 22.3 ha']);
    expect(fact('Site area')).toHaveTextContent('22.3 ha (from file)');
    expect(sitesShown.at(-1)).toMatchObject({ parcelName: 'Hillside', border: SEVERAL[2].boundary });
    await waitFor(() => expect(fact('Elevation')).toHaveTextContent('100 m (90–120 m within border)'));
  });

  it('confirms every polygon Choose all chose as its own submission with the file, one after another', async () => {
    const file = new File(['<kml/>'], 'sites.kml');
    let posts = 0;
    vi.mocked(intakeApi.submitWithTicket).mockImplementation(async () => ({
      accepted: { reference: `reference-${++posts}` },
      ticket: `ticket-posted-${posts}`,
    }));
    vi.mocked(intakeApi.sendDocument).mockImplementation(async (submissionId) => ({
      documentId: `document-${submissionId}`,
      ticket: `ticket-sent-${submissionId}`,
    }));
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: SEVERAL, shapeNames: [], ticket: 'ticket-2' });
    await opened();
    fireEvent.change(screen.getByLabelText('Parcel file'), { target: { files: [file] } });
    await screen.findByRole('definition', { name: 'Site area' });

    press('Choose all');
    press('Confirm 4 sites');

    await waitFor(() => expect(confirmed).toHaveBeenCalled());
    const calls = vi.mocked(intakeApi.submitWithTicket).mock.calls;
    const submissionIds = calls.map(([posted]) => posted.submissionId);
    expect(calls.map(([posted]) => posted.parcel?.boundary)).toEqual(SEVERAL.map((area) => area.boundary));
    expect(calls.slice(0, 3).map(([posted]) => posted.site?.name)).toEqual(['Upper meadow', 'Lower terrace', 'Hillside']);
    expect(new Set(submissionIds).size).toBe(4);
    expect(calls[1][1]).toBe(`ticket-sent-${submissionIds[0]}`);
    expect(vi.mocked(intakeApi.sendDocument).mock.calls.map(([submissionId, sent]) => [submissionId, sent])).toEqual(
      submissionIds.map((submissionId) => [submissionId, file]),
    );
    expect(confirmed).toHaveBeenCalledWith([
      { submissionId: submissionIds[0], name: 'Upper meadow' },
      { submissionId: submissionIds[1], name: 'Lower terrace' },
      { submissionId: submissionIds[2], name: 'Hillside, part 2' },
      { submissionId: submissionIds[3], name: 'Unnamed area' },
    ]);
  });

  it('says how many sites were sent when a later one is refused, and confirming again sends only the rest', async () => {
    await severalRead();
    vi.mocked(intakeApi.submitWithTicket)
      .mockReset()
      .mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-posted' })
      .mockResolvedValueOnce({ accepted: { reference: 'reference-1' }, ticket: 'ticket-posted' })
      .mockRejectedValueOnce(new Error('the service is busy'));
    vi.mocked(intakeApi.sendDocument)
      .mockReset()
      .mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-sent' });
    press('Choose all');
    press('Confirm 4 sites');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('the service is busy');
    expect(alert).toHaveTextContent('1 of 4 sites were sent. Confirm again to send the rest.');
    expect(confirmed).not.toHaveBeenCalled();

    press('Confirm 4 sites');

    await waitFor(() => expect(confirmed).toHaveBeenCalled());
    const posted = vi.mocked(intakeApi.submitWithTicket).mock.calls.map(([submission]) => submission);
    expect(posted.map((submission) => submission.parcel?.boundary)).toEqual(
      [0, 1, 1, 2, 3].map((index) => SEVERAL[index].boundary),
    );
    expect(posted[2].submissionId).toBe(posted[1].submissionId);
    const sentOnce = [0, 1, 3, 4].map((index) => posted[index].submissionId);
    expect(vi.mocked(intakeApi.sendDocument).mock.calls.map(([submissionId]) => submissionId)).toEqual(sentOnce);
    expect(confirmed.mock.calls[0][0].map((site: { submissionId: string }) => site.submissionId)).toEqual(sentOnce);
  });

  it('sends only the file again when the site was sent and its file was refused', async () => {
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: [SEVERAL[0]], shapeNames: [], ticket: 'ticket-2' });
    vi.mocked(intakeApi.submitWithTicket)
      .mockReset()
      .mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-posted' });
    vi.mocked(intakeApi.sendDocument)
      .mockReset()
      .mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-sent' })
      .mockRejectedValueOnce(new Error('the file was not kept'));
    await opened();
    fireEvent.change(screen.getByLabelText('Parcel file'), { target: { files: [new File(['<kml/>'], 'site.kml')] } });
    await screen.findByRole('definition', { name: 'Site area' });

    press('Confirm site');
    expect(await screen.findByRole('alert')).toHaveTextContent('the file was not kept');
    expect(screen.getByRole('alert')).not.toHaveTextContent('Confirm again');

    press('Confirm site');

    await waitFor(() => expect(confirmed).toHaveBeenCalled());
    expect(intakeApi.submitWithTicket).toHaveBeenCalledTimes(1);
    const [[submission]] = vi.mocked(intakeApi.submitWithTicket).mock.calls;
    expect(vi.mocked(intakeApi.sendDocument).mock.calls.map(([submissionId]) => submissionId)).toEqual([
      submission.submissionId,
      submission.submissionId,
    ]);
  });

  it('confirms the sites when the service has no place for their file, and says that it was not kept', async () => {
    await severalRead();
    vi.mocked(intakeApi.submitWithTicket)
      .mockReset()
      .mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-posted' })
      .mockResolvedValueOnce({ accepted: { reference: 'reference-1' }, ticket: 'ticket-posted' })
      .mockRejectedValueOnce(new Error('the service is busy'));
    vi.mocked(intakeApi.sendDocument)
      .mockReset()
      .mockRejectedValue(refusalIn({ code: 'filesNotTaken', error: 'Files are not taken here.' }, 404));
    press('Choose all');
    press('Confirm 4 sites');
    expect(await screen.findByRole('alert')).toHaveTextContent('the service is busy 1 of 4 sites were sent.');

    press('Confirm 4 sites');

    await waitFor(() => expect(confirmed).toHaveBeenCalled());
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByText('The file was not kept, because files are not taken here.')).toBeInTheDocument();
    const posted = vi.mocked(intakeApi.submitWithTicket).mock.calls.map(([submission]) => submission.submissionId);
    expect(posted[2]).toBe(posted[1]);
    const sentOnce = [0, 1, 3, 4].map((index) => posted[index]);
    expect(vi.mocked(intakeApi.sendDocument).mock.calls.map(([submissionId]) => submissionId)).toEqual(sentOnce);
    expect(confirmed.mock.calls[0][0].map((site: { submissionId: string }) => site.submissionId)).toEqual(sentOnce);
  });

  it('says how many polygons a file holds past the most studied together, offers no Choose all, and holds a choice of more', async () => {
    await severalRead(2);

    expect(screen.getByText('This file holds 4 sites. At most 2 can be studied together.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Choose all' })).not.toBeInTheDocument();

    tick('Lower terrace · 33.0 ha');
    tick('Hillside, part 2 · 22.3 ha');
    expect(screen.getByRole('button', { name: 'Confirm 3 sites' })).toBeDisabled();

    tick('Hillside, part 2 · 22.3 ha');
    expect(screen.getByRole('button', { name: 'Confirm 2 sites' })).toBeEnabled();
    await waitFor(() => expect(fact('Elevation')).toHaveTextContent('100 m (90–120 m within border)'));
  });

  const searchBox = () => screen.getByRole<HTMLInputElement>('searchbox', { name: 'Address or coordinates' });
  const fileRead = () =>
    vi.mocked(intakeApi.readFile).mockResolvedValue({
      areas: [{ name: 'North field', part: null, boundary: BORDER, hectares: 10.14 }],
      shapeNames: ['North field'],
      ticket: 'ticket-2',
    });

  it('fills the empty search box with the border’s centre, as the Coordinates fact shows it', async () => {
    fileRead();
    await opened();

    choose();

    const coordinates = (await screen.findByRole('definition', { name: 'Coordinates' })).textContent;
    expect(coordinates).toMatch(/^25\.\d{5}°N, 55\.\d{5}°E$/);
    expect(searchBox().value).toBe(coordinates);
  });

  it('keeps the address a search found in the search box', async () => {
    fileRead();
    vi.mocked(intakeApi.searchPlaces).mockResolvedValue({
      places: [{ name: 'Al Awir 2, Dubai', latitude: 25.15, longitude: 55.55 }],
      attribution: null,
      ticket: 'ticket-2',
    });
    await opened();
    fireEvent.change(searchBox(), { target: { value: 'Al Awir' } });
    press('Find');
    await screen.findByRole('definition', { name: 'Address' });

    choose();

    await screen.findByRole('definition', { name: 'Site area' });
    expect(searchBox().value).toBe('Al Awir 2, Dubai');
    expect(fact('Address')).toHaveTextContent('Al Awir 2, Dubai');
  });

  it('asks no search and keeps the border when Find is pressed on the coordinates it filled in', async () => {
    fileRead();
    await opened();
    choose();
    await screen.findByRole('definition', { name: 'Site area' });
    expect(searchBox().value).not.toBe('');
    const shownBefore = sitesShown.length;

    press('Find');
    await act(() => new Promise((resolve) => setTimeout(resolve, 0)));

    expect(intakeApi.searchPlaces).not.toHaveBeenCalled();
    expect(sitesShown).toHaveLength(shownBefore);
    expect(fact('Site area')).toHaveTextContent('10.1 ha (from file)');
  });

  it('says so when the file holds no polygon, and when the intake refuses it', async () => {
    vi.mocked(intakeApi.readFile)
      .mockResolvedValueOnce({ areas: [], shapeNames: ['A track'], ticket: 'ticket-2' })
      .mockRejectedValueOnce(new Error('the file is not a parcel file'));
    await opened();

    choose();
    expect(await screen.findByText('No polygon found in this file.')).toBeInTheDocument();
    choose();
    expect(await screen.findByText('Could not read the file: the file is not a parcel file')).toBeInTheDocument();
  });
});

describe('choosing a plot', () => {
  const PLOT = { boundary: BORDER, identifier: 'Plot 7', areaHectares: 9.04 };
  const VIEW = { southLatitude: 25.14, westLongitude: 55.54, northLatitude: 25.16, eastLongitude: 55.56 };

  it('is greyed as coming soon where the model holds no plot register', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, parcelLookup: false });
    await opened();
    await findSiteByCoordinates();

    expect(screen.getByRole('button', { name: 'Choose plot' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Choose plot' })).toHaveAttribute('title', 'Coming soon: needs cadastral plot data');
  });

  it('asks for the plots in view once the map rests close in, and takes the one pressed with its register area', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    vi.mocked(intakeApi.plotsInView).mockResolvedValue({ plots: [PLOT], attributions: [], ticket: 'ticket-3' });
    await opened();
    await findSiteByCoordinates();
    press('Choose plot');

    act(() => map().onViewSettle!(VIEW, 14));
    act(() => map().onViewSettle!(VIEW, 15.2));
    await act(() => vi.advanceTimersByTimeAsync(250));
    vi.useRealTimers();

    expect(intakeApi.plotsInView).toHaveBeenCalledTimes(1);
    expect(intakeApi.plotsInView).toHaveBeenCalledWith(VIEW, 15.2, 'ticket-1');
    await waitFor(() => expect(map().plots).toEqual([BORDER]));
    act(() => map().onPlotPress!(0));

    expect(await screen.findByRole('definition', { name: 'Site area' })).toHaveTextContent('9.0 ha (Plot 7)');
    expect(map().plots).toBeUndefined();
  });

  it('greys Choose plot once the intake says no register covers the view', async () => {
    vi.mocked(intakeApi.plotsInView).mockResolvedValue({ plots: null, attributions: [], ticket: 'ticket-1' });
    await opened();
    await findSiteByCoordinates();
    act(() => map().onViewSettle!(VIEW, 16));

    press('Choose plot');

    await waitFor(() => expect(screen.getByRole('button', { name: 'Choose plot' })).toBeDisabled());
    expect(intakeApi.plotsInView).toHaveBeenCalledWith(VIEW, 16, 'ticket-1');
  });

  it('shows what the intake said when it refuses the plots', async () => {
    vi.mocked(intakeApi.plotsInView).mockRejectedValue(new Error('Too many requests for now.'));
    await opened();
    await findSiteByCoordinates();
    act(() => map().onViewSettle!(VIEW, 16));

    press('Choose plot');

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many requests for now.');
  });
});

describe('the label on the border', () => {
  it('names the parcel and its area', async () => {
    vi.mocked(intakeApi.readFile).mockResolvedValue({
      areas: [{ name: 'North field', part: null, boundary: BORDER, hectares: 10.14 }],
      shapeNames: ['North field'],
      ticket: 'ticket-2',
    });
    await opened();

    fireEvent.change(screen.getByLabelText('Parcel file'), { target: { files: [new File(['<kml/>'], 'site.kml')] } });

    await waitFor(() => expect(map().boundaryLabel).toBe('North field · 10.1 ha'));
  });

  it('says Site for a border with no parcel or plot name, and is not shown while the border is being drawn', async () => {
    await opened();
    await findSiteByCoordinates();
    press('Draw border');
    BORDER.forEach((corner) => edit({ kind: 'place', corner }));
    expect(map().boundaryLabel).toBeUndefined();

    edit({ kind: 'close' });

    await waitFor(() => expect(map().boundaryLabel).toMatch(/^Site · \d+\.\d ha$/));
  });
});

describe('confirming the site', () => {
  it('waits for a border', async () => {
    await opened();
    await findSiteByCoordinates();

    expect(screen.getByRole('button', { name: 'Confirm site' })).toBeDisabled();
  });

  it('posts the submission with the ticket each answer renewed, keeps the imported file, and says it is confirmed', async () => {
    const file = new File(['<kml/>'], 'site.kml');
    vi.mocked(intakeApi.readFile).mockResolvedValue({
      areas: [{ name: 'North field', part: null, boundary: BORDER, hectares: 10.14 }],
      shapeNames: ['North field'],
      ticket: 'ticket-2',
    });
    vi.mocked(intakeApi.submitWithTicket).mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-4' });
    vi.mocked(intakeApi.sendDocument).mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-5' });
    await opened();
    fireEvent.change(screen.getByLabelText('Parcel file'), { target: { files: [file] } });
    await screen.findByRole('definition', { name: 'Site area' });
    await waitFor(() => expect(fact('Elevation')).toHaveTextContent('100 m'));
    expect(intakeApi.borderElevation).toHaveBeenCalledWith(BORDER, 'ticket-2');

    press('Confirm site');

    await waitFor(() => expect(confirmed).toHaveBeenCalled());
    const [posted, ticket] = vi.mocked(intakeApi.submitWithTicket).mock.calls[0];
    expect(ticket).toBe('ticket-elevation');
    expect(posted).toMatchObject({
      contact: { name: 'planner@example.org', emailAddress: 'planner@example.org' },
      site: { name: 'North field' },
      parcel: { boundarySource: 'source-imported', boundary: BORDER },
    });
    expect(intakeApi.sendDocument).toHaveBeenCalledWith(posted.submissionId, file, 'ticket-4');
  });

  it('shows the intake’s refusal and stays on the page', async () => {
    vi.mocked(intakeApi.submitWithTicket).mockRejectedValue(new Error('the site name is missing'));
    await opened();
    await findSiteByCoordinates();
    await drawBorder();

    press('Confirm site');

    expect(await screen.findByRole('alert')).toHaveTextContent('the site name is missing');
    expect(confirmed).not.toHaveBeenCalled();
  });

  it('asks for the form’s options again when they were refused, and names the border’s source by them', async () => {
    vi.mocked(intakeApi.formOptions).mockRejectedValueOnce(new Error('The intake cannot read the model.'));
    vi.mocked(intakeApi.submitWithTicket).mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-2' });
    render(<Page siteAtStart={CONFIRMED_SITE} />);
    await screen.findByText('The intake cannot read the model.');

    press('Confirm site');

    await waitFor(() => expect(confirmed).toHaveBeenCalledOnce());
    expect(vi.mocked(intakeApi.submitWithTicket).mock.calls[0][0].parcel?.boundarySource).toBe('source-drawn');
  });

  it('sends nothing and keeps the border when the form’s options are refused again', async () => {
    vi.mocked(intakeApi.formOptions)
      .mockRejectedValueOnce(new Error('The intake cannot read the model.'))
      .mockRejectedValueOnce(new Error('The intake still cannot read the model.'));
    render(<Page siteAtStart={CONFIRMED_SITE} />);
    await screen.findByText('The intake cannot read the model.');

    press('Confirm site');

    expect(await screen.findByText('The intake still cannot read the model.')).toBeVisible();
    expect(intakeApi.submitWithTicket).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Redraw' })).toBeVisible();
  });
});

const LOCATION_PAGE = {
  title: 'Location',
  subtitle: 'Where the site is, and what each map layer shows there',
  sections: [
    {
      title: 'Map layers',
      widgets: [
        {
          type: 'table',
          columns: [{ key: 'kind', label: 'Kind' }],
          rows: { kind: 'thingList', archetype: 'kind-1', scope: { viaPredicate: 'has-1' } },
        },
      ],
    },
  ],
};

function locationFindings(awaitsDiscovery: boolean, discoveryStopped = false): FindingsAnswer {
  const site = { Id: 'site-1', Name: 'Al Awir', Properties: {} } as unknown as VosThing;
  return {
    specification: JSON.stringify(LOCATION_PAGE),
    scopeId: 'site-1',
    things: [site],
    relationships: [],
    ranges: {},
    awaitsDiscovery,
    discoveryStopped,
  };
}

function findingsWithAFeatureNotYetMeasured(): FindingsAnswer {
  const thing = (Id: string, Name: string, Properties: Record<string, unknown> = {}) =>
    ({ Id, Name, Properties }) as unknown as VosThing;
  const edge = (SubjectId: string, PredicateId: string, TargetId: string) => ({
    Id: `${SubjectId}-${TargetId}`,
    Name: '',
    SubjectId,
    PredicateId,
    TargetId,
    Properties: {},
  });
  return {
    ...locationFindings(false),
    things: [
      thing('site-1', 'Al Awir'),
      thing('is-1', 'is'),
      thing('has-1', 'has'),
      thing('kind-1', 'SiteLayerFeature'),
      thing('feature-1', 'Upper catchment', { geometry: { type: 'Point', coordinates: [55.551, 25.15] } }),
    ],
    relationships: [edge('feature-1', 'is-1', 'kind-1'), edge('site-1', 'has-1', 'feature-1')],
  };
}

const FIGURES_NOT_ARRIVED = 'Figures have not arrived for some features.';

async function waitedForFiguresUntilTheLimit() {
  vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: findingsWithAFeatureNotYetMeasured(), ticket: 'ticket-findings' });
  render(<Page confirmedAtStart="submission-1" siteAtStart={CONFIRMED_SITE} />);
  fireEvent.click(await screen.findByRole('tab', { name: 'Numbers' }));
  expect(within(await screen.findByRole('listitem', { name: 'Upper catchment' })).getByText('not yet')).toBeInTheDocument();
  // The page starts its wait only once the drawer has handed it the features, which a busy machine can delay past the list.
  await waitFor(() => expect(map().layerFeatures).toHaveLength(1));

  await act(() => vi.advanceTimersByTimeAsync(585_000));
  expect(screen.queryByText(FIGURES_NOT_ARRIVED)).toBeNull();
  await act(() => vi.advanceTimersByTimeAsync(30_000));
  expect(screen.getByText(FIGURES_NOT_ARRIVED)).toBeInTheDocument();
}

describe('waiting for the figures of a layer feature', () => {
  it('stops reading again 600 seconds after a feature without figures is listed, and says the figures have not arrived', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      await waitedForFiguresUntilTheLimit();
      const reads = vi.mocked(findingsApi.readWithTicket).mock.calls.length;

      await act(() => vi.advanceTimersByTimeAsync(60_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads);
      expect(screen.getByRole('button', { name: 'Look again' })).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });

  it('reads once on Look again and waits another 600 seconds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      await waitedForFiguresUntilTheLimit();
      const reads = vi.mocked(findingsApi.readWithTicket).mock.calls.length;

      fireEvent.click(screen.getByRole('button', { name: 'Look again' }));
      await waitFor(() => expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads + 1));
      expect(screen.queryByText(FIGURES_NOT_ARRIVED)).toBeNull();

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads + 2);
      await act(() => vi.advanceTimersByTimeAsync(600_000));
      expect(screen.getByText(FIGURES_NOT_ARRIVED)).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });

  it('stops reading again once the read Look again asks for is refused', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      await waitedForFiguresUntilTheLimit();
      const reads = vi.mocked(findingsApi.readWithTicket).mock.calls.length;
      vi.mocked(findingsApi.readWithTicket).mockRejectedValueOnce(new Error('down'));

      await act(async () => {
        fireEvent.click(screen.getByRole('button', { name: 'Look again' }));
      });
      await act(() => vi.advanceTimersByTimeAsync(60_000));

      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads + 1);
    } finally {
      vi.useRealTimers();
    }
  });

  it('waits another 600 seconds once a layer is sent', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      vi.mocked(intakeApi.formOptions).mockResolvedValue({
        ...FORM,
        layerKinds: [{ id: 'kind-flood', name: 'FloodExtent', colour: null, themes: [] }],
        wording: {},
      });
      vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: [], shapeNames: ['Lower catchment'], ticket: 'ticket-5' });
      vi.mocked(intakeApi.sendDocument).mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-6' });
      await waitedForFiguresUntilTheLimit();
      const reads = vi.mocked(findingsApi.readWithTicket).mock.calls.length;

      fireEvent.click(screen.getByRole('button', { name: 'Add data layer' }));
      fireEvent.change(screen.getByLabelText('Layer file'), { target: { files: [new File(['{}'], 'layers.geojson')] } });
      const file = await screen.findByRole('region', { name: 'layers.geojson' });
      fireEvent.change(within(file).getByRole('combobox', { name: 'Kind of Lower catchment' }), { target: { value: 'kind-flood' } });
      fireEvent.click(within(file).getByRole('button', { name: 'Send' }));
      await waitFor(() => expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads + 1));
      expect(screen.queryByText(FIGURES_NOT_ARRIVED)).toBeNull();

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(reads + 2);
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('the drawer beside the map', () => {
  beforeEach(() => {
    vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: locationFindings(false), ticket: 'ticket-findings' });
  });

  it('reads nothing before the site is confirmed', async () => {
    await opened();
    expect(findingsApi.readWithTicket).not.toHaveBeenCalled();
    expect(screen.queryByRole('tablist')).not.toBeInTheDocument();
  });

  it("reads the Location page once the site is confirmed, and explains the step in the page's own words", async () => {
    render(<Page confirmedAtStart="submission-1" />);

    expect(await screen.findByRole('tab', { name: 'Explain' })).toBeInTheDocument();
    expect(screen.getByText('Where the site is, and what each map layer shows there')).toBeInTheDocument();
    expect(findingsApi.readWithTicket).toHaveBeenCalledWith(
      'submission-1',
      SESSION.emailAddress,
      LAND_INTAKE_ROLE.SubmitterLocationPage,
      'ticket-1',
    );
  });

  it('reads again every 15 seconds while the analysis has not written its figures, and stops once it has', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      vi.mocked(findingsApi.readWithTicket)
        .mockResolvedValueOnce({ findings: locationFindings(true), ticket: 'ticket-findings' })
        .mockResolvedValue({ findings: locationFindings(false), ticket: 'ticket-findings' });
      render(<Page confirmedAtStart="submission-1" />);
      await screen.findByRole('tab', { name: 'Explain' });

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
    } finally {
      vi.useRealTimers();
    }
  });

  it('stops reading again once an answer says discovery has stopped', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      vi.mocked(findingsApi.readWithTicket)
        .mockResolvedValueOnce({ findings: locationFindings(true), ticket: 'ticket-findings' })
        .mockResolvedValue({ findings: locationFindings(true, true), ticket: 'ticket-findings' });
      render(<Page confirmedAtStart="submission-1" />);
      await screen.findByRole('tab', { name: 'Explain' });

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
    } finally {
      vi.useRealTimers();
    }
  });

  it('stops reading again once a read is refused, and keeps the page it read', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      vi.mocked(findingsApi.readWithTicket)
        .mockResolvedValueOnce({ findings: locationFindings(true), ticket: 'ticket-findings' })
        .mockRejectedValue(new Error('down'));
      render(<Page confirmedAtStart="submission-1" />);
      await screen.findByRole('tab', { name: 'Explain' });

      await act(() => vi.advanceTimersByTimeAsync(15_000));
      await act(() => vi.advanceTimersByTimeAsync(15_000));

      expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2);
      expect(screen.getByText('Where the site is, and what each map layer shows there')).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });

  it('keeps a kind unticked once it is unticked in the drawer', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({
      ...FORM,
      layerKinds: [{ id: 'kind-spring', name: 'spring', colour: null, themes: [] }],
    });
    vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: findingsWithAFeatureNotYetMeasured(), ticket: 'ticket-findings' });
    render(<Page confirmedAtStart="submission-1" />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Layers' }));
    await waitFor(() => expect(map().layerFeatures).toHaveLength(1));
    const kind = within(screen.getByRole('tabpanel')).getByRole('checkbox');
    expect(kind).toBeChecked();

    fireEvent.click(kind);

    expect(within(screen.getByRole('tabpanel')).getByRole('checkbox')).not.toBeChecked();
  });
});

describe('Sources and credits on the Location step', () => {
  it('lists the place search the page called, once, with the credit it answered', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({
      ...FORM,
      lookups: [{ role: LAND_INTAKE_ROLE.PlaceSearch, id: 'gazetteer', name: 'Gazetteer', licences: [] }],
    });
    vi.mocked(intakeApi.searchPlaces).mockResolvedValue({
      places: [{ name: 'Al Awir 2, Dubai', latitude: 25.15, longitude: 55.55 }],
      attribution: '© Gazetteer contributors',
      ticket: 'ticket-2',
    });
    await opened();
    fireEvent.change(screen.getByRole('searchbox', { name: 'Address or coordinates' }), { target: { value: 'Al Awir' } });
    press('Find');
    await screen.findByRole('definition', { name: 'Address' });

    press('Sources and credits');

    const lookups = within(screen.getByRole('dialog', { name: 'Sources and credits' })).getByRole('region', { name: 'Searches and lookups' });
    expect(within(lookups).getAllByRole('listitem').map((item) => item.getAttribute('aria-label'))).toEqual(['Gazetteer']);
    expect(within(lookups).getByText('© Gazetteer contributors')).toBeInTheDocument();
  });

  it('closes again from its own button', async () => {
    await opened();
    press('Sources and credits');

    fireEvent.click(within(screen.getByRole('dialog', { name: 'Sources and credits' })).getByRole('button', { name: 'Close' }));

    expect(screen.queryByRole('dialog', { name: 'Sources and credits' })).not.toBeInTheDocument();
  });
});

describe('adding a data layer', () => {
  const KINDS = [{ id: 'kind-flood', name: 'FloodExtent', colour: null, themes: [] }];

  async function confirmedSite() {
    vi.mocked(intakeApi.submitWithTicket).mockResolvedValue({ accepted: { reference: 'reference-1' }, ticket: 'ticket-4' });
    await opened();
    await findSiteByCoordinates();
    await drawBorder();
  }

  it('offers the window once the site is confirmed, since a layer is sent to the submission', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, layerKinds: KINDS, wording: {} });
    await confirmedSite();
    expect(screen.queryByRole('button', { name: 'Add data layer' })).toBeNull();

    press('Confirm site');
    fireEvent.click(await screen.findByRole('button', { name: 'Add data layer' }));

    expect(screen.getByRole('dialog', { name: 'Add data layer' })).toBeInTheDocument();
    expect(await screen.findByLabelText('Layer file')).toBeInTheDocument();
  });

  it('keeps the files read when the window is closed and opened again', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, layerKinds: KINDS, wording: {} });
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: [], shapeNames: ['Upper catchment'], ticket: 'ticket-5' });
    await confirmedSite();
    press('Confirm site');
    fireEvent.click(await screen.findByRole('button', { name: 'Add data layer' }));
    fireEvent.change(screen.getByLabelText('Layer file'), { target: { files: [new File(['{}'], 'layers.geojson')] } });
    await screen.findByRole('region', { name: 'layers.geojson' });

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog', { name: 'Add data layer' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Add data layer' }));

    expect(screen.getByRole('region', { name: 'layers.geojson' })).toBeInTheDocument();
  });

  it('reads the Location page again once a layer is sent, and once more when it is removed', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, layerKinds: KINDS, wording: {} });
    vi.mocked(intakeApi.readFile).mockResolvedValue({ areas: [], shapeNames: ['Upper catchment'], ticket: 'ticket-5' });
    vi.mocked(intakeApi.sendDocument).mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-6' });
    vi.mocked(intakeApi.removeDocument).mockResolvedValue('ticket-7');
    vi.mocked(findingsApi.readWithTicket).mockResolvedValue({ findings: locationFindings(false), ticket: 'ticket-findings' });
    render(<Page confirmedAtStart="submission-1" siteAtStart={CONFIRMED_SITE} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Add data layer' }));
    fireEvent.change(screen.getByLabelText('Layer file'), { target: { files: [new File(['{}'], 'layers.geojson')] } });
    const file = await screen.findByRole('region', { name: 'layers.geojson' });
    expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(1);

    fireEvent.change(within(file).getByRole('combobox', { name: 'Kind of Upper catchment' }), { target: { value: 'kind-flood' } });
    fireEvent.click(within(file).getByRole('button', { name: 'Send' }));
    await within(file).findByText('Sent');
    await waitFor(() => expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(2));

    fireEvent.click(within(file).getByRole('button', { name: 'Remove' }));
    await waitFor(() => expect(screen.queryByRole('region', { name: 'layers.geojson' })).toBeNull());
    await waitFor(() => expect(findingsApi.readWithTicket).toHaveBeenCalledTimes(3));
    expect(findingsApi.readWithTicket).toHaveBeenLastCalledWith(
      'submission-1',
      SESSION.emailAddress,
      LAND_INTAKE_ROLE.SubmitterLocationPage,
      'ticket-7',
    );
  });

  it('offers no window where the model declares no layer kind, since no feature could be given one', async () => {
    vi.mocked(intakeApi.formOptions).mockResolvedValue({ ...FORM, layerKinds: [], wording: {} });
    await confirmedSite();

    press('Confirm site');
    await waitFor(() => expect(confirmed).toHaveBeenCalled());

    expect(screen.queryByRole('button', { name: 'Add data layer' })).toBeNull();
  });
});
