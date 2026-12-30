import { asNumber, asRows, nullableNumber, resolveBinding, scaledRows, type BindingResult, type ResolveContext } from '../api/dashboardApi';
import { missingPartsOf, slotsOf } from '../api/pageSelector';
import { BASE_LANGUAGE } from '../i18n/languages';
import type { Binding, NumberFormat, TableColumn, Widget } from '../types/dashboard';
import { figureText, originLines, leverSentence, verdictReadings, workingRuns, type OriginLine, type WorkingRun } from './figureReadings';
import { MOST_CELLS_A_MAP_DRAWS, cellsIn, gridOf } from '../utils/gridValue';
import { formatNumberIn } from './formatNumber';
import { cellCountWords, cellWords, gridLegend, raisedSurfaceRange, type GridLegend, type SurfaceRange } from './gridReading';
import { placesMapReading, type PlacesMapReading } from './placesMap';
import { profileFigures, profilePoints, profileSpanOf, profileWords, type ProfileFigures } from './profileReading';

interface Titled {
  title?: string;
}

type Slot = { kind: string; result: BindingResult };

type PeriodColumn = { label: string; unit?: string; periods: { key: string; value: number | null; worded: string }[] };

type WidgetReading =
  | (Titled & { type: 'kpi'; value: BindingResult; worded: string; unit?: string; origin: OriginLine[] })
  | (Titled & {
      type: 'verdict';
      rows: { label: string; verdicts: { state: string; sentence: string; levers: string[] }[] }[];
    })
  | (Titled & {
      type: 'working';
      rows: { label: string; value: number | null; worded: string; unit?: string; runs: WorkingRun[] }[];
    })
  | (Titled & {
      type: 'profileLine';
      span: { from: number; to: number } | null;
      figures: ProfileFigures | null;
      worded: Record<keyof ProfileFigures, string> | null;
    })
  | (Titled & { type: 'historyTable'; columns: PeriodColumn[] })
  | (Titled & { type: 'monthStrip'; columns: PeriodColumn[]; slots: Slot[] })
  | (Titled & {
      type: 'gridMap';
      slots: Slot[];
      cells: number | null;
      drawn: boolean;
      legend: GridLegend | null;
      worded: { cells: string; most: string; legend: Record<keyof GridLegend, string> | null } | null;
    })
  | (Titled & { type: 'placesMap'; slots: Slot[] } & PlacesMapReading)
  | (Titled & {
      type: 'raisedSurface';
      slots: Slot[];
      cells: number | null;
      tabled: boolean;
      range: SurfaceRange | null;
      worded: { cells: string; most: string; range: Record<keyof SurfaceRange, string> | null } | null;
    })
  | (Titled & { type: Widget['type']; columns?: TableColumn[]; slots: Slot[]; missingParts?: string[] });

async function bindingsRead(bindings: Binding[], context: ResolveContext): Promise<Slot[]> {
  const slots = [];
  for (const binding of bindings) slots.push({ kind: binding.kind, result: await resolveBinding(binding, context) });
  return slots;
}

const slotsRead = (widget: Widget, context: ResolveContext): Promise<Slot[]> => bindingsRead(slotsOf(widget), context);

async function periodColumn(
  { label, value, format, unit, scale }: { label: string; value: Binding; format?: NumberFormat; unit?: string; scale?: number }, context: ResolveContext,
): Promise<PeriodColumn> {
  const periods = asRows(scaledRows(await resolveBinding(value, context), scale)).map((row) => {
    const figure = nullableNumber(row.value);
    return { key: String(row.key), value: figure, worded: formatNumberIn(figure, format, context.language ?? BASE_LANGUAGE) };
  });
  return { label, ...(unit ? { unit } : {}), periods };
}

/**
 * One widget read out for a reader with no screen. A widget that shows a figure comes back worded as
 * the console words it, from the same functions, and so does each period of a table of history questions
 * or of a month strip.
 * Any other widget draws a chart or a table, which no sentence stands for, so it comes back as what each of
 * its bindings resolved to, with the columns a table declares.
 */
export async function readWidget(widget: Widget, context: ResolveContext): Promise<WidgetReading> {
  const language = context.language ?? BASE_LANGUAGE;
  const titled: Titled = widget.title !== undefined ? { title: widget.title } : {};
  const missingParts = missingPartsOf(widget);
  if (missingParts.length > 0) return { ...titled, type: widget.type, slots: [], missingParts };
  switch (widget.type) {
    case 'kpi': {
      const value = await resolveBinding(widget.value, context);
      const origin = widget.origin ? asRows(await resolveBinding(widget.origin, context)) : [];
      const isAWord = typeof value === 'string' && value !== '';
      return {
        ...titled,
        type: 'kpi',
        value,
        worded: figureText(value, widget.format, language),
        ...(widget.unit && !isAWord ? { unit: widget.unit } : {}),
        origin: originLines(origin),
      };
    }
    case 'verdict': {
      const rows = [];
      for (const row of widget.rows) {
        const verdicts = verdictReadings(row, asRows(await resolveBinding(row.verdicts, context)), language);
        rows.push({
          label: row.label,
          verdicts: verdicts.map((verdict) => ({ state: verdict.state, sentence: verdict.sentence, levers: verdict.levers.map(leverSentence) })),
        });
      }
      return { ...titled, type: 'verdict', rows };
    }
    case 'working': {
      const rows = [];
      for (const row of widget.rows) {
        const value = asNumber(await resolveBinding(row.value, context));
        rows.push({
          label: row.label,
          value,
          worded: formatNumberIn(value, row.format, language),
          ...(row.unit ? { unit: row.unit } : {}),
          runs: workingRuns(asRows(await resolveBinding(row.working, context)), language),
        });
      }
      return { ...titled, type: 'working', rows };
    }
    case 'historyTable': {
      const columns = [];
      for (const series of widget.series) columns.push(await periodColumn(series, context));
      return { ...titled, type: 'historyTable', columns };
    }
    case 'monthStrip': {
      const { value, low, note, format, unit, scale } = widget;
      const columns = [await periodColumn({ label: 'value', value, format, unit, scale }, context)];
      if (low) columns.push(await periodColumn({ label: 'low', value: low, format, unit, scale }, context));
      if (note) columns.push(await periodColumn({ label: 'note', ...note }, context));
      const worded = [value, low, note?.value];
      return { ...titled, type: 'monthStrip', columns, slots: await bindingsRead(slotsOf(widget).filter((binding) => !worded.includes(binding)), context) };
    }
    case 'profileLine': {
      const points = profilePoints(await resolveBinding(widget.profile, context));
      const span = widget.span
        ? profileSpanOf(await resolveBinding(widget.span.from, context), await resolveBinding(widget.span.to, context))
        : null;
      const figures = points ? profileFigures(points, span) : null;
      return {
        ...titled,
        type: 'profileLine',
        span,
        figures,
        worded: figures ? profileWords(figures, widget.format, widget.unit, language) : null,
      };
    }
    case 'gridMap': {
      const slots = await slotsRead(widget, context);
      const grid = gridOf(slots[0]?.result);
      const legend = grid ? gridLegend(grid, widget) : null;
      const worded = (value: number) => cellWords(value, widget.format, widget.unit, language);
      return {
        ...titled,
        type: 'gridMap',
        slots,
        cells: grid ? cellsIn(grid) : null,
        drawn: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
        legend,
        worded: grid
          ? { ...cellCountWords(grid, language), legend: legend ? { floor: worded(legend.floor), ceiling: worded(legend.ceiling) } : null }
          : null,
      };
    }
    case 'placesMap': {
      const slots = await slotsRead(widget, context);
      return { ...titled, type: 'placesMap', slots, ...placesMapReading(widget, slots.map((slot) => slot.result)) };
    }
    case 'raisedSurface': {
      const slots = await slotsRead(widget, context);
      const grid = gridOf(slots[0]?.result);
      const range = grid ? raisedSurfaceRange(grid) : null;
      const worded = (value: number) => cellWords(value, widget.format, widget.unit, language);
      return {
        ...titled,
        type: 'raisedSurface',
        slots,
        cells: grid ? cellsIn(grid) : null,
        tabled: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
        range,
        worded: grid
          ? { ...cellCountWords(grid, language), range: range ? { lowest: worded(range.lowest), highest: worded(range.highest) } : null }
          : null,
      };
    }
    default: {
      const slots = await slotsRead(widget, context);
      return { ...titled, type: widget.type, ...('columns' in widget && widget.columns ? { columns: widget.columns } : {}), slots };
    }
  }
}
