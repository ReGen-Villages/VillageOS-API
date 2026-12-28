/** Drawn by the operations page and by a themed page's opened topic, so a bulletin turns its pages, holds its
 *  month and plays the same on both. */
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { DashboardSection, ResolveContext, Widget } from '@tendril-ui/tendril';
import { useReducedMotion } from '../../hooks/useReducedMotion';
import { BulletinMonth, type ShownMonth } from './widgets/bulletinMonth';
import { WidgetRenderer } from './widgets/WidgetRenderer';

const MONTH_STEP_MILLISECONDS = 1500;
const REST_MILLISECONDS = 6000;

type Shown = { page: number; month: number };

function listsADrawing(page: Widget | undefined): boolean {
  return (page?.overlays?.length ?? 0) > 0;
}

export function Bulletin({
  section,
  context,
  isWide,
  openDetail,
  entityToChoose,
}: {
  section: DashboardSection;
  context: ResolveContext;
  isWide: boolean;
  openDetail?: (thingId: string) => void;
  entityToChoose?: string;
}) {
  const { t } = useTranslation();
  const pages = section.widgets;
  const last = pages.length - 1;
  const [shown, setShown] = useState<Shown>({ page: 0, month: 1 });
  const [playing, setPlaying] = useState(false);
  const reducedMotion = useReducedMotion();
  // Play reads and moves the position here, so each step schedules the next without waiting for a render.
  const position = useRef(shown);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  useEffect(() => () => clearTimeout(timer.current), []);

  if (pages.length === 0) return null;
  const shownAt = Math.min(shown.page, last);
  const page = pages[shownAt];
  const backdrop = section.backdrop;

  const show = (next: Shown) => {
    position.current = next;
    setShown(next);
  };

  const pause = () => {
    clearTimeout(timer.current);
    setPlaying(false);
  };

  const play = () => {
    setPlaying(true);
    const step = () => {
      const { page: at, month } = position.current;
      const stepsMonths = listsADrawing(pages[at]);
      timer.current = setTimeout(() => {
        if (stepsMonths && month < 12) show({ page: at, month: month + 1 });
        else if (at < last) show({ page: at + 1, month: 1 });
        else {
          setPlaying(false);
          return;
        }
        step();
      }, stepsMonths ? MONTH_STEP_MILLISECONDS : REST_MILLISECONDS);
    };
    step();
  };

  const monthShown: ShownMonth = {
    month: shown.month,
    showMonth: (month) => show({ page: shownAt, month }),
    moving: playing && !reducedMotion,
    page,
  };
  const overMap = backdrop !== undefined && isWide;
  const control = 'rounded-md border border-zinc-300 px-2.5 py-1 hover:bg-zinc-100 disabled:cursor-not-allowed disabled:opacity-40 dark:border-zinc-600 dark:hover:bg-zinc-700';

  return (
    <BulletinMonth.Provider value={monthShown}>
      <div>
        {backdrop && (
          <div className={overMap ? 'h-[560px]' : 'h-72'}>
            <WidgetRenderer widget={backdrop} context={context} openDetail={openDetail} entityToChoose={entityToChoose} />
          </div>
        )}
        <div className={overMap ? 'relative mx-4 -mt-56 rounded-lg bg-white/90 p-3 shadow-lg dark:bg-zinc-900/90' : backdrop ? 'mt-3' : undefined}>
          <WidgetRenderer key={shownAt} widget={page} context={context} openDetail={openDetail} entityToChoose={entityToChoose} />
        </div>
        <div className="mt-3 flex items-center justify-between gap-3 text-[12px] text-zinc-600 dark:text-zinc-300">
          <button type="button" className={control} disabled={shownAt === 0} onClick={() => show({ page: shownAt - 1, month: shown.month })}>
            {t('widgets.bulletin.previous')}
          </button>
          <span aria-live="polite" className="tabular-nums">{t('widgets.bulletin.page', { page: shownAt + 1, total: pages.length })}</span>
          {backdrop && (
            <button type="button" className={control} onClick={playing ? pause : play}>
              {playing ? t('widgets.bulletin.pause') : t('widgets.bulletin.play')}
            </button>
          )}
          <button type="button" className={control} disabled={shownAt === last} onClick={() => show({ page: shownAt + 1, month: shown.month })}>
            {t('widgets.bulletin.next')}
          </button>
        </div>
      </div>
    </BulletinMonth.Provider>
  );
}
