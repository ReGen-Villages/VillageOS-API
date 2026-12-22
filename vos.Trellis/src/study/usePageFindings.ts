import { useCallback, useEffect, useRef, useState } from 'react';
import type { HeldTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import { afterReadingAgain, type DrawnFindings } from './drawnFindings';
import { readPageFindings } from './pageFindings';
import type { StudySession } from './SignIn';
import { useReadAgain } from './useReadAgain';

/** `page` is the role of the page the open step shows. */
export interface PageAsked {
  session: StudySession;
  submissionId: string;
  page: string;
  ticket: HeldTicket;
}

export type DiscoveryLine = 'study.data.discoveryRunning' | 'study.data.discoveryStopped';

export interface PageFindings {
  loaded: { drawn: DrawnFindings; form: FormOptions } | null;
  refusal: string | null;
  discoveryLine: DiscoveryLine | null;
  /** Answers whether the read brought anything new. */
  readAgain: () => Promise<boolean>;
}

const nothingToMark = () => () => {};

/** `readStarted` is called as a read begins, and what it answers is called once that read is drawn. */
export function usePageFindings(
  { session, submissionId, page, ticket }: PageAsked,
  readStarted: () => () => void = nothingToMark,
): PageFindings {
  const [loaded, setLoaded] = useState<PageFindings['loaded']>(null);
  const [refusal, setRefusal] = useState<string | null>(null);
  // Strict mode runs an effect twice; the second run waits on the first read, so the page is read once.
  const reading = useRef<{ submissionId: string; answer: Promise<NonNullable<PageFindings['loaded']>> } | null>(null);
  const drawnNow = useRef<DrawnFindings | null>(null);

  useEffect(() => {
    let live = true;
    if (reading.current?.submissionId !== submissionId) {
      reading.current = {
        submissionId,
        answer: Promise.all([intakeApi.formOptions(), readPageFindings(page, session, submissionId, ticket)]).then(
          ([form, drawn]) => ({ form, drawn }),
        ),
      };
    }
    reading.current.answer.then(
      (answer) => {
        if (!live) return;
        drawnNow.current = answer.drawn;
        setLoaded(answer);
      },
      (error: unknown) => live && setRefusal(error instanceof Error ? error.message : String(error)),
    );
    return () => {
      live = false;
    };
  }, [session, submissionId, page, ticket]);

  const lastStarted = useRef(0);
  const lastDrawn = useRef(0);
  const readAgain = useCallback(async () => {
    const started = ++lastStarted.current;
    const drawnUpToHere = readStarted();
    const read = await readPageFindings(page, session, submissionId, ticket, drawnNow.current?.names);
    // A read that began earlier can be answered later, and then holds older figures.
    if (started < lastDrawn.current || drawnNow.current === null) return false;
    lastDrawn.current = started;

    const drawn = afterReadingAgain(drawnNow.current, read);
    const isNew = drawn !== drawnNow.current;
    drawnNow.current = drawn;
    if (isNew) setLoaded((current) => current && { ...current, drawn });
    drawnUpToHere();
    return isNew;
  }, [page, session, submissionId, ticket, readStarted]);

  const [readingAgainRefused, setReadingAgainRefused] = useState(false);
  const discoveryStopped = loaded?.drawn.awaitsDiscovery === true && loaded.drawn.discoveryStopped;
  const readsAgain = loaded?.drawn.awaitsDiscovery === true && !discoveryStopped && !readingAgainRefused;
  useReadAgain(readsAgain, readAgain, () => {}, () => setReadingAgainRefused(true));

  return {
    loaded,
    refusal,
    discoveryLine: discoveryStopped ? 'study.data.discoveryStopped' : readsAgain ? 'study.data.discoveryRunning' : null,
    readAgain,
  };
}
