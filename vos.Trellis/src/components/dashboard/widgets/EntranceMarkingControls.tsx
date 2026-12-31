import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import type { EntranceMarking } from './useEntranceMarking';

const BUTTON_CLASSES = 'rounded border border-zinc-300 px-2 py-1 dark:border-zinc-600';

export function EntranceMarkingControls({ label, hubLabel, entrances, marking }: {
  label: string;
  hubLabel?: string;
  entrances: readonly { number: number; hasMobilityHub?: boolean }[];
  marking: EntranceMarking;
}) {
  const { t } = useTranslation();
  const markButton = useRef<HTMLButtonElement>(null);
  const { isOn, outcome, toggle, remove, switchHub } = marking;
  const isSending = outcome?.kind === 'sending';
  const removeAndKeepTheFocus = async (number: number) => {
    if (await remove(number)) markButton.current?.focus();
  };

  return (
    <div className="mt-2 text-[13px] text-zinc-600 dark:text-zinc-300">
      <div className="flex flex-wrap gap-2">
        <button ref={markButton} type="button" aria-pressed={isOn} onClick={toggle} className={`${BUTTON_CLASSES} ${isOn ? 'bg-zinc-200 dark:bg-zinc-700' : ''}`}>
          {t('widgets.placesMap.mark', { label })}
        </button>
        {entrances.map(({ number, hasMobilityHub }) => (
          // Not `disabled`, which would take the focus from the control a person just pressed.
          <span key={number} className="inline-flex items-center gap-2">
            <button
              type="button"
              aria-disabled={isSending}
              onClick={() => void removeAndKeepTheFocus(number)}
              className={`${BUTTON_CLASSES} aria-disabled:cursor-not-allowed aria-disabled:opacity-50`}
            >
              {t('widgets.placesMap.remove', { name: `${label} ${number}` })}
            </button>
            {hubLabel !== undefined && hasMobilityHub !== undefined && (
              <label className="inline-flex items-center gap-1">
                <input
                  type="checkbox"
                  role="switch"
                  aria-label={`${hubLabel}: ${label} ${number}`}
                  aria-disabled={isSending}
                  checked={hasMobilityHub}
                  onChange={(event) => switchHub(number, event.target.checked)}
                  className="aria-disabled:cursor-not-allowed aria-disabled:opacity-50"
                />
                {hubLabel}
              </label>
            )}
          </span>
        ))}
      </div>
      {(isOn || entrances.length > 0) && <p className="mt-1">{t(isOn ? 'widgets.placesMap.howToMark' : 'widgets.placesMap.howToMove')}</p>}
      <p role="status" className="mt-1">
        {isSending && t('widgets.placesMap.sending')}
        {outcome?.kind === 'marked' && t('widgets.placesMap.marked', { name: `${label} ${outcome.number}` })}
        {outcome?.kind === 'removed' && t('widgets.placesMap.removed', { name: `${label} ${outcome.number}` })}
        {outcome?.kind === 'changed' && t('widgets.placesMap.changed', { name: `${label} ${outcome.number}` })}
      </p>
      {outcome?.kind === 'refused' && <p role="alert" className="mt-1 text-red-700 dark:text-red-400">{outcome.reason}</p>}
    </div>
  );
}
