import { useMemo, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type {
  BindingResult, ListDetailColumnField, ListDetailField, ListDetailFiguresField, ListDetailLine, ListDetailThingsField, ListDetailWidget,
  NumberFormat, ResolveContext, Row,
} from '@tendril-ui/tendril';
import { asRows, figuresSentence, useBinding, useBindings } from '@tendril-ui/tendril';
import { TableCell } from './DataTable';
import { badgeTone, formatNumber } from './format';
import { rowLabel } from './rowLabel';
import { WidgetCard } from './WidgetCard';

const isHeld = (cell: unknown) => cell !== undefined && cell !== null && cell !== '';
const isShownOn = (row: Row, field: ListDetailField) => !field.shownWhere || row[field.shownWhere.key] === field.shownWhere.equals;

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
              {widget.detail.filter((field) => isShownOn(chosen, field)).map((field, at) => {
                if ('figures' in field) return <FiguresField key={at} field={field} context={context} />;
                // Keyed by the row, because a binding keeps its last answer until the next one arrives.
                if ('rows' in field) return <ThingsField key={`${at} ${chosen.id}`} field={field} row={chosen} context={context} />;
                return isHeld(chosen[field.key]) && <ColumnField key={at} field={field} row={chosen} />;
              })}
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

function ColumnField({ field, row }: { field: ListDetailColumnField; row: Row }) {
  return (
    <Labelled label={field.label}>
      <TableCell row={row} column={field} />
    </Labelled>
  );
}

function FiguresField({ field, context }: { field: ListDetailFiguresField; context: ResolveContext }) {
  const names = Object.keys(field.figures);
  const answers = useBindings(names.map((name) => field.figures[name]), context);
  const worded = names.map((name, at) => [name, wordOf(answers[at].value, field.format)] as const);
  const sentence = field.wording ? figuresSentence(field.wording, Object.fromEntries(worded)) : null;
  return sentence === null ? null : <Labelled label={field.label}>{sentence}</Labelled>;
}

function ThingsField({ field, row, context }: { field: ListDetailThingsField; row: Row; context: ResolveContext }) {
  const rowContext = useMemo(() => ({ ...context, scopeId: typeof row.id === 'string' ? row.id : null }), [context, row.id]);
  const things = asRows(useBinding(field.rows, rowContext).value);
  if (things.length === 0) return null;
  return (
    <Labelled label={field.label}>
      <ul aria-label={field.label} className="flex flex-col gap-2">
        {things.map((thing, at) => (
          <li key={String(thing.id ?? at)}>
            {isHeld(thing[field.nameKey]) && <p>{String(thing[field.nameKey])}</p>}
            {field.lines.filter((line) => isHeld(thing[line.key])).map((line) => (
              <p key={line.key} className="break-words text-zinc-500 dark:text-zinc-400">
                {line.label && <span className="mr-1">{line.label}</span>}
                <LineText text={String(thing[line.key])} link={line.link} />
              </p>
            ))}
          </li>
        ))}
      </ul>
    </Labelled>
  );
}

function LineText({ text, link }: { text: string; link: ListDetailLine['link'] }) {
  const address = addressOf(text, link);
  if (address === null) return <span>{text}</span>;
  return (
    <a href={address} {...(link === 'web' && { target: '_blank', rel: 'noreferrer' })} className="underline">
      {text}
    </a>
  );
}

function addressOf(text: string, link: ListDetailLine['link']): string | null {
  if (link === 'web') return /^https?:\/\//i.test(text) ? text : null;
  if (link === 'email') return `mailto:${text.split('@').map(encodeURIComponent).join('@')}`;
  if (link === 'telephone') return `tel:${text.replace(/[^+\d]/g, '')}`;
  return null;
}

function wordOf(figure: BindingResult, format: NumberFormat | undefined): string | null {
  if (typeof figure === 'number') return formatNumber(figure, format);
  return typeof figure === 'string' && figure !== '' ? figure : null;
}

function Labelled({ label, children }: { label: string | undefined; children: ReactNode }) {
  const value = 'text-[13px] leading-relaxed text-zinc-700 dark:text-zinc-200';
  if (!label) return <div className={value}>{children}</div>;
  return (
    <dl>
      <dt className="text-[11px] font-semibold uppercase tracking-wide text-zinc-500 dark:text-zinc-400">{label}</dt>
      <dd className={value}>{children}</dd>
    </dl>
  );
}
