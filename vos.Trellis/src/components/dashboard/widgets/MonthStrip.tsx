import { useContext, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { DynamicIcon, iconNames, type IconName } from 'lucide-react/dynamic';
import { asRows, nullableNumber, type MonthStripWidget, type ResolveContext } from '@tendril-ui/tendril';
import { useElementWidth } from '../../../hooks/useElementWidth';
import { modelMonthNamer } from '../widgetWords';
import { WidgetCard } from './WidgetCard';
import { BulletinMonth } from './bulletinMonth';
import { AxisLabel, AxisUnit, ChartLegend, ChartTooltip, HistoryWindow, MonthColumn, SeriesTable, ValueGridlines } from './chartChrome';
import { frameOf } from './chartFrame';
import { answeredRanges, classHolding } from './chartClasses';
import { monthSlots, paddedDomain } from './chartScale';
import { groupsByKey, monthNames, windowOf } from './historySeries';
import { formatNumber } from './format';
import { useChartBindings } from './useChartBindings';

const WIDEST_BAR = 24;
const UNCLASSED_FILL = 'var(--series-1)';
const NOTE_BAND = 14;
const BEARING_BAND = 22;
const ARROW_LENGTH = 14;
const ICON_SIZE = 12;
const ICON_NAMES: ReadonlySet<string> = new Set(iconNames);

type Month = { key: string; name: string; shortName: string; value: number | null; low: number | null; note: number | null; bearing: number | null };

export function MonthStrip({ widget, context }: { widget: MonthStripWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const [measure, measuredWidth] = useElementWidth();
  const [active, setActive] = useState<string | null>(null);
  const bulletin = useContext(BulletinMonth);

  const classBounds = (widget.classes ?? []).flatMap((entry) => [entry.from, entry.to]);
  const [value, low, note, bearing, monthWords, ...bounds] = useChartBindings(
    [widget.value, widget.low, widget.note?.value, widget.bearing?.rows, widget.monthWords?.rows, ...classBounds], context);
  const classes = answeredRanges(widget.classes, bounds);

  const scale = widget.scale ?? 1;
  const values = groupsByKey(value.value);
  const lows = groupsByKey(low.value);
  const notes = groupsByKey(note.value);
  const bearings = new Map(widget.bearing
    ? asRows(bearing.value).map((row) => [String(row[widget.bearing!.monthKey]), nullableNumber(row[widget.bearing!.bearingKey])])
    : []);
  const shortNames = monthNames(i18n.language);
  const modelName = widget.monthWords ? modelMonthNamer(widget.monthWords, monthWords.value, i18n.language) : () => undefined;

  const months: Month[] = shortNames.map((shortName, at) => {
    const key = String(at + 1);
    const scaled = (figures: Map<string, number>) => (figures.has(key) ? figures.get(key)! * scale : null);
    return {
      key,
      name: modelName(at + 1) ?? shortName,
      shortName,
      value: scaled(values),
      low: scaled(lows),
      note: notes.get(key) ?? null,
      bearing: bearings.get(key) ?? null,
    };
  });
  const barred = months.filter((month) => month.value !== null && (widget.low === undefined || month.low !== null));

  const drawn = barred.flatMap((month) => [month.value!, ...(month.low === null ? [] : [month.low])]);
  const [lowest, highest] = widget.low ? [Math.min(...drawn), Math.max(...drawn)] : [Math.min(0, ...drawn), Math.max(0, ...drawn)];
  const domain: [number, number] = drawn.length === 0 || lowest === highest
    ? [Math.min(0, lowest), Math.max(1, highest)]
    : widget.low ? paddedDomain([lowest, highest]) : [lowest, highest];
  const frame = frameOf(measuredWidth, domain);
  const { plotTop, plotBottom, plotLeft, plotRight, y, ticks } = frame;
  const noteRow = frame.height + NOTE_BAND - 4;
  const bearingRow = frame.height + (widget.note ? NOTE_BAND : 0) + BEARING_BAND / 2;
  const height = frame.height + (widget.note ? NOTE_BAND : 0) + (widget.bearing ? BEARING_BAND : 0);
  const { slotWidth, centreOf } = monthSlots(plotLeft, plotRight, false);
  const barWidth = Math.min(WIDEST_BAR, slotWidth * 0.6);

  const figure = (stated: number | null) =>
    stated === null ? '' : `${formatNumber(stated, widget.format)}${widget.unit ? ` ${widget.unit}` : ''}`;
  const noteFigure = (stated: number | null) =>
    stated === null ? '' : `${formatNumber(stated, widget.note?.format)}${widget.note?.unit ? ` ${widget.note.unit}` : ''}`;
  const readOut = (month: Month) =>
    [month.low === null ? figure(month.value) : `${figure(month.low)} – ${figure(month.value)}`, noteFigure(month.note)]
      .filter(Boolean).join(', ');
  const shown = months.find((month) => month.key === active);

  return (
    <WidgetCard title={widget.title} hint={widget.hint} right={<HistoryWindow window={windowOf(widget.value)} />}>
      <div ref={measure} className="relative mt-2">
        <svg width={frame.width} height={height} viewBox={`0 0 ${frame.width} ${height}`} role={bulletin ? 'group' : 'img'} aria-label={widget.title ?? ''} className="block max-w-full">
          <ValueGridlines ticks={ticks} y={y} left={plotLeft} right={plotRight} format={widget.format} />
          <AxisUnit unit={widget.unit} left={plotLeft} plotBottom={plotBottom} />
          {months.map((month, at) => {
            const centre = centreOf(at);
            const bar = barred.includes(month);
            const top = bar ? y(Math.max(month.value!, month.low ?? 0)) : 0;
            const bottom = bar ? y(Math.min(month.value!, month.low ?? 0)) : 0;
            return (
              <MonthColumn
                key={month.key}
                monthKey={month.key}
                centre={centre}
                markWidth={barWidth}
                plotTop={plotTop}
                plotBottom={plotBottom}
                name={month.shortName}
                readOut={`${month.name}: ${readOut(month)}`}
                active={active === month.key}
                onActive={(on) => setActive(on ? month.key : null)}
                pressed={bulletin ? bulletin.month === at + 1 : undefined}
                onPress={bulletin ? () => bulletin.showMonth(at + 1) : undefined}
              >
                {bar && (
                  <rect
                    data-month={month.key}
                    x={centre - barWidth / 2}
                    y={top}
                    width={barWidth}
                    height={bottom - top}
                    rx={2}
                    fill={classHolding(classes, month.value!)?.colour ?? UNCLASSED_FILL}
                  />
                )}
                {bar && widget.icon && (
                  <g data-icon={widget.icon} transform={`translate(${centre - ICON_SIZE / 2},${top + 2})`} aria-hidden="true">
                    {ICON_NAMES.has(widget.icon) && <DynamicIcon name={widget.icon as IconName} size={ICON_SIZE} color="var(--chart-ink)" />}
                  </g>
                )}
                {month.note !== null && (
                  <AxisLabel data-note={month.key} x={centre} y={noteRow} fontSize={10} textAnchor="middle" fill="var(--chart-ink-muted)" className="tabular-nums">
                    {formatNumber(month.note, widget.note?.format)}
                  </AxisLabel>
                )}
                {month.bearing !== null && (
                  <g transform={`translate(${centre},${bearingRow})`} aria-hidden="true">
                    <g data-bearing={month.key} transform={`rotate(${month.bearing})`}>
                      <line x1={0} y1={ARROW_LENGTH / 2} x2={0} y2={-ARROW_LENGTH / 2} stroke="var(--chart-ink-muted)" strokeWidth={1.5} />
                      <path d={`M -3.5 ${-ARROW_LENGTH / 2 + 4} L 0 ${-ARROW_LENGTH / 2} L 3.5 ${-ARROW_LENGTH / 2 + 4}`} fill="none" stroke="var(--chart-ink-muted)" strokeWidth={1.5} />
                    </g>
                  </g>
                )}
              </MonthColumn>
            );
          })}
        </svg>
        {shown && (
          <ChartTooltip left={centreOf(months.indexOf(shown))} top={plotTop} width={frame.width} title={shown.name}>
            <span className="font-semibold tabular-nums">{readOut(shown)}</span>
          </ChartTooltip>
        )}
      </div>
      {classes.length > 0 && (
        <ChartLegend>
          {classes.map((entry) => (
            <li key={entry.label} className="inline-flex items-center gap-1.5">
              <i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: entry.colour }} aria-hidden="true" />
              {entry.label}
            </li>
          ))}
        </ChartLegend>
      )}
      <SeriesTable
        caption={widget.title ?? ''}
        columns={[
          widget.title ?? '',
          ...(widget.low ? [t('widgets.monthStrip.low')] : []),
          ...(widget.note ? [t('widgets.monthStrip.note')] : []),
        ]}
        rows={months
          .filter((month) => month.value !== null || month.low !== null || month.note !== null)
          .map((month) => ({
            name: month.name,
            cells: [
              figure(month.value),
              ...(widget.low ? [figure(month.low)] : []),
              ...(widget.note ? [noteFigure(month.note)] : []),
            ],
          }))}
      />
    </WidgetCard>
  );
}
