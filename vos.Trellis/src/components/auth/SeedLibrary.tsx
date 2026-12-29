import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibrarySeed } from '../../api/myceliumApi';
import { ChoiceScreen } from './ChoiceScreen';

interface SeedLibraryProperties {
  seeds: LibrarySeed[];
  onLoadSeed: (name: string) => Promise<void>;
  onSaveSeed: (name: string) => Promise<void>;
  onCancel: () => void;
  error: string | null;
  loading: boolean;
}

export function SeedLibrary({ seeds, onLoadSeed, onSaveSeed, onCancel, error, loading }: SeedLibraryProperties) {
  const { t } = useTranslation();
  const [saveName, setSaveName] = useState('');
  const choices = useMemo(
    () => seeds.map(({ name, sizeMb }) => ({ key: name, label: name.replace('.seed.json', ''), sizeMb })),
    [seeds],
  );

  return (
    <ChoiceScreen
      title={t('authentication.loadSeed')}
      warning={t('authentication.loadSeedReplaces')}
      searchLabel={t('authentication.searchSeeds')}
      noMatch={t('authentication.noMatch')}
      noneAvailable={t('authentication.noneAvailable')}
      countOf={(shown, total) => t('authentication.seedCount', { shown, total })}
      choices={choices}
      onChoose={onLoadSeed}
      onCancel={onCancel}
      error={error}
      loading={loading}
    >
      <div className="mt-4 pt-4 border-t border-zinc-200 dark:border-zinc-700">
        <p className="text-sm text-zinc-600 dark:text-zinc-400 mb-2">{t('authentication.saveModel')}</p>
        <form
          onSubmit={async (e) => {
            e.preventDefault();
            if (saveName.trim()) await onSaveSeed(saveName.trim());
          }}
          className="flex gap-2"
        >
          <input
            type="text"
            value={saveName}
            onChange={(e) => setSaveName(e.target.value)}
            placeholder={t('authentication.seedNamePlaceholder')}
            disabled={loading}
            className="flex-1 px-3 py-2 bg-zinc-50 dark:bg-zinc-700 border border-zinc-300 dark:border-zinc-600 rounded text-zinc-900 dark:text-white placeholder-zinc-400 dark:placeholder-zinc-500 focus:outline-none focus:border-blue-500 text-sm"
          />
          <button
            type="submit"
            disabled={loading || !saveName.trim()}
            className="px-4 py-2 bg-emerald-600 hover:bg-emerald-500 disabled:bg-zinc-300 dark:disabled:bg-zinc-600 disabled:cursor-not-allowed text-white text-sm font-medium rounded transition-colors"
          >
            {t('authentication.save')}
          </button>
        </form>
      </div>
    </ChoiceScreen>
  );
}
