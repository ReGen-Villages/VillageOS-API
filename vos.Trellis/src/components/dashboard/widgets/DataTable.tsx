import { Fragment, useContext, useMemo, useState, type ReactNode, type UIEvent } from 'react';
import { Download } from 'lucide-react';
import { useTranslation } from 'react-i18next';
import type { Binding, CellEquals, EditableTableColumn, StudyInput, TableColumn } from '@tendril-ui/tendril';
import type { ModelIndex, ResolveContext, Row } from '@tendril-ui/tendril';
import { asRows, filterRows, inputBehind, wordsInLanguage } from '@tendril-ui/tendril';
import { useBinding } from '@tendril-ui/tendril';
import { useStudyEditing } from '../../../study/studyEditing';
import { useElementHeight } from '../../../hooks/useElementHeight';
import { triggerDownload } from '../../../utils/logDownload';
import { DrawnOutsideTheConsole } from '../drawnOutsideTheConsole';
import { formatNumber, badgeTone, columnMaxima, statedBadgeTone } from './format';
import { InputControl, UnsourcedMark } from './InputControl';
import { csvFileName, shownCell, tableToCsv } from './tableToCsv';

/* One body row of the visibleRows cap: the 1.5 line box at the table font, plus the py-2 padding
   and bottom border of the cells below. In em, so the cap follows the font size — which is why
   `text-[12.5px]` sits on the scroll container the cap applies to rather than on the table. The
   header is measured rather than derived: its labels wrap in narrow columns, and column widths
   depend on the data, so no constant is right for every table. */
const BODY_ROW_HEIGHT = '(1.5em + 1rem + 1px)';

/* The same in pixels. The window assumes it until a row reports its own height, and where nothing reports,
   because without it the first paint of a long list would put every row in the page. The spacers assume it
   too, so only the drawn rows can drift, and that stays inside the overscan however far the list scrolls. */
const ESTIMATED_BODY_ROW_HEIGHT = 12.5 * 1.5 + 16 + 1;

/* Rows kept in the document above and below the cap, so a small scroll reveals a row that is
   already there rather than a gap waiting for the next render. */
const OVERSCAN_ROWS = 6;

/** Rows come from a `rowsBinding` resolved here, or directly through `rows`, as the funnel's search across
 *  stages passes them. */
export function DataTable({
  columns,
  rowsBinding,
  rows: rowsProperty,
  context,
  minWidth = 520,
  sortKey,
  sortDirection = 'descending',
  visibleRows,
  emptyLabel,
  footnote,
  query,
  searchKeys,
  onRowClick,
  markedWhere,
  title,
}: {
  columns: EditableTableColumn[];
  rowsBinding?: Binding;
  rows?: Row[];
  context: ResolveContext;
  minWidth?: number;
  sortKey?: string;
  sortDirection?: 'ascending' | 'descending';
  visibleRows?: number;
  emptyLabel?: string;
  footnote?: string;
  query?: string;
  searchKeys?: string[];
  onRowClick?: (row: Row) => void;
  markedWhere?: CellEquals;
  /** What the table is called, which names the file it downloads as. */
  title?: string;
}) {
  const { t, i18n } = useTranslation();
  const outsideTheConsole = useContext(DrawnOutsideTheConsole);
  const { loading, value } = useBinding(rowsBinding, context);
  const [headerReference, headerHeight] = useElementHeight();
  /* Measured from whichever row is at the top of the window, and only until a height comes back:
     the row at the top is a different element after every scroll that moves the window, so keeping
     it observed would tear down and rebuild an observer once per row crossed. Rows are one line of
     a fixed size, so one measurement holds for all of them. */
  const [bodyRowReference, measuredRowHeight] = useElementHeight();
  const [firstVisibleRow, setFirstVisibleRow] = useState(0);
  const [heldOrder, setHeldOrder] = useState<HeldOrder | null>(null);
  // A capped table counts on rows of one line.
  const breaksLines = columns.length === 1 && !visibleRows;
  const answered = rowsProperty ?? asRows(value);
  const inputs = useMemo(() => inputsBehindCells(answered, columns, context.index), [answered, columns, context.index]);
  const resolved = useMemo(() => withTheirInputs(answered, inputs), [answered, inputs]);
  const rows = useMemo(() => {
    const columnAt = new Map(columns.map((column) => [column.key, column]));
    return filterRows(resolved, query, searchKeys, (row, key) => shownCell(row, columnAt.get(key) ?? { key }, i18n.language));
  }, [resolved, query, searchKeys, columns, i18n.language]);
  const [sort, setSort] = useState<{ key: string; direction: 1 | -1 }>({
    key: sortKey ?? columns[0]?.key ?? '',
    direction: sortDirection === 'ascending' ? 1 : -1,
  });

  const sorted = useMemo(() => {
    const column: Omit<TableColumn, 'label'> = columns.find((c) => c.key === sort.key) ?? { key: sort.key };
    const byCell = rows.map((row) => ({ row, cell: shownCell(row, column, i18n.language) }));
    byCell.sort((a, b) => {
      let x = a.cell;
      let y = b.cell;
      if (column.numeric) {
        x = Number(x) || 0;
        y = Number(y) || 0;
        return ((x as number) - (y as number)) * sort.direction;
      }
      if (typeof x === 'number' && typeof y === 'number') return (x - y) * sort.direction;
      const sx = String(x ?? '').toLowerCase();
      const sy = String(y ?? '').toLowerCase();
      return (sx < sy ? -1 : sx > sy ? 1 : 0) * sort.direction;
    });
    const inOrder = byCell.map(({ row }) => row);
    if (heldOrder === null) return inOrder;
    const placeOf = (row: Row) => heldOrder.places.get(row.id) ?? heldOrder.places.size;
    return inOrder.sort((one, other) => placeOf(one) - placeOf(other));
  }, [rows, sort, columns, i18n.language, heldOrder]);

  const maxByKey = useMemo(() => columnMaxima(rows, columns), [rows, columns]);

  /* Only a capped table owns a scroll container of a known height, so only a capped table can say
     which rows are in view. Sorting and searching stay over the whole list: what a row cap bounds is
     the document, never the rows a reader can reach. */
  const rowHeight = measuredRowHeight || ESTIMATED_BODY_ROW_HEIGHT;
  const windowSize = visibleRows ? visibleRows + 2 * OVERSCAN_ROWS : 0;
  const windowed = windowSize > 0 && sorted.length > windowSize;
  const firstShown = windowed
    ? Math.min(Math.max(0, firstVisibleRow - OVERSCAN_ROWS), sorted.length - windowSize)
    : 0;
  const shown = windowed ? sorted.slice(firstShown, firstShown + windowSize) : sorted;
  const rowsBelow = sorted.length - firstShown - shown.length;

  // React reports no blur for a cell it takes out of the page.
  if (heldOrder !== null && !shown.some((row) => row.id === heldOrder.typedInId)) setHeldOrder(null);

  /* Kept as a row index rather than pixels, so a scroll within one row costs no render. Followed on every
     scroll of a capped table, because a search narrowing the list sends it to the top, and the position must
     follow or clearing the search would show rows the scrollbar disagrees with. */
  const followScroll = visibleRows
    ? (event: UIEvent<HTMLDivElement>) => setFirstVisibleRow(Math.floor(event.currentTarget.scrollTop / rowHeight))
    : undefined;

  function toggleSort(key: string, numeric?: boolean) {
    setHeldOrder(null);
    setSort((s) => (s.key === key ? { key, direction: (s.direction * -1) as 1 | -1 } : { key, direction: numeric ? -1 : 1 }));
  }

  if (loading) return <div className="py-6 text-center text-xs text-zinc-400">{t('common.loading')}</div>;
  if (!rows.length)
    return (
      <div className="py-6 text-center text-xs text-zinc-400">
        {query?.trim() ? t('widgets.table.noMatches', { query: query.trim() }) : (emptyLabel ?? t('widgets.table.noRows'))}
      </div>
    );

  return (
    <div>
      <div
        className={`overflow-x-auto text-[12.5px] ${visibleRows ? 'overflow-y-auto' : ''}`}
        style={visibleRows ? { maxHeight: `calc(${headerHeight}px + ${visibleRows} * ${BODY_ROW_HEIGHT})` } : undefined}
        onScroll={followScroll}
      >
        <table className="w-full border-collapse" style={{ minWidth: breaksLines ? undefined : minWidth }}>
          <thead>
            <tr ref={visibleRows ? headerReference : undefined}>
              {columns.map((c) => (
                <th
                  key={c.key}
                  onClick={() => toggleSort(c.key, c.numeric)}
                  className={`sticky top-0 bg-white dark:bg-zinc-800 px-2.5 py-2 border-b border-zinc-200 dark:border-zinc-700 text-[10.5px] uppercase tracking-wide text-zinc-500 dark:text-zinc-400 font-semibold cursor-pointer select-none hover:text-zinc-800 dark:hover:text-zinc-200 ${
                    c.numeric ? 'text-right' : 'text-start'
                  }`}
                >
                  {c.label}
                  {sort.key === c.key && <span className="opacity-50 text-[9px] ms-1">{sort.direction > 0 ? '▲' : '▼'}</span>}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            <SpacerRow height={firstShown * rowHeight} columnCount={columns.length} />
            {shown.map((r, i) => (
              <tr
                key={(r.id as string) ?? i}
                ref={windowed && i === 0 && !measuredRowHeight ? bodyRowReference : undefined}
                onClick={onRowClick ? () => onRowClick(r) : undefined}
                aria-current={isMarked(r, markedWhere) ? 'true' : undefined}
                className={`aria-[current=true]:bg-blue-50 aria-[current=true]:dark:bg-blue-900/40 aria-[current=true]:font-semibold hover:bg-zinc-50 dark:hover:bg-zinc-700/40 ${onRowClick ? 'cursor-pointer' : ''}`}
              >
                {columns.map((c) => (
                  <td
                    key={c.key}
                    className={`px-2.5 py-2 border-b border-zinc-100 dark:border-zinc-700/60 ${breaksLines ? '' : 'whitespace-nowrap'} ${
                      c.numeric ? 'text-right tabular-nums' : 'text-start'
                    }`}
                  >
                    <InputCell
                      input={inputs.get(r.id)?.get(c.key)}
                      onTyping={() => setHeldOrder({ typedInId: r.id, places: new Map(sorted.map((row, place) => [row.id, place])) })}
                      onLeft={() => setHeldOrder(null)}
                    >
                      <TableCell row={r} column={c} max={maxByKey[c.key]} />
                    </InputCell>
                  </td>
                ))}
              </tr>
            ))}
            <SpacerRow height={rowsBelow * rowHeight} columnCount={columns.length} />
          </tbody>
        </table>
      </div>
      <div className="flex items-baseline justify-between gap-2 mt-2">
        {footnote ? <div className="text-[11px] text-zinc-400 dark:text-zinc-500">{footnote}</div> : <span />}
        {!outsideTheConsole && (
          <button
            type="button"
            data-download
            onClick={() => triggerDownload(
              new Blob([tableToCsv(columns, sorted, i18n.language)], { type: 'text/csv;charset=utf-8' }),
              csvFileName(title),
            )}
            className="inline-flex items-center gap-1 text-[11px] text-zinc-500 dark:text-zinc-400 hover:text-zinc-800 dark:hover:text-zinc-200"
          >
            <Download size={12} aria-hidden="true" />
            {t('table.downloadAsCsv')}
          </button>
        )}
      </div>
    </div>
  );
}

const isMarked = (row: Row, where: CellEquals | undefined) => where !== undefined && row[where.key] === where.equals;

interface HeldOrder {
  typedInId: unknown;
  places: Map<unknown, number>;
}

type CellInputs = Map<unknown, Map<string, StudyInput>>;

function inputsBehindCells(rows: Row[], columns: EditableTableColumn[], index: ModelIndex): CellInputs {
  const editable = columns.filter((column) => column.editable);
  if (editable.length === 0) return new Map();
  return new Map(rows.map((row) => {
    const thing = index.byId.get(String(row.id));
    const behind = thing ? editable.map((column) => [column.key, inputBehind(thing, column.key, index)] as const) : [];
    return [row.id, new Map(behind.filter(([, input]) => input.isEditable))];
  }));
}

/** A cell sorts, exports and shows the value it sets, which a formula may have changed on its way to the row. */
function withTheirInputs(rows: Row[], inputs: CellInputs): Row[] {
  if (inputs.size === 0) return rows;
  return rows.map((row) => {
    const cells = [...(inputs.get(row.id) ?? [])].map(([key, input]) => [key, input.value]);
    return { ...row, ...Object.fromEntries(cells) } as Row;
  });
}

function InputCell({ input, onTyping, onLeft, children }: {
  input: StudyInput | undefined;
  onTyping: () => void;
  onLeft: () => void;
  children: ReactNode;
}) {
  const { i18n } = useTranslation();
  const editing = useStudyEditing();
  if (!editing || !input?.inputId) return children;
  const name = wordsInLanguage(input.words, i18n.language) ?? '';
  return (
    <div onClick={(event) => event.stopPropagation()} onFocus={onTyping} onBlur={onLeft}>
      <UnsourcedMark input={input} /> <InputControl input={input} inputId={input.inputId} name={name} editing={editing} />
    </div>
  );
}

/** Stands in for the rows outside the window, so the scrollbar measures the whole list. Hidden from
 *  assistive technology, which reads the rows themselves and has nothing to read here. */
function SpacerRow({ height, columnCount }: { height: number; columnCount: number }) {
  if (height <= 0) return null;
  return (
    <tr aria-hidden="true">
      <td colSpan={columnCount} style={{ height, padding: 0, border: 0 }} />
    </tr>
  );
}

export function TableCell({ row, column, max }: { row: Row; column: Omit<TableColumn, 'label'>; max?: number }) {
  const { i18n } = useTranslation();
  const raw = shownCell(row, column, i18n.language);
  if (column.render === 'id') {
    return <span className="font-mono text-[11.5px] text-zinc-600 dark:text-zinc-300">{String(raw ?? '')}</span>;
  }
  if (column.render === 'badge') {
    return (
      <span className={`text-[10.5px] font-bold px-2 py-0.5 rounded-full ${statedBadgeTone(column, row[column.key]) ?? badgeTone(String(raw ?? ''))}`}>
        {String(raw ?? '')}
      </span>
    );
  }
  if (column.render === 'agebar') {
    const n = Number(raw) || 0;
    const frac = max ? n / max : 0;
    const color = frac > 0.66 ? 'var(--crit)' : frac > 0.4 ? 'var(--warn)' : 'var(--good)';
    return (
      <span className="inline-flex items-center gap-2 justify-end">
        {formatNumber(n, column.format)}
        <span
          className="inline-block h-1.5 rounded-full align-middle"
          style={{ width: `${Math.max(4, frac * 34)}px`, background: color }}
        />
      </span>
    );
  }
  if (column.numeric) return formatNumber(Number(raw), column.format);
  const text = String(raw ?? '');
  if (column.render === 'emphasis') return <Emphasised text={text} />;
  return text;
}

function Emphasised({ text }: { text: string }) {
  const parts = text.split('**');
  const lastMarkUnclosed = parts.length % 2 === 0;
  return parts.map((part, at) => {
    if (at % 2 === 0) return <Fragment key={at}>{part}</Fragment>;
    if (lastMarkUnclosed && at === parts.length - 1) return <Fragment key={at}>**{part}</Fragment>;
    return <strong key={at}>{part}</strong>;
  });
}
