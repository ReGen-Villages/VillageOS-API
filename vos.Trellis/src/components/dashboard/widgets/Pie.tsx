import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { PiePart, PieWidget, ResolveContext } from '@tendril-ui/tendril';
import { asRows, pieNotUsed, pieParts, pieSlices, shareOfHundred, useBindings } from '@tendril-ui/tendril';
import { ChartTooltip, SeriesTable } from './chartChrome';
import { formatNumber } from './format';
import { WidgetCard } from './WidgetCard';

const SIZE = 220;
const RADIUS = SIZE / 2;

export function Pie({ widget, context }: { widget: PieWidget; context: ResolveContext }) {
  const { t, i18n } = useTranslation();
  const [active, setActive] = useState<string | null>(null);
  const [rows] = useBindings([widget.rows], context);

  const parts = pieParts(asRows(rows.value), widget, i18n.language);
  const slices = pieSlices(parts);
  const whole = Math.max(100, slices.reduce((sum, slice) => sum + slice.percent, 0));
  const notUsed = pieNotUsed(parts);

  const share = (percent: number | null) => formatNumber(shareOfHundred(percent), 'percent1');
  const amount = (value: number | null) => [formatNumber(value, widget.format), widget.unit].filter(Boolean).join(' ');
  const amountOf = (part: PiePart) =>
    part.amount === null || part.whole === null
      ? share(part.percent)
      : t('widgets.pie.amountOfWhole', { amount: amount(part.amount), whole: amount(part.whole), share: share(part.percent) });
  const shown = slices.find((slice) => slice.id === active);

  return (
    <WidgetCard title={widget.title} hint={widget.hint}>
      <div className="relative mt-2" style={{ width: SIZE }}>
        <svg width={SIZE} height={SIZE} viewBox={`0 0 ${SIZE} ${SIZE}`} role="img" aria-label={widget.title ?? ''} className="block">
          <circle cx={RADIUS} cy={RADIUS} r={RADIUS - 1} fill="none" stroke="var(--chart-grid)" strokeWidth={1} />
          <g transform={`rotate(-90 ${RADIUS} ${RADIUS})`}>
            {slices.map((slice) => (
              <circle
                key={slice.id}
                data-slice={slice.label}
                role="img"
                tabIndex={0}
                aria-label={`${slice.label} ${amountOf(slice)}`}
                cx={RADIUS}
                cy={RADIUS}
                r={RADIUS / 2}
                pathLength={whole}
                fill="none"
                stroke={slice.colour}
                strokeWidth={RADIUS}
                strokeDasharray={`${slice.percent} ${whole}`}
                strokeDashoffset={-slice.start}
                onFocus={() => setActive(slice.id)}
                onBlur={() => setActive(null)}
                onMouseEnter={() => setActive(slice.id)}
                onMouseLeave={() => setActive(null)}
                className="outline-none"
              />
            ))}
          </g>
        </svg>
        {shown && (
          <ChartTooltip left={0} top={0} width={SIZE} title={shown.label}>
            <span className="tabular-nums">{amountOf(shown)}</span>
          </ChartTooltip>
        )}
      </div>
      <ul className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-zinc-500 dark:text-zinc-400">
        {parts.map((part) => (
          <li key={part.id} className="inline-flex items-center gap-1.5">
            <i className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: part.colour }} aria-hidden="true" />
            {part.laidOver
              ? t('widgets.pie.laidOver', { part: `${part.label} ${share(part.percent)}` })
              : `${part.label} ${share(part.percent)}`}
          </li>
        ))}
        {notUsed > 0 && <li>{`${t('widgets.pie.notUsed')} ${share(notUsed)}`}</li>}
      </ul>
      <SeriesTable
        caption={widget.title ?? ''}
        columns={[t('widgets.pie.share')]}
        rows={parts.map((part) => ({ name: part.label, cells: [amountOf(part)] }))}
      />
    </WidgetCard>
  );
}
