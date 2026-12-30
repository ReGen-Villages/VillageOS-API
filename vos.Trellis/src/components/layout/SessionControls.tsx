import { LogOut, ArrowLeftRight, FolderOpen, Plug } from 'lucide-react';
import { Link } from 'react-router-dom';
import clsx from 'clsx';
import { useTranslation } from 'react-i18next';
import { useAuthentication } from '../../hooks/useAuthentication';
import { ThemeToggleButton } from '../common/ThemeToggleButton';
import { LanguageSwitcher } from '../common/LanguageSwitcher';

/** In the sidebar footer, so every page reaches these controls without its own copy of them. */
export function SessionControls({ isCollapsed }: { isCollapsed: boolean }) {
  const { logout, switchModel, openSeedLibrary, role } = useAuthentication();
  const { t } = useTranslation();

  const buttonClass =
    'flex items-center justify-center rounded p-1.5 text-zinc-600 hover:bg-zinc-200 dark:text-zinc-300 dark:hover:bg-zinc-800 transition-colors';

  const actions = (
    <>
      <ThemeToggleButton />
      <button
        type="button"
        onClick={switchModel}
        title={t('common.switchModel')}
        aria-label={t('common.switchModel')}
        className={buttonClass}
      >
        <ArrowLeftRight size={16} />
      </button>
      {role === 'admin' && (
        <button
          type="button"
          onClick={openSeedLibrary}
          title={t('authentication.loadSeed')}
          aria-label={t('authentication.loadSeed')}
          className={buttonClass}
        >
          <FolderOpen size={16} />
        </button>
      )}
      <Link
        to="/connections"
        title={t('chatApplications.connectionsTitle')}
        aria-label={t('chatApplications.connectionsTitle')}
        className={buttonClass}
      >
        <Plug size={16} />
      </Link>
      <button
        type="button"
        onClick={logout}
        title={t('common.logout')}
        aria-label={t('common.logout')}
        className={clsx(
          buttonClass,
          'hover:bg-red-100 hover:text-red-600 dark:hover:bg-red-900/30 dark:hover:text-red-400',
        )}
      >
        <LogOut size={16} />
      </button>
    </>
  );

  if (isCollapsed) {
    return (
      <div className="flex flex-col items-center gap-1">
        {actions}
        <LanguageSwitcher />
      </div>
    );
  }

  return (
    <div className="flex items-center justify-between gap-1">
      <div className="flex items-center gap-1">{actions}</div>
      <LanguageSwitcher align="right" />
    </div>
  );
}
