import type { Widget } from '../types/dashboard';

/** The widgets a chat shows as their title and one sentence, each with the key of that sentence. */
export const SHOWN_ONLY_IN_THE_CONSOLE = {
  action: 'pageView.actionList',
  form: 'pageView.form',
  overlayMap: 'pageView.drawing',
  placesMap: 'pageView.drawing',
} as const satisfies Partial<Record<Widget['type'], string>>;

export const isShownOnlyInTheConsole = (type: string): type is keyof typeof SHOWN_ONLY_IN_THE_CONSOLE => type in SHOWN_ONLY_IN_THE_CONSOLE;
