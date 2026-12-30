import { useEffect, useRef } from 'react';

const READ_AGAIN_MILLISECONDS = 15_000;

export function useReadAgain<T>(
  waiting: boolean,
  read: () => Promise<T>,
  onRead: (answer: T) => void,
  onRefused: () => void,
  everyMilliseconds = READ_AGAIN_MILLISECONDS,
): void {
  const latest = useRef({ read, onRead, onRefused });
  useEffect(() => {
    latest.current = { read, onRead, onRefused };
  });

  useEffect(() => {
    if (!waiting) return;
    let live = true;
    let asking = false;
    const readAgain = () => {
      if (document.hidden || asking) return;
      asking = true;
      latest.current.read().then(
        (answer) => {
          asking = false;
          if (live) latest.current.onRead(answer);
        },
        () => live && latest.current.onRefused(),
      );
    };
    let timer = setInterval(readAgain, everyMilliseconds);
    const readWhenShown = () => {
      if (document.hidden) return;
      clearInterval(timer);
      readAgain();
      timer = setInterval(readAgain, everyMilliseconds);
    };
    document.addEventListener('visibilitychange', readWhenShown);
    return () => {
      live = false;
      clearInterval(timer);
      document.removeEventListener('visibilitychange', readWhenShown);
    };
  }, [waiting, everyMilliseconds]);
}
