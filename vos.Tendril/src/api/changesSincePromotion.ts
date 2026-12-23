import { tendrilWord } from '../i18n/words';
import type { RecordChanges } from '../types/vos';
import type { ModelReads } from './modelReads';

const MOST_RECORDS_IN_ONE_REQUEST = 100;

export async function changesSincePromotion(
  recordIds: string[], followedPredicateIds: string[], reads: ModelReads,
): Promise<Map<string, RecordChanges>> {
  const changes = new Map<string, RecordChanges>();
  if (recordIds.length === 0) return changes;
  if (!reads.changesSincePromotion) throw new Error(tendrilWord('cannotReadChanges'));
  for (let start = 0; start < recordIds.length; start += MOST_RECORDS_IN_ONE_REQUEST) {
    const { records } = await reads.changesSincePromotion({
      RecordIds: recordIds.slice(start, start + MOST_RECORDS_IN_ONE_REQUEST),
      FollowedPredicateNames: followedPredicateIds,
    });
    for (const record of records) changes.set(record.record, record);
  }
  return changes;
}
