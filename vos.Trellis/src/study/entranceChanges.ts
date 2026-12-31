import { createContext, useContext } from 'react';

/** Without a number a new entrance is marked, with one the entrance of that number is moved, switched or removed. */
export interface EntranceChange {
  number?: number;
  latitude?: number;
  longitude?: number;
  remove?: boolean;
  mobilityHub?: boolean;
}

export interface MarkedEntrance {
  number: number;
  latitude: number;
  longitude: number;
}

/** Answers with the entrance where the intake stored it, or null after a removal. */
export type ChangeEntrance = (change: EntranceChange) => Promise<MarkedEntrance | null>;

const EntranceChangesContext = createContext<ChangeEntrance | null>(null);

export const EntranceChangesProvider = EntranceChangesContext.Provider;

/** Null on a page that takes no edits. */
export function useEntranceChanges(): ChangeEntrance | null {
  return useContext(EntranceChangesContext);
}
