/** `workingOut` while the last read brought something new, `refused` while the last read failed. */
export type Reading = 'workingOut' | 'settled' | 'refused';

const READ_AGAIN_AFTER_MILLISECONDS = [2000, 4000, 8000];

/** `read` answers whether it brought anything new. */
export function readingAfterEachWrite(
  read: () => Promise<boolean>,
  onReading: (reading: Reading) => void,
): { start: () => void; written: () => void; stop: () => void } {
  let timers: ReturnType<typeof setTimeout>[] = [];
  let latestWrite = 0;
  let isStarted = false;

  function ask(write: number, isLast: boolean) {
    const say = (reading: Reading) => write === latestWrite && onReading(reading);
    read().then(
      (isNew) => say(isNew && !isLast ? 'workingOut' : 'settled'),
      () => say('refused'),
    );
  }

  function dropEarlierReads() {
    timers.forEach(clearTimeout);
    timers = [];
    latestWrite += 1;
  }

  return {
    start() {
      isStarted = true;
    },
    written() {
      if (!isStarted) return;
      dropEarlierReads();
      const write = latestWrite;
      onReading('workingOut');
      ask(write, false);
      timers = READ_AGAIN_AFTER_MILLISECONDS.map((wait, at, waits) =>
        setTimeout(() => ask(write, at === waits.length - 1), wait),
      );
    },
    stop() {
      isStarted = false;
      dropEarlierReads();
    },
  };
}
