import { useId } from 'react';
import type { DifferingLine } from '../api/dashboardWrites';
import { tendrilWord } from '../i18n/words';
import { MUTED_CLASS, TEXT_CLASS } from './roleClasses';
import { sideText, subjectOf, type Picked, type Side } from './differingLines';

const SIDES: readonly Side[] = ['project', 'submission'];

export function LinesToChoose({ lines, picked, onPick, disabled, language }: {
  lines: DifferingLine[];
  picked: Picked;
  onPick: (line: DifferingLine, side: Side) => void;
  disabled: boolean;
  language: string;
}) {
  const group = useId();
  return (
    <div className="flex w-full flex-col gap-2">
      <p className={`text-sm ${TEXT_CLASS}`}>{tendrilWord('chooseEachLine')}</p>
      {lines.map((line, position) => (
        <fieldset key={subjectOf(line)} disabled={disabled} className="flex flex-wrap items-center gap-3">
          <legend className={`text-sm ${MUTED_CLASS}`}>{subjectOf(line)}</legend>
          {SIDES.map((side) => (
            <label key={side} className={`flex items-center gap-1 text-sm ${TEXT_CLASS}`}>
              <input type="radio" name={`${group}-${position}`} checked={picked.get(line) === side} onChange={() => onPick(line, side)} />
              {sideText(line, side, language)}
            </label>
          ))}
        </fieldset>
      ))}
    </div>
  );
}

export function LinesKept({ lines, language }: { lines: DifferingLine[]; language: string }) {
  return (
    <div className={`mt-2 text-sm ${MUTED_CLASS}`}>
      <p>{tendrilWord('keptInTheProject')}</p>
      <ul>
        {lines.map((line) => (
          <li key={subjectOf(line)}>{`${subjectOf(line)}. ${SIDES.map((side) => `${sideText(line, side, language)}.`).join(' ')}`}</li>
        ))}
      </ul>
    </div>
  );
}
