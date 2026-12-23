import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { asNumber, useBindings } from '@tendril-ui/tendril';
import type { DashboardSection, KpiWidget, ResolveContext } from '@tendril-ui/tendril';
import { makeSpecificationTranslator } from '../api/dashboardLocalization';
import type { FormOptions } from '../api/intakeApi';
import { ThemedTiles, type FactsLayout } from '../components/dashboard/ThemedTiles';
import { formatNumber } from '../components/dashboard/widgets/format';
import type { Findings } from '../publicPages/answeredFindings';
import { DrawnPage, PageRefusal } from './DrawnPage';
import { usePageFindings, type DiscoveryLine, type PageAsked } from './usePageFindings';

export function DataPage(asked: PageAsked) {
  const { loaded, refusal, discoveryLine } = usePageFindings(asked);

  if (refusal !== null) return <PageRefusal>{refusal}</PageRefusal>;
  return loaded === null ? null : (
    <Drawn findings={loaded.drawn.findings} form={loaded.form} discoveryLine={discoveryLine} />
  );
}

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
  const translate = useMemo(
    () => makeSpecificationTranslator(findings.specification, i18n.language),
    [findings.specification, i18n.language],
  );

  return (
    <DrawnPage findings={findings} form={form} lines={[discoveryLine && t(discoveryLine)]}>
      {(specification, context) => {
        const facts = specification.sections.find((section) => section.facts === true);
        return (
          <ThemedTiles
            sections={specification.sections}
            themes={form.themes}
            wording={form.wording}
            context={context}
            translate={translate}
            sources={specification.sources}
            facts={facts === undefined ? undefined : (layout) => <Facts section={facts} context={context} layout={layout} />}
          />
        );
      }}
    </DrawnPage>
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
