/** `workingOut` from a write until its read is answered, `refused` while the last read failed. */
export type Reading = 'workingOut' | 'settled' | 'refused';

const READ_AGAIN_AFTER_A_FAILED_READ_MILLISECONDS = [2000, 4000, 8000];

/** One read is enough, because the model works its figures out again before it answers the write. */
export function readingAfterEachWrite(
  read: () => Promise<void>,
  onReading: (reading: Reading) => void,
): { start: () => void; written: () => void; stop: () => void } {
  let timer: ReturnType<typeof setTimeout> | undefined;
  let latestWrite = 0;
  let isStarted = false;

  function ask(write: number, [wait, ...laterWaits]: number[]) {
    read().then(
      () => {
        if (write === latestWrite) onReading('settled');
      },
      () => {
        if (write !== latestWrite) return;
        onReading('refused');
        if (wait !== undefined) timer = setTimeout(() => ask(write, laterWaits), wait);
      },
    );
  }

  function dropEarlierReads() {
    clearTimeout(timer);
    latestWrite += 1;
  }

  return {
    start() {
      isStarted = true;
    },
    written() {
      if (!isStarted) return;
      dropEarlierReads();
      onReading('workingOut');
      ask(latestWrite, READ_AGAIN_AFTER_A_FAILED_READ_MILLISECONDS);
    },
    stop() {
      isStarted = false;
      dropEarlierReads();
    },
  };
}
