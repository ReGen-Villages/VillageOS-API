import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ColumnsWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { groupsByKey } from '@tendril-ui/tendril';
import { useElementWidth } from '../../../hooks/useElementWidth';
import { WidgetCard } from './WidgetCard';
import { AxisUnit, ChartLegend, ChartTooltip, HistoryWindow, MonthColumn, SeriesTable, ValueGridlines } from './chartChrome';
import { frameOf } from './chartFrame';
import { groupNamesOf, inPlatformOrder } from './historySeries';
import { formatNumber } from './format';
import { useChartBindings } from './useChartBindings';
import { useReportDrawsNothing } from './smallPicture';

const WIDEST_BAR = 24;

type Series = { label: string; colour: string; groups: Map<string, number> };
type Part = { label: string; colour: string; value: number; from: number; to: number };

function stackedAt(key: string, series: Series[]): Part[] {
  let top = 0;
  let bottom = 0;
  return series.flatMap(({ label, colour, groups }) => {
    const value = groups.get(key);
    if (value === undefined) return [];
    const from = value < 0 ? bottom : top;
    const to = from + value;
    if (value < 0) bottom = to;
    else top = to;
    return [{ label, colour, value, from, to }];
  });
}

export function Columns({ widget, context }: { widget: ColumnsWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [measure, measuredWidth] = useElementWidth();
  const [active, setActive] = useState<string | null>(null);

  const resolved = useChartBindings(widget.series.map((entry) => entry.value), context);
  const series = widget.series
    .map((entry, at) => ({
      label: entry.label, colour: entry.colour ?? `var(--series-${at + 1})`, groups: groupsByKey(resolved[at]?.value ?? null),
    }))
    .filter((entry) => entry.groups.size > 0);
  const window = widget.series[0]?.value;
  const nameOf = groupNamesOf(window, i18n.language);
  const columns = inPlatformOrder(new Set(series.flatMap((entry) => [...entry.groups.keys()])))
    .map((key) => ({ key, name: nameOf(key), parts: stackedAt(key, series) }));
  useReportDrawsNothing(columns.length === 0);

  const ends = columns.flatMap((column) => column.parts.map((part) => part.to));
  const lowest = Math.min(0, ...ends);
  const highest = Math.max(0, ...ends);
  const { width, height, plotTop, plotBottom, plotLeft, plotRight, y, ticks } =
    frameOf(measuredWidth, lowest === highest ? [0, 1] : [lowest, highest]);
  const slotWidth = (plotRight - plotLeft) / Math.max(1, columns.length);
  const centreOf = (at: number) => plotLeft + slotWidth * (at + 0.5);
  const barWidth = Math.min(WIDEST_BAR, slotWidth * 0.6);
  const stacks = widget.series.length > 1;
  const figure = (value: number | undefined) =>
    value === undefined ? '—' : `${formatNumber(value, widget.format)}${widget.unit ? ` ${widget.unit}` : ''}`;
  const readOut = (part: Part) => (stacks ? `${part.label} ${figure(part.value)}` : figure(part.value));
  const shownAt = columns.findIndex((column) => column.key === active);

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={<HistoryWindow binding={window} context={context} />}>
      <div ref={measure} className="relative mt-2">
        <svg
          width={width}
          height={height}
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={widget.title ?? ''}
          className="block max-w-full"
        >
          <ValueGridlines ticks={ticks} y={y} left={plotLeft} right={plotRight} format={widget.format} />
          <AxisUnit unit={widget.unit} left={plotLeft} plotBottom={plotBottom} />
          <line data-mark="baseline" x1={plotLeft} x2={plotRight} y1={y(0)} y2={y(0)} stroke="var(--chart-axis)" strokeWidth={1} />
          {columns.map((column, at) => (
            <MonthColumn
              key={column.key}
              monthKey={column.key}
              centre={centreOf(at)}
              markWidth={barWidth}
              plotTop={plotTop}
              plotBottom={plotBottom}
              name={column.name}
              readOut={`${column.name}: ${column.parts.map(readOut).join(', ')}`}
              active={active === column.key}
              onActive={(on) => setActive(on ? column.key : null)}
            >
              {column.parts.map((part) => (
                <rect
                  key={part.label}
                  data-column={column.key}
                  data-part={part.label}
                  x={centreOf(at) - barWidth / 2}
                  y={Math.min(y(part.from), y(part.to))}
                  width={barWidth}
                  height={Math.abs(y(part.to) - y(part.from))}
                  fill={part.colour}
                />
              ))}
            </MonthColumn>
          ))}
        </svg>
        {shownAt >= 0 && (
          <ChartTooltip left={centreOf(shownAt)} top={plotTop} width={width} title={columns[shownAt].name}>
            {columns[shownAt].parts.map((part) => (
              <div key={part.label} className="font-semibold tabular-nums">{readOut(part)}</div>
            ))}
          </ChartTooltip>
        )}
      </div>
      {stacks && (
        <ChartLegend>
          {series.map((entry) => (
            <li key={entry.label} className="inline-flex items-center gap-1.5">
              <i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: entry.colour }} aria-hidden="true" />
              {entry.label}
            </li>
          ))}
        </ChartLegend>
      )}
      <SeriesTable
        caption={widget.title ?? ''}
        columns={series.map((entry) => entry.label)}
        rows={columns.map((column) => ({ name: column.name, cells: series.map((entry) => figure(entry.groups.get(column.key))) }))}
      />
    </WidgetCard>
  );
}
