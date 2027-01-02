import { useCallback, useEffect, useReducer, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import type { Findings } from '../publicPages/answeredFindings';
import { PageRefusal } from './DrawnPage';
import type { StudyEdit } from './editsPerPause';
import { EntranceChangesProvider, type EntranceChange, type MarkedEntrance } from './entranceChanges';
import { holdingEdits, type HeldEdits } from './heldEdits';
import { readingAfterEachWrite, type Reading } from './readsAfterAWrite';
import { StudyEditingProvider } from './studyEditing';
import { usePageFindings, type PageAsked, type PageFindings } from './usePageFindings';
import { ZoneChangesProvider, type ZoneChange } from './zoneChanges';

export interface EditedStudy {
  findings: Findings;
  form: FormOptions;
  lines: (string | null)[];
  writes: number;
  readAgain: PageFindings['readAgain'];
}

type DrawStudy = (study: EditedStudy) => ReactNode;

export function EditedPage({ asked, children }: { asked: PageAsked; children: DrawStudy }) {
  const heldEdits = useRef<HeldEdits | null>(null);
  const readStarted = useCallback(() => heldEdits.current?.readStarted() ?? (() => {}), []);
  const { loaded, refusal, discoveryLine, readAgain } = usePageFindings(asked, readStarted);

  if (refusal !== null) return <PageRefusal>{refusal}</PageRefusal>;
  return loaded === null ? null : (
    <Edited
      asked={asked}
      loaded={loaded}
      discoveryLine={discoveryLine}
      readAgain={readAgain}
      onHolding={(held) => (heldEdits.current = held)}
    >
      {children}
    </Edited>
  );
}

const READING_LINES = {
  workingOut: 'study.edits.workingOut',
  refused: 'study.edits.notReadAgain',
} as const satisfies Partial<Record<Reading, string>>;

async function editsSent({ session, submissionId, ticket }: PageAsked, edits: StudyEdit[]): Promise<void> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.changeStudy(submissionId, session.emailAddress, edits, current),
  );
  ticket.current = answer.ticket;
}

async function entranceSent({ session, submissionId, ticket }: PageAsked, change: EntranceChange): Promise<MarkedEntrance | null> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.changeEntrance(submissionId, session.emailAddress, change, current),
  );
  ticket.current = answer.ticket;
  return answer.entrance;
}

async function zoneSent({ session, submissionId, ticket }: PageAsked, change: ZoneChange): Promise<string | null> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.changeZone(submissionId, session.emailAddress, change, current),
  );
  ticket.current = answer.ticket;
  return answer.zone;
}

function Edited({
  asked,
  loaded: { drawn, form },
  discoveryLine,
  readAgain,
  onHolding,
  children,
}: {
  asked: PageAsked;
  loaded: NonNullable<PageFindings['loaded']>;
  discoveryLine: PageFindings['discoveryLine'];
  readAgain: PageFindings['readAgain'];
  onHolding: (held: HeldEdits) => void;
  children: DrawStudy;
}) {
  const { t } = useTranslation();
  const [reading, setReading] = useState<Reading>('settled');
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const [writes, countAWrite] = useReducer((times: number) => times + 1, 0);
  const [reads] = useState(() => readingAfterEachWrite(readAgain, setReading));
  const written = () => {
    reads.written();
    countAWrite();
  };
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds: form.editPauseMilliseconds,
      send: (edits) => editsSent(asked, edits),
      onWritten: written,
      onChanged: drawAgain,
    }),
  );
  const changeEntrance = async (change: EntranceChange) => {
    const entrance = await entranceSent(asked, change);
    written();
    return entrance;
  };
  const changeZone = async (change: ZoneChange) => {
    const zone = await zoneSent(asked, change);
    written();
    return zone;
  };

  const announce = useRef(onHolding);
  useEffect(() => {
    reads.start();
    announce.current(held);
    return () => {
      reads.stop();
      held.sendNow();
    };
  }, [held, reads]);

  return (
    <StudyEditingProvider value={{ edit: held.edit, dropUnsent: held.dropUnsent, unsaved: held.unsaved, refusal: held.refusal }}>
      <EntranceChangesProvider value={changeEntrance}>
        <ZoneChangesProvider value={changeZone}>
          {children({
            findings: drawn.findings,
            form,
            lines: [discoveryLine && t(discoveryLine), reading === 'settled' ? null : t(READING_LINES[reading])],
            writes,
            readAgain,
          })}
        </ZoneChangesProvider>
      </EntranceChangesProvider>
    </StudyEditingProvider>
  );
}
