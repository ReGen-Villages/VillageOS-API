import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import type { LeaderboardWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { asRows, nullableNumber, rankedByScore } from '@tendril-ui/tendril';
import { useBinding } from '@tendril-ui/tendril';
import { WidgetCard } from './WidgetCard';
import { formatNumber } from './format';

export function Leaderboard({ widget, context }: { widget: LeaderboardWidget; context: ResolveContext }) {
  const { t } = useTranslation();
  const { loading, value } = useBinding(widget.entities, context);
  const rows = asRows(value);
  const labelKey = widget.labelKey ?? 'name';

  const ranked = useMemo(() => rankedByScore(rows, widget.metrics), [rows, widget.metrics]);
  const maxScore = Math.max(1, ...ranked.map(({ score }) => score ?? 0));

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      {loading ? (
        <div className="py-6 text-center text-xs text-zinc-400">{t('common.loading')}</div>
      ) : !ranked.length ? (
        <div className="py-6 text-center text-xs text-zinc-400">{t('widgets.leaderboard.none')}</div>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-[12.5px] mt-2">
            <thead>
              <tr>
                <th className="text-start px-2.5 py-2 border-b border-zinc-200 dark:border-zinc-700 text-[11px] uppercase tracking-wide text-zinc-500 dark:text-zinc-400 font-semibold">
                  {widget.labelKey ? '' : t('widgets.leaderboard.entity')}
                </th>
                {widget.metrics.map((m) => (
                  <th key={m.key} className="text-right px-2.5 py-2 border-b border-zinc-200 dark:border-zinc-700 text-[11px] uppercase tracking-wide text-zinc-500 dark:text-zinc-400 font-semibold">
                    {m.label}
                  </th>
                ))}
                <th className="text-right px-2.5 py-2 border-b border-zinc-200 dark:border-zinc-700 text-[11px] uppercase tracking-wide text-zinc-500 dark:text-zinc-400 font-semibold">
                  {t('widgets.leaderboard.score')}
                </th>
              </tr>
            </thead>
            <tbody>
              {ranked.map(({ row: r, score }, i) => (
                <tr key={(r.id as string) ?? i}>
                  <td className="px-2.5 py-2.5 border-b border-zinc-100 dark:border-zinc-700/60">
                    <div className="font-bold flex items-center gap-2 text-zinc-800 dark:text-zinc-100">
                      <span className="w-4 inline-block">{i === 0 && score !== null ? '🏆' : ''}</span>
                      {String(r[labelKey] ?? r.name ?? '')}
                      {widget.sublabelKey && r[widget.sublabelKey] !== undefined && (
                        <span className="font-normal text-zinc-400 dark:text-zinc-500 text-[11.5px]">{String(r[widget.sublabelKey])}</span>
                      )}
                    </div>
                  </td>
                  {widget.metrics.map((m) => (
                    <td key={m.key} className="px-2.5 py-2.5 border-b border-zinc-100 dark:border-zinc-700/60 text-right tabular-nums">
                      {formatNumber(nullableNumber(r[m.key]), m.format)}
                    </td>
                  ))}
                  <td className="px-2.5 py-2.5 border-b border-zinc-100 dark:border-zinc-700/60 text-right tabular-nums">
                    <span className="font-bold">{formatNumber(score, 'decimal1')}</span>
                    <span className="inline-block w-[54px] h-1.5 rounded-full bg-zinc-100 dark:bg-zinc-700 relative align-middle ms-2">
                      <i
                        className="absolute left-0 top-0 h-1.5 rounded-full"
                        style={{ width: `${((score ?? 0) / maxScore) * 100}%`, background: i === 0 ? 'var(--good)' : 'var(--spark)' }}
                      />
                    </span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </WidgetCard>
  );
}
