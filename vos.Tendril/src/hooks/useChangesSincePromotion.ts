import { useEffect, useRef, useState } from 'react';
import { changesSincePromotion } from '../api/changesSincePromotion';
import type { ResolveContext } from '../api/dashboardApi';
import type { RecordChanges } from '../types/vos';
import { useLatest } from './useLatest';

/** In milliseconds. The page is told of every write to the model, and each read costs the server far more than a state's rows. */
export const LEAST_TIME_BETWEEN_READS = 60_000;

export interface ChangesRead {
  byRecord: ReadonlyMap<string, RecordChanges>;
  failure?: string;
}

const NOTHING_READ: ChangesRead = { byRecord: new Map() };

export function useChangesSincePromotion(
  recordIds: string[] | undefined, followedPredicateIds: string[], context: ResolveContext,
): ChangesRead {
  const question = recordIds?.length ? JSON.stringify([recordIds, followedPredicateIds]) : '';
  const latestContext = useLatest(context);
  const latestQuestion = useRef(question);
  const lastRead = useRef({ question: '', at: 0 });
  const [read, setRead] = useState(NOTHING_READ);

  useEffect(() => {
    latestQuestion.current = question;
    if (!question) return;
    const wait = lastRead.current.question === question
      ? Math.max(0, lastRead.current.at + LEAST_TIME_BETWEEN_READS - Date.now())
      : 0;
    const timer = setTimeout(() => {
      lastRead.current = { question, at: Date.now() };
      const take = (answer: ChangesRead) => {
        if (latestQuestion.current === question) setRead(answer);
      };
      const [records, predicates] = JSON.parse(question) as [string[], string[]];
      changesSincePromotion(records, predicates, latestContext.current.reads).then(
        (byRecord) => take({ byRecord }),
        (refusal) => take({ ...NOTHING_READ, failure: refusal instanceof Error ? refusal.message : String(refusal) }),
      );
    }, wait);
    return () => clearTimeout(timer);
  }, [question, context.serverRefresh, latestContext]);

  return question ? read : NOTHING_READ;
}
