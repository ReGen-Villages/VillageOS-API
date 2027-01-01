import { useTranslation } from 'react-i18next';
import type { PlacesMapReading } from '@tendril-ui/tendril';

// The ring outside the white edge makes that edge visible on a white page.
const PLOT_SWATCH_CLASSES = 'h-3 w-3 border border-white ring-1 ring-zinc-400';
const LIST_CLASSES = 'flex flex-wrap gap-x-3 gap-y-1';

export interface LegendEntry {
  label: string;
  colour: string;
  group?: string;
  hasAreas: boolean;
  isPlot: boolean;
}

export interface MapGroup {
  key: string;
  label: string;
  isOn: boolean;
}

export function PlacesMapLegend({ entries, groups, arrow, markedLabel, onMark, onSwitch }: {
  entries: readonly LegendEntry[];
  groups: readonly MapGroup[];
  arrow: PlacesMapReading['arrow'];
  markedLabel: string | null;
  onMark: (label: string | null) => void;
  onSwitch: (key: string, isOn: boolean) => void;
}) {
  const { t } = useTranslation();
  const listed = new Set(groups.map(({ key }) => key));
  const draw = (entry: LegendEntry) => <Entry key={entry.label} entry={entry} isMarked={entry.label === markedLabel} onMark={onMark} />;
  return (
    <div className="mt-2 text-[11px] text-zinc-500 dark:text-zinc-400">
      <ul className={LIST_CLASSES}>
        {entries.filter(({ group }) => group === undefined || !listed.has(group)).map(draw)}
        {arrow && (
          <li className="inline-flex items-center gap-1.5">
            <i className="inline-block not-italic" style={{ transform: `rotate(${arrow.towardsDegrees}deg)` }} aria-hidden="true">↑</i>
            {arrow.label}
          </li>
        )}
      </ul>
      {groups.length > 0 && (
        <div role="group" aria-label={t('widgets.placesMap.groups')} className="mt-2 space-y-1">
          {groups.map(({ key, label, isOn }) => (
            <div key={key} className="flex flex-wrap items-center gap-x-3 gap-y-1">
              <label className="inline-flex items-center gap-1.5 font-medium text-zinc-700 dark:text-zinc-200">
                <input type="checkbox" role="switch" checked={isOn} onChange={(event) => onSwitch(key, event.target.checked)} />
                {label}
              </label>
              {isOn && <ul className={LIST_CLASSES}>{entries.filter(({ group }) => group === key).map(draw)}</ul>}
            </div>
          ))}
        </div>
      )}
    </div>
  );
}

function Entry({ entry: { label, colour, hasAreas, isPlot }, isMarked, onMark }: {
  entry: LegendEntry;
  isMarked: boolean;
  onMark: (label: string | null) => void;
}) {
  return (
    <li className="inline-flex items-center gap-1.5">
      <i className={`inline-block ${isPlot ? PLOT_SWATCH_CLASSES : 'h-2.5 w-2.5 rounded-full'}`} style={{ background: colour }} aria-hidden="true" />
      {hasAreas ? (
        <button
          type="button"
          aria-pressed={isMarked}
          className="aria-pressed:text-zinc-900 aria-pressed:underline dark:aria-pressed:text-zinc-100"
          onFocus={() => onMark(label)}
          onMouseEnter={() => onMark(label)}
          onClick={() => onMark(label)}
          onBlur={() => onMark(null)}
          onMouseLeave={() => onMark(null)}
        >
          {label}
        </button>
      ) : label}
    </li>
  );
}
