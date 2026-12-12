import { createContext } from 'react';
import type { Widget } from '@tendril-ui/tendril';

export const DRAWN_AS_SMALL_PICTURES: ReadonlySet<Widget['type']> = new Set([
  'lineSeries', 'columns', 'rangeBar', 'boxPlot', 'heatmap', 'stackedShares', 'divergingBar', 'densityGrid', 'depthProfile',
]);

export type Answers = 'waiting' | 'failed' | 'arrived';

/** Present where a chart is drawn as a small picture; the chart reports whether its answers arrived to whoever draws the tile. */
export const SmallPicture = createContext<{ answers: Answers; report: (answers: Answers, failure?: string) => void } | null>(null);
