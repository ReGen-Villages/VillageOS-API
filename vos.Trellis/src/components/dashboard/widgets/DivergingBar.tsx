import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { DivergingBarSide, DivergingBarWidget } from '@tendril-ui/tendril';
import type { ResolveContext } from '@tendril-ui/tendril';
import { asNumber } from '@tendril-ui/tendril';
import { useChartBindings } from './useChartBindings';
import { useReportDrawsNothing } from './smallPicture';
import { useElementWidth } from '../../../hooks/useElementWidth';
import { WidgetCard } from './WidgetCard';
import { ChartLegend, ChartTooltip, HistoryWindow, MonthColumn, SeriesTable, ValueGridlines } from './chartChrome';
import { frameOf, PLOT_HEIGHT } from './chartFrame';
import { linearScale, monthSlots, niceTicks } from './chartScale';
import { groupsByKey, monthNames, windowOf } from './historySeries';
import { formatNumber } from './format';

const WIDEST_BAR = 24;
const TICK_COUNT = 3;

export const SIDES = [
  { direction: 'up', fill: 'var(--chart-warm-far)', word: 'above' },
  { direction: 'down', fill: 'var(--chart-cool-far)', word: 'below' },
] as const;
type Direction = (typeof SIDES)[number]['direction'];

export function DivergingBar({ widget, context }: { widget: DivergingBarWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const [measure, measuredWidth] = useElementWidth();
  const [active, setActive] = useState<number | null>(null);

  const sides: Record<Direction, DivergingBarSide> = { up: widget.up, down: widget.down };
  const resolved = useChartBindings([widget.up.value, widget.up.threshold, widget.down.value, widget.down.threshold], context);
  const groups: Record<Direction, Map<string, number>> = {
    up: groupsByKey(resolved[0]?.value ?? null),
    down: groupsByKey(resolved[2]?.value ?? null),
  };
  const thresholds: Record<Direction, number | null> = {
    up: asNumber(resolved[1]?.value ?? null),
    down: asNumber(resolved[3]?.value ?? null),
  };

  const names = monthNames(i18n.language);
  const months = names
    .map((name, at) => ({ name, at, up: groups.up.get(String(at + 1)), down: groups.down.get(String(at + 1)) }))
    .filter((month) => month.up !== undefined || month.down !== undefined);
  useReportDrawsNothing(months.length === 0);

  // One scale for both directions, so the taller figure is the taller bar whichever side it is on.
  const reach = Math.max(1, ...months.flatMap((month) => [month.up ?? 0, month.down ?? 0]));
  const { width, height, plotTop, plotBottom, plotLeft, plotRight } = frameOf(measuredWidth, [0, reach]);
  const baseline = (plotTop + plotBottom) / 2;
  const half = PLOT_HEIGHT / 2;
  const heightOf = (figure: number) => (figure / reach) * half;
  const { slotWidth, centreOf } = monthSlots(plotLeft, plotRight, false);
  const barWidth = Math.min(WIDEST_BAR, slotWidth * 0.6);
  const yUp = linearScale([0, reach], [baseline, plotTop]);
  const yDown = linearScale([0, reach], [baseline, plotBottom]);
  const ticks = niceTicks(0, reach, TICK_COUNT).filter((tick) => tick > 0 && tick <= reach);
  const figure = (value: number | undefined) =>
    value === undefined ? '—' : `${formatNumber(value, widget.format)}${widget.unit ? ` ${widget.unit}` : ''}`;
  const legendOf = (direction: Direction) => {
    const threshold = thresholds[direction];
    const side = SIDES.find((candidate) => candidate.direction === direction)!;
    return threshold === null
      ? sides[direction].label
      : `${sides[direction].label} · ${t(`widgets.divergingBar.${side.word}`, { threshold: formatNumber(threshold) })}`;
  };
  const readOut = (month: (typeof months)[number]) =>
    `${month.name}: ${sides.up.label} ${figure(month.up)}, ${sides.down.label} ${figure(month.down)}`;
  const shown = active === null ? undefined : months.find((month) => month.at === active);

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={<HistoryWindow window={windowOf(widget.up.value)} />}>
      <div ref={measure} className="relative mt-2">
        <svg
          width={width}
          height={height}
          viewBox={`0 0 ${width} ${height}`}
          role="img"
          aria-label={widget.title ?? ''}
          className="block max-w-full"
        >
          <ValueGridlines ticks={ticks} y={yUp} left={plotLeft} right={plotRight} />
          <ValueGridlines ticks={ticks} y={yDown} left={plotLeft} right={plotRight} />
          <line data-mark="baseline" x1={plotLeft} x2={plotRight} y1={baseline} y2={baseline} stroke="var(--chart-axis)" strokeWidth={1} />
          {months.map((month) => {
            const centre = centreOf(month.at);
            const left = centre - barWidth / 2;
            const up = heightOf(month.up ?? 0);
            const down = heightOf(month.down ?? 0);
            return (
              <MonthColumn
                key={month.at}
                monthKey={String(month.at + 1)}
                centre={centre}
                markWidth={barWidth}
                plotTop={plotTop}
                plotBottom={plotBottom}
                name={month.name}
                readOut={readOut(month)}
                active={active === month.at}
                onActive={(on) => setActive(on ? month.at : null)}
              >
                <rect data-direction="up" x={left} y={baseline - up} width={barWidth} height={up} fill={SIDES[0].fill} />
                <rect data-direction="down" x={left} y={baseline} width={barWidth} height={down} fill={SIDES[1].fill} />
              </MonthColumn>
            );
          })}
        </svg>
        {shown && (
          <ChartTooltip left={centreOf(shown.at)} top={plotTop} width={width} title={shown.name}>
            {SIDES.map((side) => (
              <div key={side.direction} className="flex items-baseline gap-2">
                <Swatch fill={side.fill} />
                <span className="font-semibold tabular-nums">{figure(shown[side.direction])}</span>
                <span className="text-zinc-500 dark:text-zinc-400">{sides[side.direction].label}</span>
              </div>
            ))}
          </ChartTooltip>
        )}
      </div>
      <ChartLegend>
        {SIDES.map((side) => (
          <li key={side.direction} className="inline-flex items-center gap-1.5">
            <Swatch fill={side.fill} />
            {legendOf(side.direction)}
          </li>
        ))}
      </ChartLegend>
      <SeriesTable
        caption={widget.title ?? ''}
        columns={[sides.up.label, sides.down.label]}
        rows={months.map((month) => ({ name: month.name, cells: [figure(month.up), figure(month.down)] }))}
      />
    </WidgetCard>
  );
}

function Swatch({ fill }: { fill: string }) {
  return <i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: fill }} aria-hidden="true" />;
}
