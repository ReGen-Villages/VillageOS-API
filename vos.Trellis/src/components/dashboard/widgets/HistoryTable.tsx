import { useTranslation } from 'react-i18next';
import { groupsByKey, type HistoryTableWidget, type ResolveContext } from '@tendril-ui/tendril';
import { FigureTable, HistoryWindow } from './chartChrome';
import { formatNumber, labelWithUnit } from './format';
import { inPlatformOrder, periodNamesOf } from './historySeries';
import { useChartBindings } from './useChartBindings';
import { WidgetCard } from './WidgetCard';

export function HistoryTable({ widget, context }: { widget: HistoryTableWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const answers = useChartBindings(widget.series.map((column) => column.value), context);
  const groups = answers.map((answer) => groupsByKey(answer.value));
  const firstQuestion = widget.series[0]?.value;
  const nameOf = periodNamesOf(firstQuestion, i18n.language);
  const rows = inPlatformOrder(new Set(groups.flatMap((column) => [...column.keys()]))).map((key) => ({
    name: nameOf(key),
    cells: widget.series.map(({ format }, at) => formatNumber(groups[at].get(key) ?? null, format)),
  }));
  const refused = answers.find((answer) => answer.error);
  const isLoading = answers.some((answer) => answer.loading);

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={<HistoryWindow binding={firstQuestion} context={context} />}>
      {rows.length > 0 && (
        <div className="mt-2 max-h-80 overflow-auto text-xs text-zinc-700 dark:text-zinc-300">
          <FigureTable
            caption={widget.title ?? ''}
            isCaptionHidden
            columns={widget.series.map(({ label, unit }) => labelWithUnit(label, unit))}
            rows={rows}
          />
        </div>
      )}
      {rows.length === 0 && !refused && (
        <p className="py-6 text-center text-xs text-zinc-500 dark:text-zinc-400">{t(isLoading ? 'common.loading' : 'widgets.table.noRows')}</p>
      )}
      {refused && (
        <p role="alert" className="mt-2 text-xs text-red-700 dark:text-red-400">{refused.failure ?? t('widgets.historyTable.notRead')}</p>
      )}
    </WidgetCard>
  );
}
