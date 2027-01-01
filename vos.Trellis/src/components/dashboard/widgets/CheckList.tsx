import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { CheckListItem, CheckListWidget, ResolveContext } from '@tendril-ui/tendril';
import { asRows, checkListGroupName, checkListItems, reasonsOn, useBindings, verdictReadings } from '@tendril-ui/tendril';
import { useStudyEditing } from '../../../study/studyEditing';
import { Refusal } from './InputControl';
import { WidgetCard } from './WidgetCard';

export function CheckList({ widget, context }: { widget: CheckListWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [rows] = useBindings([widget.rows], context);
  const items = checkListItems(asRows(rows.value), widget, context.index, i18n.language);
  const verdicts = items.map(({ input }) => reasonsOn(input.thingId, widget.reasons));
  const held = useBindings(verdicts, context);
  const reasons = new Map(items.map(({ input, label }, at) => [
    input.thingId,
    verdictReadings({ label, verdicts: verdicts[at], format: widget.format }, asRows(held[at]?.value ?? null), i18n.language)
      .map(({ sentence }) => sentence),
  ]));

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <div className="mt-2 grid gap-4 sm:grid-cols-2">
        {widget.groups.map((group) => {
          const inGroup = items.filter((item) => item.group === group);
          return inGroup.length === 0 ? null : (
            <Group key={group} name={checkListGroupName(group, context.index, i18n.language)}>
              {inGroup.map((item) => <Tick key={item.input.thingId} item={item} reasons={reasons.get(item.input.thingId) ?? []} />)}
            </Group>
          );
        })}
      </div>
    </WidgetCard>
  );
}

function Group({ name, children }: { name: string; children: React.ReactNode }) {
  return (
    <div role="group" aria-label={name} className="min-w-0">
      <div className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-zinc-500 dark:text-zinc-400">{name}</div>
      <div className="flex flex-col gap-2">{children}</div>
    </div>
  );
}

function Tick({ item: { input, label, isIncluded, isAvailable }, reasons }: { item: CheckListItem; reasons: string[] }) {
  const editing = useStudyEditing();
  const reasonsId = useId();
  const inputId = editing && input.isEditable ? input.inputId : undefined;
  const unsaved = inputId === undefined ? undefined : editing?.unsaved(input.thingId, inputId);
  const refusal = inputId === undefined ? undefined : editing?.refusal(input.thingId, inputId);
  const shown = typeof unsaved?.value === 'boolean' ? unsaved.value : isIncluded;
  return (
    <div className="text-sm">
      <label className="flex items-start gap-2">
        <input
          type="checkbox"
          aria-label={label}
          aria-describedby={reasons.length > 0 ? reasonsId : undefined}
          aria-busy={unsaved !== undefined}
          ref={(box) => {
            if (box) box.indeterminate = shown === null;
          }}
          checked={shown === true}
          disabled={inputId === undefined || (!isAvailable && shown !== true)}
          onChange={(event) => inputId !== undefined && editing?.edit({ thingId: input.thingId, inputId, value: event.target.checked })}
          className="mt-0.5 aria-busy:opacity-50"
        />
        <span>{label}</span>
      </label>
      {reasons.length > 0 && (
        <p id={reasonsId} className="ms-6 text-xs text-zinc-500 dark:text-zinc-400">{reasons.join(' ')}</p>
      )}
      {refusal && <Refusal reason={refusal} />}
    </div>
  );
}
