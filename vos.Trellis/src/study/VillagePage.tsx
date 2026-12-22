import { useCallback, useEffect, useReducer, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { DrawnPage, PageRefusal } from './DrawnPage';
import { holdingEdits, type HeldEdits } from './heldEdits';
import { readingAfterEachWrite, type Reading } from './readsAfterAWrite';
import { StudyEditingProvider } from './studyEditing';
import { usePageFindings, type PageAsked, type PageFindings } from './usePageFindings';

export function VillagePage(asked: PageAsked) {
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
    />
  );
}

const READING_LINES = {
  workingOut: 'study.village.workingOut',
  refused: 'study.village.notReadAgain',
} as const satisfies Partial<Record<Reading, string>>;

function Edited({
  asked: { session, submissionId, ticket },
  loaded: { drawn, form },
  discoveryLine,
  readAgain,
  onHolding,
}: {
  asked: PageAsked;
  loaded: NonNullable<PageFindings['loaded']>;
  discoveryLine: PageFindings['discoveryLine'];
  readAgain: PageFindings['readAgain'];
  onHolding: (held: HeldEdits) => void;
}) {
  const { t } = useTranslation();
  const isWide = useIsWide(DESKTOP_WIDTH);
  const [reading, setReading] = useState<Reading>('settled');
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const isOpen = useRef(false);
  const [reads] = useState(() => readingAfterEachWrite(readAgain, setReading));
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds: form.editPauseMilliseconds,
      send: async (edits) => {
        const answer = await askedUnderTicket(ticket, (current) =>
          intakeApi.changeStudy(submissionId, session.emailAddress, edits, current),
        );
        ticket.current = answer.ticket;
      },
      onWritten: () => {
        if (isOpen.current) reads.written();
      },
      onChanged: drawAgain,
    }),
  );

  const announce = useRef(onHolding);
  useEffect(() => {
    isOpen.current = true;
    announce.current(held);
    return () => {
      isOpen.current = false;
      reads.stop();
      held.sendNow();
    };
  }, [held, reads]);

  return (
    <StudyEditingProvider value={{ edit: held.edit, unsaved: held.unsaved, refusal: held.refusal }}>
      <DrawnPage
        findings={drawn.findings}
        form={form}
        lines={[discoveryLine && t(discoveryLine), reading === 'settled' ? null : t(READING_LINES[reading])]}
      >
        {(specification, context) => (
          <DashboardSections sections={specification.sections} context={context} isWide={isWide} whenEmpty={null} />
        )}
      </DrawnPage>
    </StudyEditingProvider>
  );
}
