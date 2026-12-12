import { useState, type PointerEvent as ReactPointerEvent, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { storedSheetHeight, storeSheetHeight } from './sheetHeight';

const LOWEST_PIXELS = 96;
const HIGHEST_SHARE_OF_WINDOW = 0.9;

const browserStorage = () => localStorage;

export function BottomSheet({
  children,
  onSourcesOpen,
  storage = browserStorage,
}: {
  children: ReactNode;
  onSourcesOpen: () => void;
  storage?: () => Storage;
}) {
  const { t } = useTranslation();
  const [height, setHeight] = useState<number | null>(() => storedSheetHeight(storage));

  function startDragging(event: ReactPointerEvent) {
    event.preventDefault();
    const heightAt = (clientY: number) =>
      Math.round(Math.min(Math.max(window.innerHeight - clientY, LOWEST_PIXELS), window.innerHeight * HIGHEST_SHARE_OF_WINDOW));
    const move = (moved: PointerEvent) => setHeight(heightAt(moved.clientY));
    const stop = (stopped: PointerEvent) => {
      const kept = heightAt(stopped.clientY);
      setHeight(kept);
      storeSheetHeight(storage, kept);
      window.removeEventListener('pointermove', move);
      window.removeEventListener('pointerup', stop);
    };
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', stop);
  }

  function reset() {
    setHeight(null);
    storeSheetHeight(storage, null);
  }

  return (
    <section
      aria-label={t('study.sheet.label')}
      style={height === null ? undefined : { height: `${height}px` }}
      className={`absolute inset-x-0 bottom-0 flex flex-col border-t border-zinc-200 bg-white/95 text-sm dark:border-zinc-800 dark:bg-zinc-900/95 ${height === null ? 'max-h-[60%]' : ''}`}
    >
      <div
        role="separator"
        aria-orientation="horizontal"
        aria-label={t('study.sheet.resize')}
        onPointerDown={startDragging}
        onDoubleClick={reset}
        className="flex h-3 shrink-0 cursor-row-resize touch-none items-center justify-center"
      >
        <span className="h-1 w-10 rounded-full bg-zinc-300 dark:bg-zinc-600" />
      </div>
      <div className="flex-1 overflow-auto px-6 pb-2">{children}</div>
      <div className="flex shrink-0 justify-end px-6 pb-3">
        <SourcesButton onOpen={onSourcesOpen} />
      </div>
    </section>
  );
}

export function SourcesButton({ onOpen }: { onOpen: () => void }) {
  const { t } = useTranslation();
  return (
    <button type="button" onClick={onOpen} className="text-xs text-zinc-600 underline dark:text-zinc-300">
      {t('study.sources.open')}
    </button>
  );
}
