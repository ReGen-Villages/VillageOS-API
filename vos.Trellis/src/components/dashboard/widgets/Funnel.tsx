import { useMemo, useState } from 'react';
import { Search, X } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { FunnelWidget, TableColumn } from '@tendril-ui/tendril';
import type { ResolveContext, Row } from '@tendril-ui/tendril';
import { asNumber, asRows, percentKept } from '@tendril-ui/tendril';
import { useBindings } from '@tendril-ui/tendril';
import { WidgetCard } from './WidgetCard';
import { DataTable } from './DataTable';
import { formatNumber } from './format';

const DEFAULT_COLORS = ['#f43f5e', '#f59e0b', '#f59e0b', '#0ea5e9', '#3b82f6', '#3b82f6', '#10b981'];

/** With `searchable`, a search filters the chosen stage's rows, or every stage's rows when none is chosen. */
export function Funnel({
  widget,
  context,
  openDetail,
}: {
  widget: FunnelWidget;
  context: ResolveContext;
  openDetail?: (thingId: string) => void;
}) {
  const { t } = useTranslation();
  const counts = useBindings(
    widget.stages.map((s) => s.count),
    context,
  );
  const [drill, setDrill] = useState<number | null>(null);
  const [query, setQuery] = useState('');

  const values = counts.map((c) => asNumber(c.value));
  const max = Math.max(1, ...values.map((value) => value ?? 0));
  const active = drill !== null ? widget.stages[drill] : null;

  const searching = widget.searchable && query.trim() !== '';
  const searchAllStages = searching && drill === null;
  const onRowClick =
    widget.rowDetail && openDetail ? (row: Row) => openDetail(String(row.id)) : undefined;

  // Every stage's rows are read only while a search across stages is active.
  const allDrills = useBindings(searchAllStages ? widget.stages.map((s) => s.drill) : [], context);
  const mergedRows = useMemo(() => {
    if (!searchAllStages) return [];
    const byId = new Map<string, Row>();
    allDrills.forEach((state, i) => {
      const label = widget.stages[i].label;
      for (const row of asRows(state.value)) {
        const id = String(row.id ?? '');
        const existing = byId.get(id);
        if (existing) existing.__stage = `${existing.__stage}, ${label}`;
        else byId.set(id, { ...row, __stage: label });
      }
    });
    return [...byId.values()];
  }, [searchAllStages, allDrills, widget.stages]);

  const searchNoun = widget.searchNoun ?? t('widgets.funnel.rows');
  const stageColumn: TableColumn = { key: '__stage', label: t('widgets.funnel.stage'), render: 'badge' };
  const drillColumns = widget.drillColumns ?? [{ key: 'name', label: t('widgets.funnel.thing'), render: 'id' }];
  const searchBox = widget.searchable ? (
    <div className="flex items-center gap-1.5 bg-zinc-100 dark:bg-zinc-900/50 rounded px-2 py-1 w-52">
      <Search size={12} className="text-zinc-400 flex-shrink-0" />
      <input
        value={query}
        onChange={(e) => setQuery(e.target.value)}
        placeholder={drill !== null ? t('widgets.funnel.searchStage', { stage: active?.label }) : t('widgets.funnel.searchAll', { noun: searchNoun })}
        className="bg-transparent text-xs text-zinc-700 dark:text-zinc-200 placeholder-zinc-400 dark:placeholder-zinc-600 focus:outline-none flex-1 min-w-0"
      />
      {query && (
        <button onClick={() => setQuery('')} className="text-zinc-400 hover:text-zinc-600 dark:hover:text-zinc-300 flex-shrink-0">
          <X size={12} />
        </button>
      )}
    </div>
  ) : undefined;

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={searchBox}>
      <div className="flex flex-col gap-1.5 mt-2">
        {widget.stages.map((stage, i) => {
          const count = values[i];
          const color = stage.color ?? DEFAULT_COLORS[i % DEFAULT_COLORS.length];
          const isMissing = count === null && !counts[i].loading;
          const w = Math.max(6, ((count ?? 0) / max) * 100);
          const conv = i === 0 ? null : percentKept(values[i], values[i - 1]);
          const isActive = drill === i;
          const clickable = !!stage.drill;
          return (
            <div
              key={stage.label}
              onClick={() => clickable && setDrill(isActive ? null : i)}
              className={`grid items-center gap-3 rounded-lg px-1 py-0.5 ${
                clickable ? 'cursor-pointer' : ''
              } ${isActive ? 'bg-blue-50 dark:bg-blue-900/20 ring-1 ring-blue-400' : clickable ? 'hover:bg-zinc-50 dark:hover:bg-zinc-700/40' : ''}`}
              style={{ gridTemplateColumns: '104px 1fr 96px' }}
            >
              <div className="text-right">
                <div className="text-[12.5px] font-semibold text-zinc-600 dark:text-zinc-300 leading-tight">{stage.label}</div>
                {stage.sublabel && <div className="text-[10px] text-zinc-400 dark:text-zinc-500">{stage.sublabel}</div>}
              </div>
              <div className="h-[26px] flex items-center">
                {isMissing ? (
                  <span className="pl-2.5 text-[12px] font-bold text-zinc-400 dark:text-zinc-500">—</span>
                ) : (
                  <div
                    className="h-[26px] rounded-md flex items-center pl-2.5 text-white text-[12px] font-bold tabular-nums transition-[width] duration-500"
                    style={{ width: `${w}%`, background: color, minWidth: 34 }}
                  >
                    {counts[i].loading ? '' : formatNumber(count, 'integer')}
                  </div>
                )}
              </div>
              <div className="text-right text-[11px] text-zinc-400 dark:text-zinc-500">
                {i === 0 ? t('widgets.funnel.entry') : conv === null ? '—' : t('widgets.funnel.kept', { percent: conv })}
              </div>
            </div>
          );
        })}
      </div>

      {searchAllStages && (
        <div className="mt-4 pt-3 border-t border-zinc-200 dark:border-zinc-700">
          <div className="text-[13px] font-bold text-zinc-800 dark:text-zinc-100 mb-2">
            {t('widgets.funnel.allMatching', { noun: searchNoun, query: query.trim() })}
          </div>
          <DataTable
            columns={[stageColumn, ...drillColumns]}
            rows={mergedRows}
            context={context}
            query={query}
            searchKeys={widget.searchKeys}
            onRowClick={onRowClick}
            sortKey="__stage"
          />
        </div>
      )}

      {!searchAllStages && active && active.drill && (
        <div className="mt-4 pt-3 border-t border-zinc-200 dark:border-zinc-700">
          <div className="flex items-center justify-between mb-2">
            <div className="text-[13px] font-bold text-zinc-800 dark:text-zinc-100 flex items-center gap-2">
              <span className="w-2.5 h-2.5 rounded-sm inline-block" style={{ background: active.color ?? DEFAULT_COLORS[drill! % DEFAULT_COLORS.length] }} />
              {active.label}
            </div>
            <button
              onClick={() => setDrill(null)}
              className="text-xs font-semibold px-2.5 py-1 rounded-md border border-zinc-200 dark:border-zinc-600 text-zinc-500 hover:text-zinc-800 dark:hover:text-zinc-200"
            >
              ✕ {t('common.close')}
            </button>
          </div>
          <DataTable
            columns={drillColumns}
            rowsBinding={active.drill}
            context={context}
            query={widget.searchable ? query : undefined}
            searchKeys={widget.searchKeys}
            onRowClick={onRowClick}
            sortKey={widget.drillColumns?.[0]?.key}
          />
        </div>
      )}
    </WidgetCard>
  );
}
