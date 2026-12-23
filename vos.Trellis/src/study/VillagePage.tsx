import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { PROPERTY_NAME_WORDING, wordingIn, wordsInLanguage } from '@tendril-ui/tendril';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { AssumptionsRegister, type StudySources } from './AssumptionsRegister';
import { DrawnPage } from './DrawnPage';
import { EditedPage, type EditedStudy } from './EditedPage';
import { LogTab, type ReadChanges } from './LogTab';
import { TabbedDrawer } from './TabbedDrawer';
import type { PageAsked } from './usePageFindings';

export function VillagePage(asked: PageAsked) {
  return <EditedPage asked={asked}>{(study) => <Village asked={asked} {...study} />}</EditedPage>;
}

const LOG_TAB = 'log';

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

function Village({ asked, findings, form, lines, writes }: EditedStudy & { asked: PageAsked }) {
  const { t, i18n } = useTranslation();
  const isWide = useIsWide(DESKTOP_WIDTH);
  const { byId } = findings.index;
  const nameOf = useCallback(
    (id: string, name: string) =>
      wordsInLanguage(wordingIn(byId.get(id)?.Properties?.[PROPERTY_NAME_WORDING]) ?? undefined, i18n.language) ?? name,
    [byId, i18n.language],
  );

  return (
    <DrawnPage
      findings={findings}
      form={form}
      lines={lines}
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
  );
}
