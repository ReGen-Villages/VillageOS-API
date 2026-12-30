import { asNumber, asRows, nullableNumber, resolveBinding, scaledRows, type BindingResult, type ResolveContext, type Row } from '../api/dashboardApi';
import { reasonsOn, slotsOf, thingOfField } from '../api/pageSelector';
import { choiceOn, inputOn } from '../api/studyInputs';
import { chartWordsIn, filledIn } from '../i18n/chartWords';
import { BASE_LANGUAGE } from '../i18n/languages';
import { wordsInLanguage } from '../i18n/termWording';
import type { Binding, BoxSeries, ListDetailColumnField, ListDetailField, NumberFormat, RangeSeries, TableColumn, Widget } from '../types/dashboard';
import { propertyReference } from '../utils/propertyMapper';
import { answeredRanges, groupsByKey, rowLabel, sharesOfClasses } from './chartGroups';
import {
  countedClasses, densityCells, densityCellWidth, drawsARoseAMonth, percentKept, pieNotUsed, pieParts, rankedByScore, roseCellsById,
  roseClasses, roseHours, roseShares, shareInRose, shareOfHundred,
} from './chartShares';
import { answerWords, verdictReadings } from './figureReadings';
import { figuresSentence } from './figuresSentence';
import { filledCell } from './filledCell';
import { formatNumberIn } from './formatNumber';
import {
  answersTo, checkListGroupName, checkListItems, criteriaInOrder, inputName, inputText, statesAnswering,
} from './listedItems';

/** `value` is the number `worded` is written from, so 25% has the value 0.25. */
export interface DrawnFigure {
  key: string;
  label?: string;
  value: number | boolean | string | null;
  worded: string;
}

export interface DrawnSeries {
  label: string;
  unit?: string;
  figures: DrawnFigure[];
}

export type Slot = { kind: string; result: BindingResult };

/** Holds what one widget's bindings answered, so a binding read for its figures and given beside them is asked once. */
export interface ReadingContext extends ResolveContext {
  answers: Map<Binding, Promise<BindingResult>>;
}

type Drawn<Kind extends Widget['type']> = Extract<Widget, { type: Kind }>;
type Written = { label: string; format?: NumberFormat; unit?: string };
type PeriodSeries = Written & { value: Binding | undefined; annual?: Binding; scale?: number };

/** A box plot's five figures from the bottom up, the order its table reads them in. */
export const BOX_PLOT_PARTS = ['whiskerLow', 'boxLow', 'median', 'boxHigh', 'whiskerHigh'] as const satisfies readonly (keyof BoxSeries)[];
/** A range bar's seven statistics in the order its legend, its tooltip and its table read them: top down. */
export const RANGE_BAR_STATISTICS = [
  'recordedHigh', 'designHigh', 'averageHigh', 'mean', 'averageLow', 'designLow', 'recordedLow',
] as const satisfies readonly (keyof RangeSeries)[];
export const BULLET_FORMAT: NumberFormat = 'percent';

/** The percentile a part's binding asks for, where its last step states one as a number. */
export function percentileOf(binding: Binding | undefined): number | null {
  if (binding?.kind !== 'history') return null;
  const last = binding.steps.at(-1);
  return last?.function === 'Percentile' && typeof last.percentile === 'number' ? last.percentile : null;
}

const languageOf = (context: ReadingContext): string => context.language ?? BASE_LANGUAGE;

export async function answerTo(binding: Binding | undefined, context: ReadingContext): Promise<BindingResult> {
  if (!binding) return null;
  const answer = context.answers.get(binding) ?? resolveBinding(binding, context);
  context.answers.set(binding, answer);
  return answer;
}

async function bindingsRead(bindings: Binding[], context: ReadingContext): Promise<Slot[]> {
  const slots = [];
  for (const binding of bindings) slots.push({ kind: binding.kind, result: await answerTo(binding, context) });
  return slots;
}

/** What each binding a widget declares resolved to, without those in `read`, whose figures the reading gives
 *  as the page writes them, and without those its title, its sentences and its tag are written from. */
export function slotsBeside(widget: Widget, read: readonly (Binding | undefined)[], context: ReadingContext): Promise<Slot[]> {
  const given = new Set<Binding | undefined>([
    ...read,
    ...(widget.figures ?? []).flatMap((figure) => [figure.value, figure.months?.atOrAbove, figure.months?.below]),
    ...(widget.overlayTag ?? []).flatMap((sentence) => sentence.figures.map((figure) => figure.value)),
  ]);
  return bindingsRead(slotsOf(widget).filter((binding) => !given.has(binding)), context);
}

type FilledColumn = Pick<TableColumn, 'key' | 'fill'>;

/** A row holds an inherited text twice, under its name and under its full path. */
function rowWithItsWordsFilled(row: Row, columns: readonly FilledColumn[]): Row {
  const filled = { ...row };
  for (const { key, fill } of columns) {
    if (!fill) continue;
    const { name } = propertyReference(key);
    for (const [reference, text] of Object.entries(row)) {
      if (typeof text === 'string' && propertyReference(reference).name === name) filled[reference] = filledCell(text, row, fill);
    }
  }
  return filled;
}

export async function slotsWithTheRowsFilled(
  widget: Drawn<'table' | 'listDetail'>, columns: readonly FilledColumn[], read: readonly Binding[], context: ReadingContext,
): Promise<Slot[]> {
  const slots = await slotsBeside(widget, read, context);
  const rows = await answerTo(widget.rows, context);
  if (!columns.some(({ fill }) => fill)) return slots;
  return slots.map((slot) => (slot.result === rows ? { ...slot, result: asRows(rows).map((row) => rowWithItsWordsFilled(row, columns)) } : slot));
}

export function periodFigures(answer: BindingResult, { scale, format }: { scale?: number; format?: NumberFormat }, language: string) {
  return asRows(scaledRows(answer, scale)).map((row) => {
    const value = nullableNumber(row.value);
    return { key: String(row.key), value, worded: formatNumberIn(value, format, language) };
  });
}

const drawnSeries = ({ label, unit }: Written, figures: DrawnFigure[]): DrawnSeries => ({ label, ...(unit ? { unit } : {}), figures });

/** A series nothing was answered for is left out, as the chart leaves it out. */
export async function periodSeries(parts: readonly PeriodSeries[], context: ReadingContext): Promise<DrawnSeries[]> {
  const language = languageOf(context);
  const series = [];
  for (const part of parts) {
    const figures: DrawnFigure[] = periodFigures(await answerTo(part.value, context), part, language);
    const [annual] = groupsByKey(scaledRows(await answerTo(part.annual, context), part.scale)).values();
    if (annual !== undefined) figures.push({ key: 'annual', value: annual, worded: formatNumberIn(annual, part.format, language) });
    if (figures.length > 0) series.push(drawnSeries(part, figures));
  }
  return series;
}

async function periodChart(widget: Widget, parts: readonly PeriodSeries[], context: ReadingContext) {
  return {
    series: await periodSeries(parts, context),
    slots: await slotsBeside(widget, parts.flatMap((part) => [part.value, part.annual]), context),
  };
}

export const readLineSeries = (widget: Drawn<'lineSeries'>, context: ReadingContext) =>
  periodChart(widget, widget.series.map((entry) => ({ ...entry, format: widget.format, unit: widget.unit })), context);

export const readColumns = (widget: Drawn<'columns'>, context: ReadingContext) =>
  periodChart(widget, widget.series.map(({ label, value }) => ({ label, value, format: widget.format, unit: widget.unit })), context);

export const readSmallMultiples = (widget: Drawn<'smallMultiples'>, context: ReadingContext) =>
  periodChart(widget, [widget.bars, widget.line], context);

export function readRangeBar(widget: Drawn<'rangeBar'>, context: ReadingContext) {
  const words = chartWordsIn(languageOf(context)).rangeBar;
  return periodChart(widget, RANGE_BAR_STATISTICS.map((statistic) => ({
    label: words[statistic], value: widget.months?.[statistic], annual: widget.annual?.[statistic], format: widget.format, unit: widget.unit,
  })), context);
}

export function readBoxPlot(widget: Drawn<'boxPlot'>, context: ReadingContext) {
  const words = chartWordsIn(languageOf(context)).boxPlot;
  return periodChart(widget, BOX_PLOT_PARTS.map((part) => {
    const value = widget.months?.[part];
    const percentile = percentileOf(value);
    return {
      label: percentile === null ? words[part] : filledIn(words.percentile, { value: percentile }),
      value, annual: widget.annual?.[part], format: widget.format, unit: widget.unit,
    };
  }), context);
}

export async function readDivergingBar(widget: Drawn<'divergingBar'>, context: ReadingContext) {
  const language = languageOf(context);
  const words = chartWordsIn(language);
  const parts = [];
  for (const [side, beyond] of [[widget.up, words.above], [widget.down, words.below]] as const) {
    const threshold = asNumber(await answerTo(side.threshold, context));
    parts.push({
      label: threshold === null ? side.label : `${side.label} · ${filledIn(beyond, { threshold: formatNumberIn(threshold, undefined, language) })}`,
      value: side.value, format: widget.format, unit: widget.unit,
    });
  }
  return {
    series: await periodSeries(parts, context),
    slots: await slotsBeside(widget, [widget.up.value, widget.up.threshold, widget.down.value, widget.down.threshold], context),
  };
}

export async function readStackedShares(widget: Drawn<'stackedShares'>, context: ReadingContext) {
  const { counted } = widget;
  if (!counted)
    return periodChart(widget, widget.classes.map(({ label, share, annual }) => ({ label, value: share, annual, format: 'percent' as const })), context);
  const language = languageOf(context);
  const classes = countedClasses(
    counted, asRows(await answerTo(counted.groups, context)), groupsByKey(await answerTo(counted.counts, context)),
    groupsByKey(await answerTo(counted.annual, context)), language);
  const figure = (key: string, share: number): DrawnFigure => ({ key, value: share, worded: formatNumberIn(share, 'percent', language) });
  return {
    series: classes.map(({ label, groups, annual }) => drawnSeries({ label }, [
      ...[...groups].map(([month, share]) => figure(month, share)),
      ...(annual === undefined ? [] : [figure('annual', annual)]),
    ])),
    slots: await slotsBeside(widget, [counted.counts, counted.annual], context),
  };
}

/** The cells keep the platform's keys and hold no words of their own, because there can be one for every hour of a year. */
export async function readHeatmap(widget: Drawn<'heatmap'>, context: ReadingContext) {
  const language = languageOf(context);
  const answer = await answerTo(widget.value, context);
  const bounds = [];
  for (const bound of (widget.classes ?? []).flatMap((entry) => [entry.from, entry.to])) bounds.push({ value: await answerTo(bound, context) });
  const shares = sharesOfClasses(answeredRanges(widget.classes, bounds), groupsByKey(answer).values())
    .map(({ label, share }) => ({ key: label, value: share, worded: formatNumberIn(share, 'percent', language) }));
  return {
    ...(widget.unit ? { unit: widget.unit } : {}),
    cells: asRows(answer),
    ...(shares.length > 0 ? { series: [drawnSeries({ label: chartWordsIn(language).share }, shares)] } : {}),
    slots: await slotsBeside(widget, [widget.value], context),
  };
}

/** Each cell stands from `across` and `up`, one cell's width along each axis, with its percentage of all hours counted. */
export async function readDensityGrid(widget: Drawn<'densityGrid'>, context: ReadingContext) {
  const cells = densityCells(groupsByKey(await answerTo(widget.cells, context)));
  if (cells.length === 0) return { slots: await slotsBeside(widget, [], context) };
  return {
    grid: {
      across: { ...widget.across, cellWidth: densityCellWidth(widget.cells, 'across') },
      up: { ...widget.up, cellWidth: densityCellWidth(widget.cells, 'up') },
      unit: '%',
      cells: cells.map(({ across, up, share }) => ({ across, up, value: Math.round(share * 10_000) / 100 })),
    },
    slots: await slotsBeside(widget, [widget.cells], context),
  };
}

type Labelled = { id: string; label: string };

function figureOf({ id, label }: Labelled, value: number | null, format: NumberFormat | undefined, language: string): DrawnFigure {
  return { key: id, label, value, worded: formatNumberIn(value, format, language) };
}

export async function readPolarShares(widget: Drawn<'polarShares'>, context: ReadingContext) {
  const language = languageOf(context);
  const rows = asRows(await answerTo(widget.cells, context));
  if (widget.shareKey) {
    const figures = roseShares(rows, widget, widget.shareKey, language)
      .map((share) => figureOf(share, shareOfHundred(share.percent), 'percent1', language));
    return { series: [drawnSeries({ label: chartWordsIn(language).share }, figures)], slots: await slotsBeside(widget, [], context) };
  }
  const cells = roseCellsById(rows, widget, language);
  const byMonth = drawsARoseAMonth(widget.counts);
  const roses = roseHours(groupsByKey(await answerTo(widget.counts, context)), cells, byMonth);
  const series = roseClasses(cells).map(({ label, order }) => drawnSeries({ label }, roses.flatMap((rose) =>
    [...rose.hours.keys()].filter((bearing) => rose.hours.get(bearing)?.has(order)).sort((one, other) => one - other).map((bearing) =>
      figureOf({ id: byMonth ? `${rose.key},${bearing}` : String(bearing), label: `${bearing}°` }, shareInRose(rose, bearing, order), 'percent', language)))));
  return { series: series.filter(({ figures }) => figures.length > 0), slots: await slotsBeside(widget, [widget.counts], context) };
}

export async function readPie(widget: Drawn<'pie'>, context: ReadingContext) {
  const language = languageOf(context);
  const words = chartWordsIn(language);
  const parts = pieParts(asRows(await answerTo(widget.rows, context)), widget, language);
  const notUsed = pieNotUsed(parts);
  const shares = parts.map((part) => figureOf(
    { id: part.id, label: part.laidOver ? filledIn(words.laidOver, { part: part.label }) : part.label }, shareOfHundred(part.percent), 'percent1', language));
  if (notUsed > 0) shares.push(figureOf({ id: 'notUsed', label: words.notUsed }, shareOfHundred(notUsed), 'percent1', language));
  const measured = (label: 'amount' | 'whole') =>
    drawnSeries({ label, unit: widget.unit }, parts.map((part) => figureOf(part, part[label], widget.format, language)));
  return {
    series: [drawnSeries({ label: words.share }, shares), ...(widget.amountKey ? [measured('amount')] : []), ...(widget.wholeKey ? [measured('whole')] : [])],
    slots: await slotsBeside(widget, [], context),
  };
}

export async function readShareBoxes(widget: Drawn<'shareBoxes'>, context: ReadingContext) {
  const language = languageOf(context);
  const { amountKey, orderKey } = widget;
  const placeOf = (row: Row) => (orderKey === undefined ? null : nullableNumber(row[orderKey])) ?? Infinity;
  const boxes = asRows(await answerTo(widget.rows, context))
    .flatMap((row) => {
      const thing = context.index.byId.get(String(row.id));
      if (!thing) return [];
      return [{
        id: thing.Id, label: rowLabel(row, widget.labelKey, widget.wordingKey, language), place: placeOf(row),
        percent: nullableNumber(inputOn(thing, widget.property, context.index).inForce),
        amount: amountKey === undefined ? null : nullableNumber(row[amountKey]),
      }];
    })
    .sort((one, other) => (one.place === other.place ? 0 : one.place - other.place));
  return {
    series: [
      drawnSeries({ label: chartWordsIn(language).share }, boxes.map((box) => figureOf(box, shareOfHundred(box.percent), 'percent1', language))),
      ...(amountKey === undefined ? [] : [drawnSeries({ label: 'amount', unit: widget.unit }, boxes.map((box) => figureOf(box, box.amount, widget.format, language)))]),
    ],
    slots: await slotsBeside(widget, [], context),
  };
}

export async function readDepthProfile(widget: Drawn<'depthProfile'>, context: ReadingContext) {
  const language = languageOf(context);
  const { orderKey } = widget;
  const layers = asRows(await answerTo(widget.rows, context))
    .filter((row) => widget.parts.some((part) => nullableNumber(row[part.key]) !== null))
    .map((row, at) => ({
      row, id: String(row.id), label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
      place: orderKey === undefined ? at : nullableNumber(row[orderKey]) ?? Infinity,
    }))
    .sort((one, other) => (one.place === other.place ? 0 : one.place - other.place));
  return {
    series: widget.parts.map((part) => drawnSeries(
      { label: part.label, unit: widget.unit }, layers.map((layer) => figureOf(layer, nullableNumber(layer.row[part.key]), widget.format, language)))),
    slots: await slotsBeside(widget, [], context),
  };
}

export async function readBullet(widget: Drawn<'bullet'>, context: ReadingContext) {
  const language = languageOf(context);
  const series = [];
  for (const { label, value, format } of widget.rows) {
    const figure = asNumber(await answerTo(value, context));
    series.push(drawnSeries({ label }, [{ key: 'value', value: figure, worded: formatNumberIn(figure, format ?? BULLET_FORMAT, language) }]));
  }
  return { series, slots: await slotsBeside(widget, widget.rows.map((row) => row.value), context) };
}

export async function readFunnel(widget: Drawn<'funnel'>, context: ReadingContext) {
  const language = languageOf(context);
  const words = chartWordsIn(language);
  const counts: DrawnFigure[] = [];
  const kept: DrawnFigure[] = [];
  let before: number | null = null;
  for (const [at, { label, count }] of widget.stages.entries()) {
    const value = asNumber(await answerTo(count, context));
    counts.push({ key: label, value, worded: formatNumberIn(value, 'integer', language) });
    if (at > 0) {
      const percent = percentKept(value, before);
      kept.push({ key: label, value: shareOfHundred(percent), worded: percent === null ? '—' : filledIn(words.kept, { percent }) });
    }
    before = value;
  }
  return {
    series: [drawnSeries({ label: 'count' }, counts), ...(kept.length > 0 ? [drawnSeries({ label: 'kept' }, kept)] : [])],
    slots: await slotsBeside(widget, widget.stages.map((stage) => stage.count), context),
  };
}

export async function readLeaderboard(widget: Drawn<'leaderboard'>, context: ReadingContext) {
  const language = languageOf(context);
  const ranked = rankedByScore(asRows(await answerTo(widget.entities, context)), widget.metrics)
    .map(({ row, score }) => ({ row, score, id: String(row.id), label: String(row[widget.labelKey ?? 'name'] ?? row.name ?? '') }));
  return {
    series: [
      ...widget.metrics.map(({ key, label, format }) =>
        drawnSeries({ label }, ranked.map((entity) => figureOf(entity, nullableNumber(entity.row[key]), format, language)))),
      drawnSeries({ label: chartWordsIn(language).score }, ranked.map((entity) => figureOf(entity, entity.score, 'decimal1', language))),
    ],
    slots: await slotsBeside(widget, [], context),
  };
}

const isShownOn = (row: Row, { shownWhere }: ListDetailField): boolean => !shownWhere || row[shownWhere.key] === shownWhere.equals;
const isWrittenInItsFormat = (field: ListDetailField): field is ListDetailColumnField =>
  'key' in field && (field.numeric === true || field.render === 'agebar');

export async function readListDetail(widget: Drawn<'listDetail'>, context: ReadingContext) {
  const language = languageOf(context);
  const rows = asRows(await answerTo(widget.rows, context));
  const series = widget.detail.filter(isWrittenInItsFormat).map((field) => drawnSeries(
    { label: field.label ?? field.key, unit: field.unit },
    rows.filter((row) => isShownOn(row, field) && nullableNumber(row[field.key]) !== null).map((row) => figureOf(
      { id: String(row.id), label: rowLabel(row, widget.label.key, widget.label.wordingKey, language) }, nullableNumber(row[field.key]), field.format, language))));
  const sentences: { label?: string; sentence: string }[] = [];
  const written: Binding[] = [];
  for (const field of widget.detail) {
    if (!('figures' in field)) continue;
    const words: Record<string, string | null> = {};
    for (const [name, binding] of Object.entries(field.figures)) {
      written.push(binding);
      words[name] = answerWords(await answerTo(binding, context), field.format, language);
    }
    const sentence = field.wording && rows.some((row) => isShownOn(row, field)) ? figuresSentence(field.wording, words) : null;
    if (sentence !== null) sentences.push({ ...(field.label ? { label: field.label } : {}), sentence });
  }
  const columns = widget.detail.filter((field) => 'key' in field);
  return { series, ...(sentences.length > 0 ? { sentences } : {}), slots: await slotsWithTheRowsFilled(widget, columns, written, context) };
}

export async function readInputs(widget: Drawn<'inputs'>, context: ReadingContext) {
  const language = languageOf(context);
  const series = [];
  for (const field of widget.fields) {
    const thing = context.index.byId.get(String(await answerTo(thingOfField(field), context)));
    if (!thing) continue;
    if ('predicate' in field) {
      const { chosenId } = choiceOn(thing, field.predicate, context.index);
      const held = asRows(await answerTo(field.choicesFrom, context)).find((row) => row.id === chosenId);
      series.push(drawnSeries({ label: field.label }, [{
        key: thing.Id, value: held ? String(held.id) : null, worded: held ? rowLabel(held, 'name', 'wording', language) : '—',
      }]));
      continue;
    }
    const input = inputOn(thing, field.property, context.index);
    series.push(drawnSeries({ label: inputName(input, field.property, language), unit: wordsInLanguage(input.unit, language) }, [{
      key: thing.Id, value: typeof input.value === 'boolean' ? input.value : nullableNumber(input.value), worded: inputText(input, field.format, language),
    }]));
  }
  return { series, slots: await slotsBeside(widget, [], context) };
}

async function reasonsHeld(thingId: string, states: readonly string[] | undefined, format: NumberFormat | undefined, context: ReadingContext) {
  const verdicts = reasonsOn(thingId, states);
  return verdictReadings({ label: '', verdicts, format }, asRows(await answerTo(verdicts, context)), languageOf(context));
}

export async function readCheckList(widget: Drawn<'checkList'>, context: ReadingContext) {
  const language = languageOf(context);
  const drawn = checkListItems(asRows(await answerTo(widget.rows, context)), widget, context.index, language);
  const items = [];
  for (const group of widget.groups) {
    for (const { input, label, isIncluded } of drawn.filter((item) => item.group === group)) {
      const reasons = await reasonsHeld(input.thingId, widget.reasons, widget.format, context);
      items.push({
        key: input.thingId, label, group: checkListGroupName(group, context.index, language), included: isIncluded,
        reasons: reasons.map(({ sentence }) => sentence),
      });
    }
  }
  return { items, slots: await bindingsRead([widget.rows], context) };
}

export async function readCriteriaList(widget: Drawn<'criteriaList'>, context: ReadingContext) {
  const language = languageOf(context);
  const inOrder = criteriaInOrder(asRows(await answerTo(widget.rows, context)), widget);
  const judged = await answerTo(widget.judged, context);
  const held = judged === null ? [] : await reasonsHeld(String(judged), statesAnswering(inOrder, widget), widget.format, context);
  const reasons = new Map(held.map(({ state, sentence }) => [state, sentence]));
  return {
    criteria: inOrder.map((criterion) => ({
      key: String(criterion.id),
      label: rowLabel(criterion, widget.labelKey, widget.wordingKey, language),
      answers: answersTo(criterion, widget).flatMap((answer) => {
        const reason = reasons.get(String(answer.name));
        return reason === undefined ? [] : [{ result: rowLabel(answer, widget.resultKey, widget.resultKey, language), reason }];
      }),
    })),
    slots: await slotsBeside(widget, [], context),
  };
}
