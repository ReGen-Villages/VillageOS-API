/** Shared by the operations page and the public pages a submitter opens, so a section cannot lay out one way
 *  for a planner and another for the person whose land it is about. */
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ResolveContext, Widget } from '@tendril-ui/tendril';
import type { DashboardSection } from '@tendril-ui/tendril';
import { useReducedMotion } from '../../hooks/useReducedMotion';
import { sectionGrid } from '../../utils/gridLayout';
import { BulletinMonth, type ShownMonth } from './widgets/bulletinMonth';
import { WidgetRenderer } from './widgets/WidgetRenderer';

export function DashboardSections({
  sections,
  context,
  isWide,
  openDetail,
  entityToChoose,
  whenEmpty,
}: {
  sections: DashboardSection[];
  context: ResolveContext;
  isWide: boolean;
  openDetail?: (thingId: string) => void;
  /** The word for the compared entity while none is selected and several could be. */
  entityToChoose?: string;
  /** What to say where the specification lists no sections. Each page says it in its own words; drawing
   *  nothing is how a figure the analysis has not computed reads, so a page with nothing to draw at
   *  all cannot look the same as one whose figures came back empty. */
  whenEmpty: React.ReactNode;
}) {
  if (sections.length === 0) return <>{whenEmpty}</>;

  return (
    <>
      {sections.map((section, i) => (
        <Section key={i} section={section} context={context} isWide={isWide} openDetail={openDetail} entityToChoose={entityToChoose} />
      ))}
    </>
  );
}

function Section({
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
  return (
    <section className="mb-2">
      {section.title && (
        <div className="flex items-center gap-3 mt-6 mb-3">
          <h3 className="text-[12px] uppercase tracking-wider font-bold text-zinc-400 dark:text-zinc-500">{section.title}</h3>
          {section.hint && <span className="text-[11px] text-zinc-400 dark:text-zinc-500">{section.hint}</span>}
          <div className="flex-1 h-px bg-zinc-200 dark:bg-zinc-800" />
        </div>
      )}
      {section.layout === 'bulletin'
        ? <Bulletin section={section} context={context} isWide={isWide} openDetail={openDetail} entityToChoose={entityToChoose} />
        : <SectionGrid section={section} context={context} isWide={isWide} openDetail={openDetail} entityToChoose={entityToChoose} />}
    </section>
  );
}

type SectionProperties = {
  section: DashboardSection;
  context: ResolveContext;
  openDetail?: (thingId: string) => void;
  entityToChoose?: string;
};

function SectionGrid({ section, context, isWide, openDetail, entityToChoose }: SectionProperties & { isWide: boolean }) {
  const grid = sectionGrid(section, isWide);
  return (
    <div className="grid gap-3.5" style={{ gridTemplateColumns: grid.gridTemplateColumns, gridAutoRows: grid.gridAutoRows }}>
      {section.widgets.map((widget, i) => (
        <div key={i} className="grid min-w-0 min-h-0" style={grid.cells[i]}>
          <WidgetRenderer widget={widget} context={context} openDetail={openDetail} entityToChoose={entityToChoose} />
        </div>
      ))}
    </div>
  );
}

const MONTH_STEP_MILLISECONDS = 1500;
const REST_MILLISECONDS = 6000;

type Shown = { page: number; month: number };

function listsADrawing(page: Widget | undefined): boolean {
  return (page?.overlays?.length ?? 0) > 0;
}

function Bulletin({ section, context, isWide, openDetail, entityToChoose }: SectionProperties & { isWide: boolean }) {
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
