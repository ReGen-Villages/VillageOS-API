import { useMemo, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { RegenLogo } from './RegenLogo';
import { SignInScreenControls } from './SignInScreenControls';

export interface Choice {
  key: string;
  label: string;
  sizeMb?: number;
}

interface ChoiceScreenProperties {
  title: string;
  warning?: string;
  searchLabel: string;
  noMatch: string;
  noneAvailable?: string;
  countOf: (shown: number, total: number) => string;
  choices: Choice[];
  onChoose: (key: string) => Promise<void>;
  onCancel?: () => void;
  error: string | null;
  loading: boolean;
  children?: ReactNode;
}

type SortKey = 'name' | 'size';
type SortDirection = 'asc' | 'desc';

export function ChoiceScreen({
  title, warning, searchLabel, noMatch, noneAvailable, countOf, choices, onChoose, onCancel, error, loading, children,
}: ChoiceScreenProperties) {
  const { t } = useTranslation();
  const [search, setSearch] = useState('');
  const [sortKey, setSortKey] = useState<SortKey>('name');
  const [sortDirection, setSortDirection] = useState<SortDirection>('asc');
  const statesSizes = choices.some((choice) => choice.sizeMb !== undefined);

  const toggleSort = (key: SortKey) => {
    if (sortKey === key) {
      setSortDirection(d => d === 'asc' ? 'desc' : 'asc');
    } else {
      setSortKey(key);
      setSortDirection('asc');
    }
  };

  const sortArrow = (key: SortKey) => {
    if (sortKey !== key) return '⇅';
    return sortDirection === 'asc' ? '↑' : '↓';
  };

  const shownChoices = useMemo(() => {
    const sought = search.toLowerCase();
    return choices
      .filter(({ key, label }) => label.toLowerCase().includes(sought) || key.toLowerCase().includes(sought))
      .sort((a, b) => {
        const order = sortKey === 'name' ? a.label.localeCompare(b.label) : (a.sizeMb ?? 0) - (b.sizeMb ?? 0);
        return sortDirection === 'asc' ? order : -order;
      });
  }, [choices, search, sortKey, sortDirection]);

  return (
    <div className="min-h-screen flex items-center justify-center bg-zinc-100 dark:bg-zinc-900">
      <SignInScreenControls />
      <div className="w-full max-w-lg bg-white dark:bg-zinc-800 rounded-lg shadow-lg p-8">
        <div className="flex justify-center mb-2">
          <RegenLogo className="w-40 h-40" />
        </div>
        <p className="text-sm text-zinc-600 dark:text-zinc-400 text-center mb-4">{title}</p>
        {warning && (
          <p className="bg-amber-50 dark:bg-amber-900/30 border border-amber-300 dark:border-amber-700 text-amber-900 dark:text-amber-200 px-3 py-2 rounded text-sm mb-4">
            {warning}
          </p>
        )}
        {error && (
          <div className="bg-red-100 dark:bg-red-900/50 border border-red-400 dark:border-red-500 text-red-800 dark:text-red-200 px-3 py-2 rounded text-sm mb-4">
            {error}
          </div>
        )}

        <div className="mb-3">
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={searchLabel}
            className="w-full px-3 py-2 bg-zinc-50 dark:bg-zinc-700 border border-zinc-300 dark:border-zinc-600 rounded text-zinc-900 dark:text-white placeholder-zinc-400 dark:placeholder-zinc-500 focus:outline-none focus:border-blue-500 text-sm"
          />
        </div>

        {statesSizes && (
          <div className="flex items-center text-xs text-zinc-600 dark:text-zinc-400 px-3 py-1 mb-1 border-b border-zinc-200 dark:border-zinc-700">
            <button
              onClick={() => toggleSort('name')}
              className="flex-1 text-start hover:text-zinc-900 dark:hover:text-zinc-200 transition-colors"
            >
              {t('authentication.columnName')} {sortArrow('name')}
            </button>
            <button
              onClick={() => toggleSort('size')}
              className="w-20 text-right hover:text-zinc-900 dark:hover:text-zinc-200 transition-colors"
            >
              {t('authentication.columnSize')} {sortArrow('size')}
            </button>
          </div>
        )}

        <div className="max-h-80 overflow-y-auto space-y-1 pe-1">
          {shownChoices.length === 0 ? (
            <p className="text-sm text-zinc-500 text-center py-4">{search ? noMatch : noneAvailable}</p>
          ) : (
            shownChoices.map(({ key, label, sizeMb }) => (
              <button
                key={key}
                onClick={() => onChoose(key)}
                disabled={loading}
                className="w-full flex items-center px-3 py-2 bg-zinc-50 dark:bg-zinc-700 hover:bg-zinc-200 dark:hover:bg-zinc-600 disabled:bg-zinc-300 dark:disabled:bg-zinc-600 disabled:cursor-not-allowed text-zinc-900 dark:text-white text-start rounded transition-colors text-sm"
              >
                <span className="flex-1 font-medium truncate">{label}</span>
                {sizeMb !== undefined && (
                  <span className="text-zinc-600 dark:text-zinc-400 text-xs ms-2 w-20 text-right shrink-0">
                    {t('common.megabytes', { value: sizeMb })}
                  </span>
                )}
              </button>
            ))
          )}
        </div>

        <div className="flex items-center justify-between mt-2 px-1">
          <p className="text-xs text-zinc-500">{countOf(shownChoices.length, choices.length)}</p>
          {onCancel && (
            <button
              type="button"
              onClick={onCancel}
              disabled={loading}
              className="px-3 py-1.5 text-sm rounded bg-zinc-200 dark:bg-zinc-700 hover:bg-zinc-300 dark:hover:bg-zinc-600 disabled:cursor-not-allowed text-zinc-900 dark:text-zinc-100 transition-colors"
            >
              {t('common.cancel')}
            </button>
          )}
        </div>

        {children}
      </div>
    </div>
  );
}
