import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ColumnsWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { useElementWidth } from '../../../hooks/useElementWidth';
import { WidgetCard } from './WidgetCard';
import { AxisUnit, ChartTooltip, HistoryWindow, MonthColumn, SeriesTable, ValueGridlines } from './chartChrome';
import { frameOf } from './chartFrame';
import { groupNamesOf, groupsByKey, windowOf } from './historySeries';
import { formatNumber } from './format';
import { useChartBindings } from './useChartBindings';
import { useReportDrawsNothing } from './smallPicture';

const WIDEST_BAR = 24;
const BAR_FILL = 'var(--series-1)';

export function Columns({ widget, context }: { widget: ColumnsWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [measure, measuredWidth] = useElementWidth();
  const [active, setActive] = useState<string | null>(null);

  const [resolved] = useChartBindings([widget.value], context);
  const nameOf = groupNamesOf(widget.value, i18n.language);
  const columns = [...groupsByKey(resolved?.value ?? null)].map(([key, value]) => ({ key, value, name: nameOf(key) }));
  useReportDrawsNothing(columns.length === 0);

  const values = columns.map((column) => column.value);
  const lowest = Math.min(0, ...values);
  const highest = Math.max(0, ...values);
  const { width, height, plotTop, plotBottom, plotLeft, plotRight, y, ticks } =
    frameOf(measuredWidth, lowest === highest ? [0, 1] : [lowest, highest]);
  const slotWidth = (plotRight - plotLeft) / Math.max(1, columns.length);
  const centreOf = (at: number) => plotLeft + slotWidth * (at + 0.5);
  const barWidth = Math.min(WIDEST_BAR, slotWidth * 0.6);
  const figure = (value: number) => `${formatNumber(value, widget.format)}${widget.unit ? ` ${widget.unit}` : ''}`;
  const shownAt = columns.findIndex((column) => column.key === active);

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={<HistoryWindow window={windowOf(widget.value)} />}>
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
              readOut={`${column.name}: ${figure(column.value)}`}
              active={active === column.key}
              onActive={(on) => setActive(on ? column.key : null)}
            >
              <rect
                data-column={column.key}
                x={centreOf(at) - barWidth / 2}
                y={Math.min(y(0), y(column.value))}
                width={barWidth}
                height={Math.abs(y(column.value) - y(0))}
                fill={BAR_FILL}
              />
            </MonthColumn>
          ))}
        </svg>
        {shownAt >= 0 && (
          <ChartTooltip left={centreOf(shownAt)} top={plotTop} width={width} title={columns[shownAt].name}>
            <span className="font-semibold tabular-nums">{figure(columns[shownAt].value)}</span>
          </ChartTooltip>
        )}
      </div>
      <SeriesTable
        caption={widget.title ?? ''}
        columns={[widget.title ?? '']}
        rows={columns.map((column) => ({ name: column.name, cells: [figure(column.value)] }))}
      />
    </WidgetCard>
  );
}
