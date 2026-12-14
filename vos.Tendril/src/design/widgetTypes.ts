import type { Widget } from '../types/dashboard';

const EVERY_WIDGET_TYPE: Record<Widget['type'], true> = {
  kpi: true,
  funnel: true,
  bullet: true,
  table: true,
  listDetail: true,
  gantt: true,
  leaderboard: true,
  verdict: true,
  working: true,
  exceptionBar: true,
  rangeBar: true,
  boxPlot: true,
  depthProfile: true,
  polarShares: true,
  densityGrid: true,
  gridMap: true,
  profileLine: true,
  raisedSurface: true,
  lineSeries: true,
  columns: true,
  heatmap: true,
  stackedShares: true,
  divergingBar: true,
  smallMultiples: true,
  monthStrip: true,
  overlayMap: true,
  action: true,
  form: true,
};

export const WIDGET_TYPES = Object.keys(EVERY_WIDGET_TYPE) as Widget['type'][];
