import { useMemo, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { pageSourcesOf } from '@tendril-ui/tendril';
import type { DashboardSpecification, ResolveContext } from '@tendril-ui/tendril';
import { localizeSpecification } from '../api/dashboardLocalization';
import type { FormOptions } from '../api/intakeApi';
import { MapSources } from '../components/dashboard/widgets/mapSources';
import { useResolveContext } from '../hooks/useDashboard';
import type { Findings } from '../publicPages/answeredFindings';
import { SourcesButton } from './BottomSheet';
import { SourcesDialog } from './SourcesDialog';
import { basemapsCredited, propertiesReadBy, sourcesTheBindingsRead } from './sourcesAndCredits';

/** `children` draws the sections of the page, whose specification is in the reader's language. A page that gives
 *  `assumptions` lists them in the Sources window, and opens it from the title row. */
export function DrawnPage({
  findings,
  form,
  lines,
  assumptions,
  children,
}: {
  findings: Findings;
  form: FormOptions;
  lines: readonly (string | null)[];
  assumptions?: ReactNode;
  children: (specification: DashboardSpecification, context: ResolveContext) => ReactNode;
}) {
  const { i18n } = useTranslation();
  const specification = useMemo(
    () => localizeSpecification(findings.specification, i18n.language),
    [findings.specification, i18n.language],
  );
  const context = useResolveContext(findings.index, findings.scopeId, specification.compare?.archetype, () => findings.reads);
  const [sourcesOpen, setSourcesOpen] = useState(false);
  const listedSources = useMemo(
    () =>
      sourcesTheBindingsRead(
        pageSourcesOf(specification.sources, context.scopeId, context.index, i18n.language),
        propertiesReadBy(specification),
      ),
    [specification, context.scopeId, context.index, i18n.language],
  );
  const sourcesButton = <SourcesButton onOpen={() => setSourcesOpen(true)} />;

  return (
    <div className="px-6 py-4">
      {sourcesOpen && (
        <SourcesDialog
          sources={listedSources}
          lookups={[]}
          basemaps={basemapsCredited(form.basemapSources)}
          assumptions={assumptions}
          onClose={() => setSourcesOpen(false)}
        />
      )}
      <div className="flex items-baseline justify-between gap-4">
        <h2 className="text-lg font-bold">{specification.title}</h2>
        {assumptions !== undefined && sourcesButton}
      </div>
      {lines.map(
        (line) =>
          line !== null && (
            <p key={line} role="status" className="mt-1 text-sm text-zinc-500 dark:text-zinc-400">
              {line}
            </p>
          ),
      )}
      <MapSources.Provider value={form.basemapSources}>{children(specification, context)}</MapSources.Provider>
      {assumptions === undefined && <div className="mt-4 flex justify-end">{sourcesButton}</div>}
    </div>
  );
}

export function PageRefusal({ children }: { children: string }) {
  return (
    <p role="alert" className="px-6 py-4 text-red-700 dark:text-red-400">
      {children}
    </p>
  );
}
