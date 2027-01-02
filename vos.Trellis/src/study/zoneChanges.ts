import { createContext, useContext } from 'react';
import type { BoundaryPoint } from '../utils/borderGeometry';

/** With corners a new zone is drawn, with an identifier that zone is changed or removed. What is left out stays as it is. */
export interface ZoneChange {
  id?: string;
  corners?: readonly BoundaryPoint[];
  usesNotAllowed?: readonly string[];
  limits?: readonly ZoneLimitChange[];
  source?: string;
  remove?: boolean;
}

/** Without a figure the limit is withdrawn. */
export interface ZoneLimitChange {
  limit: string;
  figure?: number;
  source?: string;
}

/** Answers with the identifier of the zone, or null after a removal. */
export type ChangeZone = (change: ZoneChange) => Promise<string | null>;

const ZoneChangesContext = createContext<ChangeZone | null>(null);

export const ZoneChangesProvider = ZoneChangesContext.Provider;

/** Null on a page that takes no edits. */
export function useZoneChanges(): ChangeZone | null {
  return useContext(ZoneChangesContext);
}
