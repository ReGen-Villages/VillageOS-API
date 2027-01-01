import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { formatNumber } from '../components/dashboard/widgets/format';
import { triggerDownload } from '../utils/logDownload';
import { changesAsCsv, changesWithTheirState, isAThing, stepsInWords, type StudyChangeStep } from './changeLog';

export interface ReadChanges {
  more: boolean;
  steps: StudyChangeStep[];
}

// Without this mark a spreadsheet reads the file in the computer's own encoding and garbles accents and Arabic.
const BYTE_ORDER_MARK = '\ufeff';

/** `writes` counts the changes written while the page is open; the log is read again when it moves. */
export function LogTab({
  read,
  writes,
  nameOf,
}: {
  read: () => Promise<ReadChanges>;
  writes: number;
  nameOf: (id: string, name: string) => string;
}) {
  const { t, i18n } = useTranslation();
  const [changes, setChanges] = useState<ReadChanges | null>(null);
  const [isRefused, setIsRefused] = useState(false);
  const readNow = useRef(read);
  useEffect(() => {
    readNow.current = read;
  });

  useEffect(() => {
    let live = true;
    readNow.current().then(
      (answer) => {
        if (!live) return;
        setChanges(answer);
        setIsRefused(false);
      },
      () => live && setIsRefused(true),
    );
    return () => {
      live = false;
    };
  }, [writes]);

  const steps = useMemo(() => stepsInWords(changes?.steps ?? [], i18n.language, nameOf), [changes, i18n.language, nameOf]);
  const time = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' });

  const inWords = (value: unknown) => {
    if (value === null || value === undefined) return t('study.log.modelsOwn');
    if (typeof value === 'boolean') return t(value ? 'study.drawer.yes' : 'study.drawer.no');
    if (typeof value === 'number') return formatNumber(value);
    return isAThing(value) ? value.name : String(value);
  };

  const saveAsCsv = () => {
    const headings = {
      at: t('study.log.at'),
      thing: t('study.log.thing'),
      input: t('study.log.input'),
      before: t('study.log.before'),
      after: t('study.log.after'),
      changedBy: t('study.log.changedBy'),
    };
    triggerDownload(
      new Blob([BYTE_ORDER_MARK, changesAsCsv(steps, headings)], { type: 'text/csv;charset=utf-8' }),
      'study-changes.csv',
    );
  };

  const saveWithState = () =>
    triggerDownload(
      new Blob([JSON.stringify({ more: changes?.more, steps: changesWithTheirState(steps) }, null, 2)], { type: 'application/json' }),
      'study-changes.json',
    );

  return (
    <>
      {isRefused && (
        <p role="alert" className="mb-2 text-red-700 dark:text-red-400">
          {t('study.log.refused')}
        </p>
      )}
      {changes !== null && steps.length === 0 && <p className="text-zinc-600 dark:text-zinc-300">{t('study.log.none')}</p>}
      {steps.length > 0 && (
        <>
          <p className="mb-2 text-xs text-zinc-600 dark:text-zinc-300">{t('study.log.about')}</p>
          <button type="button" onClick={saveAsCsv} className="block py-1 text-start underline">
            {t('study.log.csv')}
          </button>
          <button type="button" onClick={saveWithState} className="block py-1 text-start underline">
            {t('study.log.json')}
          </button>
          <ul>
            {steps
              .flatMap(({ at, changedBy, changes: together }) => together.map((change) => ({ at, changedBy, ...change })))
              .sort((one, other) => Date.parse(other.at) - Date.parse(one.at))
              .map(({ at, changedBy, thingId, thingName, inputId, input, before, after }) => (
                <li key={`${at} ${thingId} ${inputId}`} className="mt-2 border-t border-zinc-200 pt-1 dark:border-zinc-800">
                  <time dateTime={at} className="block text-xs text-zinc-600 dark:text-zinc-300">
                    {time.format(new Date(at))}
                  </time>
                  <span className="block font-semibold">{`${thingName}: ${input}`}</span>
                  <span>{`${inWords(before)} → ${inWords(after)}`}</span>
                  {changedBy && <span className="block text-xs">{`${t('study.log.changedBy')}: ${changedBy}`}</span>}
                </li>
              ))}
          </ul>
          {changes?.more === true && <p className="mt-2 text-zinc-600 dark:text-zinc-300">{t('study.log.older')}</p>}
        </>
      )}
    </>
  );
}
