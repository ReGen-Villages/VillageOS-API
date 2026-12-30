import { useTranslation } from 'react-i18next';
import type { CriteriaListWidget, ResolveContext } from '@tendril-ui/tendril';
import {
  answersTo, asRows, reasonsOn, rowLabel, rowsInStatedOrder, statesAnswering, useBindings, verdictReadings,
} from '@tendril-ui/tendril';
import { WidgetCard } from './WidgetCard';

export function CriteriaList({ widget, context }: { widget: CriteriaListWidget; context: ResolveContext }) {
  const { i18n } = useTranslation();
  const [rows, judged] = useBindings([widget.rows, widget.judged], context);
  const criteria = rowsInStatedOrder(asRows(rows.value), widget.orderKey);
  const verdicts = reasonsOn(String(judged.value), statesAnswering(criteria, widget));
  const [held] = useBindings([judged.value === null ? undefined : verdicts], context);
  const reasons = new Map(
    verdictReadings({ label: '', verdicts, format: widget.format }, asRows(held.value), i18n.language)
      .map(({ state, sentence }) => [state, sentence]),
  );

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <ul className="mt-2 flex flex-col gap-3">
        {criteria.map((criterion) => {
          const given = answersTo(criterion, widget).filter(({ name }) => reasons.has(String(name)));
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
