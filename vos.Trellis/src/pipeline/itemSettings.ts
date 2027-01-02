export const ON_ITEM_ERROR = ['fail', 'continue'] as const;
export type OnItemError = (typeof ON_ITEM_ERROR)[number];

export interface ItemSettings {
  onItemError?: OnItemError;
  /** Null once cleared, so publishing empties the live node's number. Absent on a node that states none, where
   *  publishing leaves the live node's number as it is. */
  itemsAtOnce?: number | null;
}

export const ITEM_SETTINGS = ['onItemError', 'itemsAtOnce'] as const satisfies readonly (keyof ItemSettings)[];

/** Text that is no number is kept as NaN, so validation reports it rather than the save dropping it. */
export function itemSettingsOf(stated: Record<string, unknown>): ItemSettings {
  const { onItemError, itemsAtOnce } = stated;
  const settings: ItemSettings = {};
  if (typeof onItemError === 'string')
    settings.onItemError = onItemError.toLowerCase() === 'continue' ? 'continue' : 'fail';
  if (itemsAtOnce === null || (typeof itemsAtOnce === 'string' && itemsAtOnce.trim() === '')) settings.itemsAtOnce = null;
  else if (itemsAtOnce !== undefined) settings.itemsAtOnce = Number(itemsAtOnce);
  return settings;
}

export function itemsAtOnceIsOutOfRange(itemsAtOnce: number | null | undefined): boolean {
  return typeof itemsAtOnce === 'number' && !(Number.isInteger(itemsAtOnce) && itemsAtOnce >= 1);
}
