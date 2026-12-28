import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { GridMapWidget, GridValue, ResolveContext } from '@tendril-ui/tendril';
import { MOST_CELLS_A_MAP_DRAWS, asNumber, cellCountWords, cellWords, cellsIn, gridLegend, gridOf, useBindings } from '@tendril-ui/tendril';
import { useElementWidth } from '../../../hooks/useElementWidth';
import { WidgetCard } from './WidgetCard';
import { ChartTooltip, SeriesTable } from './chartChrome';
import { rampColour } from './chartRamp';
import { answeredRanges, classHolding, type DrawnClass } from './chartClasses';
import { FALLBACK_WIDTH } from './chartFrame';
import { cellBounds, extentOf, mercator, outerRingsOf, shareOnScale } from './gridGeometry';
import { useChartSurface } from './useChartSurface';

const PLOT_HEIGHT = 280;
const LEGEND_STEPS = 24;
const OUTLINE_DASH = '4 3';
const POINT_COLOUR = 'var(--chart-ink)';

type Cell = { row: number; column: number; value: number; x: number; y: number; width: number; height: number };
type Ring = [number, number][];
type Overlaid = { grid: GridValue; atLeast: number };
type Position = { latitude: number; longitude: number };
type Layout = { cells: Cell[]; overCells: Cell[]; outlines: string[]; pointAt: { x: number; y: number } | null };

const NOTHING_LAID_OUT: Layout = { cells: [], overCells: [], outlines: [], pointAt: null };

function boundedCells(grid: GridValue, isDrawn: (value: number) => boolean) {
  return grid.values.flatMap((value, at) => {
    if (value === null || !isDrawn(value)) return [];
    const [row, column] = [Math.floor(at / grid.columns), at % grid.columns];
    return [{ value, row, column, bounds: cellBounds(grid, row, column) }];
  });
}

function layOut(grid: GridValue | null, over: Overlaid | null, rings: Ring[], point: Position | null, width: number): Layout {
  if (!grid) return NOTHING_LAID_OUT;
  const known = boundedCells(grid, () => true);
  const knownOver = over ? boundedCells(over.grid, (value) => value >= over.atLeast) : [];
  const corners = [
    ...[...known, ...knownOver].flatMap(({ bounds }) => [mercator(bounds.south, bounds.west), mercator(bounds.north, bounds.east)]),
    ...rings.flat().map(([longitude, latitude]) => mercator(latitude, longitude)),
    ...(point ? [mercator(point.latitude, point.longitude)] : []),
  ];
  const across = extentOf(corners.map((corner) => corner.x));
  const down = extentOf(corners.map((corner) => corner.y));
  if (!across || !down) return NOTHING_LAID_OUT;
  const { lowest: left, highest: right } = across;
  const { lowest: top, highest: bottom } = down;
  // One scale for both directions, so a cell keeps the proportions it has on the ground.
  const scale = Math.min(width / (right - left || 1), PLOT_HEIGHT / (bottom - top || 1));
  const offsetX = (width - (right - left) * scale) / 2;
  const offsetY = (PLOT_HEIGHT - (bottom - top) * scale) / 2;
  const place = (latitude: number, longitude: number) => {
    const point = mercator(latitude, longitude);
    return { x: offsetX + (point.x - left) * scale, y: offsetY + (point.y - top) * scale };
  };

  const drawnAt = ({ value, row, column, bounds }: (typeof known)[number]): Cell => {
    const southWest = place(bounds.south, bounds.west);
    const northEast = place(bounds.north, bounds.east);
    return { row, column, value, x: southWest.x, y: northEast.y, width: northEast.x - southWest.x, height: southWest.y - northEast.y };
  };
  const outlines = rings.map((ring) => ring.map(([longitude, latitude], at) => {
    const point = place(latitude, longitude);
    return `${at === 0 ? 'M' : 'L'}${point.x.toFixed(2)},${point.y.toFixed(2)}`;
  }).join(' ') + ' Z');
  return {
    cells: known.map(drawnAt),
    overCells: knownOver.map(drawnAt),
    outlines,
    pointAt: point && place(point.latitude, point.longitude),
  };
}

export function GridMap({ widget, context }: { widget: GridMapWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const [measure, measuredWidth] = useElementWidth();
  const [active, setActive] = useState<Cell | null>(null);
  const surface = useChartSurface();
  const [heldGrid, heldOutline, heldOver, heldLeast, heldLatitude, heldLongitude, ...classBounds] = useBindings(
    [
      widget.grid, widget.outline, widget.over?.grid, widget.over?.atLeast, widget.point?.latitude, widget.point?.longitude,
      ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to]),
    ],
    context);
  const width = measuredWidth || FALLBACK_WIDTH;
  const scale = widget.scale ?? 'linear';

  // A binding's answer keeps its identity until the next refresh, so these are worked out once per answer.
  const grid = useMemo(() => gridOf(heldGrid.value), [heldGrid.value]);
  const tooManyCells = grid !== null && cellsIn(grid) > MOST_CELLS_A_MAP_DRAWS;
  const drawn = tooManyCells ? null : grid;
  const atLeast = asNumber(heldLeast.value);
  const over = useMemo(() => {
    const overGrid = gridOf(heldOver.value);
    return overGrid && atLeast !== null && cellsIn(overGrid) <= MOST_CELLS_A_MAP_DRAWS ? { grid: overGrid, atLeast } : null;
  }, [heldOver.value, atLeast]);
  const latitude = asNumber(heldLatitude.value);
  const longitude = asNumber(heldLongitude.value);
  const { cells, overCells, outlines, pointAt } = useMemo(
    () => layOut(drawn, over, outerRingsOf(heldOutline.value), latitude === null || longitude === null ? null : { latitude, longitude }, width),
    [drawn, over, heldOutline.value, latitude, longitude, width]);
  const drawnInClasses = (widget.classes ?? []).length > 0;
  const classKey = JSON.stringify(answeredRanges(widget.classes, classBounds));
  const classes = useMemo<DrawnClass[]>(() => JSON.parse(classKey), [classKey]);

  const legend = useMemo(() => (grid ? gridLegend(grid, widget) : null), [grid, widget]);
  const figure = (value: number) => cellWords(value, widget.format, widget.unit, i18n.language);

  // Built apart from the pointer, so moving over a large grid redraws the tooltip and not every cell.
  const drawnCells = useMemo(() => cells.map((cell) => {
    const colour = drawnInClasses
      ? classHolding(classes, cell.value)?.colour
      : legend && rampColour(shareOnScale(cell.value, legend.floor, legend.ceiling, scale), surface);
    if (!colour) return null;
    return (
      <rect
        key={`${cell.row},${cell.column}`}
        data-row={cell.row}
        data-column={cell.column}
        x={cell.x}
        y={cell.y}
        width={cell.width + 0.5}
        height={cell.height + 0.5}
        fill={colour}
        onMouseEnter={() => setActive(cell)}
        onMouseLeave={() => setActive(null)}
      />
    );
  }), [cells, drawnInClasses, classes, legend, scale, surface]);

  const overColour = widget.over?.colour;
  const drawnOver = useMemo(() => overCells.map((cell) => (
    <rect
      key={`${cell.row},${cell.column}`}
      data-over={`${cell.row},${cell.column}`}
      x={cell.x}
      y={cell.y}
      width={cell.width + 0.5}
      height={cell.height + 0.5}
      fill={overColour}
      className="pointer-events-none"
    />
  )), [overCells, overColour]);

  const named = [
    ...classes.map((entry) => ({ label: entry.label, colour: entry.colour, shape: 'rounded-sm' })),
    ...(widget.over && drawn && over ? [{ label: widget.over.label, colour: widget.over.colour, shape: 'rounded-sm' }] : []),
    ...(widget.point && pointAt ? [{ label: widget.point.label, colour: POINT_COLOUR, shape: 'rounded-full' }] : []),
  ];

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      {tooManyCells && grid && (
        <p className="mt-2 text-xs text-zinc-500 dark:text-zinc-400">
          {t('widgets.gridMap.tooManyCells', cellCountWords(grid, i18n.language))}
        </p>
      )}
      <div ref={measure} className="relative mt-2">
        <svg width={width} height={PLOT_HEIGHT} viewBox={`0 0 ${width} ${PLOT_HEIGHT}`} role="img" aria-label={widget.title ?? ''} className="block max-w-full">
          {drawnCells}
          {drawnOver}
          {outlines.map((path, at) => (
            <path
              key={at}
              data-outline
              d={path}
              fill="none"
              stroke="var(--chart-ink)"
              strokeWidth={1.5}
              strokeDasharray={OUTLINE_DASH}
              className="pointer-events-none"
            />
          ))}
          {pointAt && (
            <circle
              data-point
              cx={pointAt.x}
              cy={pointAt.y}
              r={5}
              fill={POINT_COLOUR}
              stroke="var(--card-bg)"
              strokeWidth={2}
              className="pointer-events-none"
            />
          )}
        </svg>
        {active && (
          <ChartTooltip
            left={active.x}
            top={active.y}
            width={width}
            title={t('widgets.gridMap.cellAt', { row: active.row + 1, column: active.column + 1 })}
          >
            <span className="tabular-nums">{figure(active.value)}</span>
          </ChartTooltip>
        )}
      </div>
      {(drawnInClasses || named.length > 0) && (
        <ul className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-zinc-500 dark:text-zinc-400">
          {named.map((entry) => (
            <li key={entry.label} className="inline-flex items-center gap-1.5">
              <i className={`inline-block h-2.5 w-2.5 ${entry.shape}`} style={{ background: entry.colour }} aria-hidden="true" />
              {entry.label}
            </li>
          ))}
        </ul>
      )}
      {!drawnInClasses && legend && (
        <div className="mt-2 flex items-center gap-2 text-[11px] text-zinc-500 dark:text-zinc-400 tabular-nums">
          <span>{figure(legend.floor)}</span>
          <span className="flex h-2 flex-1" aria-hidden="true">
            {Array.from({ length: LEGEND_STEPS }, (_, at) => (
              <i key={at} className="h-full flex-1" style={{ background: rampColour(at / (LEGEND_STEPS - 1), surface) }} />
            ))}
          </span>
          <span>{figure(legend.ceiling)}</span>
        </div>
      )}
      {drawn && (
        <SeriesTable
          caption={widget.title ?? ''}
          columns={Array.from({ length: drawn.columns }, (_, column) => String(column + 1))}
          rows={Array.from({ length: drawn.rows }, (_, at) => drawn.rows - 1 - at).map((row) => ({
            name: String(row + 1),
            cells: Array.from({ length: drawn.columns }, (_, column) => {
              const value = drawn.values[row * drawn.columns + column];
              return value === null ? '—' : figure(value);
            }),
          }))}
          hiddenUntilShown
        />
      )}
    </WidgetCard>
  );
}
