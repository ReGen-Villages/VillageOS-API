import { createContext, useContext } from 'react';

export interface PopUps {
  /** The identifier of the Thing whose sections are open. */
  opened: string | null;
  open: (thingId: string, label: string) => void;
}

const PopUpsContext = createContext<PopUps | null>(null);

export const PopUpsProvider = PopUpsContext.Provider;

export function usePopUps(): PopUps | null {
  return useContext(PopUpsContext);
}
