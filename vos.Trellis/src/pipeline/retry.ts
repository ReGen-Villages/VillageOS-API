export const RETRY_FIELDS = ['attempts', 'pauseMinutes', 'pauseGrowth', 'pauseSpread', 'tryingMinutes'] as const;
export type RetryField = (typeof RETRY_FIELDS)[number];
export type RetrySettings = Partial<Record<RetryField, number>>;

/** Text that is no number is kept as NaN, so validation reports it rather than the save dropping it. */
export function retrySettingsOf(stated: Record<string, unknown>): RetrySettings | undefined {
  const settings: RetrySettings = {};
  for (const field of RETRY_FIELDS) {
    const raw = stated[field];
    if (typeof raw === 'number') settings[field] = raw;
    else if (typeof raw === 'string' && raw.trim() !== '') settings[field] = Number(raw);
  }
  return Object.keys(settings).length > 0 ? settings : undefined;
}

/** The orchestrator's own bounds; it reads no other number while the count is empty. */
export function retryIsOutOfRange(retry: RetrySettings | undefined): boolean {
  if (retry?.attempts === undefined) return false;
  const { attempts, pauseMinutes = 0, pauseGrowth = 1, pauseSpread = 0, tryingMinutes = 1 } = retry;
  return !(Number.isInteger(attempts) && attempts >= 1)
    || !(pauseMinutes >= 0) || !(pauseGrowth >= 1) || !(pauseSpread >= 0) || !(tryingMinutes > 0);
}
