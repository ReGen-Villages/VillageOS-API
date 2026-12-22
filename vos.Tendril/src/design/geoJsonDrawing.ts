import type { Widget } from '../types/dashboard';

/** Where each widget kind draws a shape it binds: in a chart's own units, on a map, or not at all. Every kind is
 *  listed, so a new kind does not build until it says which it is. */
export const GEOJSON_DRAWN_IN: Record<Widget['type'], 'chartUnits' | 'map' | null> = {
  kpi: null,
  funnel: null,
  bullet: null,
  table: null,
  listDetail: null,
  gantt: null,
  leaderboard: null,
  verdict: null,
  working: null,
  exceptionBar: null,
  rangeBar: null,
  boxPlot: null,
  depthProfile: null,
  polarShares: null,
  densityGrid: 'chartUnits',
  gridMap: 'map',
  profileLine: null,
  raisedSurface: null,
  lineSeries: null,
  columns: null,
  monthStrip: null,
  overlayMap: 'map',
  heatmap: null,
  stackedShares: null,
  divergingBar: null,
  smallMultiples: null,
  action: null,
  form: null,
};
