import { useCallback, useEffect, useRef, useState } from 'react';

export type SendingOutcome = { kind: 'sending' } | { kind: 'refused'; reason: string };

/** A change asked for while another is under way is not sent. `send` answers whether the change was made, and stays the
 *  same function from one render to the next. */
export function useSentOneAtATime<Change, Answer, Outcome>(change: ((asked: Change) => Promise<Answer>) | null) {
  const latestChange = useRef(change);
  useEffect(() => {
    latestChange.current = change;
  });
  const [outcome, setOutcome] = useState<Outcome | SendingOutcome | null>(null);
  const isSending = useRef(false);

  const send = useCallback(async (asked: Change, outcomeOf: (answer: Answer) => Outcome | null): Promise<boolean> => {
    if (latestChange.current === null || isSending.current) return false;
    isSending.current = true;
    setOutcome({ kind: 'sending' });
    try {
      const answer = await latestChange.current(asked);
      setOutcome(() => outcomeOf(answer));
      return true;
    } catch (reason) {
      setOutcome({ kind: 'refused', reason: reason instanceof Error ? reason.message : String(reason) });
      return false;
    } finally {
      isSending.current = false;
    }
  }, []);

  return { outcome, send };
}
