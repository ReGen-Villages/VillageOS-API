import { lazy, Suspense, useContext, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Polygon } from 'geojson';
import type { GroundPosition, PlaceOnTheGround, PlacesMapReading, PlacesMapWidget, ResolveContext } from '@tendril-ui/tendril';
import { placesMapReading, slotsOf } from '@tendril-ui/tendril';
import { useElementWidth } from '../../../hooks/useElementWidth';
import {
  circleOfRadiusAround, enclosesLand, groundAlong, middleOfExtent, PIXELS_ROUND_THE_WORLD_AT_ZOOM_NOUGHT, rectangleAround, type BoundaryPoint,
} from '../../../utils/borderGeometry';
import type { DrawnLayerFeature, DrawnMarker } from '../../map/MapView';
import { FALLBACK_WIDTH } from './chartFrame';
import { EntranceMarkingControls } from './EntranceMarkingControls';
import { extentOf, mercator, outerRingsOf } from './gridGeometry';
import { MapSources } from './mapSources';
import { useChartBindings } from './useChartBindings';
import { useEntranceMarking } from './useEntranceMarking';
import { WidgetCard } from './WidgetCard';

const MapView = lazy(() => import('../../map/MapView').then((module) => ({ default: module.MapView })));

const MAP_HEIGHT = 440;
const SHARE_THE_SITE_FILLS = 0.8;
const CLOSEST_OPENING_ZOOM = 17;
const MARKER_CLASSES = 'grid h-6 w-6 place-items-center rounded-full border-2 text-xs font-semibold shadow';
const ARROW_COLOUR = '#0f172a';
// The ring outside the white edge makes that edge visible on a white page.
const PLOT_SWATCH_CLASSES = 'h-3 w-3 border border-white ring-1 ring-zinc-400';

function zoomHolding(border: readonly BoundaryPoint[], width: number): number {
  const points = border.map((point) => mercator(point.latitude, point.longitude));
  const across = extentOf(points.map((point) => point.x))!;
  const down = extentOf(points.map((point) => point.y))!;
  const worldsPerPixel = Math.max((across.highest - across.lowest) / width, (down.highest - down.lowest) / MAP_HEIGHT);
  return Math.min(CLOSEST_OPENING_ZOOM, Math.log2(SHARE_THE_SITE_FILLS / (PIXELS_ROUND_THE_WORLD_AT_ZOOM_NOUGHT * worldsPerPixel)));
}

function markerElement(name: string, text: string, colours: { text: string; ground: string; edge: string }): HTMLElement {
  const element = document.createElement('div');
  element.className = MARKER_CLASSES;
  element.textContent = text;
  element.title = name;
  element.setAttribute('role', 'img');
  element.setAttribute('aria-label', name);
  element.style.color = colours.text;
  element.style.backgroundColor = colours.ground;
  element.style.borderColor = colours.edge;
  return element;
}

function placeMarker({ label, colour, number, filled, latitude, longitude }: PlaceOnTheGround): DrawnMarker {
  const text = number === null ? '' : String(number);
  return {
    latitude,
    longitude,
    element: markerElement(`${label} ${text}`.trim(), text, { text: filled ? 'white' : colour, ground: filled ? colour : 'white', edge: colour }),
  };
}

function northWestOf(border: readonly BoundaryPoint[]): BoundaryPoint {
  return {
    latitude: extentOf(border.map((point) => point.latitude))!.highest,
    longitude: extentOf(border.map((point) => point.longitude))!.lowest,
  };
}

export function PlacesMap({ widget, context }: { widget: PlacesMapWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const sources = useContext(MapSources);
  const [measure, measuredWidth] = useElementWidth();
  const answers = useChartBindings(slotsOf(widget), context).map((answer) => answer.value);

  // Read afresh on every render, so what the map draws is kept by what the reading holds.
  const readingKey = JSON.stringify(placesMapReading(widget, answers, i18n.language));
  const reading = useMemo<PlacesMapReading>(() => JSON.parse(readingKey), [readingKey]);
  const outline = answers[0];
  const border = useMemo(
    () => (outerRingsOf(outline)[0] ?? []).map(pointHeld),
    [outline]);
  const areas = useMemo(
    () => [
      // First, because whatever is drawn under a circle takes on its colour.
      ...reading.circles.map((circle) => ({ ...circle, solidAcrossMetres: undefined, corners: circleOfRadiusAround(circle, circle.radiusMetres) })),
      ...reading.outlines.map((area) => ({ ...area, solidAcrossMetres: undefined, corners: area.corners.map(pointHeld) })),
      ...reading.lines.flatMap((area) => {
        const corners = groundAlong(area.line.map(pointHeld), area.widthMetres);
        return enclosesLand(corners) ? [{ ...area, solidAcrossMetres: undefined, corners }] : [];
      }),
      ...reading.plots.map((plot) => ({
        ...plot,
        solidAcrossMetres: Math.min(plot.widthMetres, plot.depthMetres),
        corners: rectangleAround(plot, plot.widthMetres, plot.depthMetres, plot.bearingDegrees),
      })),
    ],
    [reading]);
  const [markedLabel, setMarkedLabel] = useState<string | null>(null);
  const layerFeatures = useMemo<DrawnLayerFeature[]>(
    () => areas.map(({ label, colour, solidAcrossMetres, corners }) => ({
      geometry: polygonAround(corners),
      colour,
      name: label,
      solidAcrossMetres,
      highlighted: label === markedLabel,
      faded: solidAcrossMetres !== undefined && markedLabel !== null && label !== markedLabel,
    })),
    [areas, markedLabel]);
  const marking = useEntranceMarking();
  const { move } = marking;
  const entranceEntry = marking.isOffered ? widget.places?.find((entry) => entry.markedAsEntrances) : undefined;
  const entranceLabel = entranceEntry?.label;
  // Not while marking is on, because a drag can end as a press on the map, which would mark another entrance.
  const draggedLabel = marking.isOn || marking.outcome?.kind === 'sending' ? undefined : entranceLabel;
  const markers = useMemo(() => {
    const { places, arrow } = reading;
    const drawn = places.map((place) => {
      const { label, number } = place;
      const marker = placeMarker(place);
      return label === draggedLabel && number !== null ? { ...marker, onDragged: (to: BoundaryPoint) => move(number, to) } : marker;
    });
    if (!arrow || !enclosesLand(border)) return drawn;
    const element = markerElement(arrow.label, '↑', { text: ARROW_COLOUR, ground: 'white', edge: ARROW_COLOUR });
    return [...drawn, { ...northWestOf(border), element, turnedDegrees: arrow.towardsDegrees }];
  }, [reading, border, draggedLabel, move]);

  if (!enclosesLand(border)) {
    return (
      <WidgetCard title={widget.title} hint={widget.hint}>
        <p className="mt-2 text-[13px] leading-relaxed text-zinc-500 dark:text-zinc-400">{t('widgets.placesMap.noBorder')}</p>
      </WidgetCard>
    );
  }

  const middle = middleOfExtent(border);
  const named = new Map([...reading.circles, ...reading.places, ...reading.outlines, ...reading.lines, ...reading.plots].map(({ label, colour }) => [label, colour]));
  const labelsWithAreas = new Set(areas.map(({ label }) => label));
  const labelsOfPlots = new Set(reading.plots.map(({ label }) => label));
  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <div
        ref={measure}
        role="group"
        aria-label={widget.title ?? ''}
        className="mt-2 overflow-hidden rounded-lg bg-zinc-100 dark:bg-zinc-800"
        style={{ height: MAP_HEIGHT }}
      >
        <Suspense fallback={null}>
          <MapView
            latitude={middle.latitude}
            longitude={middle.longitude}
            sources={[...sources]}
            initialZoom={zoomHolding(border, measuredWidth || FALLBACK_WIDTH)}
            boundary={border}
            showMarker={false}
            layerFeatures={layerFeatures}
            markers={markers}
            onPositionPick={marking.isOn ? marking.mark : undefined}
            pickAtMiddleLabel={t('widgets.placesMap.markAtMiddle')}
          />
        </Suspense>
      </div>
      {entranceLabel !== undefined && (
        <EntranceMarkingControls
          label={entranceLabel}
          hubLabel={entranceEntry?.mobilityHubLabel}
          entrances={reading.places.flatMap(({ label, number, hasMobilityHub }) => (label === entranceLabel && number !== null ? [{ number, hasMobilityHub }] : []))}
          marking={marking}
        />
      )}
      <ul className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-zinc-500 dark:text-zinc-400">
        {[...named].map(([label, colour]) => (
          <li key={label} className="inline-flex items-center gap-1.5">
            <i className={`inline-block ${labelsOfPlots.has(label) ? PLOT_SWATCH_CLASSES : 'h-2.5 w-2.5 rounded-full'}`} style={{ background: colour }} aria-hidden="true" />
            {labelsWithAreas.has(label) ? (
              <button
                type="button"
                aria-pressed={label === markedLabel}
                className="aria-pressed:text-zinc-900 aria-pressed:underline dark:aria-pressed:text-zinc-100"
                onFocus={() => setMarkedLabel(label)}
                onMouseEnter={() => setMarkedLabel(label)}
                onClick={() => setMarkedLabel(label)}
                onBlur={() => setMarkedLabel(null)}
                onMouseLeave={() => setMarkedLabel(null)}
              >
                {label}
              </button>
            ) : label}
          </li>
        ))}
        {reading.arrow && (
          <li className="inline-flex items-center gap-1.5">
            <i className="inline-block not-italic" style={{ transform: `rotate(${reading.arrow.towardsDegrees}deg)` }} aria-hidden="true">↑</i>
            {reading.arrow.label}
          </li>
        )}
      </ul>
    </WidgetCard>
  );
}

function pointHeld([longitude, latitude]: GroundPosition): BoundaryPoint {
  return { latitude, longitude };
}

function polygonAround(corners: readonly BoundaryPoint[]): Polygon {
  const closedRing = [...corners, corners[0]].map((corner) => [corner.longitude, corner.latitude]);
  return { type: 'Polygon', coordinates: [closedRing] };
}
