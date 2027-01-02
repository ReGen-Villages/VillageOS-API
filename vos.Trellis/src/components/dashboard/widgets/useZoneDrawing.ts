import { useCallback, useState } from 'react';
import { addCorner, finishDrawing, startDrawing, undoCorner, type BorderDrawing, type DrawingStep } from '../../../study/borderDrawing';
import { useZoneChanges, type ZoneChange } from '../../../study/zoneChanges';
import type { BoundaryPoint } from '../../../utils/borderGeometry';
import { useSentOneAtATime, type SendingOutcome } from './useSentOneAtATime';

type ZoneMade = { kind: 'drawn' } | { kind: 'changed' | 'removed'; name: string };

export interface ZoneDrawing {
  /** False on a page that takes no edits. */
  isOffered: boolean;
  /** Null while no zone is being drawn. */
  corners: readonly BoundaryPoint[] | null;
  problem: Exclude<DrawingStep['kind'], 'accepted'> | null;
  outcome: ZoneMade | SendingOutcome | null;
  start: () => void;
  cancel: () => void;
  place: (corner: BoundaryPoint) => void;
  undo: () => void;
  /** Answers whether the zone was stored. */
  finish: () => Promise<boolean>;
  change: (name: string, asked: ZoneChange) => void;
  /** Answers whether the zone was removed. */
  remove: (name: string, id: string) => Promise<boolean>;
}

interface Attempt {
  drawing: BorderDrawing;
  problem: ZoneDrawing['problem'];
}

export function useZoneDrawing(): ZoneDrawing {
  const changeZone = useZoneChanges();
  const { outcome, send } = useSentOneAtATime<ZoneChange, string | null, ZoneMade>(changeZone);
  const [attempt, setAttempt] = useState<Attempt | null>(null);

  const place = useCallback((corner: BoundaryPoint) => setAttempt((held) => held && after(held, addCorner(held.drawing, corner))), []);
  const finish = async () => {
    if (attempt === null) return false;
    const step = finishDrawing(attempt.drawing);
    if (step.kind !== 'accepted') {
      setAttempt(after(attempt, step));
      return false;
    }
    const isStored = await send({ corners: attempt.drawing.corners }, () => ({ kind: 'drawn' }));
    if (isStored) setAttempt(null);
    return isStored;
  };

  return {
    isOffered: changeZone !== null,
    corners: attempt?.drawing.corners ?? null,
    problem: attempt?.problem ?? null,
    outcome,
    start: () => setAttempt({ drawing: startDrawing(), problem: null }),
    cancel: () => setAttempt(null),
    place,
    undo: () => setAttempt((held) => held && { drawing: undoCorner(held.drawing), problem: null }),
    finish,
    change: (name, asked) => void send(asked, () => ({ kind: 'changed', name })),
    remove: (name, id) => send({ id, remove: true }, () => ({ kind: 'removed', name })),
  };
}

function after(held: Attempt, step: DrawingStep): Attempt {
  return step.kind === 'accepted' ? { drawing: step.drawing, problem: null } : { drawing: held.drawing, problem: step.kind };
}
