import { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  discoverDashboardsFromIndex,
  modelIndexFor,
  scopeEntities,
  unwrapRelationship,
  unwrapThing,
  type DashboardSpecification,
  type ModelIndex,
  type ModelReads,
  type ResolveContext,
} from '@tendril-ui/tendril';
import { localizeSpecification } from '../api/dashboardLocalization';
import { DashboardSections } from '../components/dashboard/DashboardSections';
import { DrawnOutsideTheConsole } from '../components/dashboard/drawnOutsideTheConsole';
import { DESKTOP_WIDTH, useIsWide } from '../hooks/useIsWide';
import { directionFor } from '../i18n/languages';
import { readsFrom, type HandedPage } from './handedPage';

const once = (paths: string[]): string[] => [...new Set(paths)];

export function PageInTheChat({ handed }: { handed: HandedPage }) {
  const { t, i18n } = useTranslation();
  const { language } = handed;
  const [notRead, setNotRead] = useState<string[]>([]);
  useEffect(() => { void i18n.changeLanguage(language); }, [i18n, language]);

  const index = useMemo(() => modelIndexFor(handed.things.map(unwrapThing), handed.relationships.map(unwrapRelationship)), [handed]);
  const reads = useMemo(() => readsFrom(handed, (path) => setNotRead((told) => once([...told, path]))), [handed]);
  const specification = useMemo(() => {
    const written = discoverDashboardsFromIndex(index).find((page) => page.id === handed.pageId)?.specification;
    return written && localizeSpecification(written, language);
  }, [index, handed.pageId, language]);
  if (i18n.language !== language) return null;
  if (!specification) return <p className="p-4 text-sm">{t('pageView.notDrawn')}</p>;

  return (
    <DrawnOutsideTheConsole.Provider value>
      <main lang={language} dir={directionFor(language)} className="bg-zinc-50 p-4 text-zinc-900 dark:bg-zinc-950 dark:text-zinc-100">
        <h1 className="text-xl font-bold leading-tight">{specification.title}</h1>
        {specification.subtitle && <p className="text-xs text-zinc-500 dark:text-zinc-400">{specification.subtitle}</p>}
        <ReadsWithoutAnAnswer label={t('pageView.refused')} paths={once(handed.refused.map((read) => read.path))} />
        <ReadsWithoutAnAnswer label={t('pageView.notRead')} paths={notRead} />
        {handed.scopeIds.map((scopeId) => (
          <PageForOneThing key={scopeId} scopeId={scopeId} index={index} reads={reads} specification={specification} language={language} />
        ))}
      </main>
    </DrawnOutsideTheConsole.Provider>
  );
}

function ReadsWithoutAnAnswer({ label, paths }: { label: string; paths: string[] }) {
  if (paths.length === 0) return null;
  return (
    <div role="note" aria-label={label} className="mt-3 rounded-md border border-amber-300 p-3 text-xs dark:border-amber-700">
      <strong>{label}</strong>
      <ul>{paths.map((path) => <li key={path} dir="ltr" className="font-mono">{path}</li>)}</ul>
    </div>
  );
}

function PageForOneThing({ scopeId, index, reads, specification, language }: {
  scopeId: string | null;
  index: ModelIndex;
  reads: ModelReads;
  specification: DashboardSpecification;
  language: string;
}) {
  const { t } = useTranslation();
  const isWide = useIsWide(DESKTOP_WIDTH);
  const compareArchetype = specification.compare?.archetype;
  const context = useMemo<ResolveContext>(
    () => ({ index, scopeId, compareArchetype, reads, language }), [index, scopeId, compareArchetype, reads, language],
  );
  const entityToChoose = specification.compare && scopeId === null && scopeEntities(specification, index, language).length > 1
    ? specification.compare.label
    : undefined;
  return (
    <section>
      {scopeId !== null && <h2 className="mt-4 text-base font-bold">{index.byId.get(scopeId)?.Name}</h2>}
      <DashboardSections
        sections={specification.sections}
        context={context}
        isWide={isWide}
        entityToChoose={entityToChoose}
        whenEmpty={<p className="mt-4 text-sm">{t('operationsPage.emptyView')}</p>}
      />
    </section>
  );
}
