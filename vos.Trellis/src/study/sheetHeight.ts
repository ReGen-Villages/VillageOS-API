const SHEET_HEIGHT_KEY = 'study.sheetHeight';

/** The storage is handed as a function because merely reaching it throws where the browser blocks it. */
export function storedSheetHeight(storage: () => Storage): number | null {
  try {
    const height = Number(storage().getItem(SHEET_HEIGHT_KEY) ?? Number.NaN);
    return Number.isFinite(height) && height > 0 ? height : null;
  } catch {
    return null;
  }
}

export function storeSheetHeight(storage: () => Storage, height: number | null): void {
  try {
    if (height === null) storage().removeItem(SHEET_HEIGHT_KEY);
    else storage().setItem(SHEET_HEIGHT_KEY, String(height));
  } catch {
    // A browser that keeps nothing opens the sheet at its default height next time.
  }
}
