import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ListDetailField, ListDetailWidget, ResolveContext, Row } from '@tendril-ui/tendril';
import { asRows, useBinding } from '@tendril-ui/tendril';
import { TableCell } from './DataTable';
import { badgeTone } from './format';
import { rowLabel } from './rowLabel';
import { WidgetCard } from './WidgetCard';

const isHeld = (cell: unknown) => cell !== undefined && cell !== null && cell !== '';

export function ListDetail({ widget, context }: { widget: ListDetailWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const rows = asRows(useBinding(widget.rows, context).value);
  const [chosenAt, setChosenAt] = useState(0);
  const chosen = rows[chosenAt] ?? rows[0];
  const labelOf = (row: Row) => rowLabel(row, widget.label.key, widget.label.wordingKey, i18n.language);

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      {chosen === undefined ? (
        <p className="mt-2 text-[12.5px] text-zinc-500 dark:text-zinc-400">{t('widgets.table.noRows')}</p>
      ) : (
        <div className="mt-2 grid grid-cols-1 gap-4 md:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
          <ul className="flex flex-col gap-1">
            {rows.map((row, at) => (
              <li key={String(row.id ?? at)}>
                <RowButton row={row} label={labelOf(row)} widget={widget} pressed={row === chosen} onPress={() => setChosenAt(at)} />
              </li>
            ))}
          </ul>
          <div role="group" aria-label={labelOf(chosen)}>
            <div className="flex flex-col gap-3">
              {widget.detail.filter((field) => isHeld(chosen[field.key])).map((field) => (
                <DetailField key={field.key} field={field} row={chosen} />
              ))}
            </div>
          </div>
        </div>
      )}
    </WidgetCard>
  );
}

function RowButton({ row, label, widget, pressed, onPress }: { row: Row; label: string; widget: ListDetailWidget; pressed: boolean; onPress: () => void }) {
  const badge = widget.badge ? row[widget.badge.key] : undefined;
  return (
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onPress}
      className={`flex w-full items-center justify-between gap-2 rounded-md border px-3 py-2 text-left text-[12.5px] focus:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500 ${
        pressed
          ? 'border-zinc-400 bg-zinc-50 dark:border-zinc-500 dark:bg-zinc-700/40'
          : 'border-zinc-200 hover:border-zinc-400 dark:border-zinc-700'
      }`}
    >
      <span className="text-zinc-900 dark:text-zinc-100">{label}</span>
      {isHeld(badge) && (
        <span className={`rounded-full px-2 py-0.5 text-[10.5px] font-bold ${badgeTone(String(badge))}`}>{String(badge)}</span>
      )}
    </button>
  );
}

function DetailField({ field, row }: { field: ListDetailField; row: Row }) {
  const value = 'text-[13px] leading-relaxed text-zinc-700 dark:text-zinc-200';
  const cell = <TableCell row={row} column={field} />;
  if (!field.label) return <div className={value}>{cell}</div>;
  return (
    <dl>
      <dt className="text-[11px] font-semibold uppercase tracking-wide text-zinc-500 dark:text-zinc-400">{field.label}</dt>
      <dd className={value}>{cell}</dd>
    </dl>
  );
}
