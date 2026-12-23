import { createContext, useContext } from 'react';
import type { SharedRoom, StudyEdit } from './editsPerPause';

export interface StudyEditing {
  edit: (edit: StudyEdit, room?: SharedRoom) => void;
  /** Forgets the last edit of an input, unless it was sent already. */
  dropUnsent: (thingId: string, inputId: string) => void;
  /** What the person set and the model does not hold yet. */
  unsaved: (thingId: string, inputId: string) => StudyEdit | undefined;
  /** Why the model did not take the last edit, in the page language. */
  refusal: (thingId: string, inputId: string) => string | undefined;
}

const StudyEditingContext = createContext<StudyEditing | null>(null);

export const StudyEditingProvider = StudyEditingContext.Provider;

/** Null on a page that takes no edits, where a widget shows its figures and no controls. */
export function useStudyEditing(): StudyEditing | null {
  return useContext(StudyEditingContext);
}
