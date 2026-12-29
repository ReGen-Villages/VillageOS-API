import { useContext, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActionList,
  RecordForm,
  missingPartsOf,
  useBindings,
  type ResolveContext,
  type Row,
  type TableWidget,
  type Widget,
} from '@tendril-ui/tendril';
import { unimplementedWordsIn } from '../../../api/bindingVocabulary';
import { titleWhileNoEntityIsChosen, widgetNeedsOneEntity } from '../../../api/selectedEntity';
import { KpiCard } from './KpiCard';
import { Funnel } from './Funnel';
import { BulletChart } from './BulletChart';
import { Gantt } from './Gantt';
import { Leaderboard } from './Leaderboard';
import { VerdictList } from './VerdictList';
import { WorkingList } from './WorkingList';
import { ExceptionBar } from './ExceptionBar';
import { DataTable } from './DataTable';
import { ListDetail } from './ListDetail';
import { RangeBar } from './RangeBar';
import { BoxPlot } from './BoxPlot';
import { DepthProfile } from './DepthProfile';
import { Inputs } from './Inputs';
import { Pie } from './Pie';
import { ShareBoxes } from './ShareBoxes';
import { CheckList } from './CheckList';
import { CriteriaList } from './CriteriaList';
import { PolarShares } from './PolarShares';
import { DensityGrid } from './DensityGrid';
import { GridMap } from './GridMap';
import { PlacesMap } from './PlacesMap';
import { ProfileLine } from './ProfileLine';
import { RaisedSurface } from './RaisedSurface';
import { LineSeries } from './LineSeries';
import { Columns } from './Columns';
import { HistoryTable } from './HistoryTable';
import { Heatmap } from './Heatmap';
import { StackedShares } from './StackedShares';
import { DivergingBar } from './DivergingBar';
import { SmallMultiples } from './SmallMultiples';
import { SearchBox } from './SearchBox';
import { WidgetCard } from './WidgetCard';
import { MonthStrip } from './MonthStrip';
import { OverlayMap } from './OverlayMap';
import { answersOf } from '../cardFigures';
import { DrawnOutsideTheConsole } from '../drawnOutsideTheConsole';
import { widgetWordBindings, widgetWords } from '../widgetWords';

/** The only place that knows the widget union. */
export function WidgetRenderer({
  widget,
  context,
  openDetail,
  entityToChoose,
}: {
  widget: Widget;
  context: ResolveContext;
  openDetail?: (thingId: string) => void;
  /** The word for the compared entity while none is selected and several could be. */
  entityToChoose?: string;
}) {
  const missingParts = missingPartsOf(widget);
  if (missingParts.length > 0) return <UnknownWidget reason={{ kind: widget.type, missingParts }} />;
  // Asked before anything resolves, because a widget drawn from a question this build only half
  // understands shows a figure rather than a gap — and a figure is read as an answer.
  const unanswered = unimplementedWordsIn(widget);
  if (unanswered.length > 0) return <UnknownWidget reason={{ unanswered }} />;
  // An empty figure here would read as no value, when the value is only waiting for an entity.
  if (entityToChoose && widgetNeedsOneEntity(widget)) return <ChooseOneEntity title={titleWhileNoEntityIsChosen(widget)} label={entityToChoose} />;
  if (widget.figures !== undefined || widget.says !== undefined) return <WordedWidget widget={widget} context={context} openDetail={openDetail} />;

  return <DrawnWidget widget={widget} context={context} openDetail={openDetail} />;
}

/** Nothing is drawn while a figure is awaited, so no title shows a placeholder before the model has answered. */
function WordedWidget({ widget, context, openDetail }: { widget: Widget; context: ResolveContext; openDetail?: (thingId: string) => void }) {
  const { t, i18n } = useTranslation();
  const answers = answersOf(useBindings(widgetWordBindings(widget), context));
  if (answers === null) return null;
  const words = widgetWords(widget, answers, i18n.language, (first, last) => t('widgets.monthStrip.span', { first, last }));
  const drawn = { ...widget, title: words.title ?? undefined, hint: words.hint ?? undefined, figures: undefined, says: undefined } as Widget;
  return (
    <div>
      <DrawnWidget widget={drawn} context={context} openDetail={openDetail} />
      {words.says.map((sentence) => (
        <p key={sentence} className="mt-2 text-[13px] leading-relaxed text-zinc-700 dark:text-zinc-200">{sentence}</p>
      ))}
    </div>
  );
}

const SHOWN_ONLY_IN_THE_CONSOLE = {
  action: 'pageView.actionList',
  form: 'pageView.form',
  overlayMap: 'pageView.drawing',
  placesMap: 'pageView.drawing',
} as const;

const isShownOnlyInTheConsole = (type: string): type is keyof typeof SHOWN_ONLY_IN_THE_CONSOLE => type in SHOWN_ONLY_IN_THE_CONSOLE;

function DrawnWidget({ widget, context, openDetail }: { widget: Widget; context: ResolveContext; openDetail?: (thingId: string) => void }) {
  const { t } = useTranslation();
  const outsideTheConsole = useContext(DrawnOutsideTheConsole);
  const { type, title } = widget;
  if (outsideTheConsole && isShownOnlyInTheConsole(type)) {
    return (
      <WidgetCard title={title} hint={'hint' in widget ? widget.hint : undefined}>
        <p className="mt-2 text-[13px] leading-relaxed text-zinc-500 dark:text-zinc-400">{t(SHOWN_ONLY_IN_THE_CONSOLE[type])}</p>
      </WidgetCard>
    );
  }

  switch (widget.type) {
    case 'monthStrip':
      return <MonthStrip widget={widget} context={context} />;
    case 'overlayMap':
      return <OverlayMap widget={widget} context={context} />;
    case 'kpi':
      return <KpiCard widget={widget} context={context} openDetail={openDetail} />;
    case 'funnel':
      return <Funnel widget={widget} context={context} openDetail={openDetail} />;
    case 'bullet':
      return <BulletChart widget={widget} context={context} />;
    case 'gantt':
      return <Gantt widget={widget} context={context} />;
    case 'leaderboard':
      return <Leaderboard widget={widget} context={context} />;
    case 'verdict':
      return <VerdictList widget={widget} context={context} />;
    case 'working':
      return <WorkingList widget={widget} context={context} />;
    case 'exceptionBar':
      return <ExceptionBar widget={widget} context={context} />;
    case 'table':
      return <TableWidgetView widget={widget} context={context} openDetail={openDetail} />;
    case 'listDetail':
      return <ListDetail widget={widget} context={context} />;
    case 'rangeBar':
      return <RangeBar widget={widget} context={context} />;
    case 'boxPlot':
      return <BoxPlot widget={widget} context={context} />;
    case 'depthProfile':
      return <DepthProfile widget={widget} context={context} />;
    case 'pie':
      return <Pie widget={widget} context={context} />;
    case 'inputs':
      return <Inputs widget={widget} context={context} />;
    case 'shareBoxes':
      return <ShareBoxes widget={widget} context={context} />;
    case 'checkList':
      return <CheckList widget={widget} context={context} />;
    case 'criteriaList':
      return <CriteriaList widget={widget} context={context} />;
    case 'polarShares':
      return <PolarShares widget={widget} context={context} />;
    case 'densityGrid':
      return <DensityGrid widget={widget} context={context} />;
    case 'gridMap':
      return <GridMap widget={widget} context={context} />;
    case 'placesMap':
      return <PlacesMap widget={widget} context={context} />;
    case 'profileLine':
      return <ProfileLine widget={widget} context={context} />;
    case 'raisedSurface':
      return <RaisedSurface widget={widget} context={context} />;
    case 'lineSeries':
      return <LineSeries widget={widget} context={context} />;
    case 'columns':
      return <Columns widget={widget} context={context} />;
    case 'historyTable':
      return <HistoryTable widget={widget} context={context} />;
    case 'heatmap':
      return <Heatmap widget={widget} context={context} />;
    case 'stackedShares':
      return <StackedShares widget={widget} context={context} />;
    case 'divergingBar':
      return <DivergingBar widget={widget} context={context} />;
    case 'smallMultiples':
      return <SmallMultiples widget={widget} context={context} />;
    case 'action':
      return (
        <WidgetCard title={widget.title} hint={widget.hint}>
          <ActionList widget={widget} context={context} />
        </WidgetCard>
      );
    case 'form':
      return (
        <WidgetCard title={widget.title} hint={widget.hint}>
          <RecordForm widget={widget} context={context} />
        </WidgetCard>
      );
    default:
      return <UnknownWidget reason={{ unknownType: (widget as { type?: unknown }).type }} />;
  }
}

function ChooseOneEntity({ title, label }: { title?: string; label: string }) {
  const { t } = useTranslation();
  const sentence = useContext(DrawnOutsideTheConsole) ? 'pageView.askForOne' : 'widgets.chooseOneEntity';
  return (
    <WidgetCard title={title}>
      <p className="mt-2 text-[13px] leading-relaxed text-zinc-500 dark:text-zinc-400">{t(sentence, { label })}</p>
    </WidgetCard>
  );
}

/** The specification is model data, so it can name a kind misspelt or newer than this client, leave out a part its kind requires, or ask in words
 *  this client cannot answer; the view draws everything else and says what it left out, rather than leaving a
 *  gap an author cannot account for. */
function UnknownWidget({ reason }: {
  reason: { unknownType: unknown } | { unanswered: string[] } | { kind: string; missingParts: string[] };
}) {
  const { t } = useTranslation();
  // A specification can leave the word out as easily as misspell it, and either way the reader is owed a
  // sentence in their own language rather than a gap where the word would be.
  const named = (word: unknown) =>
    typeof word === 'string' && word !== '' ? word : t('widgets.unknown.noKind');
  const body = 'missingParts' in reason
    ? t('widgets.unknown.missingParts', { kind: reason.kind, parts: reason.missingParts.join(', ') })
    : 'unanswered' in reason
      ? t('widgets.unknown.unanswerable', { words: reason.unanswered.map(named).join(', ') })
      : t('widgets.unknown.body', { kind: named(reason.unknownType) });
  return (
    <WidgetCard title={t('widgets.unknown.title')}>
      <p className="mt-2 text-[13px] leading-relaxed text-zinc-500 dark:text-zinc-400">{body}</p>
    </WidgetCard>
  );
}

function TableWidgetView({
  widget,
  context,
  openDetail,
}: {
  widget: TableWidget;
  context: ResolveContext;
  openDetail?: (thingId: string) => void;
}) {
  const { t } = useTranslation();
  const [query, setQuery] = useState('');
  const onRowClick = widget.rowDetail && openDetail ? (row: Row) => openDetail(String(row.id)) : undefined;

  const searchBox = widget.searchable ? (
    <SearchBox value={query} onChange={setQuery} placeholder={t('widgets.table.searchPlaceholder')} className="bg-zinc-100 dark:bg-zinc-900/50 w-44" />
  ) : undefined;

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={searchBox}>
      <DataTable
        columns={widget.columns}
        rowsBinding={widget.rows}
        context={context}
        minWidth={widget.minWidth}
        sortKey={widget.sortKey}
        sortDirection={widget.sortDirection}
        visibleRows={widget.visibleRows}
        query={widget.searchable ? query : undefined}
        searchKeys={widget.searchKeys}
        onRowClick={onRowClick}
        markedWhere={widget.markedWhere}
        title={widget.title}
      />
    </WidgetCard>
  );
}
