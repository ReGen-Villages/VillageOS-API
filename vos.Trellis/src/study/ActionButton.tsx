import type { ReactNode } from 'react';

export function ActionButton({
  children,
  onClick,
  disabled = false,
  title,
  pressed,
}: {
  children: ReactNode;
  onClick: () => void;
  disabled?: boolean;
  title?: string;
  pressed?: boolean;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      title={title}
      aria-pressed={pressed}
      className="rounded-md border border-zinc-300 px-3 py-1 disabled:opacity-40 aria-pressed:bg-zinc-800 aria-pressed:text-white dark:border-zinc-700"
    >
      {children}
    </button>
  );
}
