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
import { storedMapGroupSwitches, storeMapGroupSwitch } from './mapGroupSwitches';
import { MapSources } from './mapSources';
import { PlacesMapLegend } from './PlacesMapLegend';
import { useChartBindings } from './useChartBindings';
import { useEntranceMarking } from './useEntranceMarking';
import { WidgetCard } from './WidgetCard';

const MapView = lazy(() => import('../../map/MapView').then((module) => ({ default: module.MapView })));

const MAP_HEIGHT = 440;
const SHARE_THE_SITE_FILLS = 0.8;
const CLOSEST_OPENING_ZOOM = 17;
const MARKER_CLASSES = 'grid h-6 w-6 place-items-center rounded-full border-2 text-xs font-semibold shadow';
const ARROW_COLOUR = '#0f172a';

const browserStorage = () => localStorage;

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
  const [switched, setSwitched] = useState(() => storedMapGroupSwitches(browserStorage));
  const switchGroup = (key: string, isOn: boolean) => {
    setSwitched((held) => ({ ...held, [key]: isOn }));
    storeMapGroupSwitch(browserStorage, key, isOn);
  };
  const groupsOff = useMemo(
    () => new Set((widget.groups ?? []).filter(({ key, startsOff }) => !(switched[key] ?? !startsOff)).map(({ key }) => key)),
    [widget.groups, switched]);
  const shown = useMemo<PlacesMapReading>(() => {
    const isShown = ({ group }: { group?: string }) => group === undefined || !groupsOff.has(group);
    const { circles, places, outlines, lines, plots, arrow } = reading;
    return {
      circles: circles.filter(isShown), places: places.filter(isShown), outlines: outlines.filter(isShown),
      lines: lines.filter(isShown), plots: plots.filter(isShown), arrow,
    };
  }, [reading, groupsOff]);
  const areas = useMemo(
    () => [
      // First, because whatever is drawn under a circle takes on its colour.
      ...shown.circles.map((circle) => ({ ...circle, solidAcrossMetres: undefined, rings: [circleOfRadiusAround(circle, circle.radiusMetres)] })),
      ...shown.outlines.map((area) => ({
        ...area, solidAcrossMetres: undefined, rings: [area.corners, ...(area.holes ?? [])].map((ring) => ring.map(pointHeld)),
      })),
      ...shown.lines.flatMap((area) => {
        const corners = groundAlong(area.line.map(pointHeld), area.widthMetres);
        return enclosesLand(corners) ? [{ ...area, solidAcrossMetres: undefined, rings: [corners] }] : [];
      }),
      ...shown.plots.map((plot) => ({
        ...plot,
        solidAcrossMetres: Math.min(plot.widthMetres, plot.depthMetres),
        rings: [rectangleAround(plot, plot.widthMetres, plot.depthMetres, plot.bearingDegrees)],
      })),
    ],
    [shown]);
  const [markedLabel, setMarkedLabel] = useState<string | null>(null);
  const layerFeatures = useMemo<DrawnLayerFeature[]>(
    () => areas.map(({ label, colour, solidAcrossMetres, rings }) => ({
      geometry: polygonWithin(rings),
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
    const { places, arrow } = shown;
    const drawn = places.map((place) => {
      const { label, number } = place;
      const marker = placeMarker(place);
      return label === draggedLabel && number !== null ? { ...marker, onDragged: (to: BoundaryPoint) => move(number, to) } : marker;
    });
    if (!arrow || !enclosesLand(border)) return drawn;
    const element = markerElement(arrow.label, '↑', { text: ARROW_COLOUR, ground: 'white', edge: ARROW_COLOUR });
    return [...drawn, { ...northWestOf(border), element, turnedDegrees: arrow.towardsDegrees }];
  }, [shown, border, draggedLabel, move]);

  if (!enclosesLand(border)) {
    return (
      <WidgetCard title={widget.title} hint={widget.hint}>
        <p className="mt-2 text-[13px] leading-relaxed text-zinc-500 dark:text-zinc-400">{t('widgets.placesMap.noBorder')}</p>
      </WidgetCard>
    );
  }

  const middle = middleOfExtent(border);
  const named = new Map([...reading.circles, ...reading.places, ...reading.outlines, ...reading.lines, ...reading.plots]
    .map(({ label, colour, group }) => [label, { label, colour, group }]));
  const groupsHoldingSomething = new Set([...named.values()].map(({ group }) => group));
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
      <PlacesMapLegend
        entries={[...named.values()].map((entry) => ({ ...entry, hasAreas: labelsWithAreas.has(entry.label), isPlot: labelsOfPlots.has(entry.label) }))}
        groups={(widget.groups ?? []).filter(({ key }) => groupsHoldingSomething.has(key)).map(({ key, label }) => ({ key, label, isOn: !groupsOff.has(key) }))}
        arrow={reading.arrow}
        markedLabel={markedLabel}
        onMark={setMarkedLabel}
        onSwitch={switchGroup}
      />
    </WidgetCard>
  );
}

function pointHeld([longitude, latitude]: GroundPosition): BoundaryPoint {
  return { latitude, longitude };
}

function polygonWithin(rings: readonly BoundaryPoint[][]): Polygon {
  return { type: 'Polygon', coordinates: rings.map((ring) => [...ring, ring[0]].map((corner) => [corner.longitude, corner.latitude])) };
}
