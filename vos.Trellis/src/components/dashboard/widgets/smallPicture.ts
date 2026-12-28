import { createContext, useContext, useEffect } from 'react';
import type { Widget } from '@tendril-ui/tendril';

export const DRAWN_AS_SMALL_PICTURES: ReadonlySet<Widget['type']> = new Set([
  'lineSeries', 'columns', 'rangeBar', 'boxPlot', 'heatmap', 'stackedShares', 'divergingBar', 'densityGrid', 'depthProfile',
]);

export type Answers = 'waiting' | 'failed' | 'arrived';

interface SmallPictureState {
  answers: Answers;
  report: (answers: Answers, failure?: string) => void;
  drawsNothing: boolean;
  reportDrawsNothing: (nothing: boolean) => void;
}

/** Present where a chart is drawn as a small picture; the chart reports whether its answers arrived, and whether they
 *  left it anything to draw, to whoever draws the tile. */
export const SmallPicture = createContext<SmallPictureState | null>(null);

export function useReportDrawsNothing(nothing: boolean) {
  const reportDrawsNothing = useContext(SmallPicture)?.reportDrawsNothing;
  useEffect(() => reportDrawsNothing?.(nothing), [reportDrawsNothing, nothing]);
}
