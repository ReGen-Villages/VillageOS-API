import { asNumber, asRows, type ResolveContext } from '../api/dashboardApi';
import { missingPartsOf } from '../api/pageSelector';
import { chartWordsIn, filledIn } from '../i18n/chartWords';
import { BASE_LANGUAGE } from '../i18n/languages';
import type { Binding, NumberFormat, Widget } from '../types/dashboard';
import { MOST_CELLS_A_MAP_DRAWS, cellsIn, gridOf } from '../utils/gridValue';
import {
  answerTo, periodFigures, periodSeries, readBoxPlot, readBullet, readCheckList, readColumns, readCriteriaList, readDensityGrid, readDepthProfile,
  readDivergingBar, readFunnel, readHeatmap, readInputs, readLeaderboard, readLineSeries, readListDetail, readPie, readPolarShares, readRangeBar,
  readShareBoxes, readSmallMultiples, readStackedShares, slotsBeside, slotsWithTheRowsFilled, type DrawnSeries, type ReadingContext, type Slot,
} from './drawnFigures';
import { figureText, originLines, leverSentence, verdictReadings, workingRuns } from './figureReadings';
import { formatNumberIn } from './formatNumber';
import { cellCountWords, cellWords, gridLegend, raisedSurfaceRange } from './gridReading';
import { placesMapReading } from './placesMap';
import { profileFigures, profilePoints, profileSpanOf, profileWords } from './profileReading';
import { widgetWordBindings, widgetWords } from './widgetWords';

type Drawn<Kind extends Widget['type']> = Extract<Widget, { type: Kind }>;

async function readKpi(widget: Drawn<'kpi'>, context: ReadingContext, language: string) {
  const value = await answerTo(widget.value, context);
  const isAWord = typeof value === 'string' && value !== '';
  return {
    value,
    worded: figureText(value, widget.format, language),
    ...(widget.unit && !isAWord ? { unit: widget.unit } : {}),
    origin: originLines(asRows(await answerTo(widget.origin, context))),
  };
}

async function readVerdict(widget: Drawn<'verdict'>, context: ReadingContext, language: string) {
  const rows = [];
  for (const row of widget.rows) {
    const verdicts = verdictReadings(row, asRows(await answerTo(row.verdicts, context)), language);
    rows.push({
      label: row.label,
      verdicts: verdicts.map((verdict) => ({ state: verdict.state, sentence: verdict.sentence, levers: verdict.levers.map(leverSentence) })),
    });
  }
  return { rows };
}

async function readWorking(widget: Drawn<'working'>, context: ReadingContext, language: string) {
  const rows = [];
  for (const row of widget.rows) {
    const value = asNumber(await answerTo(row.value, context));
    rows.push({
      label: row.label,
      value,
      worded: formatNumberIn(value, row.format, language),
      ...(row.unit ? { unit: row.unit } : {}),
      runs: workingRuns(asRows(await answerTo(row.working, context)), language),
    });
  }
  return { rows };
}

async function periodColumn(
  { label, value, format, unit, scale }: { label: string; value: Binding; format?: NumberFormat; unit?: string; scale?: number },
  context: ReadingContext, language: string,
) {
  return { label, ...(unit ? { unit } : {}), periods: periodFigures(await answerTo(value, context), { scale, format }, language) };
}

async function readHistoryTable(widget: Drawn<'historyTable'>, context: ReadingContext, language: string) {
  const columns = [];
  for (const series of widget.series) columns.push(await periodColumn(series, context, language));
  return { columns };
}

async function readMonthStrip(widget: Drawn<'monthStrip'>, context: ReadingContext, language: string) {
  const { value, low, note, format, unit, scale } = widget;
  const columns = [await periodColumn({ label: 'value', value, format, unit, scale }, context, language)];
  if (low) columns.push(await periodColumn({ label: 'low', value: low, format, unit, scale }, context, language));
  if (note) columns.push(await periodColumn({ label: 'note', ...note }, context, language));
  return { columns, slots: await slotsBeside(widget, [value, low, note?.value], context) };
}

async function readProfileLine(widget: Drawn<'profileLine'>, context: ReadingContext, language: string) {
  const points = profilePoints(await answerTo(widget.profile, context));
  const span = widget.span
    ? profileSpanOf(await answerTo(widget.span.from, context), await answerTo(widget.span.to, context))
    : null;
  const figures = points ? profileFigures(points, span) : null;
  return { span, figures, worded: figures ? profileWords(figures, widget.format, widget.unit, language) : null };
}

async function readGridMap(widget: Drawn<'gridMap'>, context: ReadingContext, language: string) {
  const slots = await slotsBeside(widget, [], context);
  const grid = gridOf(slots[0]?.result);
  const legend = grid ? gridLegend(grid, widget) : null;
  const worded = (value: number) => cellWords(value, widget.format, widget.unit, language);
  return {
    slots,
    cells: grid ? cellsIn(grid) : null,
    drawn: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
    legend,
    worded: grid
      ? { ...cellCountWords(grid, language), legend: legend ? { floor: worded(legend.floor), ceiling: worded(legend.ceiling) } : null }
      : null,
  };
}

async function readPlacesMap(widget: Drawn<'placesMap'>, context: ReadingContext) {
  const slots = await slotsBeside(widget, [], context);
  return { slots, ...placesMapReading(widget, slots.map((slot) => slot.result)) };
}

async function readRaisedSurface(widget: Drawn<'raisedSurface'>, context: ReadingContext, language: string) {
  const slots = await slotsBeside(widget, [], context);
  const grid = gridOf(slots[0]?.result);
  const range = grid ? raisedSurfaceRange(grid) : null;
  const worded = (value: number) => cellWords(value, widget.format, widget.unit, language);
  return {
    slots,
    cells: grid ? cellsIn(grid) : null,
    tabled: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
    range,
    worded: grid
      ? { ...cellCountWords(grid, language), range: range ? { lowest: worded(range.lowest), highest: worded(range.highest) } : null }
      : null,
  };
}

async function readTable(widget: Drawn<'table'>, context: ReadingContext) {
  return { ...(widget.columns ? { columns: widget.columns } : {}), slots: await slotsWithTheRowsFilled(widget, widget.columns ?? [], [], context) };
}

async function readAsAnswered(widget: Widget, context: ReadingContext) {
  return { slots: await slotsBeside(widget, [], context) };
}

/** What each kind of widget draws. A kind left out does not compile; `readAsAnswered` is for one that writes no figure. */
const READINGS = {
  kpi: readKpi,
  funnel: readFunnel,
  bullet: readBullet,
  table: readTable,
  listDetail: readListDetail,
  gantt: readAsAnswered,
  leaderboard: readLeaderboard,
  verdict: readVerdict,
  working: readWorking,
  exceptionBar: readAsAnswered,
  rangeBar: readRangeBar,
  boxPlot: readBoxPlot,
  depthProfile: readDepthProfile,
  polarShares: readPolarShares,
  pie: readPie,
  inputs: readInputs,
  shareBoxes: readShareBoxes,
  checkList: readCheckList,
  criteriaList: readCriteriaList,
  densityGrid: readDensityGrid,
  gridMap: readGridMap,
  placesMap: readPlacesMap,
  profileLine: readProfileLine,
  raisedSurface: readRaisedSurface,
  lineSeries: readLineSeries,
  columns: readColumns,
  historyTable: readHistoryTable,
  monthStrip: readMonthStrip,
  overlayMap: readAsAnswered,
  heatmap: readHeatmap,
  stackedShares: readStackedShares,
  divergingBar: readDivergingBar,
  smallMultiples: readSmallMultiples,
  action: readAsAnswered,
  form: readAsAnswered,
} satisfies { [Kind in Widget['type']]: (widget: Drawn<Kind>, context: ReadingContext, language: string) => Promise<object> };

type FiguresRead = Awaited<ReturnType<(typeof READINGS)[Widget['type']]>>;
type AnyReading = (widget: Widget, context: ReadingContext, language: string) => Promise<FiguresRead>;

interface WordsAround {
  title?: string;
  /** The sentences under the widget, each with its figures filled in. */
  says?: string[];
  /** The figures a map's tag is written from, a series for each, under the sentence naming them. */
  tag?: { reads: string; series: DrawnSeries[] }[];
}

type WidgetReading = WordsAround & { type: Widget['type'] } & (FiguresRead | { slots: Slot[]; missingParts: string[] });

async function titleAndSentences(widget: Widget, context: ReadingContext, language: string): Promise<WordsAround> {
  if (widget.figures === undefined && widget.says === undefined) return widget.title !== undefined ? { title: widget.title } : {};
  const answers = [];
  for (const binding of widgetWordBindings(widget)) answers.push(await answerTo(binding, context));
  const { title, says } = widgetWords(widget, answers, language, (first, last) => filledIn(chartWordsIn(language).monthSpan, { first, last }));
  return { ...(title !== null ? { title } : {}), ...(says.length > 0 ? { says } : {}) };
}

async function tagRead(widget: Widget, context: ReadingContext): Promise<WordsAround> {
  if (!widget.overlayTag) return {};
  const tag = [];
  for (const { wordingKey, figures } of widget.overlayTag)
    tag.push({ reads: wordingKey, series: await periodSeries(figures.map(({ key, ...figure }) => ({ label: key, ...figure })), context) });
  return { tag };
}

/**
 * One widget read out for a reader with no screen. Each figure comes back as the page writes it, by the name of
 * its series and with its unit, from the same functions the console draws it with. `slots` holds what the
 * widget's other bindings resolved to, and the rows a chart is drawn from, which name their Things.
 */
export async function readWidget(widget: Widget, pageContext: ResolveContext): Promise<WidgetReading> {
  const { type } = widget;
  const language = pageContext.language ?? BASE_LANGUAGE;
  const missingParts = missingPartsOf(widget);
  if (missingParts.length > 0) return { ...(widget.title !== undefined ? { title: widget.title } : {}), type, slots: [], missingParts };
  const context: ReadingContext = { ...pageContext, answers: new Map() };
  const readings: Partial<Record<string, AnyReading>> = READINGS as Record<Widget['type'], AnyReading>;
  // A page can name a kind of widget that a later build declares.
  const read = readings[type] ?? readAsAnswered;
  return {
    ...await titleAndSentences(widget, context, language),
    ...await tagRead(widget, context),
    type,
    ...await read(widget, context, language),
  };
}
