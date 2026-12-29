import { useMemo, useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { numberIn } from '../../i18n/numbers';
import type { ModelSummary } from '@tendril-ui/tendril';
import type { StartupProgress } from '../../api/myceliumApi';
import { ChoiceScreen } from './ChoiceScreen';
import { RegenLogo } from './RegenLogo';
import { SignInScreenControls } from './SignInScreenControls';

interface LoginFormProps {
  onLogin: (username: string, password: string, modelId?: string) => Promise<void>;
  onSelectModel?: (modelId: string) => Promise<void>;
  onCancel?: () => void;
  error: string | null;
  loading: boolean;
  availableModels: ModelSummary[] | null;
  startupProgress?: StartupProgress | null;
}

export function LoginForm({ onLogin, onSelectModel, onCancel, error, loading, availableModels, startupProgress }: LoginFormProps) {
  const { t } = useTranslation();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const choices = useMemo(() => (availableModels ?? []).map(({ Id, Name }) => ({ key: Id, label: Name })), [availableModels]);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!username || !password) return;
    try {
      await onLogin(username, password);
    } catch {
      // error is surfaced via the error prop
    }
  };

  const handleModelSelect = async (modelId: string) => {
    try {
      if (!username && !password && onSelectModel) {
        await onSelectModel(modelId);
      } else {
        await onLogin(username, password, modelId);
      }
    } catch {
      // error is surfaced via the error prop
    }
  };

  if (choices.length > 0 && (onSelectModel || (username && password))) {
    return (
      <ChoiceScreen
        title={t('authentication.chooseModel')}
        searchLabel={t('authentication.searchModels')}
        noMatch={t('authentication.noModelMatches')}
        noneAvailable={t('authentication.noModelAvailable')}
        countOf={(shown, total) => t('authentication.modelCount', { shown, total })}
        choices={choices}
        onChoose={handleModelSelect}
        onCancel={onCancel}
        error={error}
        loading={loading}
      />
    );
  }

  return (
    <div className="min-h-screen flex items-center justify-center bg-zinc-100 dark:bg-zinc-900">
      <SignInScreenControls />
      <div className="w-full max-w-sm bg-white dark:bg-zinc-800 rounded-lg shadow-lg p-8">
        <div className="flex justify-center mb-6">
          <RegenLogo className="w-40 h-40" />
        </div>
        <form onSubmit={handleSubmit} className="space-y-4">
          {error && (
            <div className="bg-red-100 dark:bg-red-900/50 border border-red-400 dark:border-red-500 text-red-800 dark:text-red-200 px-3 py-2 rounded text-sm">
              {error}
            </div>
          )}
          <div>
            <label htmlFor="username" className="block text-sm font-medium text-zinc-700 dark:text-zinc-300 mb-1">
              {t('authentication.username')}
            </label>
            <input
              id="username"
              type="text"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              className="w-full px-3 py-2 bg-zinc-50 dark:bg-zinc-700 border border-zinc-300 dark:border-zinc-600 rounded text-zinc-900 dark:text-white placeholder-zinc-400 dark:placeholder-zinc-500 focus:outline-none focus:border-blue-500"
              placeholder={t('authentication.usernamePlaceholder')}
              autoComplete="username"
              autoFocus
              disabled={loading}
            />
          </div>
          <div>
            <label htmlFor="password" className="block text-sm font-medium text-zinc-700 dark:text-zinc-300 mb-1">
              {t('authentication.password')}
            </label>
            <input
              id="password"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="w-full px-3 py-2 bg-zinc-50 dark:bg-zinc-700 border border-zinc-300 dark:border-zinc-600 rounded text-zinc-900 dark:text-white placeholder-zinc-400 dark:placeholder-zinc-500 focus:outline-none focus:border-blue-500"
              placeholder={t('authentication.passwordPlaceholder')}
              autoComplete="current-password"
              disabled={loading}
            />
          </div>
          {startupProgress?.IsLoading && (
            <div className="bg-blue-50 dark:bg-blue-900/40 border border-blue-300 dark:border-blue-700 text-blue-900 dark:text-blue-200 px-3 py-3 rounded text-sm space-y-1">
              <div className="flex items-center gap-2">
                <svg className="animate-spin h-4 w-4 text-blue-600 dark:text-blue-400" viewBox="0 0 24 24">
                  <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" fill="none" />
                  <path className="opacity-75" fill="currentColor" d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4z" />
                </svg>
                <span className="font-medium">{t('authentication.loadingSeed', { file: startupProgress.CurrentFile })}</span>
              </div>
              <div className="text-xs text-blue-700 dark:text-blue-300 pl-6">
                {startupProgress.Phase}
                {startupProgress.ThingsLoaded > 0 && ` — ${t('authentication.thingsLoaded', { n: numberIn(startupProgress.ThingsLoaded) })}`}
                {startupProgress.RelationshipsLoaded > 0 && `, ${t('authentication.relationshipsLoaded', { n: numberIn(startupProgress.RelationshipsLoaded) })}`}
              </div>
              <div className="text-xs text-blue-600 dark:text-blue-400 pl-6">
                {t('authentication.autoSignIn')}
              </div>
            </div>
          )}
          <button
            type="submit"
            disabled={loading || !username || !password || !!startupProgress?.IsLoading}
            className="w-full py-2 px-4 bg-blue-600 hover:bg-blue-700 disabled:bg-zinc-300 dark:disabled:bg-zinc-600 disabled:cursor-not-allowed text-white font-medium rounded transition-colors"
          >
            {startupProgress?.IsLoading ? t('authentication.waitingForSeed') : loading ? t('authentication.signingIn') : t('authentication.signIn')}
          </button>
        </form>
      </div>
    </div>
  );
}
