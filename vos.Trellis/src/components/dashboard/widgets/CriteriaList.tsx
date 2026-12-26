import { useTranslation } from 'react-i18next';
import type { BindingResult, CriteriaListWidget, ResolveContext, Row } from '@tendril-ui/tendril';
import { asRows, nullableNumber, reasonsOn, useBindings, verdictReadings } from '@tendril-ui/tendril';
import { rowLabel } from './rowLabel';
import { WidgetCard } from './WidgetCard';

export function CriteriaList({ widget, context }: { widget: CriteriaListWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [rows, judged] = useBindings([widget.rows, widget.judged], context);
  const placeOf = (row: Row) => (widget.orderKey === undefined ? null : nullableNumber(row[widget.orderKey])) ?? Infinity;
  const criteria = [...asRows(rows.value)].sort((one, other) => (placeOf(one) === placeOf(other) ? 0 : placeOf(one) - placeOf(other)));
  const answersTo = (criterion: Row) => asRows((criterion[widget.answersKey] ?? null) as BindingResult);

  const states = [...new Set(criteria.flatMap(answersTo).map(({ name }) => String(name)))];
  const verdicts = reasonsOn(String(judged.value), states);
  const [held] = useBindings([judged.value === null ? undefined : verdicts], context);
  const reasons = new Map(
    verdictReadings({ label: '', verdicts, format: widget.format }, asRows(held.value), i18n.language)
      .map(({ state, sentence }) => [state, sentence]),
  );

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <ul className="mt-2 flex flex-col gap-3">
        {criteria.map((criterion) => {
          const given = answersTo(criterion).filter(({ name }) => reasons.has(String(name)));
          return (
            <li key={String(criterion.id)}>
              <h4 className="text-[13px] font-semibold">{rowLabel(criterion, widget.labelKey, widget.wordingKey, i18n.language)}</h4>
              {given.length === 0 && <p className="text-xs text-zinc-500 dark:text-zinc-400">—</p>}
              {given.map((answer) => (
                <p key={String(answer.id)} className="text-xs leading-relaxed text-zinc-700 dark:text-zinc-200">
                  <strong>{rowLabel(answer, widget.resultKey, widget.resultKey, i18n.language)}</strong>
                  {' '}
                  <span>{reasons.get(String(answer.name))}</span>
                </p>
              ))}
            </li>
          );
        })}
      </ul>
    </WidgetCard>
  );
}
