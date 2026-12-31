import { useContext, useEffect, useMemo, useRef, useState, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Map as MapLibreMap,
  Marker,
  config as maplibreConfiguration,
  type AddLayerObject,
  type ExpressionSpecification,
  type GeoJSONSource,
  type MapLayerMouseEvent,
  type MapMouseEvent,
  type ProjectionSpecification,
  type SkySpecification,
} from 'maplibre-gl';
import 'maplibre-gl/dist/maplibre-gl.css';
import maplibreWorkerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url';
import { carryingOwnServerHeaders, OwnServerRequestHeaders } from './ownServerRequests';
import { Navigation2 } from 'lucide-react';
import type { Feature, FeatureCollection, Geometry, Polygon } from 'geojson';
import { styleForSource } from '../../utils/basemapSources';
import { useMapStore, resolveSelectedSource } from '../../stores/mapStore';
import type { BasemapSource, RaisedGround } from '../../types/basemap';
import type { ViewBox } from '../../api/intakeApi';
import { circleOfAreaAround, enclosesLand, middleOfExtent, pixelsAtZoomNought, type BoundaryPoint } from '../../utils/borderGeometry';
import { sideMidpoints, type BorderEdit } from './borderEdit';

// Naming the worker is what makes the bundler emit it: maplibre's own address for it is computed at
// run time, which a bundler cannot see. Unnamed, no tile is ever parsed and nothing says so — see
// the map chapter of docs/FIELD_GUIDE.md.
//
// Asked for as a worker rather than as a file, because the library splits it in two and the worker
// imports the other half by name. Asked for as a file, the bundler copies only the named half, so the
// other half answers 404 and no tile is parsed.
// `ci/every-worker-carries-its-imports.mjs` fails a build that emits one that way again.
maplibreConfiguration.WORKER_URL = maplibreWorkerUrl;

const DEFAULT_ZOOM = 15;

// A control sits on the map, not on the page, so its colours follow the tiles underneath rather than
// the app's theme — light text on this chip would disappear the moment the reader switched to dark.
const CONTROL_CLASSES = 'rounded bg-white/90 px-2 py-1 text-xs text-zinc-900 shadow';

const BOUNDARY_SOURCE_ID = 'boundary';
const APPROXIMATE_AREA_SOURCE_ID = 'approximate-area';
const PLOTS_SOURCE_ID = 'plots';
const PLOTS_FILL_LAYER_ID = `${PLOTS_SOURCE_ID}-fill`;
const PLOT_OUTLINE_COLOUR = '#f5f5f4';
const LAYER_FEATURES_SOURCE_ID = 'layer-features';
const LAYER_FEATURES_FILL_LAYER_ID = `${LAYER_FEATURES_SOURCE_ID}-fill`;
const LAYER_FEATURE_COLOUR = '#0e7490';
const SOLID_EDGE_COLOUR = '#ffffff';
const MARKED_EDGE_COLOUR = '#0f172a';
const FADED_OPACITY = 0.25;

export interface BorderColours {
  readonly outline: string;
  readonly fill: string;
  readonly fillOpacity: number;
}

const CONSOLE_BORDER_COLOURS: BorderColours = { outline: '#059669', fill: '#059669', fillOpacity: 0.15 };

export interface BorderEditing {
  /** A click on the map places a corner, and a press on the first corner closes the border. */
  readonly placesCorners: boolean;
  /** Each corner can be dragged, and so can a handle at the middle of each side, which becomes a new corner. */
  readonly movesCorners: boolean;
  /** A dragged handle goes back where it was, so the page decides whether the edit stands by drawing the border it
   *  makes. */
  readonly onEdit: (edit: BorderEdit) => void;
}

const TERRAIN_SOURCE_ID = 'terrain';
const BUILDINGS_LAYER_ID = 'buildings-raised';

/** Elevation pyramids stop well short of the zooms a parcel is looked at, and the map keeps shaping
 *  the ground from the deepest tiles it has rather than asking for addresses that answer nothing. */
const TERRAIN_DEEPEST_ZOOM = 14;

/** Grey enough to read as massing rather than as a model of anybody's house. */
const BUILDING_COLOUR = '#c8ccd4';

/** Far enough over to see the fall of the land, short of the angle where the horizon takes the view. */
const TILTED_PITCH = 55;
const TILT_MILLISECONDS = 700;

/** How far over the camera may lean where there is land to look across: far enough to bring the
 *  horizon, and the sky above it, into view. The library's own ceiling stops short of the horizon. */
const HORIZON_PITCH = 80;

/** A globe from far out and the flat plane every parcel is drawn on from close in — the library's own
 *  blend between the two, by zoom. */
const GLOBE: ProjectionSpecification = { type: 'globe' };

/** Daylight over the land: a sky, a paler band at the horizon, haze on the far ground, and from far
 *  enough out the atmosphere round the globe. */
const SKY: SkySpecification = {
  'sky-color': '#a7cbee',
  'horizon-color': '#e7eff7',
  'fog-color': '#e7eff7',
  'sky-horizon-blend': 0.6,
  'horizon-fog-blend': 0.6,
  'fog-ground-blend': 0.9,
};

interface MapViewProps {
  latitude: number;
  longitude: number;
  /** The basemap sources this model holds. An empty list is a model that declares none. */
  sources: BasemapSource[];
  initialZoom?: number;
  /** Where a moved position flies to, for a map that opens on the whole world and closes in once a
   *  position is picked. A map that opens where it works stays at its one zoom. */
  focusZoom?: number;
  /** A polygon drawn over the basemap. Fewer than three corners enclose nothing and draw nothing,
   *  though each corner still gets its handle while the boundary is editable. */
  boundary?: readonly BoundaryPoint[];
  /** Shown at the middle of the boundary while it encloses land. */
  boundaryLabel?: string;
  borderColours?: BorderColours;
  borderEditing?: BorderEditing;
  /** Drawn as a dashed circle round the position while no boundary encloses land. */
  approximateHectares?: number;
  plots?: readonly (readonly BoundaryPoint[])[];
  chosenPlots?: readonly number[];
  onPlotPress?: (index: number) => void;
  onViewSettle?: (view: ViewBox, zoom: number) => void;
  /** Handed where a click landed, for a page whose position comes from the map rather than the map
   *  from the position. Placing corners wins the click: a page offering both is drawing a border. */
  onPositionPick?: (position: BoundaryPoint) => void;
  /** Names a button that hands over the middle of the map, marked by a cross, for a reader who has no pointer. */
  pickAtMiddleLabel?: string;
  /** False while the position props are a stand-in rather than anywhere anybody chose — the pin, the
   *  recentre control and the coordinate readout would all present the stand-in as an answer. */
  showMarker?: boolean;
  layerFeatures?: readonly DrawnLayerFeature[];
  markers?: readonly DrawnMarker[];
}

export interface DrawnMarker extends BoundaryPoint {
  readonly element: HTMLElement;
  /** Clockwise from north on the ground, so the element keeps its direction when a reader turns the map. */
  readonly turnedDegrees?: number;
  /** Lets the reader drag the element, which goes back where it was until the page draws it elsewhere. */
  readonly onDragged?: (to: BoundaryPoint) => void;
}

export interface DrawnLayerFeature {
  readonly geometry: Geometry;
  /** Null where the model gives the feature's kind no colour. */
  readonly colour: string | null;
  readonly highlighted: boolean;
  /** Shown where the reader points at the feature's area or presses it. */
  readonly name?: string;
  /** Fills the area at full strength, because colours that tell kinds apart look alike once the ground shows through. Holds
   *  the length of the area's shorter side, which its edge follows, so that no edge hides the colour of a small area. */
  readonly solidAcrossMetres?: number;
  /** Lets the ground show through a solid area while others are marked. */
  readonly faded?: boolean;
}

/** Knows nothing about the page showing it: each caller supplies its own position and passes the model's
 *  sources through. */
export function MapView({
  latitude,
  longitude,
  sources,
  initialZoom = DEFAULT_ZOOM,
  focusZoom,
  boundary,
  boundaryLabel,
  borderColours = CONSOLE_BORDER_COLOURS,
  borderEditing,
  approximateHectares,
  plots,
  chosenPlots,
  onPlotPress,
  onViewSettle,
  onPositionPick,
  pickAtMiddleLabel,
  showMarker = true,
  layerFeatures,
  markers,
}: MapViewProps) {
  const { t } = useTranslation();
  const ownServerHeaders = useContext(OwnServerRequestHeaders);
  const container = useRef<HTMLDivElement | null>(null);
  const map = useRef<MapLibreMap | null>(null);
  const marker = useRef<Marker | null>(null);
  /** The position the map is showing — and where a map built later starts. */
  const shownAt = useRef<[number, number] | null>(null);
  const selectedSourceName = useMapStore((s) => s.selectedSourceName);
  const tilesUnreachable = useMapStore((s) => s.tilesUnreachable);
  const selectSource = useMapStore((s) => s.selectSource);
  const reportTilesUnreachable = useMapStore((s) => s.reportTilesUnreachable);
  const selected = resolveSelectedSource(sources, selectedSourceName);
  const hasSource = selected !== null;

  // Declared before the map is built, so the first run only records where to build it. After that,
  // a moved position moves the map that exists rather than building a new one — the wizard moves it
  // with every keystroke in a coordinate field, and a rebuild refetches every tile.
  useEffect(() => {
    const [shownLongitude, shownLatitude] = shownAt.current ?? [];
    const moved = shownLongitude !== longitude || shownLatitude !== latitude;
    shownAt.current = [longitude, latitude];
    if (!map.current || !moved) return;
    marker.current?.setLngLat([longitude, latitude]);
    map.current.flyTo({ center: [longitude, latitude], zoom: focusZoom ?? initialZoom });
  }, [latitude, longitude, initialZoom, focusZoom]);

  // The zoom the map opens at, read here rather than watched: it is an opening value, and a caller
  // that changes it — a page opening on the world and closing in on a picked position — means move the
  // map, not replace it. Watched, the rebuilt map came up with the empty style it is built with and
  // the swap below, which watches the source, had no reason to run.
  const openingZoom = useRef(initialZoom);
  // Kept current ahead of the build below, which is declared after this and so sees the settled value.
  useEffect(() => {
    openingZoom.current = initialZoom;
  }, [initialZoom]);

  // Counted so everything that draws on the map runs again when there is a new one to draw on.
  const [mapGeneration, setMapGeneration] = useState(0);

  useEffect(() => {
    const centre = shownAt.current;
    if (!container.current || !hasSource || !centre) return;
    const created = new MapLibreMap({
      container: container.current,
      center: centre,
      zoom: openingZoom.current,
      transformRequest: carryingOwnServerHeaders(window.location.origin, ownServerHeaders),
      // A provider's terms can require its credit visible whenever its imagery is, so it is never folded behind a button.
      attributionControl: { compact: false },
    });
    created.on('error', reportTilesUnreachable);
    marker.current = new Marker().setLngLat(centre).addTo(created);
    map.current = created;
    setMapGeneration((generation) => generation + 1);
    return () => {
      created.remove();
      map.current = null;
      marker.current = null;
    };
  }, [hasSource, reportTilesUnreachable, ownServerHeaders]);

  // Swapping the style instead of rebuilding the map leaves the reader where they had panned to,
  // which is why the map above is built without one. What was drawn is remembered as the pair it is —
  // this style, on this map — so a source the reader switches to is drawn, and so is a map built after
  // the sources arrived, while a render that moved neither draws nothing.
  const drawn = useRef<{ map: MapLibreMap; source: BasemapSource } | null>(null);
  useEffect(() => {
    const current = map.current;
    if (!current || !selected) return;
    if (drawn.current?.map === current && drawn.current.source === selected) return;
    drawn.current = { map: current, source: selected };
    current.setStyle(styleForSource(selected));
  }, [selected, mapGeneration]);

  const boundaryOutline = useMemo(
    () => (boundary && enclosesLand(boundary) ? polygonOf(boundary) : null),
    [boundary],
  );
  const boundaryLayers = useMemo(() => borderLayers(borderColours), [borderColours]);
  useOverlay(map, mapGeneration, BOUNDARY_SOURCE_ID, boundaryOutline, boundaryLayers);

  // A marker rather than a text layer, because a basemap style need not carry the fonts a text layer draws with.
  useEffect(() => {
    const current = map.current;
    if (!current || !boundaryLabel || !boundary || !enclosesLand(boundary)) return;
    const element = document.createElement('div');
    element.textContent = boundaryLabel;
    element.style.color = borderColours.outline;
    element.className = 'rounded bg-white/90 px-1 text-xs font-semibold shadow';
    const middle = middleOfExtent(boundary);
    const label = new Marker({ element }).setLngLat([middle.longitude, middle.latitude]).addTo(current);
    return () => {
      label.remove();
    };
  }, [boundaryLabel, boundary, borderColours.outline, mapGeneration]);

  const approximateCircle = useMemo(
    () =>
      boundaryOutline === null && approximateHectares
        ? polygonOf(circleOfAreaAround({ latitude, longitude }, approximateHectares))
        : null,
    [boundaryOutline, approximateHectares, latitude, longitude],
  );
  const approximateLayers = useMemo(() => approximateAreaLayers(borderColours), [borderColours]);
  useOverlay(map, mapGeneration, APPROXIMATE_AREA_SOURCE_ID, approximateCircle, approximateLayers);

  const plotOutlines = useMemo<FeatureCollection | null>(
    () =>
      plots?.length
        ? {
            type: 'FeatureCollection',
            features: plots.map((plot, index) => ({ ...polygonOf(plot), properties: { index, chosen: chosenPlots?.includes(index) ?? false } })),
          }
        : null,
    [plots, chosenPlots],
  );
  const plotLayers = useMemo(() => plotsLayers(borderColours), [borderColours]);
  useOverlay(map, mapGeneration, PLOTS_SOURCE_ID, plotOutlines, plotLayers);

  const drawnLayerFeatures = useMemo(() => layerFeatureCollection(layerFeatures, latitude), [layerFeatures, latitude]);
  useOverlay(map, mapGeneration, LAYER_FEATURES_SOURCE_ID, drawnLayerFeatures, LAYER_FEATURES_LAYERS);

  const featuresAreNamed = layerFeatures?.some((feature) => feature.name) ?? false;
  useEffect(() => {
    const current = map.current;
    if (!current || !featuresAreNamed) return;
    const element = document.createElement('div');
    element.className = 'pointer-events-none rounded bg-white/90 px-1 text-xs font-semibold text-zinc-900 shadow';
    let shown: Marker | null = null;
    const hide = () => {
      shown?.remove();
      shown = null;
    };
    const showNameAt = (event: MapLayerMouseEvent) => {
      const name = event.features?.map((feature) => feature.properties?.name).find((held) => typeof held === 'string');
      if (name === undefined) return hide();
      element.textContent = name;
      const position: [number, number] = [event.lngLat.lng, event.lngLat.lat];
      if (shown) shown.setLngLat(position);
      else shown = new Marker({ element, anchor: 'bottom', offset: [0, -8] }).setLngLat(position).addTo(current);
    };
    current.on('mousemove', LAYER_FEATURES_FILL_LAYER_ID, showNameAt);
    current.on('click', LAYER_FEATURES_FILL_LAYER_ID, showNameAt);
    current.on('mouseleave', LAYER_FEATURES_FILL_LAYER_ID, hide);
    return () => {
      hide();
      current.off('mousemove', LAYER_FEATURES_FILL_LAYER_ID, showNameAt);
      current.off('click', LAYER_FEATURES_FILL_LAYER_ID, showNameAt);
      current.off('mouseleave', LAYER_FEATURES_FILL_LAYER_ID, hide);
    };
  }, [featuresAreNamed, mapGeneration]);

  useEffect(() => {
    const current = map.current;
    if (!current || !markers) return;
    const drawn = markers.map(({ element, turnedDegrees, onDragged, latitude, longitude }) => {
      const each = new Marker({
        element, draggable: onDragged !== undefined, ...(turnedDegrees !== undefined && { rotation: turnedDegrees, rotationAlignment: 'map' }),
      }).setLngLat([longitude, latitude]).addTo(current);
      if (onDragged) each.on('dragend', () => onDragged(droppedAndPutBack(each, { latitude, longitude })));
      return each;
    });
    return () => drawn.forEach((each) => each.remove());
  }, [markers, mapGeneration]);

  const plotsShown = plotOutlines !== null;
  useEffect(() => {
    const current = map.current;
    if (!current || !onPlotPress || !plotsShown) return;
    const press = (event: MapLayerMouseEvent) => {
      const index = event.features?.[0]?.properties?.index;
      if (typeof index === 'number') onPlotPress(index);
    };
    current.on('click', PLOTS_FILL_LAYER_ID, press);
    return () => {
      current.off('click', PLOTS_FILL_LAYER_ID, press);
    };
  }, [onPlotPress, plotsShown, mapGeneration]);

  useEffect(() => {
    const current = map.current;
    if (!current || !onViewSettle) return;
    const report = () => {
      const bounds = current.getBounds();
      onViewSettle(
        {
          southLatitude: bounds.getSouth(),
          westLongitude: bounds.getWest(),
          northLatitude: bounds.getNorth(),
          eastLongitude: bounds.getEast(),
        },
        current.getZoom(),
      );
    };
    current.on('moveend', report);
    return () => {
      current.off('moveend', report);
    };
  }, [onViewSettle, mapGeneration]);

  // The land itself: on a globe, under a sky, and where the model declares it, raised from the elevation
  // tiles with the buildings the basemap already carries raised out of it. Drawn on styledata for the
  // same reason the boundary is — a style swap wipes everything the style did not bring, all of this
  // included.
  const ground = selected?.terrain;
  const buildingSourceLayer = selected?.buildingSourceLayer;
  useEffect(() => {
    const current = map.current;
    if (!current) return;

    const dress = () => {
      if (!current.isStyleLoaded()) return;
      drawOnAGlobeUnderASky(current);
      if (ground) raiseTheGround(current, ground);
      if (buildingSourceLayer) raiseTheBuildings(current, buildingSourceLayer);
    };
    dress();
    // `styledata` fires while the style is still coming in, so a handler on it alone finds the style
    // unloaded every time and draws nothing. `idle` is the map saying it has drawn everything it
    // has, which is the first moment the style can be added to.
    current.on('styledata', dress);
    current.on('idle', dress);
    return () => {
      current.off('styledata', dress);
      current.off('idle', dress);
    };
  }, [ground, buildingSourceLayer, hasSource, mapGeneration]);

  // A map that raises land opens tilted, because looking straight down hides the fall of the land; looking
  // straight down is the reader's to ask for, and is what somebody drawing a boundary corner by corner works in. Kept here rather than on the map so the control can
  // say which view is on.
  const canTilt = Boolean(ground || buildingSourceLayer);
  const [tiltWanted, setTiltWanted] = useState(true);
  // What the reader wants is remembered, being tilted is not: switching to a source that raises nothing
  // takes the control away with it, and a camera left over is a tilted flat map with nothing to ask for
  // the way back. Switching to one that raises something again returns the view they had.
  const tilted = tiltWanted && canTilt;
  useEffect(() => {
    const current = map.current;
    if (!current) return;
    // Where there is land to look across the camera may lean to the horizon; a flat map keeps the
    // library's own ceiling, and switching to one brings the camera back under it.
    current.setMaxPitch(canTilt ? HORIZON_PITCH : null);
    current.easeTo({ pitch: tilted ? TILTED_PITCH : 0, duration: TILT_MILLISECONDS });
  }, [tilted, canTilt, mapGeneration]);

  // Turning the map is the library's own gesture — a drag with the second mouse button, or two fingers.
  // What the page adds is where north has gone, and the way back to it.
  const [bearing, setBearing] = useState(0);
  useEffect(() => {
    const current = map.current;
    if (!current) return;
    const follow = () => setBearing(current.getBearing());
    follow();
    current.on('rotate', follow);
    return () => {
      current.off('rotate', follow);
    };
  }, [hasSource, mapGeneration]);

  useEffect(() => {
    const current = map.current;
    if (!current || !borderEditing || !boundary) return;
    const { placesCorners, movesCorners, onEdit } = borderEditing;
    const handleAt = (point: BoundaryPoint, options: { className: string; scale: number }) =>
      new Marker({ ...options, draggable: movesCorners, color: borderColours.outline })
        .setLngLat([point.longitude, point.latitude])
        .addTo(current);

    const corners = boundary.map((corner, index) => {
      const handle = handleAt(corner, { className: 'border-corner', scale: 0.7 });
      if (movesCorners) {
        handle.on('dragend', () => onEdit({ kind: 'move', index, to: droppedAndPutBack(handle, corner) }));
      }
      if (placesCorners && index === 0 && enclosesLand(boundary)) {
        // The press would reach the map as a click too, and place a corner on top of the first.
        handle.on('click', (event: { originalEvent: MouseEvent }) => {
          event.originalEvent.stopPropagation();
          onEdit({ kind: 'close' });
        });
      }
      return handle;
    });
    const midpoints = movesCorners
      ? sideMidpoints(boundary).map((midpoint, side) => {
          const handle = handleAt(midpoint, { className: 'border-midpoint', scale: 0.5 });
          handle.on('dragend', () => onEdit({ kind: 'insert', side, corner: droppedAndPutBack(handle, midpoint) }));
          return handle;
        })
      : [];
    return () => [...corners, ...midpoints].forEach((handle) => handle.remove());
  }, [boundary, borderEditing, borderColours.outline, mapGeneration]);

  const placesCorners = borderEditing?.placesCorners === true;
  const onEdit = borderEditing?.onEdit;
  useEffect(() => {
    const current = map.current;
    if (!current || !placesCorners || !onEdit) return;
    const place = (event: MapMouseEvent) =>
      onEdit({ kind: 'place', corner: { latitude: event.lngLat.lat, longitude: event.lngLat.lng } });
    current.on('click', place);
    return () => {
      current.off('click', place);
    };
  }, [placesCorners, onEdit, mapGeneration]);

  useEffect(() => {
    const current = map.current;
    if (!current || !onPositionPick || placesCorners) return;
    const pick = (event: MapMouseEvent) =>
      onPositionPick({ latitude: event.lngLat.lat, longitude: event.lngLat.lng });
    current.on('click', pick);
    return () => {
      current.off('click', pick);
    };
  }, [onPositionPick, placesCorners, mapGeneration]);

  // The pin is built with the map, so hiding it is taking it off rather than never making it.
  useEffect(() => {
    const pin = marker.current;
    const current = map.current;
    if (!pin || !current) return;
    pin.remove();
    if (showMarker) pin.addTo(current);
  }, [showMarker, hasSource]);

  const coordinates = t('map.coordinates', {
    latitude: latitude.toFixed(5),
    longitude: longitude.toFixed(5),
  });

  if (!selected) {
    return (
      <div className="flex h-full flex-col items-center justify-center gap-2 text-sm">
        <p>{t('map.noSource')}</p>
        <p className="font-mono">{coordinates}</p>
      </div>
    );
  }

  return (
    <div className="relative h-full w-full">
      <div ref={container} className="h-full w-full" />
      {sources.length > 1 && (
        <div className="absolute top-2 right-2 flex flex-col gap-1" role="group" aria-label={t('map.baseLayer')}>
          {sources.map((source) => (
            <button
              key={source.id}
              type="button"
              onClick={() => selectSource(source.name)}
              aria-pressed={source.name === selected.name}
              className={CONTROL_CLASSES}
            >
              {source.name}
            </button>
          ))}
        </div>
      )}
      {onPositionPick && pickAtMiddleLabel && (
        <>
          <svg
            viewBox="0 0 24 24"
            aria-hidden="true"
            data-testid="middle-of-the-map"
            className="pointer-events-none absolute top-1/2 left-1/2 h-8 w-8 -translate-x-1/2 -translate-y-1/2"
          >
            <path d="M12 1v22M1 12h22" stroke="#ffffff" strokeWidth="4" />
            <path d="M12 2v20M2 12h20" stroke="#0f172a" strokeWidth="1.5" />
          </svg>
          <button
            type="button"
            onClick={() => {
              const middle = map.current?.getCenter();
              if (middle) onPositionPick({ latitude: middle.lat, longitude: middle.lng });
            }}
            className={`absolute bottom-2 left-2 ${CONTROL_CLASSES}`}
          >
            {pickAtMiddleLabel}
          </button>
        </>
      )}
      {showMarker && (
        <button
          type="button"
          onClick={() =>
            map.current?.flyTo({ center: [longitude, latitude], zoom: focusZoom ?? initialZoom })}
          className={`absolute bottom-2 right-2 ${CONTROL_CLASSES}`}
        >
          {t('map.recentre')}
        </button>
      )}
      <div className="absolute top-2 left-2 flex flex-col items-start gap-1">
        {/* Offered only where the model declares something to raise, so the control never promises a
            view this map cannot draw. */}
        {canTilt && (
          <button type="button" onClick={() => setTiltWanted(() => !tilted)} className={CONTROL_CLASSES}>
            {tilted ? t('map.lookDown') : t('map.tilt')}
          </button>
        )}
        <button
          type="button"
          onClick={() => map.current?.resetNorth()}
          className={`flex items-center gap-1 ${CONTROL_CLASSES}`}
        >
          <Navigation2 size={12} aria-hidden="true" style={{ transform: `rotate(${-bearing}deg)` }} />
          {t('map.northUp')}
        </button>
        {tilesUnreachable && (
          <p role="status" className={CONTROL_CLASSES}>
            {t('map.tilesUnreachable')}
          </p>
        )}
      </div>
      {showMarker && (
        <p className={`absolute bottom-2 left-2 font-mono ${CONTROL_CLASSES}`}>{coordinates}</p>
      )}
    </div>
  );
}

function droppedAndPutBack(handle: Marker, point: BoundaryPoint): BoundaryPoint {
  const at = handle.getLngLat();
  handle.setLngLat([point.longitude, point.latitude]);
  return { latitude: at.lat, longitude: at.lng };
}

// Setting the projection or the sky repaints the map, which settles into the idle this runs on; set
// on every one of those, the map never stops drawing. Each is set once per style.
function drawOnAGlobeUnderASky(map: MapLibreMap): void {
  if (map.getProjection()?.type !== GLOBE.type) map.setProjection(GLOBE);
  if (!map.getSky()) map.setSky(SKY);
}

function raiseTheGround(map: MapLibreMap, ground: NonNullable<RaisedGround['terrain']>): void {
  if (!map.getSource(TERRAIN_SOURCE_ID)) {
    map.addSource(TERRAIN_SOURCE_ID, {
      type: 'raster-dem',
      tiles: [ground.tileUrl],
      tileSize: 256,
      encoding: ground.encoding,
      maxzoom: TERRAIN_DEEPEST_ZOOM,
    });
  }
  // Draping the ground is not a call that can be repeated: maplibre rebuilds the terrain and its
  // render-to-texture cache each time, and fires the event whose own handler repaints the map —
  // which settles into the idle this runs on, and never stops.
  if (!map.getTerrain()) {
    map.setTerrain({ source: TERRAIN_SOURCE_ID, exaggeration: ground.exaggeration });
  }
}

function raiseTheBuildings(map: MapLibreMap, sourceLayer: string): void {
  if (map.getLayer(BUILDINGS_LAYER_ID)) return;
  // Which source inside the style holds them is the style's business, not the model's: the model
  // names the layer, and the first vector source is the one a vector basemap keeps it in.
  const vectorSource = Object.entries(map.getStyle()?.sources ?? {})
    .find(([, source]) => (source as { type?: string }).type === 'vector')?.[0];
  if (!vectorSource) return;
  map.addLayer({
    id: BUILDINGS_LAYER_ID,
    type: 'fill-extrusion',
    source: vectorSource,
    'source-layer': sourceLayer,
    paint: {
      'fill-extrusion-color': BUILDING_COLOUR,
      // What the footprint says it is, or a storey's worth where it says nothing — massing to
      // read the place by, never a claim about anybody's house.
      'fill-extrusion-height': ['coalesce', ['get', 'render_height'], ['get', 'height'], 3],
      'fill-extrusion-base': ['coalesce', ['get', 'render_min_height'], ['get', 'min_height'], 0],
      'fill-extrusion-opacity': 0.85,
    },
  });
}

type Overlay = Feature | FeatureCollection | null;

/** Keeps one source and its layers on the map, through every style swap, for as long as there is something to
 *  show. */
function useOverlay(
  map: RefObject<MapLibreMap | null>,
  mapGeneration: number,
  sourceId: string,
  data: Overlay,
  layers: readonly AddLayerObject[],
): void {
  // Remembered because rewriting a source's data repaints the map, which settles into another idle: a map
  // rewriting it on each of those would never stop drawing.
  const shown = useRef<Overlay | undefined>(undefined);
  useEffect(() => {
    const current = map.current;
    if (!current) return;
    // Changing a style maplibre has not finished loading throws, and a throw in an effect takes the whole page
    // down with it. A style swap wipes every source the style did not bring, and every styledata can come while
    // the sources are still loading, so the idle is what draws once the style is in.
    const draw = () => {
      if (!current.isStyleLoaded()) return;
      const onTheMap = current.getSource(sourceId) !== undefined;
      if (!onTheMap && data === null) return;
      if (onTheMap && shown.current === data) return;
      showOverlay(current, sourceId, data, layers);
      shown.current = data;
    };
    draw();
    current.on('styledata', draw);
    current.on('idle', draw);
    return () => {
      current.off('styledata', draw);
      current.off('idle', draw);
    };
  }, [map, mapGeneration, sourceId, data, layers]);
}

function showOverlay(map: MapLibreMap, sourceId: string, data: Overlay, layers: readonly AddLayerObject[]): void {
  const drawn = map.getSource(sourceId) as GeoJSONSource | undefined;
  if (data === null) {
    if (!drawn) return;
    layers.forEach((layer) => map.removeLayer(layer.id));
    map.removeSource(sourceId);
    return;
  }
  if (drawn) {
    drawn.setData(data);
    return;
  }
  map.addSource(sourceId, { type: 'geojson', data });
  layers.forEach((layer) => map.addLayer(layer));
}

function polygonOf(corners: readonly BoundaryPoint[]): Feature<Polygon> {
  const ring = [...corners, corners[0]].map((corner) => [corner.longitude, corner.latitude]);
  return { type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [ring] } };
}

function borderLayers(colours: BorderColours): AddLayerObject[] {
  return [
    {
      id: `${BOUNDARY_SOURCE_ID}-fill`,
      type: 'fill',
      source: BOUNDARY_SOURCE_ID,
      paint: { 'fill-color': colours.fill, 'fill-opacity': colours.fillOpacity },
    },
    {
      id: `${BOUNDARY_SOURCE_ID}-line`,
      type: 'line',
      source: BOUNDARY_SOURCE_ID,
      paint: { 'line-color': colours.outline, 'line-width': 2 },
    },
  ];
}

function approximateAreaLayers(colours: BorderColours): AddLayerObject[] {
  return [
    {
      id: `${APPROXIMATE_AREA_SOURCE_ID}-line`,
      type: 'line',
      source: APPROXIMATE_AREA_SOURCE_ID,
      paint: { 'line-color': colours.outline, 'line-width': 2, 'line-dasharray': [2, 2] },
    },
  ];
}

const EDGE_SHARE_OF_A_SOLID_AREA = 1 / 12;
const WIDEST_EDGE_OF_A_SOLID_AREA_PIXELS = 1;
const SMALLEST_SOLID_AREA_WITH_AN_EDGE_PIXELS = 4;
const WHOLE_ZOOMS = Array.from({ length: 23 }, (_, zoom) => zoom);

function lineWidthAt(zoom: number): ExpressionSpecification {
  const pixelsAcross: ExpressionSpecification = ['*', ['get', 'pixelsAcrossAtZoomNought'], 2 ** zoom];
  return [
    'case',
    ['!', ['get', 'solid']], ['case', ['get', 'highlighted'], 4, 2],
    ['<', pixelsAcross, SMALLEST_SOLID_AREA_WITH_AN_EDGE_PIXELS], 0,
    ['min', WIDEST_EDGE_OF_A_SOLID_AREA_PIXELS, ['*', pixelsAcross, EDGE_SHARE_OF_A_SOLID_AREA]],
  ];
}

// The map library accepts the zoom only as the input of an interpolation, so the width is worked out at each whole zoom.
const LINE_WIDTH = ['interpolate', ['exponential', 2], ['zoom'], ...WHOLE_ZOOMS.flatMap((zoom) => [zoom, lineWidthAt(zoom)])] as ExpressionSpecification;

const LAYER_FEATURES_LAYERS: readonly AddLayerObject[] = [
  {
    id: LAYER_FEATURES_FILL_LAYER_ID,
    type: 'fill',
    source: LAYER_FEATURES_SOURCE_ID,
    filter: ['match', ['geometry-type'], ['Polygon', 'MultiPolygon'], true, false],
    paint: {
      'fill-color': ['get', 'colour'],
      'fill-opacity': ['case', ['get', 'faded'], FADED_OPACITY, ['get', 'solid'], 1, ['get', 'highlighted'], 0.55, 0.25],
    },
  },
  {
    id: `${LAYER_FEATURES_SOURCE_ID}-line`,
    type: 'line',
    source: LAYER_FEATURES_SOURCE_ID,
    filter: ['match', ['geometry-type'], ['Point', 'MultiPoint'], false, true],
    paint: {
      'line-color': ['case', ['!', ['get', 'solid']], ['get', 'colour'], ['get', 'highlighted'], MARKED_EDGE_COLOUR, SOLID_EDGE_COLOUR],
      'line-width': LINE_WIDTH,
      'line-opacity': ['case', ['get', 'faded'], FADED_OPACITY, 1],
    },
  },
  {
    id: `${LAYER_FEATURES_SOURCE_ID}-point`,
    type: 'circle',
    source: LAYER_FEATURES_SOURCE_ID,
    filter: ['match', ['geometry-type'], ['Point', 'MultiPoint'], true, false],
    paint: { 'circle-color': ['get', 'colour'], 'circle-radius': ['case', ['get', 'highlighted'], 7, 4] },
  },
];

function layerFeatureCollection(features: readonly DrawnLayerFeature[] | undefined, latitude: number): FeatureCollection | null {
  return features?.length
    ? {
        type: 'FeatureCollection',
        features: features.map((feature) => ({
          type: 'Feature' as const,
          geometry: feature.geometry,
          properties: {
            colour: feature.colour ?? LAYER_FEATURE_COLOUR,
            highlighted: feature.highlighted,
            name: feature.name,
            faded: feature.faded ?? false,
            solid: feature.solidAcrossMetres !== undefined,
            pixelsAcrossAtZoomNought: pixelsAtZoomNought(feature.solidAcrossMetres ?? 0, latitude),
          },
        })),
      }
    : null;
}

function plotsLayers(colours: BorderColours): AddLayerObject[] {
  return [
    {
      // A plot is pressed anywhere inside it, so every plot has a fill, seen only on the chosen one.
      id: PLOTS_FILL_LAYER_ID,
      type: 'fill',
      source: PLOTS_SOURCE_ID,
      paint: { 'fill-color': colours.fill, 'fill-opacity': ['case', ['get', 'chosen'], colours.fillOpacity, 0] },
    },
    {
      id: `${PLOTS_SOURCE_ID}-line`,
      type: 'line',
      source: PLOTS_SOURCE_ID,
      paint: {
        'line-color': ['case', ['get', 'chosen'], colours.outline, PLOT_OUTLINE_COLOUR],
        'line-width': ['case', ['get', 'chosen'], 3, 1],
      },
    },
  ];
}
