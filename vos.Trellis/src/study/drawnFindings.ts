import type { TemporalReduceQuery, TemporalReduceResponse } from '@tendril-ui/tendril';
import { findingsFrom, type Findings, type FindingsAnswer } from '../publicPages/answeredFindings';

export interface DrawnFindings {
  readonly findings: Findings;
  readonly awaitsDiscovery: boolean;
  readonly discoveryStopped: boolean;
  readonly answered: string;
}

export function drawnFrom(
  answer: FindingsAnswer,
  reduce: (query: TemporalReduceQuery) => Promise<TemporalReduceResponse>,
): DrawnFindings {
  return {
    findings: findingsFrom(answer, reduce),
    awaitsDiscovery: answer.awaitsDiscovery,
    discoveryStopped: answer.discoveryStopped,
    answered: JSON.stringify(answer),
  };
}

/** The same object for the same answer, so a read that brought nothing new draws nothing again. */
export function afterReadingAgain(drawn: DrawnFindings, readAgain: DrawnFindings): DrawnFindings {
  return readAgain.answered === drawn.answered ? drawn : readAgain;
}
