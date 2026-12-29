import { describe, it, expect } from 'vitest';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { PipelineModel, ROLE } from './model';
import { playing, withRoles } from './roles.test.fixture';

// Shaped as the orchestrator records runs, the Thing a run is about and the Things a node run produced included.
function tracedModel({ deleted }: { deleted?: string } = {}) {
  const things: VosThing[] = [
    { Id: 'is', Name: 'is', Properties: {} },
    { Id: 'logs-step', Name: 'logsStep', Properties: playing(ROLE.HoldsNodeRun) },
    { Id: 'runs-box', Name: 'runsBox', Properties: playing(ROLE.NodeRunOf) },
    { Id: 'runs', Name: 'runs', Properties: playing(ROLE.RunOf) },
    { Id: 'run-kind', Name: 'Run', Properties: playing(ROLE.PipelineRun), IsArchetype: true },
    { Id: 'about', Name: 'about', Properties: playing(ROLE.RunSubject) },
    { Id: 'made', Name: 'made', Properties: playing(ROLE.ProducedThing) },
    { Id: 'survey', Name: 'Survey a site', Properties: {} },
    { Id: 'layout', Name: 'Lay out buildings', Properties: {} },
    { Id: 'fetch', Name: 'Fetch the terrain', Properties: {} },
    { Id: 'approve', Name: 'Wait for approval', Properties: {} },
    { Id: 'place', Name: 'Place the buildings', Properties: {} },
    { Id: 'site', Name: 'North site', Properties: {} },
    { Id: 'other-site', Name: 'South site', Properties: {} },
    { Id: 'array', Name: 'Roof array', Properties: {} },
    { Id: 'first', Name: 'Run first', Properties: { status: 'succeeded', startedUtc: '2030-06-01T10:00:00Z' } },
    { Id: 'first-fetch', Name: 'NodeRun Fetch', Properties: { status: 'succeeded', startedUtc: '2030-06-01T10:00:01Z' } },
    { Id: 'second', Name: 'Run second', Properties: { status: 'waiting', startedUtc: '2030-06-02T10:00:00Z' } },
    { Id: 'second-approve', Name: 'NodeRun Approve', Properties: { status: 'waiting', startedUtc: '2030-06-02T10:00:05Z' } },
    { Id: 'second-fetch', Name: 'NodeRun Fetch', Properties: { status: 'succeeded', startedUtc: '2030-06-02T10:00:01Z' } },
    { Id: 'third', Name: 'Run third', Properties: { status: 'succeeded', startedUtc: '2030-06-03T10:00:00Z' } },
    { Id: 'third-place', Name: 'NodeRun Place', Properties: { status: 'succeeded', startedUtc: '2030-06-03T10:00:01Z' } },
    { Id: 'third-place-item', Name: 'NodeRun Place [0]', Properties: { index: '0', status: 'succeeded', startedUtc: '2030-06-03T10:00:02Z' } },
    { Id: 'elsewhere', Name: 'Run elsewhere', Properties: { status: 'running', startedUtc: '2030-06-04T10:00:00Z' } },
  ];
  let n = 0;
  const R = (subject: string, predicate: string, target: string): VosRelationship =>
    ({ Id: `r${++n}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
  const relationships = [
    R('first', 'is', 'run-kind'), R('second', 'is', 'run-kind'), R('third', 'is', 'run-kind'), R('elsewhere', 'is', 'run-kind'),
    R('first', 'runs', 'survey'), R('second', 'runs', 'survey'), R('third', 'runs', 'layout'), R('elsewhere', 'runs', 'survey'),
    R('first', 'logs-step', 'first-fetch'),
    R('second', 'logs-step', 'second-fetch'), R('second', 'logs-step', 'second-approve'),
    R('third', 'logs-step', 'third-place'), R('third', 'logs-step', 'third-place-item'),
    R('first-fetch', 'runs-box', 'fetch'), R('second-fetch', 'runs-box', 'fetch'), R('second-approve', 'runs-box', 'approve'),
    R('third-place', 'runs-box', 'place'), R('third-place-item', 'runs-box', 'place'),
    R('first', 'about', 'site'), R('second', 'about', 'site'), R('elsewhere', 'about', 'other-site'),
    R('third', 'about', 'array'), R('third-place-item', 'made', 'site'),
  ];
  return new PipelineModel(...withRoles(
    things.filter((thing) => thing.Id !== deleted),
    relationships.filter((relationship) => relationship.SubjectId !== deleted && relationship.TargetId !== deleted),
  ));
}

describe('the trace of a Thing', () => {
  it('lists every kept run about the Thing and every run that produced it, newest first, each labelled', () => {
    const trace = tracedModel().traceOf('site');

    expect(trace.map((run) => [run.runId, run.about, run.producedBy])).toEqual([
      ['third', false, ['Place the buildings']],
      ['second', true, []],
      ['first', true, []],
    ]);
  });

  it('names each run\'s pipeline, status and start', () => {
    const [third, second] = tracedModel().traceOf('site');

    expect(third).toMatchObject({ pipelineId: 'layout', pipelineName: 'Lay out buildings', status: 'succeeded', startedUtc: '2030-06-03T10:00:00Z' });
    expect(second).toMatchObject({ pipelineId: 'survey', pipelineName: 'Survey a site', status: 'waiting' });
  });

  it('lists each node a run reached, in the order it reached them, with its outcome and the node it waits at', () => {
    const second = tracedModel().traceOf('site').find((run) => run.runId === 'second')!;

    expect(second.nodes).toEqual([
      { nodeId: 'fetch', name: 'Fetch the terrain', status: 'succeeded' },
      { nodeId: 'approve', name: 'Wait for approval', status: 'waiting' },
    ]);
  });

  it('lists a node once, by its whole record, when it spread its items out', () => {
    const third = tracedModel().traceOf('site').find((run) => run.runId === 'third')!;

    expect(third.nodes).toEqual([{ nodeId: 'place', name: 'Place the buildings', status: 'succeeded' }]);
  });

  it('still lists a run whose node is deleted, without that node', () => {
    const third = tracedModel({ deleted: 'place' }).traceOf('site').find((run) => run.runId === 'third')!;

    expect(third.nodes).toEqual([]);
    expect(third.producedBy).toEqual([]);
  });

  it('lists nothing for a Thing no kept run is about or produced', () => {
    expect(tracedModel().traceOf('nothing-ran')).toEqual([]);
  });

  it('lists nothing where the model binds neither role', () => {
    const model = new PipelineModel(...withRoles([{ Id: 'site', Name: 'North site', Properties: {} }], []));

    expect(model.traceOf('site')).toEqual([]);
  });
});

describe('the Things a trace can be opened on', () => {
  it('are the Things kept runs are about or produced, each once, by name', () => {
    expect(tracedModel().tracedThings()).toEqual([
      { id: 'site', name: 'North site' },
      { id: 'array', name: 'Roof array' },
      { id: 'other-site', name: 'South site' },
    ]);
  });
});

describe('the runs a stop on the Thing stops', () => {
  it('are the runs about it that have not finished, not the runs that only produced it', () => {
    const model = tracedModel();

    expect(goingAbout(model, 'site')).toEqual(['second']);
    expect(goingAbout(model, 'other-site')).toEqual(['elsewhere']);
    expect(goingAbout(model, 'array')).toEqual([]);
  });
});

function goingAbout(model: PipelineModel, thingId: string): string[] {
  return model.traceOf(thingId).filter((run) => run.about && run.going).map((run) => run.runId);
}
