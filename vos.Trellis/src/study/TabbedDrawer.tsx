import { useId, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';

/** `children` draws the chosen tab, so a tab nobody opened does no work. */
export function TabbedDrawer<Tab extends string>({
  tabs,
  startsOpen,
  children,
}: {
  tabs: readonly { key: Tab; label: string }[];
  startsOpen: boolean;
  children: (tab: Tab) => ReactNode;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(startsOpen);
  const [tab, setTab] = useState(tabs[0].key);
  const panelId = useId();

  return (
    <aside className="pointer-events-auto flex max-h-full w-72 flex-col rounded-md bg-white/95 text-sm shadow dark:bg-zinc-900/95">
      <button
        type="button"
        onClick={() => setOpen(!open)}
        aria-expanded={open}
        className="self-end px-3 py-1 text-xs text-zinc-600 dark:text-zinc-300"
      >
        {open ? t('study.drawer.hide') : t('study.drawer.show')}
      </button>
      {open && (
        <>
          <div role="tablist" className="flex gap-1 border-b border-zinc-200 px-2 dark:border-zinc-800">
            {tabs.map(({ key, label }) => (
              <button
                key={key}
                type="button"
                role="tab"
                aria-selected={tab === key}
                aria-controls={panelId}
                onClick={() => setTab(key)}
                className={`px-2 py-1 ${tab === key ? 'border-b-2 border-zinc-800 font-semibold dark:border-zinc-100' : 'text-zinc-600 dark:text-zinc-300'}`}
              >
                {label}
              </button>
            ))}
          </div>
          <div id={panelId} role="tabpanel" className="overflow-auto px-3 py-2">
            {children(tab)}
          </div>
        </>
      )}
    </aside>
  );
}
