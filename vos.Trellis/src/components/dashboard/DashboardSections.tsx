/** Shared by the operations page and the public pages a submitter opens, so a section cannot lay out one way
 *  for a planner and another for the person whose land it is about. */
import type { ResolveContext } from '@tendril-ui/tendril';
import type { DashboardSection } from '@tendril-ui/tendril';
import { sectionGrid } from '../../utils/gridLayout';
import { Bulletin } from './Bulletin';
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
