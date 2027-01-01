import { useState } from 'react';
import { useTranslation } from 'react-i18next';

interface Props {
  tracedThings: { id: string; name: string }[];
  onTrace: (thingId: string) => void;
}

export function TraceField({ tracedThings, onTrace }: Props) {
  const { t } = useTranslation();
  const [typed, setTyped] = useState('');
  const sought = typed.trim().toLocaleLowerCase();
  const matching = sought === '' ? [] : tracedThings.filter((thing) => thing.name.toLocaleLowerCase().includes(sought));

  return (
    <div className="p-2 border-t border-zinc-200 dark:border-zinc-700">
      <input
        value={typed}
        onChange={(event) => setTyped(event.target.value)}
        aria-label={t('pipeline.trace.field')}
        placeholder={t('pipeline.trace.field')}
        className="w-full rounded border border-zinc-300 dark:border-zinc-600 bg-white dark:bg-zinc-900 px-2 py-1 text-sm text-zinc-900 dark:text-zinc-100"
      />
      {sought !== '' && (
        <ul aria-label={t('pipeline.trace.matches')} className="mt-1 max-h-48 overflow-y-auto">
          {matching.length === 0 && <li className="px-2 py-1 text-xs text-zinc-400">{t('pipeline.trace.noMatch')}</li>}
          {matching.map((thing) => (
            <li key={thing.id}>
              <button
                type="button"
                onClick={() => { setTyped(''); onTrace(thing.id); }}
                className="w-full text-start rounded px-2 py-1 text-sm text-zinc-700 dark:text-zinc-300 hover:bg-zinc-100 dark:hover:bg-zinc-800"
              >
                {thing.name}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
