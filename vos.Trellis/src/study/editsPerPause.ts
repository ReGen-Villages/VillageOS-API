/** One input of a study given a value, or its stated value withdrawn, or the Thing chosen along it. */
export interface StudyEdit {
  thingId: string;
  inputId: string;
  value?: unknown;
  chosenId?: string;
  withdraw?: true;
}

export interface PendingEdits {
  add: (edit: StudyEdit) => void;
  sendNow: () => void;
}

export function sendingOncePerPause(
  pauseMilliseconds: number,
  send: (edits: StudyEdit[]) => Promise<void>,
  onRefused: (edits: StudyEdit[], reason: unknown) => void,
): PendingEdits {
  const waiting = new Map<string, StudyEdit>();
  let timer: ReturnType<typeof setTimeout> | undefined;
  let answering = false;
  let pauseOver = false;

  function sendWaiting() {
    if (answering || waiting.size === 0) return;
    const edits = [...waiting.values()];
    waiting.clear();
    pauseOver = false;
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
    add(edit) {
      const input = `${edit.thingId} ${edit.inputId}`;
      waiting.delete(input);
      waiting.set(input, edit);
      pauseOver = false;
      clearTimeout(timer);
      timer = setTimeout(endPause, pauseMilliseconds);
    },
    sendNow: endPause,
  };
}
