import { createContext } from 'react';

/** Present where a chart's table takes the chart's place instead of opening under it. */
export const TableInPlace = createContext<{ shown: boolean; setShown: (shown: boolean) => void } | null>(null);

/** Where a card draws the table button and the table, outside the part it hides while the table is shown. */
export const TableSlot = createContext<HTMLElement | null>(null);
