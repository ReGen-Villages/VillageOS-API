import { useCallback, useEffect, useReducer, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { PROPERTY_NAME_WORDING, wordingIn, wordsInLanguage } from '@tendril-ui/tendril';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { DrawnPage, PageRefusal } from './DrawnPage';
import { holdingEdits, type HeldEdits } from './heldEdits';
import { LogTab } from './LogTab';
import { readingAfterEachWrite, type Reading } from './readsAfterAWrite';
import { StudyEditingProvider } from './studyEditing';
import { TabbedDrawer } from './TabbedDrawer';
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
  const { t, i18n } = useTranslation();
  const isWide = useIsWide(DESKTOP_WIDTH);
  const [reading, setReading] = useState<Reading>('settled');
  const [, drawAgain] = useReducer((times: number) => times + 1, 0);
  const [writes, countAWrite] = useReducer((times: number) => times + 1, 0);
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
        if (!isOpen.current) return;
        reads.written();
        countAWrite();
      },
      onChanged: drawAgain,
    }),
  );

  const readHistory = async () => {
    const answer = await askedUnderTicket(ticket, (current) => intakeApi.studyHistory(submissionId, session.emailAddress, current));
    ticket.current = answer.ticket;
    return answer;
  };
  const { byId } = drawn.findings.index;
  const nameOf = useCallback(
    (id: string, name: string) =>
      wordsInLanguage(wordingIn(byId.get(id)?.Properties?.[PROPERTY_NAME_WORDING]) ?? undefined, i18n.language) ?? name,
    [byId, i18n.language],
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
          <div className={isWide ? 'flex items-start gap-4' : 'flex flex-col gap-4'}>
            <div className="min-w-0 flex-1">
              <DashboardSections sections={specification.sections} context={context} isWide={isWide} whenEmpty={null} />
            </div>
            <TabbedDrawer tabs={[{ key: 'log', label: t('study.log.tab') }]} startsOpen={false}>
              {() => <LogTab read={readHistory} writes={writes} nameOf={nameOf} />}
            </TabbedDrawer>
          </div>
        )}
      </DrawnPage>
    </StudyEditingProvider>
  );
}
