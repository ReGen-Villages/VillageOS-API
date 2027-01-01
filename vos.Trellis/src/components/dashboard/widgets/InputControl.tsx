import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { StudyInput } from '@tendril-ui/tendril';
import { nullableNumber, wordsInLanguage, writtenToItsStep } from '@tendril-ui/tendril';
import { numberIn } from '../../../i18n/numbers';
import type { StudyEditing } from '../../../study/studyEditing';
import { formatNumber } from './format';

export const CONTROL_CLASSES =
  'rounded-md border border-zinc-300 bg-white px-2 py-1 text-sm aria-busy:opacity-50 aria-invalid:border-red-600 disabled:cursor-not-allowed disabled:opacity-50 dark:border-zinc-700 dark:bg-zinc-900';

export function InputControl({ input, inputId, name, describedBy, editing, asSlider = false }: {
  input: StudyInput;
  inputId: string;
  name: string;
  describedBy?: string;
  editing: StudyEditing | null;
  asSlider?: boolean;
}) {
  const unsaved = editing?.unsaved(input.thingId, inputId);
  const value = unsaved && 'value' in unsaved ? unsaved.value : input.value;
  const refusal = editing?.refusal(input.thingId, inputId);
  const isDisabled = editing === null;
  const set = (next: unknown) => editing?.edit({ thingId: input.thingId, inputId, value: next });

  if (input.isYesOrNo)
    return (
      <>
        <input
          type="checkbox"
          aria-label={name}
          aria-describedby={describedBy}
          aria-busy={unsaved !== undefined}
          checked={value === true}
          disabled={isDisabled}
          onChange={(event) => set(event.target.checked)}
        />
        {refusal && <Refusal reason={refusal} />}
      </>
    );
  if (asSlider && input.lowest !== undefined && input.highest !== undefined)
    return (
      <SliderControl
        lowest={input.lowest}
        highest={input.highest}
        step={stepOf(input)}
        name={name}
        describedBy={describedBy}
        value={nullableNumber(value)}
        isBusy={unsaved !== undefined}
        isDisabled={isDisabled}
        refusal={refusal}
        onSet={set}
      />
    );
  return (
    <NumberControl
      input={input}
      name={name}
      describedBy={describedBy}
      value={nullableNumber(value)}
      isBusy={unsaved !== undefined}
      isDisabled={isDisabled}
      refusal={refusal}
      onSet={set}
      onNothingToSave={() => editing?.dropUnsent(input.thingId, inputId)}
    />
  );
}

function NumberControl({ input, name, describedBy, value, isBusy, isDisabled, refusal, onSet, onNothingToSave }: {
  input: StudyInput;
  name: string;
  describedBy?: string;
  value: number | null;
  isBusy: boolean;
  isDisabled: boolean;
  refusal: string | undefined;
  onSet: (value: number) => void;
  onNothingToSave: () => void;
}) {
  const { t } = useTranslation();
  const [typed, setTyped] = useState<string | null>(null);
  const { lowest, highest, step } = input;
  const inWords = (limit: number | undefined) => limit === undefined ? undefined : numberIn(limit);
  const isOutside = typed !== null && typed !== '' && isOutsideTheLimits(Number(typed), input);

  function type(text: string) {
    setTyped(text);
    if (text === '' || isOutsideTheLimits(Number(text), input)) onNothingToSave();
    else onSet(Number(text));
  }

  return (
    <>
      <input
        type="number"
        aria-label={name}
        aria-describedby={describedBy}
        aria-busy={isBusy}
        aria-invalid={isOutside}
        disabled={isDisabled}
        min={lowest}
        max={highest}
        step={stepOf(input)}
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

function SliderControl({ lowest, highest, step, name, describedBy, value, isBusy, isDisabled, refusal, onSet }: {
  lowest: number;
  highest: number;
  step: number | 'any';
  name: string;
  describedBy?: string;
  value: number | null;
  isBusy: boolean;
  isDisabled: boolean;
  refusal: string | undefined;
  onSet: (value: number) => void;
}) {
  const slider = useRef<HTMLInputElement>(null);
  const [draggedOver, setDraggedOver] = useState<number | null>(null);
  const shown = draggedOver ?? value;

  // React's onChange runs at every value a slider is dragged over. The browser's own change event comes once it is let go.
  useEffect(() => {
    const element = slider.current!;
    const letGo = () => {
      setDraggedOver(null);
      onSet(Number(element.value));
    };
    element.addEventListener('change', letGo);
    return () => element.removeEventListener('change', letGo);
  }, [onSet]);

  return (
    <>
      <input
        ref={slider}
        type="range"
        aria-label={name}
        aria-describedby={describedBy}
        aria-busy={isBusy}
        disabled={isDisabled}
        min={lowest}
        max={highest}
        step={step}
        value={shown ?? lowest}
        onChange={(event) => setDraggedOver(Number(event.target.value))}
        className="w-40 aria-busy:opacity-50 disabled:cursor-not-allowed disabled:opacity-50"
      />
      <span className="text-sm tabular-nums">{formatNumber(shown)}</span>
      {refusal && <Refusal reason={refusal} />}
    </>
  );
}

function stepOf({ step, isWhole }: StudyInput): number | 'any' {
  return step ?? (isWhole ? 1 : 'any');
}

export function Refusal({ reason }: { reason: string }) {
  return <p role="alert" className="mt-1 whitespace-normal text-xs text-red-700 dark:text-red-400">{reason}</p>;
}

export function UnsourcedMark({ input }: { input: StudyInput }) {
  const { i18n } = useTranslation();
  return input.isUnsourced ? <NoSourceMark status={wordsInLanguage(input.sourceStatus, i18n.language)} /> : null;
}

export function NoSourceMark({ status }: { status: string | undefined }) {
  return <span role="img" aria-label={status} title={status} className="text-red-600 dark:text-red-400">*</span>;
}

/** A value outside a single limit is the intake's to refuse, because its answer says which. */
function isOutsideTheLimits(value: number, { lowest, highest }: StudyInput): boolean {
  return lowest !== undefined && highest !== undefined && (value < lowest || value > highest);
}
