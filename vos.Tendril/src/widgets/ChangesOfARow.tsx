import type { RecordChanges } from '../types/vos';
import { changeLine, changesHeading, changesUnreadable } from './changeSentences';
import { subjectOf } from './differingLines';
import { MUTED_CLASS, REFUSAL_CLASS, TEXT_CLASS } from './roleClasses';

export function ChangesOfARow({ record, language }: { record: RecordChanges; language: string }) {
  if (record.error !== null) return <p className={`w-full text-sm ${REFUSAL_CLASS}`}>{changesUnreadable(record.error)}</p>;
  const heading = changesHeading(record, language);
  if (heading === null) return null;
  return (
    <div className="w-full text-sm">
      <p className={MUTED_CLASS}>{heading}</p>
      <ul className={TEXT_CLASS}>
        {record.changes.map((change) => <li key={`${change.thing} ${subjectOf(change)}`}>{changeLine(change, language)}</li>)}
      </ul>
    </div>
  );
}
