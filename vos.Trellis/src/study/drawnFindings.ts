import type { TemporalReduceQuery, TemporalReduceResponse } from '@tendril-ui/tendril';
import { findingsFrom, type Findings, type FindingsAnswer } from '../publicPages/answeredFindings';

export interface DrawnFindings {
  readonly findings: Findings;
  readonly awaitsDiscovery: boolean;
  readonly answered: string;
}

export function drawnFrom(
  answer: FindingsAnswer,
  reduce: (query: TemporalReduceQuery) => Promise<TemporalReduceResponse>,
): DrawnFindings {
  return { findings: findingsFrom(answer, reduce), awaitsDiscovery: answer.awaitsDiscovery, answered: JSON.stringify(answer) };
}

export function afterReadingAgain(_drawn: DrawnFindings, readAgain: DrawnFindings): DrawnFindings {
  return readAgain;
}
