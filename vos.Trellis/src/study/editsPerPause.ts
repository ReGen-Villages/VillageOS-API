/** One input of a study given a value, or its stated value withdrawn, or the Thing chosen along it. */
export interface StudyEdit {
  thingId: string;
  inputId: string;
  value?: unknown;
  chosenId?: string;
  withdraw?: true;
}

export type EditedInput = Pick<StudyEdit, 'thingId' | 'inputId'>;

export const inputOf = ({ thingId, inputId }: EditedInput) => `${thingId} ${inputId}`;

/** What an edit does to a limit that several inputs share, such as the land that is left. */
export type SharedRoom = 'taken' | 'given';

export interface PendingEdits {
  add: (edit: StudyEdit, room?: SharedRoom) => void;
  /** Answers whether an edit of the input was still waiting. */
  drop: (input: EditedInput) => boolean;
  sendNow: () => void;
}

export function sendingOncePerPause(
  pauseMilliseconds: number,
  send: (edits: StudyEdit[]) => Promise<void>,
  onRefused: (edits: StudyEdit[], reason: unknown) => void,
): PendingEdits {
  const waiting = new Map<string, { edit: StudyEdit; room?: SharedRoom }>();
  let timer: ReturnType<typeof setTimeout> | undefined;
  let answering = false;
  let pauseOver = false;

  // The intake judges a request on the room there was before it, so an edit that takes room waits for the answer to those before it.
  function nextRequest(): StudyEdit[] {
    const edits: StudyEdit[] = [];
    let changesRoom = false;
    for (const [input, { edit, room }] of waiting) {
      if (room === 'taken' && changesRoom) break;
      changesRoom ||= room !== undefined;
      edits.push(edit);
      waiting.delete(input);
    }
    return edits;
  }

  function sendWaiting() {
    if (answering || waiting.size === 0) return;
    const edits = nextRequest();
    pauseOver = waiting.size > 0;
    answering = true;
    send(edits)
      .catch((reason: unknown) => onRefused(edits, reason))
      .finally(() => {
        answering = false;
        if (pauseOver) sendWaiting();
      });
  }

  function endPause() {
    clearTimeout(timer);
    pauseOver = true;
    sendWaiting();
  }

  return {
    add(edit, room) {
      waiting.delete(inputOf(edit));
      waiting.set(inputOf(edit), { edit, room });
      pauseOver = false;
      clearTimeout(timer);
      timer = setTimeout(endPause, pauseMilliseconds);
    },
    drop: (input) => waiting.delete(inputOf(input)),
    sendNow: endPause,
  };
}
