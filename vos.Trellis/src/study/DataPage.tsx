import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { asNumber, pageSourcesOf, useBindings } from '@tendril-ui/tendril';
import type { DashboardSection, KpiWidget, ResolveContext } from '@tendril-ui/tendril';
import { localizeSpecification, makeSpecificationTranslator } from '../api/dashboardLocalization';
import type { HeldTicket } from '../api/heldTicket';
import { intakeApi, type FormOptions } from '../api/intakeApi';
import { LAND_INTAKE_ROLE } from '../api/landIntakeRoles';
import { ThemedTiles, type FactsLayout } from '../components/dashboard/ThemedTiles';
import { formatNumber } from '../components/dashboard/widgets/format';
import { MapSources } from '../components/dashboard/widgets/mapSources';
import { useResolveContext } from '../hooks/useDashboard';
import type { Findings } from '../publicPages/answeredFindings';
import { SourcesButton } from './BottomSheet';
import { afterReadingAgain, type DrawnFindings } from './drawnFindings';
import { readPageFindings } from './pageFindings';
import type { StudySession } from './SignIn';
import { SourcesDialog } from './SourcesDialog';
import { basemapsCredited, propertiesReadBy, sourcesTheBindingsRead } from './sourcesAndCredits';
import { useReadAgain } from './useReadAgain';

interface Loaded {
  drawn: DrawnFindings;
  form: FormOptions;
}

function readFindings(session: StudySession, submissionId: string, ticket: HeldTicket): Promise<DrawnFindings> {
  return readPageFindings(LAND_INTAKE_ROLE.SubmitterProDataPage, session, submissionId, ticket);
}

async function load(session: StudySession, submissionId: string, ticket: HeldTicket): Promise<Loaded> {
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
  ticket: HeldTicket;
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
  const discoveryStopped = loaded?.drawn.awaitsDiscovery === true && loaded.drawn.discoveryStopped;
  const readsAgain = loaded?.drawn.awaitsDiscovery === true && !discoveryStopped && !readingAgainRefused;
  useReadAgain(
    readsAgain,
    () => readFindings(session, submissionId, ticket),
    (read) => setLoaded((current) => keepingWhatIsDrawn(current, read)),
    () => setReadingAgainRefused(true),
  );

  if (refusal !== null) {
    return (
      <p role="alert" className="px-6 py-4 text-red-700 dark:text-red-400">
        {refusal}
      </p>
    );
  }
  return loaded === null ? null : (
    <Drawn
      findings={loaded.drawn.findings}
      form={loaded.form}
      discoveryLine={
        discoveryStopped ? 'study.data.discoveryStopped' : readsAgain ? 'study.data.discoveryRunning' : null
      }
    />
  );
}

function keepingWhatIsDrawn(current: Loaded | null, read: DrawnFindings): Loaded | null {
  if (current === null) return null;
  const drawn = afterReadingAgain(current.drawn, read);
  return drawn === current.drawn ? current : { ...current, drawn };
}

type DiscoveryLine = 'study.data.discoveryRunning' | 'study.data.discoveryStopped';

function Drawn({
  findings,
  form,
  discoveryLine,
}: {
  findings: Findings;
  form: FormOptions;
  discoveryLine: DiscoveryLine | null;
}) {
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
  const [sourcesOpen, setSourcesOpen] = useState(false);
  const listedSources = useMemo(
    () =>
      sourcesTheBindingsRead(
        pageSourcesOf(specification.sources, context.scopeId, context.index, i18n.language),
        propertiesReadBy(specification),
      ),
    [specification, context.scopeId, context.index, i18n.language],
  );

  return (
    <div className="px-6 py-4">
      {sourcesOpen && (
        <SourcesDialog
          sources={listedSources}
          lookups={[]}
          basemaps={basemapsCredited(form.basemapSources)}
          onClose={() => setSourcesOpen(false)}
        />
      )}
      <h2 className="text-lg font-bold">{specification.title}</h2>
      {discoveryLine !== null && (
        <p role="status" className="mt-1 text-sm text-zinc-500 dark:text-zinc-400">
          {t(discoveryLine)}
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
      <div className="mt-4 flex justify-end">
        <SourcesButton onOpen={() => setSourcesOpen(true)} />
      </div>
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
