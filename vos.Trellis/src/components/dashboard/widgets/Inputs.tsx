import { useId, type ReactNode } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { InputField, InputsWidget, NumberFormat, ResolveContext, Row, StudyInput, VosThing } from '@tendril-ui/tendril';
import { asRows, choiceOn, inputOn, nullableNumber, thingOfField, useBindings, wordsInLanguage } from '@tendril-ui/tendril';
import { useStudyEditing } from '../../../study/studyEditing';
import { formatNumber, writtenToItsStep } from './format';
import { CONTROL_CLASSES, InputControl, Refusal, UnsourcedMark } from './InputControl';
import { rowLabel } from './rowLabel';
import { WidgetCard } from './WidgetCard';

type ValueField = Extract<InputField, { property: string }>;
type ChoiceField = Extract<InputField, { predicate: string }>;

export function Inputs({ widget, context }: { widget: InputsWidget; context: ResolveContext }) {
  const reached = useBindings(widget.fields.map(thingOfField), context);
  const offered = useBindings(widget.fields.map((field) => ('predicate' in field ? field.choicesFrom : undefined)), context);
  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <div className="mt-2 grid gap-4 sm:grid-cols-2">
        {widget.fields.map((field, at) => {
          const thing = context.index.byId.get(String(reached[at].value));
          if (!thing) return null;
          return 'predicate' in field
            ? <Choice key={at} field={field} thing={thing} rows={asRows(offered[at].value)} context={context} />
            : <Value key={at} field={field} input={inputOn(thing, field.property, context.index)} />;
        })}
      </div>
    </WidgetCard>
  );
}

function Value({ field, input }: { field: ValueField; input: StudyInput }) {
  const { t, i18n } = useTranslation();
  const editing = useStudyEditing();
  const hintId = useId();
  const name = wordsInLanguage(input.words, i18n.language) ?? field.property;
  const hint = wordsInLanguage(input.explanation, i18n.language);
  const inputId = input.isEditable && !field.readOnly ? input.inputId : undefined;
  const isTakenBack = inputId !== undefined && editing?.unsaved(input.thingId, inputId)?.withdraw === true;
  return (
    <Labelled name={name} mark={<UnsourcedMark input={input} />}>
      <div className="flex flex-wrap items-center gap-2">
        {inputId !== undefined
          ? <InputControl input={input} inputId={inputId} name={name} describedBy={hint && hintId} editing={editing} />
          : <span className="tabular-nums">{shown(input, field.format, t)}</span>}
        {input.unit && <span className="text-xs text-zinc-500 dark:text-zinc-400">{wordsInLanguage(input.unit, i18n.language)}</span>}
        {editing && inputId !== undefined && field.estimateLabel && input.isStated && !isTakenBack && (
          <button
            type="button"
            aria-label={`${field.estimateLabel}: ${name}`}
            onClick={() => editing.edit({ thingId: input.thingId, inputId, withdraw: true })}
            className="text-xs underline"
          >
            {field.estimateLabel}
          </button>
        )}
      </div>
      {hint && <p id={hintId} className="mt-1 text-xs text-zinc-500 dark:text-zinc-400">{hint}</p>}
      {input.sources.map(({ title, address }, at) => (
        <p key={at} className="mt-1 text-xs text-zinc-500 dark:text-zinc-400">
          {address ? <a href={address} target="_blank" rel="noreferrer" className="underline">{title}</a> : title}
        </p>
      ))}
    </Labelled>
  );
}

function Choice({ field, thing, rows, context }: { field: ChoiceField; thing: VosThing; rows: Row[]; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const editing = useStudyEditing();
  const modelsChoiceId = useId();
  const { inputId, chosenId, isStated, isEditable } = choiceOn(thing, field.predicate, context.index);
  const unsaved = editing?.unsaved(thing.Id, inputId);
  const chosen = unsaved?.chosenId ?? chosenId;
  const modelsChoice = chosen !== undefined && !isStated && unsaved === undefined && (
    <p id={modelsChoiceId} className="mt-1 text-xs text-zinc-500 dark:text-zinc-400">{t('widgets.inputs.modelsChoice')}</p>
  );
  const refusal = editing?.refusal(thing.Id, inputId);
  const labelOf = (row: Row) => rowLabel(row, 'name', 'wording', i18n.language);
  const choices = field.orderKey === undefined ? rows : inOrderOf(field.orderKey, rows);
  if (!isEditable) {
    const held = rows.find((row) => row.id === chosen);
    return <Labelled name={field.label}><span>{held ? labelOf(held) : '—'}</span>{modelsChoice}</Labelled>;
  }
  return (
    <Labelled name={field.label}>
      <select
        aria-label={field.label}
        aria-describedby={modelsChoice ? modelsChoiceId : undefined}
        aria-busy={unsaved !== undefined}
        value={chosen ?? ''}
        disabled={editing === null}
        onChange={(event) => editing?.edit({ thingId: thing.Id, inputId, chosenId: event.target.value })}
        className={CONTROL_CLASSES}
      >
        <option value="" disabled />
        {choices.map((row) => <option key={String(row.id)} value={String(row.id)}>{labelOf(row)}</option>)}
      </select>
      {modelsChoice}
      {refusal && <Refusal reason={refusal} />}
    </Labelled>
  );
}

function Labelled({ name, mark, children }: { name: string; mark?: ReactNode; children: ReactNode }) {
  return (
    <div className="min-w-0 text-sm">
      <div className="mb-1 font-medium">{name} {mark}</div>
      {children}
    </div>
  );
}

function shown(input: StudyInput, format: NumberFormat | undefined, t: TFunction): string {
  if (input.isYesOrNo) return input.value === null ? '—' : t(input.value === true ? 'widgets.inputs.yes' : 'widgets.inputs.no');
  const value = nullableNumber(input.value);
  if (value === null || format !== undefined) return formatNumber(value, format);
  return writtenToItsStep(value, input.step);
}

function inOrderOf(key: string, rows: Row[]): Row[] {
  const placeOf = (row: Row) => nullableNumber(row[key]) ?? Infinity;
  return [...rows].sort((one, other) => (placeOf(one) === placeOf(other) ? 0 : placeOf(one) - placeOf(other)));
}
