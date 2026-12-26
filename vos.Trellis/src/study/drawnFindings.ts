import type { TemporalReduceQuery, TemporalReduceResponse } from '@tendril-ui/tendril';
import {
  findingsFrom, joinedWithNames, type AnsweredNames, type Findings, type FindingsAnswer,
} from '../publicPages/answeredFindings';

export interface DrawnFindings {
  readonly findings: Findings;
  readonly awaitsDiscovery: boolean;
  readonly discoveryStopped: boolean;
  readonly answered: string;
  /** Given back to a later read, which then does not ask for them. */
  readonly names?: AnsweredNames;
}

export function drawnFrom(
  answer: FindingsAnswer,
  reduce: (query: TemporalReduceQuery) => Promise<TemporalReduceResponse>,
  heldNames?: AnsweredNames,
): DrawnFindings {
  const names = answer.names ?? heldNames;
  const joined = joinedWithNames(answer, names);
  return {
    findings: findingsFrom(joined, reduce),
    awaitsDiscovery: answer.awaitsDiscovery,
    discoveryStopped: answer.discoveryStopped,
    answered: JSON.stringify({ ...joined, things: inIdentifierOrder(joined.things), relationships: inIdentifierOrder(joined.relationships) }),
    names,
  };
}

function inIdentifierOrder<Entity extends { Id: string }>(entities: Entity[]): Entity[] {
  return [...entities].sort((one, other) => (one.Id < other.Id ? -1 : 1));
}

/** The same object for the same answer, so a read that brought nothing new draws nothing again. */
export function afterReadingAgain(drawn: DrawnFindings, readAgain: DrawnFindings): DrawnFindings {
  return readAgain.answered === drawn.answered ? drawn : readAgain;
}
