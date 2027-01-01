import { tendrilWord } from '../i18n/words';
import type { InputChange, RecordChanges } from '../types/vos';
import { dateIn } from '../wording/formatNumber';
import { subjectOf, valueText } from './differingLines';

const HEADINGS = {
  promotion: { changed: 'changedSincePromotion', same: 'sameAsPromotion' },
  decision: { changed: 'changedSinceDecision', same: 'sameAsDecision' },
} as const;

export function changesHeading({ comparedWith, comparedAt, changes }: RecordChanges, language: string): string | null {
  if (comparedWith === null || comparedAt === null) return null;
  const at = dateIn(new Date(comparedAt), language, { dateStyle: 'medium', timeStyle: 'short' });
  const heading = HEADINGS[comparedWith];
  return tendrilWord(changes.length > 0 ? heading.changed : heading.same, { at });
}

export function changeLine(change: InputChange, language: string): string {
  return tendrilWord('changedFromTo', {
    subject: subjectOf(change),
    earlier: change.earlierKnown ? valueText(change.earlier, language) : tendrilWord('earlierNotKnown'),
    now: valueText(change.now, language),
  });
}

export function changesUnreadable(reason: string): string {
  return `${tendrilWord('changesUnreadable')} ${reason}`;
}
