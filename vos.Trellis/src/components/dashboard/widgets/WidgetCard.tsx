import { useContext, useState, type ReactNode } from 'react';
import { SmallPicture } from './smallPicture';
import { TableInPlace, TableSlot } from './tableInPlace';

const PICTURE_HEIGHT = 168;
const PICTURE_SCALE = 0.65;

/** `min-w-0` keeps the card in its column, because a grid item's minimum width is otherwise its content's, and
 *  a table with one long cell would take the page's width; bounded, the widget scrolls within the card. The
 *  section bounds its columns too (`OperationsPage.Section`). */
export function WidgetCard({
  title,
  hint,
  right,
  children,
}: {
  title?: string;
  hint?: string;
  right?: ReactNode;
  children: ReactNode;
}) {
  const place = useContext(TableInPlace);
  const [slot, setSlot] = useState<HTMLElement | null>(null);
  const picture = useContext(SmallPicture);
  if (picture !== null) {
    return (
      <div className="min-w-0">
        <div className="overflow-hidden" style={{ height: PICTURE_HEIGHT }} hidden={picture.answers !== 'arrived' || picture.drawsNothing}>
          <div inert style={{ width: `${100 / PICTURE_SCALE}%`, transform: `scale(${PICTURE_SCALE})`, transformOrigin: 'top left' }}>
            {children}
          </div>
        </div>
        <div className="mt-2 text-sm font-semibold text-zinc-900 dark:text-zinc-100">{title}</div>
        {right}
      </div>
    );
  }
  return (
    <div className="min-w-0 bg-white dark:bg-zinc-800 rounded-lg border border-zinc-200 dark:border-zinc-700 p-4">
      {(title || right) && (
        <div className="flex flex-wrap items-center justify-between gap-2 mb-1">
          <h3 className="text-[11px] font-semibold uppercase tracking-wide text-zinc-500 dark:text-zinc-400">
            {title}
            {hint && (
              <span className="ml-2 normal-case tracking-normal font-normal text-zinc-400 dark:text-zinc-500">
                {hint}
              </span>
            )}
          </h3>
          {right}
        </div>
      )}
      {place === null ? children : (
        <TableSlot.Provider value={slot}>
          <div hidden={place.shown}>{children}</div>
          <div ref={setSlot} />
        </TableSlot.Provider>
      )}
    </div>
  );
}
