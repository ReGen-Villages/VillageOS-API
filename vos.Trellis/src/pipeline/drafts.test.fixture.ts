import type { VosThing, VosRelationship } from '@tendril-ui/tendril';
import { PipelineModel, ROLE } from './model';
import { playing, withRoles } from './roles.test.fixture';

/** A live pipeline with a draft of it, a live pipeline with none, and one never published. The live pipeline has
 *  one live run and the draft one rehearsal, each reaching the start node it ran. */
export function liveAndDraft(
  { liveRetracted = false, bindsRevises = true, digestHoldsAStepAlongHas = false, checkStandsForRanges = false } = {},
): PipelineModel {
  const things: VosThing[] = [];
  const relationships: VosRelationship[] = [];
  let n = 0;
  const T = (id: string, name: string, props: Record<string, unknown> = {}) => {
    things.push({ Id: id, Name: name, Properties: props });
  };
  const R = (s: string, p: string, t: string) =>
    relationships.push({ Id: `r${++n}`, Name: '', SubjectId: s, PredicateId: p, TargetId: t, Properties: {} });
  const port = (id: string, portName: string, direction: 'in' | 'out', owner: string) => {
    T(id, portName, { portName, direction, type: 'any', required: 'false' });
    R(id, 'is', 'arch-port'); R(owner, 'containsPort', id);
  };

  T('is', 'is');
  T('containsBox', 'containsBox', playing(ROLE.HoldsBox));
  T('containsPort', 'containsPort', playing(ROLE.HoldsPort));
  T('containsPath', 'containsPath', playing(ROLE.HoldsPath));
  T('logsStep', 'logsStep', playing(ROLE.HoldsNodeRun));
  T('runs', 'runs', playing(ROLE.RunOf));
  T('runsBox', 'runsBox', playing(ROLE.NodeRunOf));
  T('arch-pipeline', 'Workflow', playing(ROLE.Pipeline));
  T('arch-node', 'Step', playing(ROLE.PipelineNode));
  T('arch-input', 'Start', playing(ROLE.PipelineInput)); R('arch-input', 'is', 'arch-node');
  T('arch-port', 'Socket', playing(ROLE.Port));
  T('arch-choice', 'Branch', playing(ROLE.DecisionPath));
  T('arch-run', 'Execution', playing(ROLE.PipelineRun));
  T('arch-node-run', 'Step execution', playing(ROLE.NodeRun));
  T('arch-follow-on', 'Next workflow', playing(ROLE.PipelineFollowOn)); R('arch-follow-on', 'is', 'arch-node');
  T('revises', 'reworks', bindsRevises ? playing(ROLE.Revises) : {});

  if (!liveRetracted) {
    T('L', 'Readings arrive', { published: true }); R('L', 'is', 'arch-pipeline');
    T('S', 'A reading arrives'); R('S', 'is', 'arch-input'); R('L', 'containsBox', 'S');
    port('S.seed', 'seed', 'out', 'S');
    T('N', 'Check the reading'); R('N', 'is', 'arch-node'); R('L', 'containsBox', 'N');
    T('N.high', 'high', { when: 'value > 3' }); R('N.high', 'is', 'arch-choice'); R('N', 'containsPath', 'N.high');
    if (checkStandsForRanges) {
      T('worksBy', 'worksBy', playing(ROLE.StandsFor));
      T('ranges', 'Accepted ranges'); R('N', 'worksBy', 'ranges');
    }
  }

  T('D', 'Readings arrive', { published: false }); R('D', 'is', 'arch-pipeline'); R('D', 'revises', 'L');
  T('D.S', 'A reading arrives'); R('D.S', 'is', 'arch-input'); R('D', 'containsBox', 'D.S'); R('D.S', 'revises', 'S');
  port('D.S.seed', 'seed', 'out', 'D.S');

  T('P', 'Digest', { published: 'true' }); R('P', 'is', 'arch-pipeline');
  if (digestHoldsAStepAlongHas) {
    T('has', 'has');
    T('P.N', 'Gather the day'); R('P.N', 'is', 'arch-node'); R('P', 'has', 'P.N');
  }
  T('Q', 'Refill', { published: false }); R('Q', 'is', 'arch-pipeline');

  T('live-run', 'run', { status: 'succeeded', startedUtc: '2026-12-07T09:00:00Z', rehearsal: 'false' });
  R('live-run', 'is', 'arch-run'); R('live-run', 'runs', 'L');
  T('live-run.S', 'A reading arrives run', { status: 'succeeded' });
  if (!liveRetracted) R('live-run.S', 'runsBox', 'S');
  R('live-run.S', 'is', 'arch-node-run'); R('live-run', 'logsStep', 'live-run.S');
  T('rehearsal-run', 'run', { status: 'rehearsed', startedUtc: '2026-12-07T10:00:00Z', rehearsal: 'true' });
  R('rehearsal-run', 'is', 'arch-run'); R('rehearsal-run', 'runs', 'D');
  T('rehearsal-run.S', 'A reading arrives run', { status: 'rehearsed' });
  R('rehearsal-run.S', 'runsBox', 'D.S'); R('rehearsal-run.S', 'is', 'arch-node-run'); R('rehearsal-run', 'logsStep', 'rehearsal-run.S');

  return new PipelineModel(...withRoles(things, relationships));
}
