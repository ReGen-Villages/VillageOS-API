import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { askedUnderTicket } from '../api/heldTicket';
import { intakeApi } from '../api/intakeApi';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { DrawnPage } from './DrawnPage';
import { EditedPage, type EditedStudy } from './EditedPage';
import { placesAreDue } from './placesAreDue';
import { StudyAssumptions } from './StudyAssumptions';
import type { PageAsked } from './usePageFindings';
import { usePlacesAskedFor } from './usePlacesAskedFor';
import { useReadAgain } from './useReadAgain';

const QUICK_READS = 20;
const QUICK_READ_MILLISECONDS = 3_000;

export function LayoutPage(asked: PageAsked) {
  return <EditedPage asked={asked}>{(study) => <Layout asked={asked} {...study} />}</EditedPage>;
}

async function askForPlaces({ session, submissionId, ticket }: PageAsked): Promise<void> {
  ticket.current = await askedUnderTicket(ticket, (current) =>
    intakeApi.askForPlaces(submissionId, session.emailAddress, current),
  );
}

function Layout({ asked, findings, form, lines, writes, readAgain }: EditedStudy & { asked: PageAsked }) {
  const { t } = useTranslation();
  const isWide = useIsWide(DESKTOP_WIDTH);
  const asking = usePlacesAskedFor(async () => {
    await askForPlaces(asked);
    await readAgain();
  }, writes);

  const [waited, setWaited] = useState({ after: writes, reads: 0, refused: false });
  const { reads, refused } = waited.after === writes ? waited : { reads: 0, refused: false };
  const isDue = useMemo(() => placesAreDue(findings.index), [findings.index]);
  const isRefused = asking === 'refused' || refused;
  useReadAgain(
    asking === 'answered' && isDue && !refused,
    readAgain,
    () => setWaited((held) => ({ after: writes, reads: held.after === writes ? held.reads + 1 : 1, refused: false })),
    () => setWaited({ after: writes, reads, refused: true }),
    reads < QUICK_READS ? QUICK_READ_MILLISECONDS : undefined,
  );
  const isWorkingOut = asking === 'asking' || isDue;

  return (
    <DrawnPage
      findings={findings}
      form={form}
      lines={[...lines, isRefused ? t('study.layout.notWorkedOut') : isWorkingOut ? t('study.layout.workingOut') : null]}
      assumptions={<StudyAssumptions asked={asked} />}
    >
      {(specification, context) => (
        <DashboardSections sections={specification.sections} context={context} isWide={isWide} whenEmpty={null} />
      )}
    </DrawnPage>
  );
}
