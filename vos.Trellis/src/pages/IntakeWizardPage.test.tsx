import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within, act } from '@testing-library/react';
import i18n from '../i18n';
import type { EffectiveProperty, VosRelationship, VosThing } from '@tendril-ui/tendril';
import type { BasemapSource } from '../types/basemap';
import { ALLOCATION_CATEGORY_ROLE, HAZARD_LEVEL_ROLE, HAZARD_TYPE_ROLE } from './modelVocabulary';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';

vi.mock('../api/thingApi', () => ({
  thingApi: { getAll: vi.fn(), getAllProperties: vi.fn() },
}));
vi.mock('../api/relationshipApi', () => ({
  relationshipApi: { getAll: vi.fn() },
}));
vi.mock('../api/intakeApi', () => ({
  intakeApi: { configured: vi.fn(), submit: vi.fn(), askForCode: vi.fn() },
}));
vi.mock('../components/common/toastStore', () => ({
  toast: { success: vi.fn(), error: vi.fn() },
}));
vi.mock('../hooks/useAuthentication', () => ({ useAuthentication: () => ({ modelId: 'model-1' }) }));
vi.mock('../components/map/MapView', () => ({
  MapView: ({
    latitude,
    longitude,
    sources,
    boundary,
    borderEditing,
  }: {
    latitude: number;
    longitude: number;
    sources: BasemapSource[];
    boundary?: { latitude: number; longitude: number }[];
    borderEditing?: { onEdit: (edit: { kind: 'place'; corner: { latitude: number; longitude: number } }) => void };
  }) => (
    <div
      data-testid="site-map"
      data-latitude={latitude}
      data-longitude={longitude}
      data-sources={sources.map((source) => source.name).join(',')}
      data-corners={boundary?.length ?? ''}
    >
      {borderEditing && (
        <button
          onClick={() =>
            borderEditing.onEdit({
              kind: 'place',
              corner: { latitude: 39.5 + (boundary?.length ?? 0) / 500, longitude: -8.41 },
            })
          }
        >
          stub-place-corner
        </button>
      )}
    </div>
  ),
}));

import { intakeApi } from '../api/intakeApi';
import { relationshipApi } from '../api/relationshipApi';
import { thingApi } from '../api/thingApi';
import { toast } from '../components/common/toastStore';
import { IntakeWizardPage } from './IntakeWizardPage';
import {
  BOUNDARY_GENERATED_FROM_STATED_AREA,
  loadDraft,
  saveDraft,
  emptyDraft,
  type SubmissionDraft,
} from '../intake/submissionDraft';

// Spelled unlike the shipped land-intake template, so a page answering only to that spelling fails.
const thing = (Id: string, Name: string, IsArchetype = false): VosThing => ({
  Id,
  Name,
  IsArchetype,
  Properties: {},
});

const edge = (Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship => ({
  Id,
  SubjectId,
  PredicateId,
  TargetId,
  Properties: {},
});

const THINGS: VosThing[] = [
  thing('is', 'is'),
  thing('binds', 'binds'),
  thing(ALLOCATION_CATEGORY_ROLE, 'allocationCategory'),
  thing(HAZARD_TYPE_ROLE, 'hazardType'),
  thing(HAZARD_LEVEL_ROLE, 'hazardLevel'),
  thing(LAND_INTAKE_ROLE.BasemapSource, 'basemapSource'),
  thing('land-use', 'LandUse', true),
  thing('housing', 'housing'),
  thing('growing', 'growing'),
  thing('roads', 'roads'),
  thing('basemap-source', 'BasemapSource', true),
  thing('peril', 'Peril', true),
  thing('flooding', 'flooding'),
  thing('slippage', 'slippage'),
  thing('severity', 'Severity', true),
  thing('bad', 'bad'),
  thing('mild', 'mild'),
  thing(LAND_INTAKE_ROLE.Parcel, 'parcel'),
  thing(LAND_INTAKE_ROLE.MeasuresAreaWith, 'measuresAreaWith'),
  thing(LAND_INTAKE_ROLE.MeanSphereAreaMethod, 'meanSphereAreaMethod'),
  thing(LAND_INTAKE_ROLE.Wgs84EllipsoidAreaMethod, 'wgs84EllipsoidAreaMethod'),
  thing('plot', 'Plot', true),
  thing('measured-with', 'measuredWithMethod'),
  thing('round', 'Round earth'),
  thing('oblate', 'Flattened earth'),
  thing(LAND_INTAKE_ROLE.BoundaryDrawnByHand, 'boundaryDrawnByHand'),
  thing(LAND_INTAKE_ROLE.BoundaryGeneratedFromStatedArea, 'boundaryGeneratedFromStatedArea'),
  thing('source-drawn', 'traced'),
  thing('source-generated', 'squared'),
  {
    Id: 'aerial',
    Name: 'Aerial imagery',
    Properties: { attribution: 'Sample credit', tileUrl: 'https://tiles.example.org/{z}/{x}/{y}.png' },
  },
];

const EDGES: VosRelationship[] = [
  edge('b1', ALLOCATION_CATEGORY_ROLE, 'binds', 'land-use'),
  edge('b2', HAZARD_TYPE_ROLE, 'binds', 'peril'),
  edge('b3', HAZARD_LEVEL_ROLE, 'binds', 'severity'),
  edge('b4', LAND_INTAKE_ROLE.BasemapSource, 'binds', 'basemap-source'),
  edge('e1', 'housing', 'is', 'land-use'),
  edge('e2', 'growing', 'is', 'land-use'),
  edge('e3', 'roads', 'is', 'land-use'),
  edge('e4', 'aerial', 'is', 'basemap-source'),
  edge('e5', 'flooding', 'is', 'peril'),
  edge('e6', 'slippage', 'is', 'peril'),
  edge('e7', 'bad', 'is', 'severity'),
  edge('e8', 'mild', 'is', 'severity'),
  edge('b5', LAND_INTAKE_ROLE.Parcel, 'binds', 'plot'),
  edge('b6', LAND_INTAKE_ROLE.MeasuresAreaWith, 'binds', 'measured-with'),
  edge('b7', LAND_INTAKE_ROLE.MeanSphereAreaMethod, 'binds', 'round'),
  edge('b8', LAND_INTAKE_ROLE.Wgs84EllipsoidAreaMethod, 'binds', 'oblate'),
  edge('m1', 'plot', 'measured-with', 'round'),
  edge('b9', LAND_INTAKE_ROLE.BoundaryDrawnByHand, 'binds', 'source-drawn'),
  edge('b10', LAND_INTAKE_ROLE.BoundaryGeneratedFromStatedArea, 'binds', 'source-generated'),
];

function measuringWith(method: 'round' | 'oblate' | null): VosRelationship[] {
  const others = EDGES.filter((held) => held.Id !== 'm1');
  return method === null ? others : [...others, edge('m1', 'plot', 'measured-with', method)];
}

const PROPERTIES: Record<string, Record<string, EffectiveProperty>> = {};

/** Long enough that what the answer feeds is on screen before it arrives, as on a busy build agent; a mock
 *  answering at once lets a test pass on a quiet machine and fail on the agent. */
const ANSWER_DELAY_MILLISECONDS = 50;

function answeredLate<T>(value: T): () => Promise<T> {
  return () => new Promise((resolve) => setTimeout(() => resolve(value), ANSWER_DELAY_MILLISECONDS));
}

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  vi.mocked(thingApi.getAll).mockImplementation(answeredLate(THINGS));
  vi.mocked(relationshipApi.getAll).mockImplementation(answeredLate(EDGES));
  vi.mocked(thingApi.getAllProperties).mockImplementation(answeredLate(PROPERTIES));
  vi.mocked(intakeApi.configured).mockReturnValue(true);
  vi.mocked(intakeApi.submit).mockImplementation(answeredLate({ reference: 'sub-0001' }));
  vi.mocked(intakeApi.askForCode).mockImplementation(answeredLate(undefined));
});

/** By pressing Next, which is also what makes each step reachable again. */
function goToStep(times: number): void {
  for (let step = 0; step < times; step += 1) fireEvent.click(screen.getByRole('button', { name: 'Next' }));
}

function typeInto(label: string, value: string): void {
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
}

/** The slider in the row a category's checkbox sits in, so a test never depends on the order the
 *  categories happen to be listed in. */
function sliderFor(category: string): HTMLElement {
  const row = screen.getByLabelText(category).closest('div')!;
  return within(row).getByRole('slider');
}

describe('collecting a submission', () => {
  it('opens on the project step', () => {
    render(<IntakeWizardPage />);

    expect(screen.getByLabelText('Project name')).toBeInTheDocument();
  });

  it('keeps what the planner typed when the tab is closed and opened again', () => {
    const { unmount } = render(<IntakeWizardPage />);
    typeInto('Project name', 'Willow Bend Regeneration');
    unmount();

    render(<IntakeWizardPage />);

    expect(screen.getByLabelText('Project name')).toHaveValue('Willow Bend Regeneration');
  });

  it('goes back to an earlier step and takes the changed answer with it', () => {
    render(<IntakeWizardPage />);
    typeInto('Project name', 'Willow Bend Regeneration');
    goToStep(1);

    fireEvent.click(screen.getByRole('button', { name: '1. Project' }));
    typeInto('Project name', 'Old Quarry Regeneration');

    expect(loadDraft('model-1')?.projectName).toBe('Old Quarry Regeneration');
  });

  it('keeps every answer the project step asks for', () => {
    render(<IntakeWizardPage />);

    typeInto('Project name', 'Willow Bend Regeneration');
    typeInto('Country', 'Portugal');
    typeInto('Closest city', 'Santarém');
    typeInto('Surveys or data already held', 'Rainfall held from a 2024 survey.');

    expect(loadDraft('model-1')).toMatchObject({
      projectName: 'Willow Bend Regeneration',
      country: 'Portugal',
      nearestCity: 'Santarém',
      existingDataNotes: 'Rainfall held from a 2024 survey.',
    });
  });

  it('keeps the contact answers, which hang off the project rather than the site', () => {
    render(<IntakeWizardPage />);
    goToStep(1);

    typeInto('Name', 'Ana Ferreira');
    typeInto('Relationship to the project', 'landowner');
    typeInto('Email address', 'ana.ferreira@example.pt');
    typeInto('Phone number', '+351 200 000 000');

    expect(loadDraft('model-1')?.contactName).toBe('Ana Ferreira');
    expect(loadDraft('model-1')?.relationshipToProject).toBe('landowner');
    expect(loadDraft('model-1')?.emailAddress).toBe('ana.ferreira@example.pt');
    expect(loadDraft('model-1')?.phoneNumber).toBe('+351 200 000 000');
  });

  it('steps back one at a time as well as jumping to a visited step', () => {
    render(<IntakeWizardPage />);
    goToStep(2);

    fireEvent.click(screen.getByRole('button', { name: 'Back' }));

    expect(screen.getByLabelText('Name')).toBeInTheDocument();
  });

  it('leaves a step nobody has been to yet out of reach', () => {
    render(<IntakeWizardPage />);

    expect(screen.getByRole('button', { name: '4. Size and programme' })).toBeDisabled();
  });

  it('fills the coordinates in from a pasted map link', async () => {
    render(<IntakeWizardPage />);
    goToStep(2);

    typeInto('Paste a map link', 'https://www.google.com/maps/@39.5012,-8.4137,15z');

    expect(screen.getByLabelText('Latitude')).toHaveValue('39.5012');
    expect(screen.getByLabelText('Longitude')).toHaveValue('-8.4137');
    expect(screen.getByText('Coordinates read from the link.')).toBeInTheDocument();
    expect((await screen.findByTestId('site-map')).dataset.latitude).toBe('39.5012');
  });

  it('takes a site name and coordinates typed by hand, with no link involved', async () => {
    render(<IntakeWizardPage />);
    goToStep(2);

    typeInto('Site name', 'Willow Bend');
    typeInto('Latitude', '39.5012');
    typeInto('Longitude', '-8.4137');

    expect((await screen.findByTestId('site-map')).dataset.longitude).toBe('-8.4137');
    const draft = loadDraft('model-1');
    expect(draft?.siteName).toBe('Willow Bend');
    expect(draft?.latitude).toBe('39.5012');
    expect(draft?.longitude).toBe('-8.4137');
  });

  it('stops saying anything about the link once it is cleared', () => {
    render(<IntakeWizardPage />);
    goToStep(2);
    typeInto('Paste a map link', 'https://www.example.com/about-us');
    expect(screen.getByText('No coordinates were found in that text.')).toBeInTheDocument();

    typeInto('Paste a map link', '');

    expect(screen.queryByText('No coordinates were found in that text.')).not.toBeInTheDocument();
  });

  it('says what to do about a shortened link rather than failing silently', () => {
    render(<IntakeWizardPage />);
    goToStep(2);

    typeInto('Paste a map link', 'https://maps.app.goo.gl/AbCdEf123');

    expect(screen.getByText(/shortened link cannot be opened/)).toBeInTheDocument();
    expect(screen.getByLabelText('Latitude')).toHaveValue('');
  });
});

describe('the site on the map', () => {
  it('appears once both halves of the position are given, on the sources the model declares', async () => {
    render(<IntakeWizardPage />);
    goToStep(2);
    expect(screen.getByText('The map appears once both coordinates are given.')).toBeInTheDocument();

    typeInto('Latitude', '39.5012');
    expect(screen.queryByTestId('site-map')).not.toBeInTheDocument();
    typeInto('Longitude', '-8.4137');

    const map = await screen.findByTestId('site-map');
    expect(map.dataset.latitude).toBe('39.5012');
    expect(map.dataset.longitude).toBe('-8.4137');

    // Waited for the sources themselves, not for the map that carries them: the map appears on the
    // coordinates alone, and what the model declares reaches it whenever the read answers.
    await waitFor(() => expect(map.dataset.sources).toBe('Aerial imagery'));
    expect(screen.queryByText('The map appears once both coordinates are given.')).not.toBeInTheDocument();
  });

  it('moves to what a pasted link says, and the stored coordinates follow it', async () => {
    render(<IntakeWizardPage />);
    goToStep(2);
    typeInto('Latitude', '39.5012');
    typeInto('Longitude', '-8.4137');
    await screen.findByTestId('site-map');

    typeInto('Paste a map link', 'https://www.google.com/maps/@41.1496,-8.6109,15z');

    const map = await screen.findByTestId('site-map');
    expect(map.dataset.latitude).toBe('41.1496');
    expect(map.dataset.longitude).toBe('-8.6109');
    expect(loadDraft('model-1')?.latitude).toBe('41.1496');
  });

  it('stays away while a coordinate points off the Earth, leaving the fields to correct', () => {
    render(<IntakeWizardPage />);
    goToStep(2);

    typeInto('Latitude', '95');
    typeInto('Longitude', '-8.4137');

    expect(screen.queryByTestId('site-map')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Latitude')).not.toBeDisabled();
  });
});

describe('the size and programme step', () => {
  beforeEach(() => {
    render(<IntakeWizardPage />);
    goToStep(3);
  });

  it('shows the area in the other unit as it is typed', () => {
    typeInto('Land area', '24');

    expect(screen.getByText('= 59.31 acres')).toBeInTheDocument();
  });

  it('shows an area typed in acres back in hectares', async () => {
    typeInto('Land area', '10');
    fireEvent.change(screen.getByRole('combobox'), { target: { value: 'acres' } });

    expect(screen.getByText('= 4.05 hectares')).toBeInTheDocument();
  });

  it('keeps how many people the land is for', () => {
    typeInto('Population', '320');
    typeInto('People per household', '2.4');

    expect(loadDraft('model-1')?.population).toBe('320');
    expect(loadDraft('model-1')?.householdSize).toBe('2.4');
  });

  it('says an area that is not a figure will be left out', () => {
    typeInto('Land area', '-4');

    expect(screen.getByText(/not an area/)).toBeInTheDocument();
  });

  it.each([
    ['12.5', 'Must be a whole number.'],
    ['-3', 'Cannot be negative.'],
    ['abc', 'Not a number.'],
  ])('says why a population of %s cannot be sent', (population, reason) => {
    typeInto('Population', population);

    expect(screen.getByText(reason)).toBeInTheDocument();
  });

  it.each([
    ['-3', 'Cannot be negative.'],
    ['abc', 'Not a number.'],
  ])('says why a household size of %s cannot be sent', (householdSize, reason) => {
    typeInto('People per household', householdSize);

    expect(screen.getByText(reason)).toBeInTheDocument();
  });

  it('offers the categories the model declares, not a list of its own', async () => {
    await waitFor(() => expect(screen.getByLabelText('housing')).toBeInTheDocument());

    expect(screen.getByLabelText('growing')).toBeInTheDocument();
  });

  it('moves the difference across the others when one share is dragged', async () => {
    await waitFor(() => expect(screen.getByLabelText('housing')).toBeInTheDocument());
    fireEvent.click(screen.getByLabelText('housing'));
    fireEvent.click(screen.getByLabelText('growing'));

    fireEvent.change(sliderFor('housing'), { target: { value: '70' } });

    expect(loadDraft('model-1')?.shares).toEqual({ housing: 70, growing: 30 });
  });

  it('shows percentages that add to the whole parcel, not to ninety-nine', async () => {
    await waitFor(() => expect(screen.getByLabelText('housing')).toBeInTheDocument());
    for (const category of ['housing', 'growing', 'roads']) fireEvent.click(screen.getByLabelText(category));

    const shown = screen.getAllByText(/^\d+%$/).map((cell) => Number(cell.textContent!.replace('%', '')));

    expect(shown).toHaveLength(3);
    expect(shown.reduce((sum, share) => sum + share, 0)).toBe(100);
  });

  it('gives a dropped category share back to the rest', async () => {
    await waitFor(() => expect(screen.getByLabelText('housing')).toBeInTheDocument());
    fireEvent.click(screen.getByLabelText('housing'));
    fireEvent.click(screen.getByLabelText('growing'));

    fireEvent.click(screen.getByLabelText('housing'));

    expect(loadDraft('model-1')?.shares).toEqual({ growing: 100 });
  });
});

describe('the parcel step', () => {
  function located(patch: Partial<SubmissionDraft> = {}): void {
    saveDraft('model-1', {
      ...emptyDraft('sub-0001'),
      siteName: 'Willow Bend',
      latitude: '39.5',
      longitude: '-8.41',
      statedArea: '24',
      ...patch,
    });
  }

  it('drafts a square from the stated area and reports it within tolerance of itself', async () => {
    located();
    render(<IntakeWizardPage />);
    goToStep(4);

    fireEvent.click(screen.getByRole('button', { name: 'Place a draft boundary' }));

    expect(await screen.findByText('The drawn and stated areas agree within tolerance.')).toBeInTheDocument();
    expect(loadDraft('model-1')?.boundarySource).toBe('generated');
    expect(loadDraft('model-1')?.boundary).toHaveLength(4);
    expect((await screen.findByTestId('site-map')).dataset.corners).toBe('4');
  });

  it('offers no draft while the stated area is missing', () => {
    located({ statedArea: '' });
    render(<IntakeWizardPage />);
    goToStep(4);

    expect(screen.getByRole('button', { name: 'Place a draft boundary' })).toBeDisabled();
  });

  it('marks a boundary drawn on the map as drawn by hand', async () => {
    located();
    render(<IntakeWizardPage />);
    goToStep(4);

    for (let corner = 0; corner < 3; corner += 1) {
      fireEvent.click(await screen.findByRole('button', { name: 'stub-place-corner' }));
    }

    expect(loadDraft('model-1')?.boundarySource).toBe('drawn');
    expect(loadDraft('model-1')?.boundary).toHaveLength(3);
  });

  it('says how far apart the drawn and stated areas are when they disagree', async () => {
    located({
      boundary: [
        { latitude: 39.5, longitude: -8.41 },
        { latitude: 39.501, longitude: -8.41 },
        { latitude: 39.501, longitude: -8.409 },
      ],
      boundarySource: 'drawn',
    });
    render(<IntakeWizardPage />);
    goToStep(4);

    expect(await screen.findByText(/away from the stated area/)).toBeInTheDocument();
  });

  describe('measuring the drawn border with the method the model configures', () => {
    // A box a hundredth of a degree square at the equator, against a stated 100 ha: 123.64 ha on the mean sphere,
    // 123.09 ha on the WGS84 ellipsoid.
    const box = [
      { latitude: 0, longitude: 0 },
      { latitude: 0, longitude: 0.01 },
      { latitude: 0.01, longitude: 0.01 },
      { latitude: 0.01, longitude: 0 },
    ];

    it.each([
      ['round', '23.6%'],
      ['oblate', '23.1%'],
    ] as const)('measures with the method the parcel archetype chooses (%s)', async (method, apart) => {
      vi.mocked(relationshipApi.getAll).mockImplementation(answeredLate(measuringWith(method)));
      located({ statedArea: '100', boundary: box, boundarySource: 'drawn' });
      render(<IntakeWizardPage />);
      goToStep(4);

      expect(await screen.findByText(`The drawn area is ${apart} away from the stated area.`)).toBeInTheDocument();
    });

    it('compares no areas where the model chooses no method', async () => {
      vi.mocked(relationshipApi.getAll).mockImplementation(answeredLate(measuringWith(null)));
      located({ statedArea: '100', boundary: box, boundarySource: 'drawn' });
      render(<IntakeWizardPage />);
      goToStep(4);
      await act(() => new Promise((resolve) => setTimeout(resolve, ANSWER_DELAY_MILLISECONDS * 3)));

      expect(screen.queryByText(/away from the stated area/)).not.toBeInTheDocument();
      expect(screen.queryByText('The drawn and stated areas agree within tolerance.')).not.toBeInTheDocument();
    });
  });

  it('clears the boundary from the map and the stored draft together', async () => {
    located();
    render(<IntakeWizardPage />);
    goToStep(4);
    fireEvent.click(screen.getByRole('button', { name: 'Place a draft boundary' }));

    fireEvent.click(screen.getByRole('button', { name: 'Clear the boundary' }));

    expect(loadDraft('model-1')?.boundary).toEqual([]);
    expect((await screen.findByTestId('site-map')).dataset.corners).toBe('0');
  });

  it('asks for a position before there is a map to draw on', () => {
    located({ latitude: '', longitude: '' });
    render(<IntakeWizardPage />);
    goToStep(4);

    expect(screen.getByText('The map appears once both coordinates are given.')).toBeInTheDocument();
    expect(screen.queryByTestId('site-map')).not.toBeInTheDocument();
  });
});

describe('posting the submission', () => {
  /** A draft carrying what a submission cannot go without: the site, the project it belongs to, and who
   *  to tell what was decided about it. */
  function submittable(patch: Partial<SubmissionDraft> = {}): SubmissionDraft {
    return {
      ...emptyDraft('sub-0001'),
      siteName: 'Willow Bend',
      projectName: 'Willow Bend Regeneration',
      contactName: 'Ana Ferreira',
      emailAddress: 'ana.ferreira@example.pt',
      // A draft with no land cannot be submitted, and a boundary stored without how it was obtained is
      // dropped when read back.
      boundary: [
        { latitude: 39.4988, longitude: -8.4168 },
        { latitude: 39.5036, longitude: -8.4168 },
        { latitude: 39.5036, longitude: -8.4106 },
      ],
      boundarySource: BOUNDARY_GENERATED_FROM_STATED_AREA,
      ...patch,
    };
  }

  /** Ask for a code, read it off the person's mail, and send the submission under it. */
  async function askForACodeAndSubmit(code = '314159'): Promise<void> {
    fireEvent.click(screen.getByRole('button', { name: 'Send a code' }));

    // Waited for the field itself, not for the request that leads to it: the field appears when the
    // request resolves, a tick after it was made.
    fireEvent.change(await screen.findByLabelText('Code'), { target: { value: code } });
    fireEvent.click(screen.getByRole('button', { name: 'Submit' }));
  }

  it('will not ask for a code until it names the site, the project, and who to send it to', () => {
    render(<IntakeWizardPage />);
    goToStep(5);

    expect(screen.getByRole('button', { name: 'Send a code' })).toBeDisabled();
    expect(
      screen.getByText(
        'A site name, a project name, and a contact name and email address are all needed.',
      ),
    ).toBeInTheDocument();
  });

  it('will not submit a site nobody can be told the decision about', () => {
    saveDraft('model-1', submittable({ emailAddress: '' }));
    render(<IntakeWizardPage />);
    goToStep(5);

    expect(screen.getByRole('button', { name: 'Send a code' })).toBeDisabled();
  });

  it.each([
    { population: '12.5' },
    { population: '-3' },
    { population: 'abc' },
    { householdSize: '-3' },
    { householdSize: 'abc' },
  ])('will not ask for a code while a figure cannot be read: %o', (figure) => {
    saveDraft('model-1', submittable(figure));
    render(<IntakeWizardPage />);
    goToStep(5);

    expect(screen.getByRole('button', { name: 'Send a code' })).toBeDisabled();
  });

  it('will not submit where no intake address is configured, and says so', () => {
    vi.mocked(intakeApi.configured).mockReturnValue(false);
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);

    expect(screen.getByRole('button', { name: 'Send a code' })).toBeDisabled();
    expect(screen.getByText('No intake service address is configured.')).toBeInTheDocument();
  });

  it('posts what was collected and answers with the reference to quote', async () => {
    saveDraft('model-1', submittable({ statedArea: '24' }));
    render(<IntakeWizardPage />);
    goToStep(5);

    await askForACodeAndSubmit();

    await waitFor(() => expect(screen.getByText('Submitted')).toBeInTheDocument());
    expect(intakeApi.askForCode).toHaveBeenCalledWith('ana.ferreira@example.pt');
    expect(intakeApi.submit).toHaveBeenCalledWith(
      expect.objectContaining({ submissionId: 'sub-0001', site: { name: 'Willow Bend', statedAreaHectares: 24 } }),
      '314159',
    );
    expect(screen.getByText('sub-0001')).toBeInTheDocument();
  });

  it('posts the boundary and how it was obtained along with everything else', async () => {
    const corners = [
      { latitude: 39.5, longitude: -8.41 },
      { latitude: 39.502, longitude: -8.41 },
      { latitude: 39.502, longitude: -8.408 },
    ];
    saveDraft('model-1', submittable({ boundary: corners, boundarySource: 'drawn' }));
    render(<IntakeWizardPage />);
    goToStep(5);

    await askForACodeAndSubmit();

    await waitFor(() =>
      expect(intakeApi.submit).toHaveBeenCalledWith(
        expect.objectContaining({ parcel: { boundarySource: 'source-drawn', boundary: corners } }),
        '314159',
      ),
    );
  });

  it('clears the draft once it is in the model, so reopening starts a new submission', async () => {
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);

    await askForACodeAndSubmit();

    await waitFor(() => expect(loadDraft('model-1')).toBeNull());
  });

  it('starts a fresh submission after one has landed, under a new identifier', async () => {
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);
    await askForACodeAndSubmit();
    await waitFor(() => expect(screen.getByText('Submitted')).toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: 'Start another' }));

    expect(screen.getByLabelText('Project name')).toHaveValue('');
    expect(screen.getByRole('button', { name: '4. Size and programme' })).toBeDisabled();
  });

  it('keeps the draft when the service refuses it, and says what was wrong', async () => {
    vi.mocked(intakeApi.submit).mockImplementation(
      () => new Promise((_, reject) => setTimeout(() => reject(new Error("'site.name' is missing")), ANSWER_DELAY_MILLISECONDS)),
    );
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);

    await askForACodeAndSubmit();

    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(loadDraft('model-1')?.siteName).toBe('Willow Bend');
  });

  // A code that never arrived is where a submitter is left with a form and nothing to do, so the page
  // says what went wrong and stays where it was rather than asking for a code it never sent.
  it('says why no code could be sent, and does not ask for one back', async () => {
    vi.mocked(intakeApi.askForCode).mockRejectedValue(
      new Error('That address has been sent as many codes as it can be for now.'),
    );
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);

    fireEvent.click(screen.getByRole('button', { name: 'Send a code' }));

    await waitFor(() => expect(toast.error).toHaveBeenCalled());
    expect(screen.queryByLabelText('Code')).not.toBeInTheDocument();
    expect(intakeApi.submit).not.toHaveBeenCalled();
  });

  // The code was sent to the address as it read at the time. Going back and changing it leaves that code
  // good for a mailbox this submission no longer names, and the service would refuse it — so the page
  // asks again rather than offering a box whose code cannot work.
  it('asks for a new code when the address is changed after one was sent', async () => {
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);
    fireEvent.click(screen.getByRole('button', { name: 'Send a code' }));
    await waitFor(() => expect(screen.getByLabelText('Code')).toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: '2. Contact' }));
    typeInto('Email address', 'somebody.else@example.pt');
    goToStep(4);

    expect(screen.queryByLabelText('Code')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Send a code' })).toBeInTheDocument();
  });

  // The code is what says this address can be read by whoever is submitting, so the submission cannot go
  // before one has been entered.
  it('will not submit with the code box empty', async () => {
    saveDraft('model-1', submittable());
    render(<IntakeWizardPage />);
    goToStep(5);

    fireEvent.click(screen.getByRole('button', { name: 'Send a code' }));
    await waitFor(() => expect(screen.getByLabelText('Code')).toBeInTheDocument());

    expect(screen.getByRole('button', { name: 'Submit' })).toBeDisabled();
  });
});

describe('a model the vocabulary cannot be read from', () => {
  it('says there is nothing to divide the land between rather than showing an empty list', async () => {
    vi.mocked(thingApi.getAll).mockRejectedValue(new Error('unreadable'));
    render(<IntakeWizardPage />);
    goToStep(3);

    await waitFor(() =>
      expect(screen.getByText(/declares no programme categories/)).toBeInTheDocument(),
    );
  });
});

describe('the hazards step', () => {
  // Offered rather than asked for: every hazard the model names is listed, and every one starts
  // unreported. Marking what you have seen is a different act from nominating hazards from memory.
  it('lists every hazard the model names, each unreported', async () => {
    render(<IntakeWizardPage />);
    goToStep(5);

    expect(await screen.findByLabelText('flooding')).toHaveValue('');
    expect(screen.getByLabelText('slippage')).toHaveValue('');
  });

  it('reports the level marked against the hazard it is about', async () => {
    render(<IntakeWizardPage />);
    goToStep(5);

    fireEvent.change(await screen.findByLabelText('flooding'), { target: { value: 'bad' } });

    expect(loadDraft('model-1')?.reportedHazards).toEqual({ flooding: 'bad' });
  });

  // Offered in the reader's words and submitted by the model's name, because the name is what the service
  // resolves against.
  it('offers each hazard and level in the reader’s language and reports it by its name', async () => {
    const worded = (words: Record<string, string>): EffectiveProperty =>
      ({ Value: JSON.stringify(words), Type: 'vos.String', IsInherited: false });
    vi.mocked(thingApi.getAllProperties).mockImplementation(answeredLate({
      ...PROPERTIES,
      flooding: { wording: worded({ en: 'Flooding', de: 'Überschwemmung' }) },
      bad: { wording: worded({ en: 'Bad', de: 'Schlimm' }) },
    }));
    render(<IntakeWizardPage />);
    goToStep(5);
    await screen.findByLabelText('Flooding');
    await act(() => i18n.changeLanguage('de'));
    try {

      const flooding = await screen.findByLabelText('Überschwemmung');
      expect(within(flooding).getByRole('option', { name: 'Schlimm' })).toBeInTheDocument();
      expect(screen.getByLabelText('slippage')).toBeInTheDocument();

      fireEvent.change(flooding, { target: { value: 'bad' } });
      expect(loadDraft('model-1')?.reportedHazards).toEqual({ flooding: 'bad' });
    } finally {
      await act(() => i18n.changeLanguage('en'));
    }
  });

  // A wrong click has to be undoable, so clearing a row reports nothing rather than something else.
  it('takes a report back when the row is cleared', async () => {
    render(<IntakeWizardPage />);
    goToStep(5);
    fireEvent.change(await screen.findByLabelText('flooding'), { target: { value: 'bad' } });

    fireEvent.change(screen.getByLabelText('flooding'), { target: { value: '' } });

    expect(loadDraft('model-1')?.reportedHazards).toEqual({});
  });
});
