import { refusedChangesIn } from '../api/refusals';
import { inputOf, sendingOncePerPause, type SharedRoom, type StudyEdit } from './editsPerPause';
import type { StudyEditing } from './studyEditing';

export interface HeldEdits extends StudyEditing {
  sendNow: () => void;
  /** Call as a read of the study starts, and call what it answers once that read is answered. */
  readStarted: () => () => void;
}

interface HeldEdit {
  edit: StudyEdit;
  room?: SharedRoom;
  isWritten: boolean;
}

export function holdingEdits({
  pauseMilliseconds,
  send,
  onWritten,
  onChanged,
}: {
  pauseMilliseconds: number;
  send: (edits: StudyEdit[]) => Promise<void>;
  onWritten: () => void;
  onChanged: () => void;
}): HeldEdits {
  const held = new Map<string, HeldEdit>();
  const refusals = new Map<string, string>();
  const pending = sendingOncePerPause(pauseMilliseconds, sendAndMark, takeRefusal);

  const stillHeld = (edits: readonly StudyEdit[]) =>
    edits.flatMap((edit) => {
      const holding = held.get(inputOf(edit));
      return holding?.edit === edit ? [holding] : [];
    });

  async function sendAndMark(edits: StudyEdit[]) {
    await send(edits);
    for (const holding of stillHeld(edits)) holding.isWritten = true;
    onWritten();
  }

  // The intake saves nothing of a request in which it refuses one change, so the changes it did not refuse are sent again.
  function takeRefusal(edits: StudyEdit[], reason: unknown) {
    const messages = new Map(refusedChangesIn(reason).map((change) => [edits[change.index], change.message]));
    const message = reason instanceof Error ? reason.message : String(reason);
    for (const { edit, room } of stillHeld(edits)) {
      if (messages.size > 0 && !messages.has(edit)) {
        pending.add(edit, room);
        continue;
      }
      held.delete(inputOf(edit));
      refusals.set(inputOf(edit), messages.get(edit) ?? message);
    }
    onChanged();
  }

  return {
    edit(edit, room) {
      held.set(inputOf(edit), { edit, room, isWritten: false });
      refusals.delete(inputOf(edit));
      pending.add(edit, room);
      onChanged();
    },
    dropUnsent(thingId, inputId) {
      if (!pending.drop({ thingId, inputId })) return;
      held.delete(inputOf({ thingId, inputId }));
      onChanged();
    },
    unsaved: (thingId, inputId) => held.get(inputOf({ thingId, inputId }))?.edit,
    refusal: (thingId, inputId) => refusals.get(inputOf({ thingId, inputId })),
    sendNow: pending.sendNow,
    readStarted() {
      const written = [...held].filter(([, holding]) => holding.isWritten);
      return () => {
        const carried = written.filter(([input, holding]) => held.get(input) === holding);
        carried.forEach(([input]) => held.delete(input));
        if (carried.length > 0) onChanged();
      };
    },
  };
}
