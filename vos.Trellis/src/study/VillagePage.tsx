import { useCallback, useEffect, useReducer, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { PROPERTY_NAME_WORDING, wordingIn, wordsInLanguage } from '@tendril-ui/tendril';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { AssumptionsRegister, type StudySources } from './AssumptionsRegister';
import { DrawnPage, PageRefusal } from './DrawnPage';
import type { StudyEdit } from './editsPerPause';
import { holdingEdits, type HeldEdits } from './heldEdits';
import { LogTab, type ReadChanges } from './LogTab';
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

const LOG_TAB = 'log';

async function editsSent({ session, submissionId, ticket }: PageAsked, edits: StudyEdit[]): Promise<void> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.changeStudy(submissionId, session.emailAddress, edits, current),
  );
  ticket.current = answer.ticket;
}

async function historyRead({ session, submissionId, ticket }: PageAsked): Promise<ReadChanges> {
  const answer = await askedUnderTicket(ticket, (current) => intakeApi.studyHistory(submissionId, session.emailAddress, current));
  ticket.current = answer.ticket;
  return answer;
}

async function sourcesRead({ session, submissionId, ticket }: PageAsked, language: string): Promise<StudySources> {
  const answer = await askedUnderTicket(ticket, (current) =>
    intakeApi.studySources(submissionId, session.emailAddress, language, current),
  );
  ticket.current = answer.ticket;
  return answer;
}

function Edited({
  asked,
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
  const [reads] = useState(() => readingAfterEachWrite(readAgain, setReading));
  const [held] = useState(() =>
    holdingEdits({
      pauseMilliseconds: form.editPauseMilliseconds,
      send: (edits) => editsSent(asked, edits),
      onWritten: () => {
        reads.written();
        countAWrite();
      },
      onChanged: drawAgain,
    }),
  );

  const { byId } = drawn.findings.index;
  const nameOf = useCallback(
    (id: string, name: string) =>
      wordsInLanguage(wordingIn(byId.get(id)?.Properties?.[PROPERTY_NAME_WORDING]) ?? undefined, i18n.language) ?? name,
    [byId, i18n.language],
  );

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
      <DrawnPage
        findings={drawn.findings}
        form={form}
        lines={[discoveryLine && t(discoveryLine), reading === 'settled' ? null : t(READING_LINES[reading])]}
        assumptions={<AssumptionsRegister read={(language) => sourcesRead(asked, language)} />}
      >
        {(specification, context) => {
          const inTheDrawer = specification.sections.filter((section) => section.drawer);
          const tabs = [
            ...inTheDrawer.map(({ title = '' }, place) => ({ key: String(place), label: title })),
            { key: LOG_TAB, label: t('study.log.tab') },
          ];
          return (
            <div className={isWide ? 'flex items-start gap-4' : 'flex flex-col gap-4'}>
              <div className="min-w-0 flex-1">
                <DashboardSections
                  sections={specification.sections.filter((section) => !section.drawer)}
                  context={context}
                  isWide={isWide}
                  whenEmpty={null}
                />
              </div>
              <TabbedDrawer tabs={tabs} startsOpen={false}>
                {(tab) =>
                  tab === LOG_TAB ? (
                    <LogTab read={() => historyRead(asked)} writes={writes} nameOf={nameOf} />
                  ) : (
                    <DashboardSections
                      sections={[{ ...inTheDrawer[Number(tab)], title: undefined }]}
                      context={context}
                      isWide={false}
                      whenEmpty={null}
                    />
                  )}
              </TabbedDrawer>
            </div>
          );
        }}
      </DrawnPage>
    </StudyEditingProvider>
  );
}
