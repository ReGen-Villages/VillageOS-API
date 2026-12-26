import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';

const mockGetThingStates = vi.fn();
const mockGetStateTransitions = vi.fn();

vi.mock('../../../api/stateApi', () => ({
  stateApi: {
    getThingStates: (id: string, signal?: AbortSignal) => mockGetThingStates(id, signal),
    getStateTransitions: (id: string, _from?: string, _to?: string, signal?: AbortSignal) =>
      mockGetStateTransitions(id, signal),
  },
}));

const mockGetRelationship = vi.fn();
const mockRetry = vi.fn();

vi.mock('../../../api/relationshipApi', () => ({
  relationshipApi: {
    get: (id: string, signal?: AbortSignal) => mockGetRelationship(id, signal),
    retry: (id: string, reason?: string) => mockRetry(id, reason),
  },
}));

let wiringIndex: () => ModelIndex = () => indexWithAService();

vi.mock('../../../api/serviceWiringApi', () => ({
  fetchServiceWiring: () => Promise.resolve(wiringIndex()),
}));

const mockGetAtInstant = vi.fn();

vi.mock('../../../api/thingApi', () => ({
  thingApi: {
    getAtInstant: (id: string, instant: string, signal?: AbortSignal) => mockGetAtInstant(id, instant, signal),
  },
}));

import { buildModelIndex, CALL_RECORD_ROLE_ID, type ModelIndex } from '@tendril-ui/tendril';
import { ApiError } from '../../../api/client';
import { LAND_INTAKE_ROLE } from '../../../api/landIntakeRoles';
import { modelWithOutsideEditors } from '../../../api/outsideEditors.test.fixture';
import { ROLE } from '../../../pipeline/model';
import { playing, withRoles } from '../../../pipeline/roles.test.fixture';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import type { DetailSpecification } from '@tendril-ui/tendril';
import { formatTimestamp } from '../../../utils/formatters';
import { EntityDetailWindow } from './EntityDetailWindow';

function thing(Id: string, Name: string, Properties: Record<string, unknown> = {}, IsArchetype = false): VosThing {
  return { Id, Name, Properties, IsArchetype };
}
function relationship(Id: string, SubjectId: string, PredicateId: string, TargetId: string): VosRelationship {
  return { Id, Name: Id, SubjectId, PredicateId, TargetId, Properties: {} };
}

/** A catchment feeding a reservoir. The shape a table row opens on. */
function index() {
  return buildModelIndex(
    [
      thing('is', 'is'),
      thing('feeds', 'feeds'),
      thing('catchment', 'CATCHMENT-7', { area: 12.5 }),
      thing('reservoir', 'RESERVOIR-1'),
    ],
    [relationship('r1', 'catchment', 'feeds', 'reservoir')],
  );
}

/** The same catchment, on a relationship the platform calls the metering service through. */
function indexWithAService() {
  return buildModelIndex(
    [
      thing('is', 'is'),
      thing('runs', 'runs'),
      thing('binds', 'binds'),
      thing(ROLE.Connection, 'connection role'),
      thing(ROLE.Service, 'service role'),
      thing(ROLE.RunsOn, 'runs on role'),
      thing('connectionArchetype', 'Connection', {}, true),
      thing('serviceArchetype', 'Service', {}, true),
      thing('measures', 'measures'),
      thing('meteringService', 'metering service'),
      thing('catchment', 'CATCHMENT-7', { area: 12.5 }),
      thing('reservoir', 'RESERVOIR-1'),
    ],
    [
      relationship('b1', ROLE.Connection, 'binds', 'connectionArchetype'),
      relationship('b2', ROLE.Service, 'binds', 'serviceArchetype'),
      relationship('b3', ROLE.RunsOn, 'binds', 'runs'),
      relationship('w1', 'measures', 'is', 'connectionArchetype'),
      relationship('w2', 'measures', 'runs', 'meteringService'),
      relationship('w3', 'meteringService', 'is', 'serviceArchetype'),
      relationship('e1', 'catchment', 'measures', 'reservoir'),
    ],
  );
}

const DECIDED_AT = '2026-09-22T09:14:03Z';

/**
 * The same catchment, chosen by a sourcing decision about a reservoir: a capacity constraint speaks
 * for it, and the same rule turned CATCHMENT-9 away while counting nine more it did not name. Every
 * value the model holds now is 999, so a number read at the instant cannot be mistaken for a live one.
 */
function indexWithADecision(andAnEarlierOne = false) {
  return buildModelIndex(...withRoles(
    [
      ...(andAnEarlierOne ? [thing('earlier', 'sourcing-0', { decidedAt: '2026-09-21T09:14:03Z' })] : []),
      thing('is', 'is'),
      thing('decisionArchetype', 'Decision', playing(LAND_INTAKE_ROLE.Decision), true),
      thing('constraintArchetype', 'Constraint', playing(LAND_INTAKE_ROLE.Constraint), true),
      thing('about', 'about', playing(LAND_INTAKE_ROLE.DecisionSubject)),
      thing('chose', 'chose', playing(LAND_INTAKE_ROLE.Chosen)),
      thing('under', 'under', playing(LAND_INTAKE_ROLE.DecidedUnder)),
      thing('support', 'support', playing(LAND_INTAKE_ROLE.Support)),
      thing('refusal', 'refusal', playing(LAND_INTAKE_ROLE.Refusal)),
      thing('because', 'because', playing(LAND_INTAKE_ROLE.ConsiderationCause)),
      thing('refused', 'refused', playing(LAND_INTAKE_ROLE.RefusedCandidate)),
      thing('sourcingKind', 'Sourcing'),
      thing('decision', 'sourcing-1', { decidedAt: DECIDED_AT, score: 0.31, candidatesConsidered: 4 }),
      thing('reservoir', 'RESERVOIR-1', { requestedCubicMetres: 999, capacityCubicMetres: 999 }),
      thing('catchment', 'CATCHMENT-7', { area: 12.5, storedCubicMetres: 999 }),
      thing('catchment9', 'CATCHMENT-9', { storedCubicMetres: 999 }),
      thing('rule', 'draw from the fullest catchment'),
      thing('capacity', 'capacity', {
        measureSubjectProperty: 'requestedCubicMetres',
        measureCandidateProperty: 'storedCubicMetres',
        limitSubjectProperty: 'capacityCubicMetres',
        unit: 'm3',
      }),
      thing('supportOne', 'support-1'),
      thing('refusalOne', 'refusal-1', { candidatesRefused: 10 }),
    ],
    [
      relationship('k1', 'sourcingKind', 'is', 'decisionArchetype'),
      relationship('k2', 'decision', 'is', 'sourcingKind'),
      relationship('k3', 'capacity', 'is', 'constraintArchetype'),
      relationship('d1', 'decision', 'about', 'reservoir'),
      relationship('d2', 'decision', 'chose', 'catchment'),
      relationship('d3', 'decision', 'under', 'rule'),
      relationship('d4', 'decision', 'support', 'supportOne'),
      relationship('d5', 'supportOne', 'because', 'capacity'),
      relationship('d6', 'decision', 'refusal', 'refusalOne'),
      relationship('d7', 'refusalOne', 'because', 'rule'),
      relationship('d8', 'refusalOne', 'refused', 'catchment9'),
      ...(andAnEarlierOne ? [relationship('d9', 'earlier', 'about', 'reservoir')] : []),
    ],
  ));
}

const SPECIFICATION: DetailSpecification = { relations: [{ predicate: 'feeds', direction: 'out' }] };

function open(overrides: Partial<Parameters<typeof EntityDetailWindow>[0]> = {}) {
  render(
    <EntityDetailWindow
      modelIndex={index()}
      thingId="catchment"
      detail={SPECIFICATION}
      offset={0}
      index={0}
      total={1}
      spreadTick={0}
      zIndex={40}
      onClose={vi.fn()}
      onFocus={vi.fn()}
      onSpread={vi.fn()}
      declaredTypes={{}}
      openDetail={vi.fn()}
      mayChangeData={false}
      {...overrides}
    />,
  );
}

describe('EntityDetailWindow', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockGetThingStates.mockResolvedValue({ CurrentStates: [] });
    mockGetStateTransitions.mockRejectedValue(new Error('no engine'));
    // jsdom has no pointer capture; the drag handle asks for it on every press.
    Element.prototype.setPointerCapture = () => {};
    Element.prototype.releasePointerCapture = () => {};
    mockGetAtInstant.mockReset().mockImplementation(async (id: string) =>
      id === 'reservoir'
        ? { Id: id, Name: 'RESERVOIR-1', Properties: { requestedCubicMetres: 120, capacityCubicMetres: 500 } }
        : { Id: id, Name: 'CATCHMENT-7', Properties: { storedCubicMetres: 306 } },
    );
    mockGetRelationship.mockReset().mockResolvedValue({
      Id: 'e1',
      SubjectId: 'catchment',
      PredicateId: 'measures',
      TargetId: 'reservoir',
      Properties: {
        __CallState: 'Failed',
        __CallLastAttemptAt: '2026-07-17T09:41:07Z',
        __CallLastError: 'the meter answered nothing',
      },
    });
  });

  function history(rangesKeepingHistory: string[], rangesKeepingNoHistory: string[], transitions = 0) {
    mockGetStateTransitions.mockResolvedValue({
      ThingId: 'catchment',
      ThingName: 'CATCHMENT-7',
      Coverage: {
        From: '2026-07-17T00:00:00Z',
        To: '2026-07-17T01:00:00Z',
        RangesKeepingHistory: rangesKeepingHistory,
        RangesKeepingNoHistory: rangesKeepingNoHistory,
      },
      Transitions: Array.from({ length: transitions }, (_, i) => ({
        At: `2026-07-17T00:${String(10 + i).padStart(2, '0')}:00Z`,
        Entered: ['Full'],
        Exited: [],
        States: ['Full'],
      })),
    });
  }

  it('links the Thing to the page that edits its kind', async () => {
    open({ modelIndex: buildModelIndex(...modelWithOutsideEditors()), thingId: 'spring one' });

    expect(await screen.findByRole('link', { name: 'Open in Spring ledger' })).toHaveAttribute('href', '/springs/spring%20one');
  });

  it('draws no link for a Thing whose kind relates to no page', async () => {
    open();

    await screen.findAllByText('CATCHMENT-7');
    expect(screen.queryByRole('link', { name: /^Open in/ })).toBeNull();
  });

  it('links every Thing to its trace on the Pipelines page, in a tab of its own as the page links are', async () => {
    open();

    const trace = await screen.findByRole('link', { name: 'Trace in Pipelines' });
    expect(trace).toHaveAttribute('href', '/pipelines/trace/catchment');
    expect(trace).toHaveAttribute('target', '_blank');
  });

  it('names the ranges whose history is never kept, so an absent change reads as not kept rather than never happened', async () => {
    history(['Full'], ['Low', 'Empty'], 1);
    open();

    expect(await screen.findByText('Keeps no history: Low, Empty.')).toBeInTheDocument();
    expect(screen.getByText('+ Full')).toBeInTheDocument();
  });

  it('says no range keeps history where that is why the list is empty, not that nothing changed', async () => {
    history([], ['Low', 'Empty']);
    open();

    expect(await screen.findByText('No range of this Thing keeps state history.')).toBeInTheDocument();
    expect(screen.queryByText('No state changes recorded.')).not.toBeInTheDocument();
  });

  it('says nothing changed where a range keeps history and none was recorded', async () => {
    history(['Full'], []);
    open();

    expect(await screen.findByText('No state changes recorded.')).toBeInTheDocument();
    expect(screen.queryByText(/keeps no history/i)).not.toBeInTheDocument();
  });

  it('names every service the platform ran on the Thing, when it ran and how it ended', async () => {
    open({ modelIndex: indexWithAService() });

    expect(await screen.findByText('metering service')).toBeInTheDocument();
    expect(screen.getByText('measures')).toBeInTheDocument();
    expect(screen.getByText('Failed')).toBeInTheDocument();
    expect(screen.getByText('the meter answered nothing')).toBeInTheDocument();
    expect(screen.getByText(formatTimestamp('2026-07-17T09:41:07Z'))).toBeInTheDocument();
  });

  it('opens the service its own card, because a service is a Thing like any other', async () => {
    const openDetail = vi.fn();
    open({ modelIndex: indexWithAService(), openDetail });

    fireEvent.click(await screen.findByText('metering service'));
    expect(openDetail).toHaveBeenCalledWith('meteringService');
  });

  it('says where the record starts when a service call carries no time, rather than showing a blank', async () => {
    mockGetRelationship.mockResolvedValue({
      Id: 'e1', SubjectId: 'catchment', PredicateId: 'measures', TargetId: 'reservoir', Properties: {},
    });
    open({ modelIndex: indexWithAService() });

    expect(await screen.findByText('metering service')).toBeInTheDocument();
    expect(screen.getByText(/recorded since the platform loaded this model/i)).toBeInTheDocument();
  });

  it('leaves the section out where no service was called, rather than drawing an empty one', async () => {
    open();
    await screen.findAllByText('CATCHMENT-7');
    expect(screen.queryByText(/handled by/i)).not.toBeInTheDocument();
    expect(mockGetRelationship).not.toHaveBeenCalled();
  });

  it('says what the service chose, the rule it decided under and what spoke for the choice', async () => {
    open({ modelIndex: indexWithADecision(), thingId: 'reservoir' });

    expect(await screen.findByText('Sourcing')).toBeInTheDocument();
    expect(screen.getAllByText('CATCHMENT-7').length).toBeGreaterThan(0);
    expect(screen.getAllByText('draw from the fullest catchment').length).toBeGreaterThan(0);
    expect(screen.getByText('capacity')).toBeInTheDocument();
  });

  it('reads a cited property as it stood at the instant, not as the model holds it now', async () => {
    open({ modelIndex: indexWithADecision(), thingId: 'reservoir' });

    expect(await screen.findByText('426 against 500 m3')).toBeInTheDocument();
    expect(mockGetAtInstant.mock.calls.map(([id, instant]) => [id, instant])).toEqual([
      ['reservoir', DECIDED_AT],
      ['catchment', DECIDED_AT],
    ]);
    expect(screen.queryByText(/1998/)).not.toBeInTheDocument();
  });

  it('says not recorded where the platform answers nothing for that instant, rather than a live value', async () => {
    mockGetAtInstant.mockResolvedValue(null);
    open({ modelIndex: indexWithADecision(), thingId: 'reservoir' });

    expect(await screen.findByText(/not recorded against not recorded m3/i)).toBeInTheDocument();
  });

  it('names the candidates a refusal turned away and the total it counted past its naming bound', async () => {
    open({ modelIndex: indexWithADecision(), thingId: 'reservoir' });

    expect(await screen.findByText('CATCHMENT-9')).toBeInTheDocument();
    expect(screen.getByText('(10 in total)')).toBeInTheDocument();
  });

  it('opens a Thing a decision names its own card, because a cause and a candidate are Things too', async () => {
    const openDetail = vi.fn();
    open({ modelIndex: indexWithADecision(), thingId: 'reservoir', openDetail });

    fireEvent.click(await screen.findByText('capacity'));
    expect(openDetail).toHaveBeenCalledWith('capacity');
  });

  it('says a decision chose nothing, which is itself a decision worth keeping', async () => {
    const model = buildModelIndex(...withRoles(
      [
        thing('about', 'about', playing(LAND_INTAKE_ROLE.DecisionSubject)),
        thing('decision', 'sourcing-1', { decidedAt: DECIDED_AT }),
        thing('reservoir', 'RESERVOIR-1'),
      ],
      [relationship('d1', 'decision', 'about', 'reservoir')],
    ));
    open({ modelIndex: model, thingId: 'reservoir' });

    expect(await screen.findByText('chose nothing')).toBeInTheDocument();
  });

  it('opens a decision’s own card on the decision it is', async () => {
    open({ modelIndex: indexWithADecision(), thingId: 'decision' });

    expect(await screen.findByText('Sourcing')).toBeInTheDocument();
  });

  it('leaves the section out where nothing decided about the Thing', async () => {
    open();
    await screen.findAllByText('CATCHMENT-7');

    expect(screen.queryByText(/why it was decided/i)).not.toBeInTheDocument();
    expect(mockGetAtInstant).not.toHaveBeenCalled();
  });

  it('opens on the latest decision and keeps the earlier ones one click away, each with its own instant', async () => {
    open({ modelIndex: indexWithADecision(true), thingId: 'reservoir' });

    expect(await screen.findByText('Sourcing')).toBeInTheDocument();
    expect(screen.queryByText('sourcing-0')).not.toBeInTheDocument();

    fireEvent.click(screen.getByText('Earlier decisions (1)'));
    expect(await screen.findByText('sourcing-0')).toBeInTheDocument();
    expect(screen.getAllByText(/2026-09-21/).length).toBeGreaterThan(0);
  });
});

/** A Catchment that entered OutOfDate, whose call record goes out on Estimate-Rainfall to rainfall-estimator. */
function catchmentWithACallRecord() {
  return buildModelIndex(...withRoles(
    [
      thing('is', 'is'),
      thing('has', 'has', playing(ROLE.RunsOn)),
      thing('connectionArchetype', 'a connection', playing(ROLE.Connection), true),
      thing('serviceArchetype', 'a service', playing(ROLE.Service), true),
      thing('handledBy', 'handledBy', playing(CALL_RECORD_ROLE_ID)),
      thing('estimateRainfall', 'Estimate-Rainfall'),
      thing('rainfallEstimator', 'rainfall-estimator'),
      thing('catchment', 'Catchment North'),
    ],
    [
      relationship('c1', 'estimateRainfall', 'is', 'connectionArchetype'),
      relationship('c2', 'rainfallEstimator', 'is', 'serviceArchetype'),
      relationship('c3', 'estimateRainfall', 'has', 'rainfallEstimator'),
      relationship('record', 'catchment', 'handledBy', 'estimateRainfall'),
    ],
  ));
}

const OUT_OF_DATE_REASON = 'no rainfall estimate came back while the Catchment was OutOfDate';

describe('EntityDetailWindow, retrying a call', () => {
  let recordState: string;

  beforeEach(() => {
    vi.clearAllMocks();
    wiringIndex = catchmentWithACallRecord;
    recordState = 'Failed';
    mockGetThingStates.mockResolvedValue({ CurrentStates: [] });
    mockGetStateTransitions.mockRejectedValue(new Error('no engine'));
    mockGetRelationship.mockReset().mockImplementation(async () => ({
      Id: 'record',
      SubjectId: 'catchment',
      PredicateId: 'handledBy',
      TargetId: 'estimateRainfall',
      Properties: {
        __CallState: recordState,
        __CallLastAttemptAt: '2026-11-15T08:00:00Z',
        ...(recordState === 'Pending' ? {} : { __CallLastError: OUT_OF_DATE_REASON }),
      },
    }));
    mockRetry.mockReset().mockImplementation(async () => {
      recordState = 'Pending';
      return { state: 'Pending' };
    });
  });

  afterEach(() => {
    wiringIndex = () => indexWithAService();
  });

  function openTheCatchment(mayChangeData: boolean) {
    open({ modelIndex: catchmentWithACallRecord(), thingId: 'catchment', detail: {}, mayChangeData });
  }

  async function sendTheRetry(reason?: string) {
    fireEvent.click(await screen.findByRole('button', { name: 'Retry the call to rainfall-estimator' }));
    if (reason !== undefined) fireEvent.change(screen.getByRole('textbox', { name: 'Why retry it (optional)' }), { target: { value: reason } });
    fireEvent.click(screen.getByRole('button', { name: 'Send the retry' }));
    await waitFor(() => expect(screen.queryByRole('textbox', { name: 'Why retry it (optional)' })).not.toBeInTheDocument());
  }

  it('shows a failed call on a Catchment with its reason and a Retry button', async () => {
    openTheCatchment(true);

    expect(await screen.findByText(OUT_OF_DATE_REASON)).toBeInTheDocument();
    expect(screen.getByText('Failed')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry the call to rainfall-estimator' })).toBeInTheDocument();
  });

  it('offers a blocked call for retry too, with the reason it was blocked', async () => {
    recordState = 'Blocked';
    openTheCatchment(true);

    expect(await screen.findByText(OUT_OF_DATE_REASON)).toBeInTheDocument();
    expect(screen.getByText('Blocked')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry the call to rainfall-estimator' })).toBeInTheDocument();
  });

  it('offers no retry for a call that has not failed or been blocked', async () => {
    recordState = 'Completed';
    openTheCatchment(true);

    expect(await screen.findByText('Completed')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /retry/i })).not.toBeInTheDocument();
  });

  it('sends the retry with no reason when the box is left empty, and shows the call Pending once the record is read again', async () => {
    openTheCatchment(true);

    await sendTheRetry();

    expect(await screen.findByText('Pending')).toBeInTheDocument();
    expect(mockRetry).toHaveBeenCalledWith('record', undefined);
    expect(screen.queryByText(OUT_OF_DATE_REASON)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /retry/i })).not.toBeInTheDocument();
  });

  it('asks for a reason before it sends anything', async () => {
    openTheCatchment(true);

    fireEvent.click(await screen.findByRole('button', { name: 'Retry the call to rainfall-estimator' }));

    expect(screen.getByRole('textbox', { name: 'Why retry it (optional)' })).toBeInTheDocument();
    expect(mockRetry).not.toHaveBeenCalled();
  });

  it('sends the reason typed in the box', async () => {
    openTheCatchment(true);

    await sendTheRetry('  the rainfall reading is back  ');

    await waitFor(() => expect(mockRetry).toHaveBeenCalledWith('record', 'the rainfall reading is back'));
  });

  it('sends nothing when the box is cancelled', async () => {
    openTheCatchment(true);
    fireEvent.click(await screen.findByRole('button', { name: 'Retry the call to rainfall-estimator' }));

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(screen.queryByRole('textbox', { name: 'Why retry it (optional)' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry the call to rainfall-estimator' })).toBeInTheDocument();
    expect(mockRetry).not.toHaveBeenCalled();
  });

  it('shows no Retry button to a user who may not change the model', async () => {
    openTheCatchment(false);

    expect(await screen.findByText(OUT_OF_DATE_REASON)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /retry/i })).not.toBeInTheDocument();
  });

  it('says that a call in another state was not retried, in the words the platform gave', async () => {
    const words = 'Only a failed or blocked service call can be retried, and this one is Sent.';
    mockRetry.mockRejectedValue(new ApiError(409, JSON.stringify({ error: words })));
    openTheCatchment(true);

    await sendTheRetry();

    expect(await screen.findByText(`The call was not retried: ${words}`)).toBeInTheDocument();
  });

  it.each([
    "'__CallRetryReason' of record is held by another process until it writes or its time runs out; send this again after that.",
    'The model was replaced while this request was under way, so nothing was written; read the model again before sending it.',
  ])('Bug10737 gives the words of a 409 that leaves the call failed, and does not say it is no longer failed: %s', async (words) => {
    mockRetry.mockRejectedValue(new ApiError(409, JSON.stringify({ error: words })));
    openTheCatchment(true);

    await sendTheRetry('the rainfall reading is back');

    expect(await screen.findByRole('alert')).toHaveTextContent(words);
    expect(screen.getByRole('alert')).not.toHaveTextContent('no longer failed or blocked');
    expect(screen.getByText('Failed')).toBeInTheDocument();
  });

  it('says in plain words that the user may not retry the call', async () => {
    mockRetry.mockRejectedValue(new ApiError(403, '{"error":"forbidden"}'));
    openTheCatchment(true);

    await sendTheRetry();

    expect(await screen.findByText('You may not change the model, so this call was not retried.')).toBeInTheDocument();
  });

  it('passes on any other refusal in the words the platform gave', async () => {
    mockRetry.mockRejectedValue(new ApiError(404, '{"error":"no relationship record"}'));
    openTheCatchment(true);

    await sendTheRetry();

    expect(await screen.findByText('The call was not retried: no relationship record')).toBeInTheDocument();
  });
});
