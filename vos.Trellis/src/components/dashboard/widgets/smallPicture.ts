import { createContext } from 'react';

export type Answers = 'waiting' | 'failed' | 'arrived';

/** Present where a chart is drawn as a small picture; the chart reports whether its answers arrived to whoever draws the tile. */
export const SmallPicture = createContext<{ answers: Answers; report: (answers: Answers) => void } | null>(null);
