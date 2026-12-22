import { useId, useRef, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useClosesOnEscapeOrPressOutside } from '../hooks/useClosesOnEscapeOrPressOutside';
import { SHIPPED_CREDITS, type ListedLicence, type ListedSource } from './sourcesAndCredits';

export function SourcesDialog({
  sources,
  lookups,
  basemaps,
  assumptions,
  onClose,
}: {
  sources: readonly ListedSource[];
  lookups: readonly ListedSource[];
  basemaps: readonly ListedSource[];
  assumptions?: ReactNode;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const panel = useRef<HTMLDivElement | null>(null);
  const titleId = useId();
  useClosesOnEscapeOrPressOutside(true, panel, onClose);

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/30 p-4">
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        className={`max-h-full w-full overflow-auto rounded-md bg-white p-4 text-sm shadow-lg dark:bg-zinc-900 ${
          assumptions === undefined ? 'max-w-lg' : 'max-w-6xl'
        }`}
      >
        <div className="flex items-center justify-between">
          <h2 id={titleId} className="text-base font-bold">
            {t('study.sources.title')}
          </h2>
          <button type="button" onClick={onClose} className="px-2 py-1 text-zinc-600 dark:text-zinc-300">
            {t('study.sources.close')}
          </button>
        </div>
        {assumptions}
        <Listed heading={t('study.sources.data')} listed={sources} />
        <Listed heading={t('study.sources.lookups')} listed={lookups} />
        <Listed heading={t('study.sources.basemaps')} listed={basemaps} />
        <section aria-label={t('study.sources.software')} className="mt-3">
          <h3 className="font-semibold">{t('study.sources.software')}</h3>
          <ul>
            {SHIPPED_CREDITS.map((credit) => (
              <li key={credit.name}>
                <span>{credit.name}</span> <span className="text-zinc-500 dark:text-zinc-400">{credit.licence}</span>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </div>
  );
}

function Listed({ heading, listed }: { heading: string; listed: readonly ListedSource[] }) {
  const { t } = useTranslation();
  return (
    <section aria-label={heading} className="mt-3">
      <h3 className="font-semibold">{heading}</h3>
      {listed.length === 0 ? (
        <p className="text-zinc-500 dark:text-zinc-400">{t('study.sources.none')}</p>
      ) : (
        <ul>
          {listed.map((source) => (
            <li key={source.name} aria-label={source.name} className="mt-1">
              <span className="font-medium">{source.name}</span>
              {source.credits.map((credit) => (
                <p key={credit} className="text-xs text-zinc-600 dark:text-zinc-300">
                  {credit}
                </p>
              ))}
              {source.licences.map((licence) => (
                <Licence key={licence.name} licence={licence} />
              ))}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function Licence({ licence }: { licence: ListedLicence }) {
  const { t } = useTranslation();
  const commercialUse = t(
    licence.commercialUseAllowed === null
      ? 'study.sources.answers.notStated'
      : licence.commercialUseAllowed
        ? 'study.sources.answers.allowed'
        : 'study.sources.answers.notAllowed',
  );
  const creditRequired = t(
    licence.creditRequired === null
      ? 'study.sources.answers.notStated'
      : licence.creditRequired
        ? 'study.sources.answers.yes'
        : 'study.sources.answers.no',
  );
  return (
    <div className="ml-3 mt-1 text-xs">
      {licence.termsAddress === null ? (
        <span>{licence.name}</span>
      ) : (
        <a href={licence.termsAddress} target="_blank" rel="noreferrer" className="underline">
          {licence.name}
        </a>
      )}
      {licence.creditLine !== null && <p>{licence.creditLine}</p>}
      <p>{t('study.sources.commercialUse', { answer: commercialUse })}</p>
      <p>{t('study.sources.creditRequired', { answer: creditRequired })}</p>
    </div>
  );
}
