import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { act, screen, fireEvent, waitFor, within } from '@testing-library/react';

const declaredSubscriptions: unknown[] = [];
const hearsNothing = () => () => {};
vi.mock('../hooks/useSse', () => ({
  SUBSCRIPTION_OPENED: 'SubscriptionOpened',
  useSubscription: (selector: unknown) => { declaredSubscriptions.push(selector); },
  useSse: () => ({ connection: 'live', on: hearsNothing }),
  addToSubscription: vi.fn().mockResolvedValue(null),
  removeFromSubscription: vi.fn().mockResolvedValue(undefined),
  inTurn: (change: () => Promise<void>) => change(),
  receiveAgainFrom: vi.fn(),
}));
vi.mock('../api/pipelineApi', () => ({ pipelineApi: { spawnAsync: vi.fn(), cancel: vi.fn() } }));
vi.mock('../api/modelApi', () => ({ modelApi: { applyFragment: vi.fn().mockResolvedValue({}) } }));
vi.mock('../api/thingApi', () => ({ thingApi: { create: vi.fn(), addProperty: vi.fn(), setProperty: vi.fn(), remove: vi.fn() } }));
vi.mock('../api/relationshipApi', () => ({ relationshipApi: { create: vi.fn(), setProperty: vi.fn(), remove: vi.fn() } }));
vi.mock('../components/pipeline/ServiceDetails', () => ({ ServiceDetails: ({ serviceId }: { serviceId: string }) => <p>details of {serviceId}</p> }));
vi.mock('../pipeline/stop', () => ({ requestStop: vi.fn().mockResolvedValue(undefined) }));
const signedIn = vi.hoisted(() => ({ role: 'editor' }));
vi.mock('../hooks/useAuthentication', () => ({ useAuthentication: () => ({ role: signedIn.role }) }));

import { useModelStore } from '../stores/modelStore';
import { ROLE } from '../pipeline/model';
import { catalystFixture } from '../pipeline/catalysts.test.fixture';
import { installResizeObserverDouble } from '../testResizeObserver';
import { PIPELINE_PAGE } from '../pipeline/subscription';
import { addToSubscription, removeFromSubscription } from '../hooks/useSse';
import { renderPipelinePage } from './pipelinePage.test.fixture';
import { modelApi } from '../api/modelApi';
import { pipelineApi } from '../api/pipelineApi';
import { relationshipApi } from '../api/relationshipApi';
import { thingApi } from '../api/thingApi';
import { requestStop } from '../pipeline/stop';

const SEARCH_THE_OFFERED_KINDS = 'Search every Thing of the kinds the ports offer, not only what they offer';

async function waitForTheSaveToEnd(): Promise<void> {
  await waitFor(() => expect(screen.getByRole('button', { name: 'Save' })).toBeEnabled());
}

describe('PipelinePage', () => {
  let restore: () => void;
  beforeEach(() => {
    restore = installResizeObserverDouble().restore;
    vi.mocked(addToSubscription).mockClear();
    vi.mocked(removeFromSubscription).mockClear();
    vi.mocked(modelApi.applyFragment).mockClear();
    const { things, relationships } = catalystFixture();
    useModelStore.setState({ things, relationships, loaded: true });
  });
  afterEach(() => {
    restore();
    signedIn.role = 'editor';
  });

  it('offers an editor no relate box, since only an admin may save one', async () => {
    const { things, relationships } = catalystFixture({ bindsRelate: true });
    useModelStore.setState({ things, relationships, loaded: true });
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('button', { name: /Digest/ })).toHaveAttribute('aria-current', 'true'));
    expect(screen.queryByRole('button', { name: 'Place a relate box' })).toBeNull();
  });

  it('offers an admin a relate box when the model binds one', async () => {
    signedIn.role = 'admin';
    const { things, relationships } = catalystFixture({ bindsRelate: true });
    useModelStore.setState({ things, relationships, loaded: true });
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Place a relate box' })).toBeInTheDocument());
  });

  it('opens the first pipeline on arrival, saying its end stands for a system only a tell node wired on to it can tell', async () => {
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('button', { name: /Digest/ })).toHaveAttribute('aria-current', 'true'));
    expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest');
    expect(screen.getByText('Reporting office', { selector: 'div' })).toBeInTheDocument();
    expect(within(screen.getByRole('list', { name: 'What stops this pipeline running' }))
      .getByText("'The office is told' is the Output node and stands for 'Reporting office'; a tell node wired on to it tells a system")).toBeInTheDocument();
  });

  it('places a follow-on node from a pipeline row, a tell node from a system row and a stop node with its kind’s ports', async () => {
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    const kinds = () => [...document.querySelectorAll('.react-flow__node')].map((node) => node.querySelector('span.font-mono.text-zinc-400')?.textContent);

    fireEvent.click(screen.getByRole('button', { name: 'Place a follow-on node starting Refill' }));
    fireEvent.click(screen.getByRole('button', { name: 'Place a tell node telling Reporting office' }));
    fireEvent.click(screen.getByRole('button', { name: 'Place a stop node' }));

    await waitFor(() => expect(kinds().slice(-3)).toEqual(['follow-on', 'tell', 'stop']));
    const stop = [...document.querySelectorAll('.react-flow__node')].at(-1) as HTMLElement;
    expect(within(stop).getByText('things')).toBeInTheDocument();
    expect(within(stop).getByText('requested')).toBeInTheDocument();
  });

  it('refuses a start standing for something that starts nothing, in the findings under the canvas', async () => {
    // A pipeline saved with its start standing for a system that only receives: nothing on the page
    // offers such a start, but the model can hold one, and the drawing is judged when it opens.
    const { things, relationships, id } = catalystFixture();
    const named = (name: string) => things.find((thing) => thing.Name === name)!.Id;
    things.push({ Id: 'misdrawn', Name: 'Misdrawn', Properties: {} }, { Id: 'misdrawn-start', Name: 'From the office', Properties: { x: 0, y: 0 } });
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    relate('misdrawn', id.is, named('Workflow'));
    relate('misdrawn-start', id.is, named('Step'));
    relate('misdrawn-start', id.is, named('Beginning'));
    relate('misdrawn', id.containsBox, 'misdrawn-start');
    relate('misdrawn-start', id.standsFor, id.reportingOffice);
    useModelStore.setState({ things, relationships, loaded: true });

    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    expect(screen.queryByText(/starts nothing/)).toBeNull();
    fireEvent.click(within(screen.getByRole('complementary', { name: 'Pipelines' })).getByRole('button', { name: /Misdrawn/ }));
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Misdrawn'));
    expect(screen.getByRole('list', { name: 'What stops this pipeline running' }))
      .toHaveTextContent("'From the office' is where this pipeline starts and stands for 'Reporting office', which starts nothing");
    expect(screen.getByRole('button', { name: 'Try it' })).toBeDisabled();
  });

  it('links a run chosen from the history to the request it started from, and a run no request started to nothing', async () => {
    const { things, relationships, id } = catalystFixture();
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    things.push(      { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
      { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
      { Id: 'from-a-request', Name: 'run 1', Properties: { status: 'succeeded', startedUtc: '2026-10-03T11:00:00Z', requestId: 'r-request' } },
      { Id: 'by-hand', Name: 'run 2', Properties: { status: 'failed', startedUtc: '2026-10-03T12:00:00Z' } },
    );
    relate(ROLE.PipelineRun, id.binds, 'run-kind');
    for (const run of ['from-a-request', 'by-hand']) {
      relate(run, id.is, 'run-kind');
      relate(run, id.runs, id.digest);
    }
    useModelStore.setState({ things, relationships, loaded: true });

    renderPipelinePage();
    const history = await screen.findByRole('combobox', { name: 'Run history' });

    fireEvent.change(history, { target: { value: 'by-hand' } });
    expect(screen.queryByRole('link', { name: /Request/ })).toBeNull();

    fireEvent.change(history, { target: { value: 'from-a-request' } });
    expect(screen.getByRole('link', { name: /Request/ })).toHaveAttribute('href', '/requests?entry=r-request');
  });

  it('shows a run paused at a waiting node as waiting, with the node marked, and offers Cancel, which stops a waiting run at once', async () => {
    const { things, relationships, id } = catalystFixture();
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    things.push(      { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
      { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
      { Id: 'held-up', Name: 'run 3', Properties: { status: 'waiting', startedUtc: '2026-10-15T09:00:00Z' } },
      { Id: 'held-up-at-the-end', Name: 'The office is told run', Properties: { status: 'waiting' } },
    );
    relate(ROLE.PipelineRun, id.binds, 'run-kind');
    relate('held-up-at-the-end', id.runsBox, id.digestEnd);
    relate('held-up', id.is, 'run-kind');
    relate('held-up', id.runs, id.digest);
    relate('held-up', id.logsStep, 'held-up-at-the-end');
    useModelStore.setState({ things, relationships, loaded: true });

    renderPipelinePage();
    const history = await screen.findByRole('combobox', { name: 'Run history' });
    fireEvent.change(history, { target: { value: 'held-up' } });

    expect(screen.getByText('Run waiting…')).toHaveClass('text-amber-600');
    await waitFor(() => expect(screen.getByText('The office is told: waiting')).toBeInTheDocument());
    expect(document.querySelector('.ring-amber-400')).not.toBeNull();
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Run' })).toBeNull();
  });

  it('shows a run no place was free for as queued, and offers Cancel', async () => {
    const { things, relationships, id } = catalystFixture();
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    things.push(      { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
      { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
      { Id: 'in-line', Name: 'run 4', Properties: { status: 'queued', startedUtc: '2026-10-15T09:00:00Z' } },
    );
    relate(ROLE.PipelineRun, id.binds, 'run-kind');
    relate('in-line', id.is, 'run-kind');
    relate('in-line', id.runs, id.digest);
    useModelStore.setState({ things, relationships, loaded: true });

    renderPipelinePage();
    fireEvent.change(await screen.findByRole('combobox', { name: 'Run history' }), { target: { value: 'in-line' } });

    expect(screen.getByText('Run queued…')).toHaveClass('text-amber-600');
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Run' })).toBeNull();
  });

  it('saves an Output rule and a choice set in the node inspector, and the wire it already had taken on success', async () => {
    const { id } = catalystFixture();
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    fireEvent.click(within(screen.getByRole('complementary', { name: 'Pipelines' })).getByRole('button', { name: /Readings arrive/ }));
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Readings arrive'));

    const canvasNode = (label: RegExp) =>
      [...document.querySelectorAll('.react-flow__node')].filter((node) => label.test(node.textContent ?? '')).at(-1)!;
    fireEvent.click(canvasNode(/The answer/));
    fireEvent.click(screen.getByText('+ add rule'));
    fireEvent.click(within(screen.getByRole('list', { name: 'Services' })).getByRole('button', { name: /intake/ }));
    fireEvent.click(canvasNode(/intake/));
    fireEvent.click(screen.getByText('+ add choice'));
    fireEvent.click(screen.getByText('+ add choice'));
    fireEvent.click(screen.getByLabelText('Remove choice choice1'));
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(vi.mocked(modelApi.applyFragment)).toHaveBeenCalled());
    await waitForTheSaveToEnd();
    const written = JSON.parse(vi.mocked(modelApi.applyFragment).mock.calls.at(-1)![0]);
    expect(written.Relationships).toContainEqual(expect.objectContaining({ Subject: id.readingsWire, Predicate: id.takenOn, Target: id.success }));
    expect(written.Things.find((thing: { Id: string }) => thing.Id === id.readingsEnd).Properties.when.value).toBe('$count(failures) = 0');
    expect(written.Things.filter((thing: { Name: string }) => thing.Name.startsWith('choice')).map((thing: { Name: string }) => thing.Name))
      .toEqual(['choice2']);
  });

  it('declares the Things its roles reach, never the whole model', () => {
    renderPipelinePage();
    expect(declaredSubscriptions).toContainEqual(PIPELINE_PAGE);
    expect(declaredSubscriptions).not.toContainEqual({ all: true });
  });

  it('saves what a node chose and a Thing its choice compares with, found by searching the offered kinds', async () => {
    const { id } = catalystFixture();
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));

    fireEvent.click(within(screen.getByRole('list', { name: 'Services' })).getByRole('button', { name: /intake/ }));
    fireEvent.click([...document.querySelectorAll('.react-flow__node')].filter((node) => /intake/.test(node.textContent ?? '')).at(-1)!);
    fireEvent.change(screen.getByLabelText('Chosen for cadence'), { target: { value: id.daily } });
    fireEvent.click(screen.getByText('+ add choice'));
    fireEvent.click(screen.getByLabelText(SEARCH_THE_OFFERED_KINDS));
    const addCompared = screen.getByPlaceholderText('Add a Thing for choice 1 to compare with');
    fireEvent.change(addCompared, { target: { value: 'Weekly' } });
    fireEvent.click(within(addCompared.parentElement!).getByText('Weekly'));
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(vi.mocked(modelApi.applyFragment)).toHaveBeenCalled());
    await waitForTheSaveToEnd();
    const written = JSON.parse(vi.mocked(modelApi.applyFragment).mock.calls.at(-1)![0]);
    expect(written.Relationships).toContainEqual(expect.objectContaining({ Predicate: id.offers, Target: id.daily }));
    expect(written.Relationships).toContainEqual(expect.objectContaining({ Predicate: id.comparesWith, Target: id.weekly }));
  });

  it('gives a box another service from its panel, opens the service\'s details, and takes the change back with Undo', async () => {
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    const lastBox = () => [...document.querySelectorAll('.react-flow__node')].at(-1) as HTMLElement;
    fireEvent.click(within(screen.getByRole('list', { name: 'Services' })).getByRole('button', { name: /intake/ }));
    await waitFor(() => expect(lastBox()).toHaveTextContent('intake'));
    fireEvent.click(lastBox());

    fireEvent.click(screen.getByRole('button', { name: 'Reader' }));
    expect(screen.getByText(/^details of /)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Use another service' }));
    fireEvent.click(within(screen.getByRole('list', { name: 'Services this node can use' })).getByRole('button', { name: /spare/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Change the service' }));
    await waitFor(() => expect(lastBox()).toHaveTextContent('spare'));

    fireEvent.click(screen.getByRole('button', { name: 'Undo' }));
    await waitFor(() => expect(lastBox()).toHaveTextContent('intake'));
  });

  it('offers no other service to a box that calls none', async () => {
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    fireEvent.click(document.querySelector('.react-flow__node')!);

    expect(screen.getByRole('button', { name: 'Close inspector' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Use another service' })).toBeNull();
  });

  // The page holds only what its roles reach, so the wider list is asked of the platform by the kinds
  // the node's in ports offer, and what it answers is listed with a count — and taken away again when
  // the search ends, except what the drawing now compares with.
  it('asks the subscription for the offered kinds while a choice searches them, lists what arrives, and lets it go after', async () => {
    const { id } = catalystFixture();
    const stale = { Id: 'stale', Name: 'Fortnightly', Properties: {} };
    vi.mocked(addToSubscription).mockResolvedValueOnce({
      things: [stale],
      relationships: [{ Id: 'stale-is', Name: '', SubjectId: 'stale', PredicateId: id.is, TargetId: id.rhythm, Properties: {} }],
      thingStates: new Map(),
      watermark: 4,
    });
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    fireEvent.click(within(screen.getByRole('list', { name: 'Services' })).getByRole('button', { name: /intake/ }));
    fireEvent.click([...document.querySelectorAll('.react-flow__node')].filter((node) => /intake/.test(node.textContent ?? '')).at(-1)!);
    fireEvent.click(screen.getByText('+ add choice'));
    expect(addToSubscription).not.toHaveBeenCalled();

    fireEvent.click(screen.getByLabelText(SEARCH_THE_OFFERED_KINDS));

    await waitFor(() => expect(addToSubscription).toHaveBeenCalledWith({ typeIds: [id.rhythm] }));
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('4 Things of those kinds'));
    const addCompared = screen.getByPlaceholderText('Add a Thing for choice 1 to compare with');
    fireEvent.change(addCompared, { target: { value: 'Fortnightly' } });
    fireEvent.click(within(addCompared.parentElement!).getByText('Fortnightly'));

    expect(screen.getByLabelText(SEARCH_THE_OFFERED_KINDS)).not.toBeChecked();
    expect(screen.getByLabelText('Stop comparing with Fortnightly')).toBeInTheDocument();
    expect(removeFromSubscription).not.toHaveBeenCalled();
    expect(useModelStore.getState().things.some((thing) => thing.Id === 'stale')).toBe(true);
  });

  it('shows what a saved node chose and keeps it through a save', async () => {
    const { things, relationships, id } = catalystFixture();
    const relate = (subject: string, predicate: string, target: string) =>
      relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
    things.push({ Id: 'reads-daily', Name: 'Reads daily', Properties: { x: 200, y: 0 } });
    relate('reads-daily', id.is, things.find((thing) => thing.Name === 'Step')!.Id);
    relate('reads-daily', id.dialsThrough, id.intakeConnection);
    relate(id.digest, id.containsBox, 'reads-daily');
    relate('reads-daily', id.offers, id.daily);
    useModelStore.setState({ things, relationships, loaded: true });

    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    fireEvent.click([...document.querySelectorAll('.react-flow__node')].find((node) => /Reads daily/.test(node.textContent ?? ''))!);
    expect(screen.getByLabelText('Chosen for cadence')).toHaveValue(id.daily);
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(vi.mocked(modelApi.applyFragment)).toHaveBeenCalled());
    await waitForTheSaveToEnd();
    const written = JSON.parse(vi.mocked(modelApi.applyFragment).mock.calls.at(-1)![0]);
    expect(written.Retractions ?? []).not.toContainEqual({ Id: `reads-daily-${id.offers}-${id.daily}` });
  });

  it('names a new pipeline from the roster and leaves the canvas empty for it', async () => {
    renderPipelinePage();
    await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
    const field = screen.getByRole('textbox', { name: 'Name a new pipeline' });
    fireEvent.change(field, { target: { value: 'Night watch' } });
    fireEvent.keyDown(field, { key: 'Enter' });
    expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Night watch');
    expect(screen.getByText('Start a new pipeline')).toBeInTheDocument();
  });

  describe('what the toolbar, the canvas and the panels under it do', () => {
    const canvasNodes = () => [...document.querySelectorAll('.react-flow__node')] as HTMLElement[];
    const canvasNode = (label: RegExp) => canvasNodes().filter((node) => label.test(node.textContent ?? '')).at(-1)!;
    const placeTheIntakeService = () =>
      fireEvent.click(within(screen.getByRole('list', { name: 'Services' })).getByRole('button', { name: /intake/ }));

    async function openReadingsArrive() {
      renderPipelinePage();
      await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));
      fireEvent.click(within(screen.getByRole('complementary', { name: 'Pipelines' })).getByRole('button', { name: /Readings arrive/ }));
      await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Readings arrive'));
      await waitFor(() => expect(canvasNodes()).toHaveLength(2));
    }

    it('takes back the last change with Undo, and the canvas stays unsaved', async () => {
      await openReadingsArrive();
      expect(screen.getByRole('button', { name: 'Undo' })).toBeDisabled();
      expect(screen.getByText('saved')).toBeInTheDocument();

      placeTheIntakeService();
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));
      expect(screen.getByText('unsaved changes')).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: 'Undo' }));
      await waitFor(() => expect(canvasNodes()).toHaveLength(2));
      expect(screen.getByText('unsaved changes')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Undo' })).toBeDisabled();
    });

    it('undoes on Ctrl or Cmd+Z, but not inside a text box, with Shift held, or for another key', async () => {
      await openReadingsArrive();
      placeTheIntakeService();
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));

      fireEvent.keyDown(screen.getByRole('textbox', { name: 'Pipeline name' }), { key: 'z', ctrlKey: true });
      fireEvent.keyDown(window, { key: 'z', ctrlKey: true, shiftKey: true });
      fireEvent.keyDown(window, { key: 'y', ctrlKey: true });
      fireEvent.keyDown(window, { key: 'z' });
      expect(canvasNodes()).toHaveLength(3);

      fireEvent.keyDown(window, { key: 'Z', metaKey: true });
      await waitFor(() => expect(canvasNodes()).toHaveLength(2));
    });

    it('keeps the drawing, its unsaved mark and its undo history when a save of a saved pipeline is refused, and says why', async () => {
      await openReadingsArrive();
      placeTheIntakeService();
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));
      vi.mocked(modelApi.applyFragment).mockRejectedValueOnce(new Error('The broker refused the fragment'));

      fireEvent.click(screen.getByRole('button', { name: 'Save' }));

      await waitFor(() => expect(screen.getByText('The broker refused the fragment')).toBeInTheDocument());
      expect(canvasNodes()).toHaveLength(3);
      expect(screen.getByText('unsaved changes')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Undo' })).toBeEnabled();
    });

    it('keeps the drawing, its unsaved mark and its undo history when the first save of a new pipeline is refused', async () => {
      await openReadingsArrive();
      fireEvent.click(screen.getByRole('button', { name: 'New' }));
      placeTheIntakeService();
      await waitFor(() => expect(canvasNodes()).toHaveLength(1));
      vi.mocked(modelApi.applyFragment).mockRejectedValueOnce(new Error('The broker refused the fragment'));

      fireEvent.click(screen.getByRole('button', { name: 'Save' }));

      await waitFor(() => expect(screen.getByText('The broker refused the fragment')).toBeInTheDocument());
      expect(canvasNodes()).toHaveLength(1);
      expect(screen.getByText('unsaved changes')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Undo' })).toBeEnabled();
    });

    it('says a save failed when the refusal carries no message', async () => {
      await openReadingsArrive();
      placeTheIntakeService();
      vi.mocked(modelApi.applyFragment).mockRejectedValueOnce('refused');

      fireEvent.click(screen.getByRole('button', { name: 'Save' }));

      await waitFor(() => expect(screen.getByText('Save failed.')).toBeInTheDocument());
    });

    it('offers a box for each run parameter a node is bound to, and tries the pipeline with what was typed, read as JSON when it is', async () => {
      vi.mocked(pipelineApi.spawnAsync).mockResolvedValueOnce({ runId: 'run-from-the-page' } as never);
      const { id } = catalystFixture();
      await openReadingsArrive();
      placeTheIntakeService();
      fireEvent.click(canvasNode(/intake/));
      fireEvent.change(screen.getByPlaceholderText('from param…'), { target: { value: ' rhythms ' } });
      fireEvent.click(screen.getByRole('button', { name: 'Save' }));
      await waitFor(() => expect(screen.getByText('saved')).toBeInTheDocument());

      const parameter = within(screen.getByText('rhythms').closest('label')!).getByRole('textbox');
      fireEvent.change(parameter, { target: { value: '["daily","hourly"]' } });
      fireEvent.click(screen.getByRole('button', { name: 'Try it' }));

      await waitFor(() => expect(vi.mocked(pipelineApi.spawnAsync)).toHaveBeenCalledWith(id.readingsArrive, { rhythms: ['daily', 'hourly'] }, true));
      expect(await screen.findByText('Run starting…')).toBeInTheDocument();
      expect(screen.getByText('intake: pending')).toBeInTheDocument();
    });

    it('drops a binding whose parameter is cleared', async () => {
      await openReadingsArrive();
      placeTheIntakeService();
      fireEvent.click(canvasNode(/intake/));
      fireEvent.change(screen.getByPlaceholderText('from param…'), { target: { value: 'rhythms' } });
      expect(screen.getByText('rhythms')).toBeInTheDocument();

      fireEvent.change(screen.getByPlaceholderText('from param…'), { target: { value: '  ' } });

      expect(screen.queryByText('Params')).toBeNull();
    });

    it('says why a run could not start', async () => {
      await openReadingsArrive();
      vi.mocked(pipelineApi.spawnAsync).mockRejectedValueOnce(new Error('No orchestrator is running'));
      fireEvent.click(screen.getByRole('button', { name: 'Try it' }));
      await waitFor(() => expect(screen.getByText('No orchestrator is running')).toBeInTheDocument());

      vi.mocked(pipelineApi.spawnAsync).mockRejectedValueOnce('refused');
      fireEvent.click(screen.getByRole('button', { name: 'Try it' }));
      await waitFor(() => expect(screen.getByText('Run failed.')).toBeInTheDocument());
    });

    it('opens a node in the inspector and closes it with the close button or a click on the empty canvas', async () => {
      await openReadingsArrive();
      fireEvent.click(canvasNode(/The answer/));
      expect(screen.getByRole('button', { name: 'Close inspector' })).toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Close inspector' }));
      expect(screen.queryByRole('button', { name: 'Close inspector' })).toBeNull();

      fireEvent.click(canvasNode(/The answer/));
      fireEvent.click(document.querySelector('.react-flow__pane')!);
      expect(screen.queryByRole('button', { name: 'Close inspector' })).toBeNull();
    });

    it('places a start by hand with a payload port, and one standing for a state with a subject port', async () => {
      await openReadingsArrive();
      fireEvent.click(screen.getByRole('button', { name: 'Place a start by hand' }));
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));
      expect(within(canvasNodes().at(-1)!).getByText('Input')).toBeInTheDocument();
      expect(within(canvasNodes().at(-1)!).getByText('payload')).toBeInTheDocument();

      fireEvent.click(screen.getAllByRole('button', { name: /Place a start node standing for .*running low/ })[0]);
      await waitFor(() => expect(canvasNodes()).toHaveLength(4));
      expect(within(canvasNodes().at(-1)!).getByText('subject')).toBeInTheDocument();
    });

    it('places an Output node from the answer row', async () => {
      await openReadingsArrive();
      fireEvent.click(screen.getByRole('button', { name: /Place an end node standing for/ }));
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));
      expect(within(canvasNodes().at(-1)!).getByText('Output')).toBeInTheDocument();
      expect(within(canvasNodes().at(-1)!).getByText('value')).toBeInTheDocument();
    });

    it('says why a state could not be handed to the orchestrator', async () => {
      vi.mocked(relationshipApi.create).mockRejectedValueOnce(new Error('The broker refused the relationship'));
      vi.mocked(relationshipApi.remove).mockRejectedValueOnce(new Error('The broker refused the relationship'));
      await openReadingsArrive();

      fireEvent.click(screen.getAllByRole('button', { name: /with the orchestrator/ })[0]);

      await waitFor(() => expect(screen.getByText('The broker refused the relationship')).toBeInTheDocument());
    });

    it('says a hand-over failed when the refusal carries no message', async () => {
      vi.mocked(relationshipApi.create).mockRejectedValueOnce('refused');
      vi.mocked(relationshipApi.remove).mockRejectedValueOnce('refused');
      await openReadingsArrive();

      fireEvent.click(screen.getAllByRole('button', { name: /with the orchestrator/ })[0]);

      await waitFor(() => expect(screen.getByText('The state could not be handed to the orchestrator')).toBeInTheDocument());
    });

    it('renames the pipeline started by a follow-on node and adds a port it passes on', async () => {
      await openReadingsArrive();
      fireEvent.click(screen.getByRole('button', { name: 'Place a follow-on node starting Refill' }));
      await waitFor(() => expect(canvasNodes()).toHaveLength(3));
      fireEvent.click(canvasNodes().at(-1)!);

      fireEvent.change(screen.getByRole('combobox', { name: 'Starts' }), { target: { value: catalystFixture().id.storeSurplus } });
      fireEvent.click(screen.getByText('+ add port'));

      expect(screen.getByRole('combobox', { name: 'Starts' })).toHaveValue(catalystFixture().id.storeSurplus);
      expect(screen.getByRole('textbox', { name: 'Port 2 name' })).toHaveValue('port2');
      expect(screen.getByText('unsaved changes')).toBeInTheDocument();
    });

    it('starts an empty canvas from New, and takes a new name from the name box', async () => {
      await openReadingsArrive();
      fireEvent.click(screen.getByRole('button', { name: 'New' }));
      expect(canvasNodes()).toHaveLength(0);
      expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('New Pipeline');
      expect(screen.getByText('Start a new pipeline')).toBeInTheDocument();

      fireEvent.change(screen.getByRole('textbox', { name: 'Pipeline name' }), { target: { value: 'Overflow' } });
      expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Overflow');
    });

    it('says there are no services when the model holds no connection', () => {
      useModelStore.setState({ things: [], relationships: [], loaded: true });
      renderPipelinePage();
      expect(screen.getByText('No services available')).toBeInTheDocument();
    });

    it('says why a run could not be cancelled', async () => {
      const { things, relationships, id } = catalystFixture();
      const relate = (subject: string, predicate: string, target: string) =>
        relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
      things.push(        { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
        { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
        { Id: 'held-up', Name: 'run 3', Properties: { status: 'waiting', startedUtc: '2026-10-15T09:00:00Z' } },
      );
      relate(ROLE.PipelineRun, id.binds, 'run-kind');
      relate('held-up', id.is, 'run-kind');
      relate('held-up', id.runs, id.digest);
      useModelStore.setState({ things, relationships, loaded: true });
      renderPipelinePage();
      fireEvent.change(await screen.findByRole('combobox', { name: 'Run history' }), { target: { value: 'held-up' } });

      vi.mocked(requestStop).mockRejectedValueOnce(new Error('The run had already ended'));
      fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
      await waitFor(() => expect(screen.getByText('The run had already ended')).toBeInTheDocument());
      expect(vi.mocked(requestStop)).toHaveBeenCalledWith('held-up', 'Cancelled from the Pipelines page.', expect.anything());

      vi.mocked(requestStop).mockRejectedValueOnce('refused');
      fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
      await waitFor(() => expect(screen.getByText('Cancel failed.')).toBeInTheDocument());
    });
  });

  describe('the trace of a Thing', () => {
    let asked: ReturnType<typeof vi.spyOn>;
    beforeEach(() => { asked = vi.spyOn(window, 'confirm').mockReturnValue(true); });
    afterEach(() => asked.mockRestore());

    function withARunAboutASite() {
      const { things, relationships, id } = catalystFixture();
      const relate = (subject: string, predicate: string, target: string) =>
        relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
      things.push(        { Id: 'about', Name: 'about', Properties: {} },
        { Id: 'run-kind', Name: 'Execution', IsArchetype: true, Properties: {} },
        { Id: ROLE.PipelineRun, Name: 'pipelineRun role', Properties: {} },
        { Id: ROLE.RunSubject, Name: 'runSubject role', Properties: {} },
        { Id: 'site', Name: 'North site', Properties: {} },
        { Id: 'held-up', Name: 'run 3', Properties: { status: 'waiting', startedUtc: '2026-10-15T09:00:00Z' } },
        { Id: 'held-up-at-the-end', Name: 'The office is told run', Properties: { status: 'waiting', startedUtc: '2026-10-15T09:00:01Z' } },
      );
      relate('held-up-at-the-end', id.runsBox, id.digestEnd);
      relate(ROLE.PipelineRun, id.binds, 'run-kind');
      relate(ROLE.RunSubject, id.binds, 'about');
      relate('held-up', id.is, 'run-kind');
      relate('held-up', id.runs, id.digest);
      relate('held-up', id.logsStep, 'held-up-at-the-end');
      relate('held-up', 'about', 'site');
      useModelStore.setState({ things, relationships, loaded: true });
      return id;
    }

    it('opens from the field at the foot of the roster, at its own address, listing each run with what it is to the Thing', async () => {
      withARunAboutASite();
      const page = renderPipelinePage();
      await waitFor(() => expect(screen.getByRole('textbox', { name: 'Pipeline name' })).toHaveValue('Digest'));

      fireEvent.change(screen.getByRole('textbox', { name: 'Trace a Thing' }), { target: { value: 'north' } });
      fireEvent.click(within(screen.getByRole('list', { name: 'Things to trace' })).getByRole('button', { name: 'North site' }));

      await waitFor(() => expect(page.address()).toBe('/pipelines/trace/site'));
      const trace = screen.getByRole('region', { name: 'Trace of North site' });
      expect(within(trace).getByText('About it')).toBeInTheDocument();
      expect(within(trace).getByText('The office is told: waiting')).toBeInTheDocument();
      expect(within(trace).getByText(/lists only the runs still kept/)).toBeInTheDocument();
    });

    it('says no kept run is about a Thing or produced it', async () => {
      withARunAboutASite();
      renderPipelinePage('/pipelines/trace/held-by-nothing');

      expect(await screen.findByText('No kept run is about this Thing or produced it.')).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: /^Stop every run about/ })).toBeNull();
    });

    it('stops every run about the Thing with one request, after asking once how many it stops', async () => {
      vi.mocked(requestStop).mockClear();
      withARunAboutASite();
      renderPipelinePage('/pipelines/trace/site');
      const stop = await screen.findByRole('button', { name: 'Stop every run about North site' });

      asked.mockReturnValueOnce(false);
      fireEvent.click(stop);
      expect(asked).toHaveBeenCalledWith('Stop 1 run about North site?');
      expect(vi.mocked(requestStop)).not.toHaveBeenCalled();

      fireEvent.click(stop);
      await waitFor(() => expect(vi.mocked(requestStop)).toHaveBeenCalledWith('site', 'Stopped from the trace on the Pipelines page.', expect.anything()));
      expect(vi.mocked(requestStop)).toHaveBeenCalledTimes(1);
    });

    it('says why the runs about the Thing could not be stopped', async () => {
      vi.mocked(requestStop).mockRejectedValueOnce(new Error('The stop request was refused'));
      withARunAboutASite();
      renderPipelinePage('/pipelines/trace/site');

      fireEvent.click(await screen.findByRole('button', { name: 'Stop every run about North site' }));

      await waitFor(() => expect(screen.getByText('The stop request was refused')).toBeInTheDocument());
    });

    it('opens a run chosen from the trace in its pipeline, with the run painted', async () => {
      const id = withARunAboutASite();
      const page = renderPipelinePage('/pipelines/trace/site');

      const trace = await screen.findByRole('region', { name: 'Trace of North site' });
      fireEvent.click(within(trace).getByRole('button', { name: /^Digest/ }));

      await waitFor(() => expect(page.address()).toBe(`/pipelines/${id.digest}`));
      expect(screen.getByRole('combobox', { name: 'Run history' })).toHaveValue('held-up');
      await waitFor(() => expect(document.querySelector('.ring-amber-400')).not.toBeNull());
    });
  });

  describe('a draft of a live pipeline', () => {
    function digestIsLiveWithADraft() {
      const { things, relationships, id, model } = catalystFixture();
      const relate = (subject: string, predicate: string, target: string) =>
        relationships.push({ Id: `${subject}-${predicate}-${target}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
      const digest = things.find((thing) => thing.Id === id.digest)!;
      digest.Properties = { ...digest.Properties, published: true };
      things.push(
        { Id: 'revises', Name: 'revises', Properties: {} },
        { Id: ROLE.Revises, Name: 'revises role', Properties: {} },
        { Id: 'digest-draft', Name: 'Digest', Properties: { published: false } },
      );
      relate(ROLE.Revises, id.binds, 'revises');
      relate('digest-draft', id.is, model.kindsOf(id.digest)[0]);
      relate('digest-draft', 'revises', id.digest);
      useModelStore.setState({ things, relationships, loaded: true });
      return id;
    }
    const digestRow = () => within(screen.getByRole('complementary', { name: 'Pipelines' })).getByRole('button', { name: /Digest/ });

    it('opens the draft in place of the live pipeline, says whose draft it is, and lists the live pipeline once, marked', async () => {
      const id = digestIsLiveWithADraft();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);

      await waitFor(() => expect(page.address()).toBe('/pipelines/digest-draft'));
      expect(screen.getByText('Draft of Digest')).toBeInTheDocument();
      expect(digestRow()).toHaveAttribute('aria-current', 'true');
      expect(within(digestRow()).getByText('draft')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Try it' })).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Publish' })).toBeInTheDocument();
      expect(screen.queryByRole('button', { name: 'Run' })).toBeNull();
    });

    it('discards the draft after one question, and opens the live pipeline', async () => {
      const asked = vi.spyOn(window, 'confirm').mockReturnValue(true);
      const id = digestIsLiveWithADraft();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(page.address()).toBe('/pipelines/digest-draft'));

      fireEvent.click(screen.getByRole('button', { name: 'Discard draft' }));

      expect(asked).toHaveBeenCalledWith('Discard the draft of Digest? Its changes cannot be got back.');
      await waitFor(() => expect(page.address()).toBe(`/pipelines/${id.digest}`));
      expect(vi.mocked(thingApi.remove)).toHaveBeenLastCalledWith('digest-draft');
      expect(screen.queryByText('Draft of Digest')).toBeNull();
      expect(screen.getByRole('button', { name: 'Run' })).toBeInTheDocument();
      asked.mockRestore();
    });

    it('publishes the draft onto the live pipeline and opens the live pipeline at its own address', async () => {
      const id = digestIsLiveWithADraft();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(page.address()).toBe('/pipelines/digest-draft'));
      const publish = screen.getByRole('button', { name: 'Publish' });
      expect(publish).toBeEnabled();

      fireEvent.click(publish);

      await waitFor(() => expect(page.address()).toBe(`/pipelines/${id.digest}`));
      expect(vi.mocked(thingApi.remove)).toHaveBeenLastCalledWith('digest-draft');
      expect(screen.queryByText('Draft of Digest')).toBeNull();
      expect(screen.getByRole('button', { name: 'Run' })).toBeInTheDocument();
    });

    it('keeps the draft when the question is declined', async () => {
      const asked = vi.spyOn(window, 'confirm').mockReturnValue(false);
      const id = digestIsLiveWithADraft();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(page.address()).toBe('/pipelines/digest-draft'));
      vi.mocked(thingApi.remove).mockClear();

      fireEvent.click(screen.getByRole('button', { name: 'Discard draft' }));

      expect(vi.mocked(thingApi.remove)).not.toHaveBeenCalled();
      expect(page.address()).toBe('/pipelines/digest-draft');
      asked.mockRestore();
    });
  });

  describe('the address', () => {
    const nameShown = () => screen.getByRole('textbox', { name: 'Pipeline name' });
    const canvasNodes = () => [...document.querySelectorAll('.react-flow__node')];
    const openFromTheList = (name: RegExp) =>
      fireEvent.click(within(screen.getByRole('complementary', { name: 'Pipelines' })).getByRole('button', { name }));
    const NOT_FOUND = 'No pipeline was found at this address.';
    let asked: ReturnType<typeof vi.spyOn>;
    beforeEach(() => { asked = vi.spyOn(window, 'confirm').mockReturnValue(true); });
    afterEach(() => asked.mockRestore());

    it('opens the pipeline it names, not the first in name order', async () => {
      const { id } = catalystFixture();
      const page = renderPipelinePage(`/pipelines/${id.refill}`);
      await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
      expect(page.address()).toBe(`/pipelines/${id.refill}`);
      expect(screen.queryByText(NOT_FOUND)).toBeNull();
    });

    it.each([
      ['an identifier the model does not hold', () => 'held-by-nothing'],
      ['a Thing that is not a pipeline', () => catalystFixture().id.reportingOffice],
    ])('shows an empty canvas and says the pipeline was not found for %s', async (_, identifier) => {
      const page = renderPipelinePage(`/pipelines/${identifier()}`);
      await waitFor(() => expect(screen.getByText(NOT_FOUND)).toBeInTheDocument());
      expect(canvasNodes()).toHaveLength(0);
      expect(nameShown()).toHaveValue('New Pipeline');
      expect(page.address()).toBe(`/pipelines/${identifier()}`);
    });

    it('judges the address only once the model has loaded', async () => {
      const { id } = catalystFixture();
      useModelStore.setState({ loaded: false });
      renderPipelinePage(`/pipelines/${id.refill}`);
      expect(screen.queryByText(NOT_FOUND)).toBeNull();
      expect(nameShown()).toHaveValue('New Pipeline');

      act(() => useModelStore.setState({ loaded: true }));
      await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
    });

    it('takes the address of the first pipeline when none is named, in place of the bare one', async () => {
      const { id } = catalystFixture();
      const page = renderPipelinePage('/pipelines');
      await waitFor(() => expect(page.address()).toBe(`/pipelines/${id.digest}`));
      expect(nameShown()).toHaveValue('Digest');

      page.goBack();
      expect(page.address()).toBe(`/pipelines/${id.digest}`);
    });

    it('follows a pipeline opened from the list, and Back returns to the one before', async () => {
      const { id } = catalystFixture();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(nameShown()).toHaveValue('Digest'));

      openFromTheList(/Refill/);
      await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
      expect(page.address()).toBe(`/pipelines/${id.refill}`);

      page.goBack();
      await waitFor(() => expect(nameShown()).toHaveValue('Digest'));
      expect(page.address()).toBe(`/pipelines/${id.digest}`);
    });

    it('shows the bare address for a new pipeline, and its identifier once it is first saved', async () => {
      const { id } = catalystFixture();
      const page = renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(nameShown()).toHaveValue('Digest'));

      fireEvent.click(screen.getByRole('button', { name: 'New' }));
      await waitFor(() => expect(page.address()).toBe('/pipelines'));
      expect(canvasNodes()).toHaveLength(0);

      fireEvent.click(screen.getByRole('button', { name: 'Place a stop node' }));
      await waitFor(() => expect(canvasNodes()).toHaveLength(1));
      fireEvent.click(screen.getByRole('button', { name: 'Save' }));
      await waitFor(() => expect(page.address()).toMatch(/^\/pipelines\/[0-9a-f-]{36}$/));
      expect(canvasNodes()).toHaveLength(1);
      expect(screen.queryByText(NOT_FOUND)).toBeNull();

      page.goBack();
      await waitFor(() => expect(nameShown()).toHaveValue('Digest'));
    });

    describe('with unsaved drawing', () => {
      async function drawOnDigest() {
        const { id } = catalystFixture();
        const page = renderPipelinePage(`/pipelines/${id.digest}`);
        await waitFor(() => expect(nameShown()).toHaveValue('Digest'));
        const before = canvasNodes().length;
        fireEvent.click(screen.getByRole('button', { name: 'Place a stop node' }));
        await waitFor(() => expect(canvasNodes()).toHaveLength(before + 1));
        return { id, page, drawn: before + 1 };
      }

      it('asks before another pipeline is opened from the list, and keeps the drawing and the address when declined', async () => {
        const { id, page, drawn } = await drawOnDigest();
        asked.mockReturnValue(false);

        openFromTheList(/Refill/);

        expect(asked).toHaveBeenCalledWith('Discard the unsaved changes to this pipeline?');
        expect(nameShown()).toHaveValue('Digest');
        expect(canvasNodes()).toHaveLength(drawn);
        expect(page.address()).toBe(`/pipelines/${id.digest}`);
      });

      it('opens the other pipeline when the person accepts, asking once', async () => {
        const { id, page } = await drawOnDigest();

        openFromTheList(/Refill/);

        await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
        expect(asked).toHaveBeenCalledTimes(1);
        expect(page.address()).toBe(`/pipelines/${id.refill}`);
      });

      it('asks before New empties the canvas', async () => {
        const { id, page, drawn } = await drawOnDigest();
        asked.mockReturnValue(false);

        fireEvent.click(screen.getByRole('button', { name: 'New' }));

        expect(asked).toHaveBeenCalledTimes(1);
        expect(canvasNodes()).toHaveLength(drawn);
        expect(page.address()).toBe(`/pipelines/${id.digest}`);
      });

      it('asks when Back names another pipeline, and returns to the drawn one when declined', async () => {
        const { id } = catalystFixture();
        const page = renderPipelinePage(`/pipelines/${id.digest}`);
        await waitFor(() => expect(nameShown()).toHaveValue('Digest'));
        openFromTheList(/Refill/);
        await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
        const before = canvasNodes().length;
        fireEvent.click(screen.getByRole('button', { name: 'Place a stop node' }));
        await waitFor(() => expect(canvasNodes()).toHaveLength(before + 1));
        asked.mockReturnValue(false);

        page.goBack();

        await waitFor(() => expect(page.address()).toBe(`/pipelines/${id.refill}`));
        expect(asked).toHaveBeenCalledTimes(1);
        expect(nameShown()).toHaveValue('Refill');
        expect(canvasNodes()).toHaveLength(before + 1);
      });
    });

    it('asks nothing when nothing is unsaved', async () => {
      const { id } = catalystFixture();
      renderPipelinePage(`/pipelines/${id.digest}`);
      await waitFor(() => expect(nameShown()).toHaveValue('Digest'));

      openFromTheList(/Refill/);

      await waitFor(() => expect(nameShown()).toHaveValue('Refill'));
      expect(asked).not.toHaveBeenCalled();
    });
  });
});
