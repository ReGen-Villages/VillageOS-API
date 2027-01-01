/** Shared by the operations page and the public pages a submitter opens, so a section cannot lay out one way
 *  for a planner and another for the person whose land it is about. */
import { useCallback, useEffect, useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { SCROLL_BAR_CLASS, type ResolveContext } from '@tendril-ui/tendril';
import type { DashboardSection } from '@tendril-ui/tendril';
import { sectionGrid } from '../../utils/gridLayout';
import { Bulletin } from './Bulletin';
import { PopUpsProvider, type PopUps } from './popUps';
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
  const [chosen, setChosen] = useState<{ thingId: string; label: string } | null>(null);
  const popUps = useMemo<PopUps>(
    () => ({ opened: chosen?.thingId ?? null, open: (thingId, label) => setChosen({ thingId, label }) }),
    [chosen],
  );
  const close = useCallback(() => setChosen(null), []);
  const onThePage = sections.filter((section) => section.popUpFor === undefined);
  const inThePopUp = sections.filter((section) => chosen !== null && section.popUpFor === chosen.thingId);
  if (onThePage.length === 0) return <>{whenEmpty}</>;

  const draw = (section: DashboardSection, i: number) => (
    <Section key={i} section={section} context={context} isWide={isWide} openDetail={openDetail} entityToChoose={entityToChoose} />
  );
  return (
    <PopUpsProvider value={popUps}>
      {onThePage.map(draw)}
      {chosen && inThePopUp.length > 0 && (
        <PopUp key={chosen.thingId} label={chosen.label} onClose={close}>
          {inThePopUp.map(draw)}
        </PopUp>
      )}
    </PopUpsProvider>
  );
}

function PopUp({ label, onClose, children }: { label: string; onClose: () => void; children: React.ReactNode }) {
  const { t } = useTranslation();
  const titleId = useId();
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  return (
    <div
      role="dialog"
      aria-labelledby={titleId}
      className="fixed inset-x-4 top-16 bottom-48 z-40 mx-auto max-w-5xl overflow-auto rounded-md border border-zinc-200 bg-white p-4 shadow-lg dark:border-zinc-800 dark:bg-zinc-900"
    >
      <div className="flex items-center justify-between">
        <h2 id={titleId} className="text-base font-bold">{label}</h2>
        <button type="button" onClick={onClose} className="px-2 py-1 text-sm text-zinc-600 dark:text-zinc-300">
          {t('common.close')}
        </button>
      </div>
      {children}
    </div>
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
  const scrolling = grid.gridAutoRows ? `overflow-auto ${SCROLL_BAR_CLASS}` : '';
  return (
    <div className="grid gap-3.5" style={{ gridTemplateColumns: grid.gridTemplateColumns, gridAutoRows: grid.gridAutoRows }}>
      {section.widgets.map((widget, i) => (
        <div key={i} className={`grid min-w-0 min-h-0 ${scrolling}`} style={grid.cells[i]}>
          <WidgetRenderer widget={widget} context={context} openDetail={openDetail} entityToChoose={entityToChoose} />
        </div>
      ))}
    </div>
  );
}
