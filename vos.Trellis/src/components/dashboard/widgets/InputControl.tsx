import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { StudyInput } from '@tendril-ui/tendril';
import { nullableNumber, wordsInLanguage } from '@tendril-ui/tendril';
import type { StudyEditing } from '../../../study/studyEditing';

export const CONTROL_CLASSES =
  'rounded-md border border-zinc-300 bg-white px-2 py-1 text-sm aria-busy:opacity-50 aria-invalid:border-red-600 dark:border-zinc-700 dark:bg-zinc-900';

export function InputControl({ input, inputId, name, describedBy, editing }: {
  input: StudyInput;
  inputId: string;
  name: string;
  describedBy?: string;
  editing: StudyEditing;
}) {
  const unsaved = editing.unsaved(input.thingId, inputId);
  const value = unsaved && 'value' in unsaved ? unsaved.value : input.value;
  const refusal = editing.refusal(input.thingId, inputId);
  const set = (next: unknown) => editing.edit({ thingId: input.thingId, inputId, value: next });

  if (input.isYesOrNo)
    return (
      <>
        <input
          type="checkbox"
          aria-label={name}
          aria-describedby={describedBy}
          aria-busy={unsaved !== undefined}
          checked={value === true}
          onChange={(event) => set(event.target.checked)}
        />
        {refusal && <Refusal reason={refusal} />}
      </>
    );
  return (
    <NumberControl
      input={input}
      name={name}
      describedBy={describedBy}
      value={nullableNumber(value)}
      isBusy={unsaved !== undefined}
      refusal={refusal}
      onSet={set}
    />
  );
}

function NumberControl({ input, name, describedBy, value, isBusy, refusal, onSet }: {
  input: StudyInput;
  name: string;
  describedBy?: string;
  value: number | null;
  isBusy: boolean;
  refusal: string | undefined;
  onSet: (value: number) => void;
}) {
  const { t, i18n } = useTranslation();
  const [typed, setTyped] = useState<string | null>(null);
  const { lowest, highest, step } = input;
  const inWords = (limit: number | undefined) => limit?.toLocaleString(i18n.language);
  const isOutside = typed !== null && typed !== '' && isOutsideTheLimits(Number(typed), input);

  function type(text: string) {
    setTyped(text);
    if (text !== '' && !isOutsideTheLimits(Number(text), input)) onSet(Number(text));
  }

  return (
    <>
      <input
        type="number"
        aria-label={name}
        aria-describedby={describedBy}
        aria-busy={isBusy}
        aria-invalid={isOutside}
        min={lowest}
        max={highest}
        step={step ?? (input.isWhole ? 1 : 'any')}
        value={typed ?? writtenToItsStep(value, step)}
        onChange={(event) => type(event.target.value)}
        onBlur={() => setTyped(null)}
        className={`w-28 text-right tabular-nums ${CONTROL_CLASSES}`}
      />
      {isOutside
        ? <Refusal reason={t('widgets.inputs.outside', { lowest: inWords(lowest), highest: inWords(highest) })} />
        : refusal && <Refusal reason={refusal} />}
    </>
  );
}

export function Refusal({ reason }: { reason: string }) {
  return <p role="alert" className="mt-1 whitespace-normal text-xs text-red-700 dark:text-red-400">{reason}</p>;
}

export function UnsourcedMark({ input }: { input: StudyInput }) {
  const { i18n } = useTranslation();
  const status = wordsInLanguage(input.sourceStatus, i18n.language);
  if (!input.isUnsourced) return null;
  return <span role="img" aria-label={status} title={status} className="text-red-600 dark:text-red-400">*</span>;
}

export function writtenToItsStep(value: number | null, step: number | undefined): string {
  if (value === null) return '';
  if (step === undefined) return String(value);
  const places = String(step).split('.')[1]?.length ?? 0;
  return String(Number(value.toFixed(places)));
}

/** A value outside a single limit is the intake's to refuse, because its answer says which. */
function isOutsideTheLimits(value: number, { lowest, highest }: StudyInput): boolean {
  return lowest !== undefined && highest !== undefined && (value < lowest || value > highest);
}
