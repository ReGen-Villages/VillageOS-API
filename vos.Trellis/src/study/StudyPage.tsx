import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { wordsInLanguage } from '@tendril-ui/tendril';
import { askedUnderTicket, type HeldTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { studyStepsApi, type StudyStepAnswer } from '../api/studyStepsApi';
import { useStandalonePageDocument } from '../hooks/useStandalonePageDocument';
import { ActionButton } from './ActionButton';
import { DataPage } from './DataPage';
import { LayoutPage } from './LayoutPage';
import { LocationPage } from './LocationPage';
import type { ConfirmedSite, LocationSite } from './locationSite';
import { SignIn, type StudySession } from './SignIn';
import { chooseEdition, EDITION_ROLE, EDITIONS, editionChosen, type Edition } from './studySteps';
import { VillagePage } from './VillagePage';

const PAGES: Partial<Record<string, typeof DataPage>> = {
  [LAND_INTAKE_ROLE.SubmitterProVillagePage]: VillagePage,
  [LAND_INTAKE_ROLE.SubmitterProLayoutPage]: LayoutPage,
};

export function StudyPage() {
  useStandalonePageDocument('study.title');
  const [session, setSession] = useState<StudySession | null>(null);
  const [lapsed, setLapsed] = useState(false);
  const waitingForSignIn = useRef<(() => void)[]>([]);
  const held = useRef('');
  const [ticket] = useState<HeldTicket>(() => ({
    get current() {
      return held.current;
    },
    set current(renewed: string) {
      held.current = renewed;
    },
    lapsed: () =>
      new Promise<void>((resume) => {
        waitingForSignIn.current.push(resume);
        setLapsed(true);
      }),
  }));

  function signedIn(signed: StudySession) {
    held.current = signed.ticket;
    setSession(signed);
  }

  function signedInAgain(again: StudySession) {
    held.current = again.ticket;
    setLapsed(false);
    waitingForSignIn.current.splice(0).forEach((resume) => resume());
  }

  return (
    <div className="min-h-screen bg-zinc-50 text-zinc-900 dark:bg-zinc-950 dark:text-zinc-100">
      {session === null ? (
        <SignIn onSignedIn={signedIn} />
      ) : (
        <>
          {lapsed && <SignIn onSignedIn={signedInAgain} lapsed={session} />}
          <StudyFrame session={session} ticket={ticket} hidden={lapsed} />
        </>
      )}
    </div>
  );
}

function StudyFrame({ session, ticket, hidden }: { session: StudySession; ticket: HeldTicket; hidden: boolean }) {
  const { t, i18n } = useTranslation();
  const [edition, setEdition] = useState<Edition>(() => editionChosen(localStorage));
  const [steps, setSteps] = useState<StudyStepAnswer[] | null>(null);
  const [stepsRefusal, setStepsRefusal] = useState<string | null>(null);
  const [opened, setOpened] = useState(0);
  const [site, setSite] = useState<LocationSite | null>(null);
  const [confirmedSites, setConfirmedSites] = useState<readonly ConfirmedSite[]>([]);
  const [shownSite, setShownSite] = useState(0);
  const sitesStudiedId = useId();
  const confirmedSubmission = confirmedSites[shownSite]?.submissionId ?? null;
  const severalStudied = confirmedSites.length > 1;
  const [locationNeeded, setLocationNeeded] = useState(false);
  const form = useRef<Promise<FormOptions> | null>(null);
  const readForm = useCallback(() => {
    form.current ??= intakeApi.formOptions(ticket.current).catch((error: unknown) => {
      form.current = null;
      throw error;
    });
    return form.current;
  }, [ticket]);

  useEffect(() => {
    let live = true;
    askedUnderTicket(ticket, (current) =>
      studyStepsApi.readWithTicket(EDITION_ROLE[edition], session.emailAddress, confirmedSubmission, current),
    ).then(
      (read) => {
        ticket.current = read.ticket;
        if (!live) return;
        setSteps(read.answer.steps);
        setStepsRefusal(null);
      },
      (error: unknown) => live && setStepsRefusal(error instanceof Error ? error.message : String(error)),
    );
    return () => {
      live = false;
    };
  }, [edition, confirmedSubmission, session, ticket]);

  const chain = steps ?? [];
  const canShow = (index: number) => chain[index]?.opens === true && chain[index].pageRole !== null;
  const current = canShow(opened) ? opened : 0;
  const shown = chain[current]?.pageRole;
  const Page = PAGES[shown ?? ''] ?? DataPage;
  const next = current + 1 < chain.length ? current + 1 : undefined;

  function siteChanged(changed: LocationSite) {
    setSite(changed);
    setConfirmedSites([]);
  }

  function confirmed(sites: readonly ConfirmedSite[]) {
    setConfirmedSites(sites);
    setShownSite(0);
  }

  function choose(chosen: Edition) {
    chooseEdition(localStorage, chosen);
    setEdition(chosen);
    setOpened(0);
  }

  function open(index: number) {
    setLocationNeeded(confirmedSubmission === null && !chain[index].opens);
    if (canShow(index)) setOpened(index);
  }

  return (
    <div hidden={hidden} className="flex h-full min-h-screen flex-col">
      <header className="flex items-center justify-between gap-4 border-b border-zinc-200 px-6 py-3 dark:border-zinc-800">
        <span className="font-semibold">{session.projectName}</span>
        <span className="truncate text-sm text-zinc-500 dark:text-zinc-400">
          {severalStudied ? confirmedSites[shownSite].name : (site?.address ?? t('study.noAddress'))}
        </span>
        <span />
      </header>

      <main className="flex flex-1 flex-col">
        {locationNeeded && (
          <p role="status" className="px-6 py-2 text-sm text-red-700 dark:text-red-400">
            {t('study.locationNeeded')}
          </p>
        )}
        {shown && shown !== LAND_INTAKE_ROLE.SubmitterLocationPage && confirmedSubmission !== null ? (
          <>
            {severalStudied && (
              <div className="flex flex-wrap items-center gap-2 px-6 pt-3 text-sm">
                <span id={sitesStudiedId} className="text-zinc-600 dark:text-zinc-300">
                  {t('study.sitesStudied')}
                </span>
                <ul aria-labelledby={sitesStudiedId} className="flex flex-wrap gap-2">
                  {confirmedSites.map((studied, index) => (
                    <li key={studied.submissionId}>
                      <ActionButton pressed={index === shownSite} onClick={() => setShownSite(index)}>
                        {studied.name}
                      </ActionButton>
                    </li>
                  ))}
                </ul>
              </div>
            )}
            <Page
              key={`${shown} ${confirmedSubmission}`}
              session={session}
              submissionId={confirmedSubmission}
              page={shown}
              ticket={ticket}
              readForm={readForm}
            />
          </>
        ) : (
          <LocationPage
            session={session}
            ticket={ticket}
            readForm={readForm}
            submissionId={confirmedSubmission}
            site={site}
            onSiteChange={siteChanged}
            onConfirmed={confirmed}
          />
        )}
      </main>

      <footer className="flex flex-wrap items-center justify-between gap-4 border-t border-zinc-200 px-6 py-3 dark:border-zinc-800">
        {stepsRefusal !== null && (
          <p role="alert" className="text-sm text-red-700 dark:text-red-400">
            {stepsRefusal}
          </p>
        )}
        {steps !== null && (
          <nav aria-label={t('study.stepsLabel')}>
            <ol className="flex flex-wrap items-center gap-2">
              {steps.map((step, index) => (
                <li key={index}>
                  <button
                    type="button"
                    onClick={() => open(index)}
                    aria-current={index === current ? 'step' : undefined}
                    title={step.pageRole === null ? t('study.comingSoon') : undefined}
                    className={`rounded-md px-3 py-1 text-sm ${index === current ? 'bg-zinc-800 text-white' : 'text-zinc-500 dark:text-zinc-400'}`}
                  >
                    {wordsInLanguage(step.wording, i18n.language)}
                  </button>
                </li>
              ))}
            </ol>
          </nav>
        )}
        <button
          type="button"
          disabled={next === undefined || !canShow(next)}
          onClick={() => next !== undefined && open(next)}
          title={t('study.completeThisStep')}
          className="rounded-md bg-zinc-800 px-4 py-1 text-sm text-white disabled:opacity-40"
        >
          {t('study.next')}
        </button>
        <div className="flex items-center gap-2 text-sm">
          <span>{t('study.version')}</span>
          {EDITIONS.map((choice) => (
            <button
              key={choice}
              type="button"
              aria-pressed={choice === edition}
              onClick={() => choose(choice)}
              className={`rounded-md border px-2 py-0.5 ${choice === edition ? 'border-zinc-800 font-semibold' : 'border-zinc-300'}`}
            >
              {t(`study.editions.${choice}`)}
            </button>
          ))}
        </div>
      </footer>
    </div>
  );
}
