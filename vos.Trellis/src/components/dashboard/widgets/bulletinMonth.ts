import { createContext } from 'react';
import type { Widget } from '@tendril-ui/tendril';

/** `month` counts from 1 for January. */
export type ShownMonth = {
  month: number;
  showMonth: (month: number) => void;
  moving: boolean;
  page: Widget;
};

export const BulletinMonth = createContext<ShownMonth | null>(null);
