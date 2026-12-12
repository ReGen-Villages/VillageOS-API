import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { studyStepsApi, type StudyStepAnswer } from '../api/studyStepsApi';
import { useStandalonePageDocument } from '../hooks/useStandalonePageDocument';
import { DataPage } from './DataPage';
import { LocationPage } from './LocationPage';
import type { LocationSite } from './locationSite';
import { SignIn, type StudySession } from './SignIn';
import { chooseEdition, EDITION_ROLE, EDITIONS, editionChosen, type Edition } from './studySteps';

export function StudyPage() {
  useStandalonePageDocument('study.title');
  const [session, setSession] = useState<StudySession | null>(null);
  return session === null ? <SignIn onSignedIn={setSession} /> : <StudyFrame session={session} />;
}

function StudyFrame({ session }: { session: StudySession }) {
  const { t, i18n } = useTranslation();
  const [edition, setEdition] = useState<Edition>(() => editionChosen(localStorage));
  const ticket = useRef(session.ticket);
  const [steps, setSteps] = useState<StudyStepAnswer[] | null>(null);
  const [stepsRefusal, setStepsRefusal] = useState<string | null>(null);
  const [opened, setOpened] = useState(0);
  const [site, setSite] = useState<LocationSite | null>(null);
  const [confirmedSubmission, setConfirmedSubmission] = useState<string | null>(null);
  const [locationNeeded, setLocationNeeded] = useState(false);

  useEffect(() => {
    let live = true;
    studyStepsApi.readWithTicket(EDITION_ROLE[edition], session.emailAddress, confirmedSubmission, ticket.current).then(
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
  }, [edition, confirmedSubmission, session]);

  const chain = steps ?? [];
  const canShow = (index: number) => chain[index]?.opens === true && chain[index].pageRole !== null;
  const current = canShow(opened) ? opened : 0;
  const shown = chain[current]?.pageRole;
  const next = current + 1 < chain.length ? current + 1 : undefined;

  function said(wording: Record<string, string>) {
    return wording[i18n.resolvedLanguage ?? i18n.language] ?? wording.en ?? '';
  }

  function siteChanged(changed: LocationSite) {
    setSite(changed);
    setConfirmedSubmission(null);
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
    <div className="flex h-full min-h-screen flex-col bg-zinc-50 text-zinc-900 dark:bg-zinc-950 dark:text-zinc-100">
      <header className="flex items-center justify-between gap-4 border-b border-zinc-200 px-6 py-3 dark:border-zinc-800">
        <span className="font-semibold">{session.projectName}</span>
        <span className="truncate text-sm text-zinc-500">{site?.address ?? t('study.noAddress')}</span>
        <span />
      </header>

      <main className="flex flex-1 flex-col">
        {locationNeeded && (
          <p role="status" className="px-6 py-2 text-sm text-red-700">
            {t('study.locationNeeded')}
          </p>
        )}
        {shown && shown !== LAND_INTAKE_ROLE.SubmitterLocationPage && confirmedSubmission !== null ? (
          <DataPage key={shown} session={session} submissionId={confirmedSubmission} page={shown} ticket={ticket} />
        ) : (
          <LocationPage
            session={session}
            ticket={ticket}
            submissionId={confirmedSubmission}
            site={site}
            onSiteChange={siteChanged}
            onConfirmed={setConfirmedSubmission}
          />
        )}
      </main>

      <footer className="flex flex-wrap items-center justify-between gap-4 border-t border-zinc-200 px-6 py-3 dark:border-zinc-800">
        {stepsRefusal !== null && (
          <p role="alert" className="text-sm text-red-700">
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
                    className={`rounded-md px-3 py-1 text-sm ${index === current ? 'bg-zinc-800 text-white' : 'text-zinc-400'}`}
                  >
                    {said(step.wording)}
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
