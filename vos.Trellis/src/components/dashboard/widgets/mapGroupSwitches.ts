const MAP_GROUPS_KEY = 'vos-map-groups';

/** The storage is handed as a function because merely reaching it throws where the browser blocks it. */
export function storedMapGroupSwitches(storage: () => Storage): Record<string, boolean> {
  try {
    const held: unknown = JSON.parse(storage().getItem(MAP_GROUPS_KEY) ?? '{}');
    if (held === null || typeof held !== 'object' || Array.isArray(held)) return {};
    return Object.fromEntries(Object.entries(held).filter((entry): entry is [string, boolean] => typeof entry[1] === 'boolean'));
  } catch {
    return {};
  }
}

export function storeMapGroupSwitch(storage: () => Storage, key: string, isOn: boolean): void {
  try {
    storage().setItem(MAP_GROUPS_KEY, JSON.stringify({ ...storedMapGroupSwitches(storage), [key]: isOn }));
  } catch {
    // A browser that keeps nothing opens the map with the page's own choice next time.
  }
}
