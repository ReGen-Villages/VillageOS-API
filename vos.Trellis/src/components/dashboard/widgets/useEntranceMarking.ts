import { useCallback, useEffect, useRef, useState } from 'react';
import { useEntranceChanges, type EntranceChange, type MarkedEntrance } from '../../../study/entranceChanges';
import type { BoundaryPoint } from '../../../utils/borderGeometry';

export type MarkingOutcome =
  | { kind: 'sending' }
  | { kind: 'marked' | 'removed' | 'changed'; number: number }
  | { kind: 'refused'; reason: string };

export interface EntranceMarking {
  /** False on a page that takes no edits. */
  isOffered: boolean;
  isOn: boolean;
  outcome: MarkingOutcome | null;
  toggle: () => void;
  mark: (at: BoundaryPoint) => void;
  move: (number: number, to: BoundaryPoint) => void;
  /** Answers whether the entrance was removed. */
  remove: (number: number) => Promise<boolean>;
  switchHub: (number: number, mobilityHub: boolean) => void;
}

export function useEntranceMarking(): EntranceMarking {
  const change = useEntranceChanges();
  const latestChange = useRef(change);
  useEffect(() => {
    latestChange.current = change;
  });
  const [isOn, setIsOn] = useState(false);
  const [outcome, setOutcome] = useState<MarkingOutcome | null>(null);
  const isSending = useRef(false);

  const send = useCallback(async (asked: EntranceChange, outcomeOf: (entrance: MarkedEntrance | null) => MarkingOutcome | null): Promise<boolean> => {
    if (latestChange.current === null || isSending.current) return false;
    isSending.current = true;
    setOutcome({ kind: 'sending' });
    try {
      setOutcome(outcomeOf(await latestChange.current(asked)));
      return true;
    } catch (reason) {
      setOutcome({ kind: 'refused', reason: reason instanceof Error ? reason.message : String(reason) });
      return false;
    } finally {
      isSending.current = false;
    }
  }, []);

  const mark = useCallback((at: BoundaryPoint) => void send({ ...at }, markedAs), [send]);
  const move = useCallback((number: number, to: BoundaryPoint) => void send({ number, ...to }, markedAs), [send]);
  const remove = useCallback((number: number) => send({ number, remove: true }, () => ({ kind: 'removed', number })), [send]);
  const switchHub = (number: number, mobilityHub: boolean) => void send({ number, mobilityHub }, () => ({ kind: 'changed', number }));
  return { isOffered: change !== null, isOn, outcome, toggle: () => setIsOn((held) => !held), mark, move, remove, switchHub };
}

function markedAs(entrance: MarkedEntrance | null): MarkingOutcome | null {
  return entrance && { kind: 'marked', number: entrance.number };
}
