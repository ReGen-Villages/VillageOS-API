import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { asNumber, useBindings } from '@tendril-ui/tendril';
import type { DashboardSection, KpiWidget, ResolveContext, TemporalReduceQuery } from '@tendril-ui/tendril';
import { localizeSpecification, makeSpecificationTranslator } from '../api/dashboardLocalization';
import { findingsApi } from '../api/findingsApi';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { reduceUnderTicket } from '../api/reduceUnderTicket';
import { ThemedTiles, type FactsLayout } from '../components/dashboard/ThemedTiles';
import { formatNumber } from '../components/dashboard/widgets/format';
import { MapSources } from '../components/dashboard/widgets/mapSources';
import { useResolveContext } from '../hooks/useDashboard';
import type { Findings } from '../publicPages/answeredFindings';
import { afterReadingAgain, drawnFrom, type DrawnFindings } from './drawnFindings';
import type { StudySession } from './SignIn';

const READ_AGAIN_MILLISECONDS = 15_000;

interface Loaded {
  drawn: DrawnFindings;
  form: FormOptions;
}

async function readFindings(session: StudySession, submissionId: string, ticket: { current: string }): Promise<DrawnFindings> {
  const read = await findingsApi.readWithTicket(
    submissionId, session.emailAddress, LAND_INTAKE_ROLE.SubmitterProDataPage, ticket.current,
  );
  ticket.current = read.ticket;
  const reduce = (query: TemporalReduceQuery) => reduceUnderTicket(query, submissionId, ticket);
  return drawnFrom(read.findings, reduce);
}

async function load(session: StudySession, submissionId: string, ticket: { current: string }): Promise<Loaded> {
  const [form, drawn] = await Promise.all([intakeApi.formOptions(), readFindings(session, submissionId, ticket)]);
  return { drawn, form };
}

export function DataPage({
  session,
  submissionId,
  ticket,
}: {
  session: StudySession;
  submissionId: string;
  ticket: { current: string };
}) {
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);
  // Strict mode runs an effect twice; the second run waits on the first read, so the page is read once.
  const reading = useRef<{ submissionId: string; answer: Promise<Loaded> } | null>(null);

  useEffect(() => {
    let live = true;
    if (reading.current?.submissionId !== submissionId) {
      reading.current = { submissionId, answer: load(session, submissionId, ticket) };
    }
    reading.current.answer.then(
      (answer) => live && setLoaded(answer),
      (error: unknown) => live && setRefusal(error instanceof Error ? error.message : String(error)),
    );
    return () => {
      live = false;
    };
  }, [session, submissionId, ticket]);

  const [readingAgainRefused, setReadingAgainRefused] = useState(false);
  const awaitsDiscovery = loaded?.drawn.awaitsDiscovery === true && !readingAgainRefused;

  useEffect(() => {
    if (!awaitsDiscovery) return;
    let live = true;
    let asking = false;
    const readAgain = () => {
      if (document.hidden || asking) return;
      asking = true;
      readFindings(session, submissionId, ticket).then(
        (read) => {
          asking = false;
          if (live) setLoaded((current) => keepingWhatIsDrawn(current, read));
        },
        () => live && setReadingAgainRefused(true),
      );
    };
    let timer = setInterval(readAgain, READ_AGAIN_MILLISECONDS);
    const readWhenShown = () => {
      if (document.hidden) return;
      clearInterval(timer);
      readAgain();
      timer = setInterval(readAgain, READ_AGAIN_MILLISECONDS);
    };
    document.addEventListener('visibilitychange', readWhenShown);
    return () => {
      live = false;
      clearInterval(timer);
      document.removeEventListener('visibilitychange', readWhenShown);
    };
  }, [awaitsDiscovery, session, submissionId, ticket]);

  if (refusal !== null) {
    return (
      <p role="alert" className="px-6 py-4 text-red-700">
        {refusal}
      </p>
    );
  }
  return loaded === null ? null : (
    <Drawn findings={loaded.drawn.findings} form={loaded.form} awaitsDiscovery={awaitsDiscovery} />
  );
}

function keepingWhatIsDrawn(current: Loaded | null, read: DrawnFindings): Loaded | null {
  if (current === null) return null;
  const drawn = afterReadingAgain(current.drawn, read);
  return drawn === current.drawn ? current : { ...current, drawn };
}

function Drawn({ findings, form, awaitsDiscovery }: { findings: Findings; form: FormOptions; awaitsDiscovery: boolean }) {
  const { t, i18n } = useTranslation();
  const specification = useMemo(
    () => localizeSpecification(findings.specification, i18n.language),
    [findings.specification, i18n.language],
  );
  const translate = useMemo(
    () => makeSpecificationTranslator(findings.specification, i18n.language),
    [findings.specification, i18n.language],
  );
  const context = useResolveContext(findings.index, findings.scopeId, specification.compare?.archetype, () => findings.reads);
  const facts = specification.sections.find((section) => section.facts === true);

  return (
    <div className="px-6 py-4">
      <h2 className="text-lg font-bold">{specification.title}</h2>
      {awaitsDiscovery && (
        <p role="status" className="mt-1 text-sm text-zinc-500 dark:text-zinc-400">
          {t('study.data.discoveryRunning')}
        </p>
      )}
      <MapSources.Provider value={form.basemapSources}>
        <ThemedTiles
          sections={specification.sections}
          themes={form.themes}
          wording={form.wording}
          context={context}
          translate={translate}
          sources={specification.sources}
          facts={facts === undefined ? undefined : (layout) => <Facts section={facts} context={context} layout={layout} />}
        />
      </MapSources.Provider>
    </div>
  );
}

function Facts({ section, context, layout }: { section: DashboardSection; context: ResolveContext; layout: FactsLayout }) {
  const figures = section.widgets.filter((widget): widget is KpiWidget => widget.type === 'kpi');
  const answers = useBindings(figures.map((figure) => figure.value), context);

  return (
    <section aria-label={section.title}>
      <dl className={layout === 'row' ? 'mt-3 flex flex-wrap gap-x-8 gap-y-2' : 'grid grid-cols-2 gap-x-6 gap-y-1 text-right'}>
        {figures.map((figure, at) => {
          const answered = asNumber(answers[at]?.value ?? null);
          return (
            <div key={at}>
              <dt className="text-xs text-zinc-500 dark:text-zinc-400">{figure.title}</dt>
              <dd className="text-sm font-semibold tabular-nums">
                {formatNumber(answered, figure.format)}
                {answered !== null && figure.unit ? ` ${figure.unit}` : ''}
              </dd>
            </div>
          );
        })}
      </dl>
    </section>
  );
}
