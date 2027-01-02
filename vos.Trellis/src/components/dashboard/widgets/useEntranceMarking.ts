import { useCallback, useState } from 'react';
import { useEntranceChanges, type EntranceChange, type MarkedEntrance } from '../../../study/entranceChanges';
import type { BoundaryPoint } from '../../../utils/borderGeometry';
import { useSentOneAtATime, type SendingOutcome } from './useSentOneAtATime';

type EntranceOutcome = { kind: 'marked' | 'removed' | 'changed'; number: number };

export type MarkingOutcome = EntranceOutcome | SendingOutcome;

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
  const { outcome, send } = useSentOneAtATime<EntranceChange, MarkedEntrance | null, EntranceOutcome>(change);
  const [isOn, setIsOn] = useState(false);

  const mark = useCallback((at: BoundaryPoint) => void send({ ...at }, markedAs), [send]);
  const move = useCallback((number: number, to: BoundaryPoint) => void send({ number, ...to }, markedAs), [send]);
  const remove = useCallback((number: number) => send({ number, remove: true }, () => ({ kind: 'removed', number })), [send]);
  const switchHub = (number: number, mobilityHub: boolean) => void send({ number, mobilityHub }, () => ({ kind: 'changed', number }));
  return { isOffered: change !== null, isOn, outcome, toggle: () => setIsOn((held) => !held), mark, move, remove, switchHub };
}

function markedAs(entrance: MarkedEntrance | null): EntranceOutcome | null {
  return entrance && { kind: 'marked', number: entrance.number };
}
