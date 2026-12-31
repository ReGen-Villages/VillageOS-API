import type { GanttWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { useBinding } from '@tendril-ui/tendril';
import { useTranslation } from 'react-i18next';
import { WidgetCard } from './WidgetCard';

interface GanttBar {
  label?: string;
  start: number;
  end: number;
  color?: string;
}
interface GanttRow {
  row: string;
  bars: GanttBar[];
}

export function Gantt({ widget, context }: { widget: GanttWidget; context: ResolveContext }) {
  const { t } = useTranslation();
  const { loading, value } = useBinding(widget.rows, context);
  const rows: GanttRow[] = Array.isArray(value) ? (value as unknown as GanttRow[]) : [];
  const now = widget.now;

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      {loading ? (
        <div className="py-6 text-center text-xs text-zinc-400">{t('common.loading')}</div>
      ) : !rows.length ? (
        <div className="py-8 text-center text-xs text-zinc-400 dark:text-zinc-500">
          {t('widgets.gantt.empty')}
        </div>
      ) : (
        <div className="mt-2">
          {widget.ticks && (
            <div className="grid mb-1" style={{ gridTemplateColumns: '66px 1fr' }}>
              <div />
              <div dir="ltr" className="flex justify-between text-[10px] text-zinc-400 dark:text-zinc-500">
                {widget.ticks.map((t) => (
                  <span key={t}>{t}</span>
                ))}
              </div>
            </div>
          )}
          {rows.map((r) => (
            <div key={r.row} className="grid items-center h-[22px]" style={{ gridTemplateColumns: '66px 1fr' }}>
              <div className="text-[11px] font-semibold text-zinc-600 dark:text-zinc-300">{r.row}</div>
              <div dir="ltr" className="relative h-4 bg-zinc-100 dark:bg-zinc-700 rounded">
                {r.bars.map((b, i) => (
                  <div
                    key={i}
                    title={b.label}
                    className="absolute top-0 h-4 rounded flex items-center px-1.5 text-[9.5px] text-white font-semibold overflow-hidden whitespace-nowrap"
                    style={{
                      left: `${b.start * 100}%`,
                      width: `${Math.max(0, (b.end - b.start) * 100)}%`,
                      background: b.color ?? '#3b82f6',
                    }}
                  >
                    {b.end - b.start > 0.16 ? b.label : ''}
                  </div>
                ))}
                {now !== undefined && (
                  <div className="absolute -top-[3px] h-[22px] w-0.5" style={{ left: `${now * 100}%`, background: 'var(--crit)' }} />
                )}
              </div>
            </div>
          ))}
        </div>
      )}
    </WidgetCard>
  );
}
