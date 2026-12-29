import { describe, it, expect } from 'vitest';
import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { PipelineModel, ROLE } from './model';
import { playing, withRoles } from './roles.test.fixture';

// Shaped as the orchestrator records a retried node: one Thing per finished attempt, of the kind the attempt role binds.
function retriedRun() {
  const things: VosThing[] = [
    { Id: 'is', Name: 'is', Properties: {} },
    { Id: 'logs-step', Name: 'logsStep', Properties: playing(ROLE.HoldsNodeRun) },
    { Id: 'logs-try', Name: 'logsTry', Properties: playing(ROLE.HoldsAttempt) },
    { Id: 'attempt-kind', Name: 'Try', Properties: playing(ROLE.Attempt), IsArchetype: true },
    { Id: 'run', Name: 'Run', Properties: { status: 'running' } },
    { Id: 'runs-box', Name: 'runsBox', Properties: playing(ROLE.NodeRunOf) },
    { Id: 'fetch', Name: 'Fetch', Properties: {} },
    { Id: 'billing', Name: 'Billing', Properties: {} },
    { Id: 'fetch-run', Name: 'NodeRun Fetch', Properties: { status: 'trying', attempts: '2' } },
    { Id: 'billing-run', Name: 'NodeRun Billing', Properties: { status: 'cannotRehearse', error: 'Billing does not rehearse.' } },
    { Id: 'second', Name: 'Attempt 2', Properties: { number: '2', startedUtc: '2030-06-01T12:01:00Z', finishedUtc: '2030-06-01T12:01:05Z', status: 'failed', error: 'timed out' } },
    { Id: 'first', Name: 'Attempt 1', Properties: { number: '1', startedUtc: '2030-06-01T12:00:00Z', finishedUtc: '2030-06-01T12:00:03Z', status: 'failed', error: 'connection refused' } },
    { Id: 'note', Name: 'Not an attempt', Properties: { number: '9' } },
  ];
  let n = 0;
  const R = (subject: string, predicate: string, target: string): VosRelationship =>
    ({ Id: `r${++n}`, Name: '', SubjectId: subject, PredicateId: predicate, TargetId: target, Properties: {} });
  const relationships = [
    R('run', 'logs-step', 'fetch-run'), R('run', 'logs-step', 'billing-run'),
    R('fetch-run', 'runs-box', 'fetch'), R('billing-run', 'runs-box', 'billing'),
    R('fetch-run', 'logs-try', 'second'), R('fetch-run', 'logs-try', 'first'), R('fetch-run', 'logs-try', 'note'),
    R('second', 'is', 'attempt-kind'), R('first', 'is', 'attempt-kind'),
  ];
  return new PipelineModel(...withRoles(things, relationships));
}

describe('the attempts a node run made', () => {
  it('lists each finished attempt in order, with when it started and ended, how it ended and its error', () => {
    expect(retriedRun().attemptsOf('run', 'fetch')).toEqual([
      { number: 1, startedUtc: '2030-06-01T12:00:00Z', finishedUtc: '2030-06-01T12:00:03Z', status: 'failed', error: 'connection refused' },
      { number: 2, startedUtc: '2030-06-01T12:01:00Z', finishedUtc: '2030-06-01T12:01:05Z', status: 'failed', error: 'timed out' },
    ]);
  });

  it('lists none for a node that was never retried, or that the run did not reach', () => {
    const model = retriedRun();

    expect(model.attemptsOf('run', 'billing')).toEqual([]);
    expect(model.attemptsOf('run', 'nowhere')).toEqual([]);
  });

  it('counts the attempts of every node the run reached in one reading, keyed by its node', () => {
    expect(retriedRun().attemptCounts('run')).toEqual({ fetch: 2, billing: 0 });
  });

  it('reads the sentence a node run ended with, keyed by its node', () => {
    expect(retriedRun().nodeRunErrors('run')).toEqual({ billing: 'Billing does not rehearse.' });
  });
});
