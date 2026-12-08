import type { Binding, BindingResult, Widget } from '@tendril-ui/tendril';

export interface WidgetWords {
  title: string | null;
  hint: string | null;
  says: string[];
}

export function widgetWordBindings(widget: Widget): (Binding | undefined)[] {
  void widget;
  return [];
}

/** `results` answer `widgetWordBindings` in its order. */
export function widgetWords(
  widget: Widget,
  results: readonly BindingResult[],
  language: string,
  spanWords: (first: string, last: string) => string,
): WidgetWords {
  void widget; void results; void language; void spanWords;
  return { title: 'not built', hint: 'not built', says: ['not built'] };
}
